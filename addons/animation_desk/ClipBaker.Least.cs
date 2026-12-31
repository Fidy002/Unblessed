#if TOOLS
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// The same movement in as many poses as are asked for and no more, put where they come closest to it. Bones that hardly move get one key at the
/// beginning. It starts out from what lies in Animations/Originals, or lays the movement there first.
///   godot --headless --path . res://addons/animation_desk/Bake.tscn -- Least Hero Sword/Regular_A=4 Sword/Regular_B=4
public sealed partial class ClipBaker
{
    const float Hardly = 5f, HardlyCurls = 40f; // degrees
    const float Sunk = 0.015f; // metres: worse than a limb that is a little elsewhere is a foot in the ground

    void Least(string kind, string[] orders)
    {
        Node model = GD.Load<PackedScene>($"res://Art/{kind}/Models/{kind}.glb").Instantiate();
        AddChild(model);
        var skeleton = (Skeleton3D)model.FindChildren("*", "Skeleton3D", true, false)[0];
        string path = "Model/" + model.GetPathTo(skeleton);
        var body = new Figure(skeleton);
        foreach (string order in orders)
        {
            string name = order.Split('=')[0], file = ClipLibrary.FileOf(kind, name), kept = $"res://Animations/Originals/{kind}/{name}.tres";
            string wanted = order.Split('=')[1];
            if (!FileAccess.FileExists(kept))
            {
                DirAccess.MakeDirRecursiveAbsolute(kept.GetBaseDir());
                if (DirAccess.CopyAbsolute(file, kept) is not Error.Ok and var why) throw new InvalidOperationException(kept + ": " + why);
            }
            var before = ResourceLoader.Load<Animation>(kept, "", ResourceLoader.CacheMode.Ignore);
            Clip clip = ClipLibrary.Read(name, before, body);
            bool loops = before.LoopMode != Animation.LoopModeEnum.None;
            // A number alone: so many, wherever they serve best. Otherwise the seconds at which they are to be.
            float[] at = wanted.Contains(',') ? wanted.Split(',').Select(t => Mathf.Min(t.ToFloat() / clip.Length, 1f)).ToArray() : Best(clip, body, path, wanted.ToInt(), loops);
            Animation made = Quiet(Fitted(clip, body, path, at, loops), clip, body);
            foreach (StringName marker in before.GetMarkerNames()) made.AddMarker(marker, before.GetMarkerTime(marker));
            made.ResourceName = name.GetFile();
            made.Step = 1f / 60f;
            if (ResourceSaver.Save(made, file) is not Error.Ok and var error) throw new InvalidOperationException(file + ": " + error);
            GD.Print($"{name}: poses at {string.Join(" ", at.Select(a => (a * clip.Length).ToString("0.000")))}, {Keys(before)} -> {Keys(made)} keys, {Farthest(made, clip, body)}");
        }
    }

    /// Where so many poses serve the movement best, as shares of its length. It begins and ends with one.
    static float[] Best(Clip clip, Figure body, string path, int poses, bool loops)
    {
        int last = clip.Pictures - 1, grid = Mathf.Max(1, Mathf.RoundToInt(last / clip.Length / 60f)), room = last / grid;
        float[] Shares(int[] at) => at.Prepend(0).Append(room).Select(p => Mathf.Min((float)p * grid / last, 1f)).ToArray();
        float Score(int[] at)
        {
            Animation made = Fitted(clip, body, path, Shares(at), loops);
            return Misses(made, clip, body).Zip(Sinks(made, clip, body), (m, s) => m * m * m * m + Mathf.Pow(s / Sunk, 4f)).Sum();
        }
        bool Fits(int[] at) => at.Prepend(0).Zip(at.Append(room)).All(p => p.Second - p.First >= 4);
        int inner = poses - 2;
        (int[] at, float score) best = (null, float.MaxValue);
        // From several beginnings, as one alone gets stuck.
        foreach (float lean in new[] { 0.6f, 1f, 1.7f })
        {
            int[] at = Enumerable.Range(1, inner).Select(i => Mathf.RoundToInt(room * Mathf.Pow(i / (inner + 1f), lean))).ToArray();
            if (!Fits(at)) continue;
            float score = Score(at);
            while (true)
            {
                var others = Enumerable.Range(0, inner).SelectMany(i => new[] { -6, -3, -1, 1, 3, 6 }.Select(s => { var o = (int[])at.Clone(); o[i] += s; return o; })).Where(Fits).ToArray();
                if (others.Length == 0) break;
                var tried = others.AsParallel().WithDegreeOfParallelism(8).Select(o => (at: o, score: Score(o))).MinBy(t => t.score);
                if (tried.score >= score * 0.999f) break;
                (at, score) = tried;
            }
            if (score < best.score) best = (at, score);
        }
        return Shares(best.at ?? throw new InvalidOperationException(clip.Name + " is too short for so many poses"));
    }

    /// For every picture, how far a foot is lower than it ever was.
    static float[] Sinks(Animation made, Clip clip, Figure body)
    {
        Clip read = ClipLibrary.Read(clip.Name, made, body, clip.Pictures);
        float[] low = Heights(clip, body), now = Heights(read, body);
        float floor = low.Min();
        return Array.ConvertAll(now, h => Mathf.Max(floor - h, 0f));
    }

    /// Of the lower one of both ankles.
    static float[] Heights(Clip of, Figure body)
    {
        int hips = body[Bone.Hips].Index;
        var low = new float[of.Pictures];
        for (int p = 0; p < of.Pictures; p++)
        {
            float High(Bone bone)
            {
                Vector3 at = Vector3.Zero;
                for (Joint j = body[bone]; j.Index >= 0; j = j.Parent) at = (j.Index == hips ? of.Hips[p] : body.Skeleton.GetBoneRest(j.Index).Origin) + of.Turns[p * of.Bones + j.Index] * at;
                return at.Y;
            }
            low[p] = Mathf.Min(High(Bone.LeftFoot), High(Bone.RightFoot));
        }
        return low;
    }

    /// What hardly moves keeps the pose it begins with.
    static Animation Quiet(Animation made, Clip clip, Figure body)
    {
        for (int t = 0; t < made.GetTrackCount(); t++)
        {
            if (made.TrackGetType(t) != Animation.TrackType.Rotation3D) continue;
            string bone = made.TrackGetPath(t).GetConcatenatedSubNames();
            int i = Array.FindIndex(body.Joints, j => j.Name == bone);
            float most = 0f;
            for (int p = 0; p < clip.Pictures; p++) most = Mathf.Max(most, Mathf.RadToDeg(clip.Turns[i].AngleTo(clip.Turns[p * clip.Bones + i])));
            bool finger = bone.Length > 3 && bone[..3] is "ind" or "mid" or "rin" or "pin" or "thu";
            if (most > (finger ? HardlyCurls : Hardly)) continue;
            for (int k = made.TrackGetKeyCount(t) - 1; k > 0; k--) made.TrackRemoveKey(t, k);
        }
        return made;
    }
}
#endif
