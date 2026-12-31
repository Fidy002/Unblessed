#if TOOLS
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// Leaves of a movement only the poses that make it. What was there before stays in Animations/Originals,
/// and the button "Original" in the editor brings it back, one movement at a time.
///   godot --headless --path . res://addons/animation_desk/Bake.tscn -- Few Hero Roll Death01
public sealed partial class ClipBaker
{
    // By how much a movement may change: metres a joint, degrees a bone, degrees a finger, metres the end of a blade.
    const float MayMove = 0.06f, MayTurn = 15f, MayCurl = 40f, MaySwing = 0.18f, Blade = 0.9f;

    void Few(string kind, string[] names)
    {
        var scene = GD.Load<PackedScene>($"res://Art/{kind}/Models/{kind}.glb");
        Node model = scene.Instantiate();
        AddChild(model);
        var skeleton = (Skeleton3D)model.FindChildren("*", "Skeleton3D", true, false)[0];
        string path = "Model/" + model.GetPathTo(skeleton);
        var body = new Figure(skeleton);
        DirAccess.MakeDirRecursiveAbsolute($"res://Animations/Originals/{kind}");
        if (!FileAccess.FileExists("res://Animations/Originals/.gdignore")) FileAccess.Open("res://Animations/Originals/.gdignore", FileAccess.ModeFlags.Write).Close();
        foreach (string name in names)
        {
            string file = ClipLibrary.FileOf(kind, name), kept = $"res://Animations/Originals/{kind}/{name}.tres";
            if (FileAccess.FileExists(kept)) { GD.Print("done before: ", name); continue; }
            var before = GD.Load<Animation>(file);
            Clip clip = ClipLibrary.Read(name, before, body);
            Animation made = Fewest(clip, body, path, before.LoopMode != Animation.LoopModeEnum.None, Moments(name));
            DirAccess.MakeDirRecursiveAbsolute(kept.GetBaseDir());
            Error error = DirAccess.CopyAbsolute(file, kept);
            if (error != Error.Ok) throw new InvalidOperationException(kept + ": " + error);
            made.ResourceName = name.GetFile();
            made.Step = 1f / 60f;
            error = ResourceSaver.Save(made, file);
            if (error != Error.Ok) throw new InvalidOperationException(file + ": " + error);
            GD.Print($"{name}: {Poses(before)} -> {Poses(made)} poses, {Keys(before)} -> {Keys(made)} keys, {Farthest(made, clip, body)}");
        }
    }

    static int Keys(Animation of) => Enumerable.Range(0, of.GetTrackCount()).Sum(of.TrackGetKeyCount);
    static int Poses(Animation of) => Enumerable.Range(0, of.GetTrackCount()).SelectMany(t => Enumerable.Range(0, of.TrackGetKeyCount(t)).Select(k => Mathf.RoundToInt(of.TrackGetKeyTime(t, k) * 60f))).Distinct().Count();

    /// Where a blow begins to cut: whoever changes the movement wants a pose right there.
    static float[] Moments(string clip) => WeaponType.All.SelectMany(w => w.Moves).Where(m => m.Clip == clip).Select(m => m.Hit).Order().ToArray();

    static Animation Fewest(Clip clip, Figure body, string path, bool loops, float[] moments, int apart = 5)
    {
        int last = clip.Pictures - 1, grid = Mathf.Max(1, Mathf.RoundToInt(last / clip.Length / 60f)); // no two poses closer than the editor's raster
        var at = new List<int> { 0 };
        if (!loops) at.Add(last);
        foreach (float moment in moments)
        {
            int p = Mathf.RoundToInt(moment / clip.Length * last / grid) * grid;
            if (p <= last && at.TrueForAll(k => Mathf.Abs(k - p) > apart * grid)) at.Add(p);
        }
        int firm = at.Count;
        (float worst, float score, float[] all) Try(List<int> keys)
        {
            float[] miss = Misses(Fitted(clip, body, path, keys.Order().Select(p => (float)p / last).ToArray(), loops), clip, body);
            return (miss.Max(), miss.Sum(m => m * m * m * m), miss);
        }
        var now = Try(at);
        while (now.worst > 1f)
        {
            int next = Enumerable.Range(1, last - 1).Where(p => p % grid == 0 && !at.Contains(p)).MaxBy(p => now.all[p]);
            at.Add(next);
            now = Try(at);
            // Each pose moves to where it helps most.
            while (true)
            {
                var others = new List<List<int>>();
                for (int i = firm; i < at.Count; i++)
                    foreach (int step in new[] { -4, -1, 1, 4 })
                    {
                        var other = new List<int>(at) { [i] = Mathf.Clamp(at[i] + step * grid, grid, last - grid) };
                        if (other.Distinct().Count() == other.Count) others.Add(other);
                    }
                if (others.Count == 0) break;
                var tried = others.AsParallel().WithDegreeOfParallelism(8).Select(o => (keys: o, how: Try(o))).MinBy(t => t.how.score);
                if (tried.how.score >= now.score * 0.93f) break;
                (at, now) = (tried.keys, tried.how);
            }
        }
        for (int i = at.Count - 1; i >= firm; i--)
        {
            var other = new List<int>(at);
            other.RemoveAt(i);
            if (Try(other).worst <= 1f) at = other;
        }
        return Fitted(clip, body, path, at.Order().Select(p => (float)p / last).ToArray(), loops);
    }

    /// Poses that were not simply cut out of the movement, but put so that what runs between them comes as close to it as it can.
    static Animation Fitted(Clip clip, Figure body, string path, float[] at, bool loops)
    {
        Animation made = Write(clip, body, path, at, loops, clip.Length);
        int keys = at.Length, pictures = clip.Pictures;
        // How much each pose counts in each picture. The engine's curves add up, so three can be asked at once.
        var share = new double[pictures, keys];
        for (int k = 0; k < keys; k += 3)
        {
            var one = new Animation { Length = clip.Length, LoopMode = made.LoopMode };
            int t = one.AddTrack(Animation.TrackType.Position3D);
            one.TrackSetInterpolationType(t, Animation.InterpolationType.Cubic);
            one.TrackSetInterpolationLoopWrap(t, loops);
            for (int i = 0; i < keys; i++) one.PositionTrackInsertKey(t, at[i] * clip.Length, new Vector3(i == k ? 1f : 0f, i == k + 1 ? 1f : 0f, i == k + 2 ? 1f : 0f));
            for (int p = 0; p < pictures; p++)
            {
                Vector3 now = one.PositionTrackInterpolate(t, clip.Length * p / (pictures - 1.0));
                for (int i = 0; i < 3 && k + i < keys; i++) share[p, k + i] = now[i];
            }
        }
        double Counts(int p) => !loops && (p == 0 || p == pictures - 1) ? 100.0 : 1.0; // it begins and ends where it did
        var sum = new double[keys, keys];
        for (int a = 0; a < keys; a++)
            for (int b = 0; b < keys; b++)
            {
                for (int p = 0; p < pictures; p++) sum[a, b] += Counts(p) * share[p, a] * share[p, b];
                if (a == b) sum[a, b] += 0.02;
            }
        double[,] back = Inverse(sum);
        Vector3[] Solve(Vector3[] miss)
        {
            var pull = new Vector3[keys];
            for (int k = 0; k < keys; k++) for (int p = 0; p < pictures; p++) pull[k] += miss[p] * (float)(Counts(p) * share[p, k]);
            var move = new Vector3[keys];
            for (int k = 0; k < keys; k++) for (int j = 0; j < keys; j++) move[k] += pull[j] * (float)back[k, j];
            return move;
        }
        var off = new Vector3[pictures];
        for (int round = 0; round < 2; round++)
            for (int t = 0; t < made.GetTrackCount(); t++)
            {
                if (made.TrackGetKeyCount(t) != keys) continue; // it never moves
                bool turns = made.TrackGetType(t) == Animation.TrackType.Rotation3D;
                int bone = turns ? Array.FindIndex(body.Joints, j => j.Name == made.TrackGetPath(t).GetConcatenatedSubNames()) : -1;
                for (int p = 0; p < pictures; p++)
                {
                    double time = clip.Length * p / (pictures - 1.0);
                    off[p] = turns ? Turning(made.RotationTrackInterpolate(t, time).Normalized().Inverse() * clip.Turns[p * clip.Bones + bone]) : clip.Hips[p] - made.PositionTrackInterpolate(t, time);
                }
                Vector3[] move = Solve(off);
                for (int k = 0; k < keys; k++)
                {
                    Variant now = made.TrackGetKeyValue(t, k);
                    if (!turns) made.TrackSetKeyValue(t, k, now.AsVector3() + move[k]);
                    else if (move[k].Length() > 1e-5f) made.TrackSetKeyValue(t, k, (now.AsQuaternion() * new Quaternion(move[k].Normalized(), move[k].Length())).Normalized());
                }
            }
        return made;
    }

    /// Axis times angle, the short way round.
    static Vector3 Turning(Quaternion turn)
    {
        turn = turn.Normalized();
        if (turn.W < 0f) turn = -turn;
        var axis = new Vector3(turn.X, turn.Y, turn.Z);
        float sine = axis.Length();
        return sine < 1e-6f ? axis * 2f : axis / sine * (2f * Mathf.Atan2(sine, turn.W));
    }

    static double[,] Inverse(double[,] of)
    {
        int n = of.GetLength(0);
        var left = (double[,])of.Clone();
        var right = new double[n, n];
        for (int i = 0; i < n; i++) right[i, i] = 1.0;
        for (int c = 0; c < n; c++) // positive definite: no row has to change places
        {
            double by = 1.0 / left[c, c];
            for (int j = 0; j < n; j++) { left[c, j] *= by; right[c, j] *= by; }
            for (int r = 0; r < n; r++)
            {
                double times = left[r, c];
                if (r == c || times == 0.0) continue;
                for (int j = 0; j < n; j++) { left[r, j] -= times * left[c, j]; right[r, j] -= times * right[c, j]; }
            }
        }
        return right;
    }

    /// For every picture, how far the poses miss the movement. 1: as far as they may.
    static float[] Misses(Animation made, Clip clip, Figure body)
    {
        var off = new float[clip.Pictures];
        Compare(made, clip, body, (p, place, turn, curl, tip) => off[p] = Mathf.Max(Mathf.Max(place / MayMove, turn / MayTurn), Mathf.Max(curl / MayCurl, tip / MaySwing)));
        return off;
    }

    static string Farthest(Animation made, Clip clip, Figure body)
    {
        float far = 0f, turned = 0f, swung = 0f, mean = 0f;
        Compare(made, clip, body, (p, place, turn, curl, tip) => { far = Mathf.Max(far, place); turned = Mathf.Max(turned, turn); swung = Mathf.Max(swung, tip); mean += place / clip.Pictures; });
        return $"off by at most {far * 100f:0.0} cm, {turned:0} degrees, blade {swung * 100f:0} cm, usually {mean * 100f:0.0} cm";
    }

    /// A picture too early or too late is nothing anybody sees, so the nearest of three counts.
    static void Compare(Animation made, Clip clip, Figure body, Action<int, float, float, float, float> each)
    {
        Clip read = ClipLibrary.Read(clip.Name, made, body, clip.Pictures);
        int bones = clip.Bones, hips = body[Bone.Hips].Index;
        Joint blade = FiendRig.Grip(body, 'r');
        Vector3[] Places(Clip of)
        {
            var all = new Vector3[of.Pictures * (bones + 1)];
            var turns = new Quaternion[bones];
            for (int p = 0; p < of.Pictures; p++)
            {
                int row = p * (bones + 1);
                for (int i = 0; i < bones; i++)
                {
                    int above = body.Joints[i].Parent.Index;
                    Vector3 from = i == hips ? of.Hips[p] : built[i];
                    turns[i] = (above < 0 ? of.Turns[p * bones + i] : turns[above] * of.Turns[p * bones + i]).Normalized();
                    all[row + i] = above < 0 ? from : all[row + above] + turns[above] * from;
                }
                int hand = blade.Parent.Index;
                all[row + bones] = all[row + hand] + turns[hand] * (blade.LocalPosition + blade.LocalRotation * (Vector3.Up * Blade));
            }
            return all;
        }
        if (compared != clip) (built, compared) = (body.Joints.Select(j => body.Skeleton.GetBoneRest(j.Index).Origin).ToArray(), clip);
        if (original == null || original.Length != clip.Pictures * (bones + 1) || originalOf != clip) (original, originalOf) = (Places(clip), clip);
        Vector3[] now = Places(read);
        for (int p = 0; p < clip.Pictures; p++)
        {
            (float sum, float place, float turn, float curl, float tip) best = (float.MaxValue, 0f, 0f, 0f, 0f);
            for (int q = Mathf.Max(p - 1, 0); q <= Mathf.Min(p + 1, clip.Pictures - 1); q++)
            {
                float place = 0f, turn = 0f, curl = 0f;
                for (int i = 0; i < bones; i++)
                {
                    float angle = Mathf.RadToDeg(clip.Turns[q * bones + i].AngleTo(read.Turns[p * bones + i]));
                    string bone = body.Joints[i].Name;
                    if (bone.Length > 3 && bone[..3] is "ind" or "mid" or "rin" or "pin" or "thu") { curl = Mathf.Max(curl, angle); continue; }
                    place = Mathf.Max(place, original[q * (bones + 1) + i].DistanceTo(now[p * (bones + 1) + i]));
                    turn = Mathf.Max(turn, angle);
                }
                float tip = original[q * (bones + 1) + bones].DistanceTo(now[p * (bones + 1) + bones]);
                float sum = Mathf.Max(Mathf.Max(place / MayMove, turn / MayTurn), Mathf.Max(curl / MayCurl, tip / MaySwing));
                if (sum < best.sum) best = (sum, place, turn, curl, tip);
            }
            each(p, best.place, best.turn, best.curl, best.tip);
        }
    }
    static Clip compared;
    static Clip originalOf;
    static Vector3[] original, built; // where every bone is in it, and where each was made
}
#endif
