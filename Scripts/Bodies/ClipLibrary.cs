using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// One movement, laid out picture by picture for one kind of body.
public sealed class Clip
{
    public const float Rate = 30f;
    public readonly string Name;
    public readonly float Length;
    public readonly int Bones, Pictures;
    public readonly Quaternion[] Turns; // picture by picture, bone by bone, as the bone above sees it
    public readonly Vector3[] Hips;
    public bool ByHand; // from a file of its own

    public Clip(string name, float length, int bones, int pictures = 0)
    {
        Name = name; Length = length; Bones = bones;
        Pictures = pictures > 0 ? pictures : Mathf.Max(2, Mathf.CeilToInt(length * Rate) + 1);
        Turns = new Quaternion[Pictures * bones];
        Hips = new Vector3[Pictures];
    }

    /// The two pictures around this moment, and how far it is from the first to the second.
    public (int a, int b, float t) At(float time)
    {
        float at = Mathf.Clamp(time / Length, 0f, 1f) * (Pictures - 1);
        int a = Mathf.Min((int)at, Pictures - 2);
        return (a, a + 1, at - a);
    }
}

/// The movements everybody shares, from the Universal Animation Library. They were made for a mannequin; each kind of body gets them
/// fitted to its own bones the first time it asks.
public static class ClipLibrary
{
    static readonly string[] sources = { "res://Animations/UAL1_Standard.glb", "res://Animations/UAL2_Standard.glb" };
    static readonly Dictionary<string, Dictionary<string, Clip>> fitted = new();

    // Where these limbs point is taken from the mannequin; everything else only turns as much as it turns there.
    static readonly (string from, string to)[] limbs =
    {
        ("upperarm_l", "lowerarm_l"), ("lowerarm_l", "hand_l"), ("hand_l", "middle_01_l"), ("upperarm_r", "lowerarm_r"), ("lowerarm_r", "hand_r"), ("hand_r", "middle_01_r"),
        ("thigh_l", "calf_l"), ("calf_l", "foot_l"), ("thigh_r", "calf_r"), ("calf_r", "foot_r")
    };

    /// Movements made or reworked by hand lie here, one file each: <kind>/<clip>.tres. Where there is one, it is what is played.
    public static string FileOf(string kind, string clip) => $"res://Animations/{kind}/{clip}.tres";

    /// A blow of a moveset, <moveset>/<blow>, is made once for everybody who has hands, on the mannequin of the library.
    public static string Shared(string clip) => $"res://Animations/Movesets/{clip.Split('@')[0]}.tres"; // behind the @: with which hand, see Shares

    /// What a movement says that is made anew by hand, from nothing: which one it is to take the place of, "" if there was none.
    public const string Replaces = "replaces";
    /// It is only the pose it begins with. With a second one it counts, however unfinished it is.
    public static bool IsEmpty(Animation movement) => movement.HasMeta(Replaces) && !Enumerable.Range(0, movement.GetTrackCount()).Any(t => movement.TrackGetKeyCount(t) > 1);
    /// The clip that is played for this one: itself, or the one before it for as long as it is empty.
    public static string Played(string kind, string clip) =>
        kind == "Hero" && ResourceLoader.Exists(FileOf(kind, clip)) && GD.Load<Animation>(FileOf(kind, clip)) is { } now && IsEmpty(now) && now.GetMeta(Replaces).AsString() is not "" and var before ? before : clip;

    /// What is played: that of this very kind, before the one for everybody. Null: there is none but perhaps in the library.
    public static string Path(string kind, string clip) =>
        ResourceLoader.Exists(FileOf(kind, clip)) ? FileOf(kind, Played(kind, clip)) : clip.Contains('/') && ResourceLoader.Exists(Shared(clip)) ? Shared(clip) : null;

    /// kind: a name for this sort of body. clips: all it will ever play, or all that it now needs besides what it had.
    public static Dictionary<string, Clip> For(string kind, Figure body, IReadOnlyList<string> clips)
    {
        if (!fitted.TryGetValue(kind, out var known)) known = new Dictionary<string, Clip>();
        var shared = new List<string>();
        foreach (string name in clips)
        {
            if (known.ContainsKey(name) || Path(kind, name) is not string file) continue;
            if (file == Shared(name)) shared.Add(name);
            else known[name] = Read(name, GD.Load<Animation>(file), body);
        }
        if (shared.Count > 0)
        {
            Node scene = GD.Load<PackedScene>(sources[0]).Instantiate();
            var skeleton = (Skeleton3D)scene.FindChildren("*", "Skeleton3D", true, false)[0];
            foreach (string name in shared) known[name] = Shares.Special(name, body) ? Shares.Fit(name, GD.Load<Animation>(Shared(name)), body, known) : Fit(name, GD.Load<Animation>(Shared(name)), skeleton, body, 2f);
            scene.Free();
        }
        FitAll(body, clips, known);
        foreach (string name in clips) if (!known.ContainsKey(name)) throw new ArgumentException("There is no clip " + name);
        return fitted[kind] = known;
    }

    /// Those of the library that are not known yet.
    public static void FitAll(Figure body, IReadOnlyList<string> clips, Dictionary<string, Clip> known)
    {
        foreach (string source in sources)
        {
            bool all = true;
            foreach (string name in clips) all &= known.ContainsKey(name);
            if (all) return;
            Node scene = GD.Load<PackedScene>(source).Instantiate();
            var player = (AnimationPlayer)scene.FindChildren("*", "AnimationPlayer", true, false)[0];
            var skeleton = (Skeleton3D)scene.FindChildren("*", "Skeleton3D", true, false)[0];
            foreach (string name in clips)
                if (!known.ContainsKey(name) && Find(player, name) is Animation movement) known[name] = Fit(name, movement, skeleton, body);
            scene.Free();
        }
    }

    /// One that was made on this very body: nothing has to be fitted. Bones it does not move stay as they were made.
    public static Clip Read(string name, Animation movement, Figure body, int pictures = 0)
    {
        movement = AsPlayed(movement, body.Skeleton);
        int own = body.Joints.Length, hips = body[Bone.Hips]?.Index ?? -1, place = -1;
        var turning = new int[own];
        Array.Fill(turning, -1);
        for (int t = 0; t < movement.GetTrackCount(); t++)
        {
            string bone = movement.TrackGetPath(t).GetConcatenatedSubNames();
            int i = Array.FindIndex(body.Joints, j => j.Name == bone);
            if (i < 0 || !movement.TrackIsEnabled(t) || movement.TrackGetKeyCount(t) == 0) continue;
            if (movement.TrackGetType(t) == Animation.TrackType.Rotation3D) turning[i] = t;
            else if (movement.TrackGetType(t) == Animation.TrackType.Position3D && i == hips) place = t;
        }
        var clip = new Clip(name, (float)movement.Length, own, pictures > 0 ? pictures : Mathf.CeilToInt(movement.Length * Clip.Rate * 2f) + 1) { ByHand = true };
        for (int p = 0; p < clip.Pictures; p++)
        {
            double time = movement.Length * p / (clip.Pictures - 1);
            for (int i = 0; i < own; i++)
                clip.Turns[p * own + i] = (turning[i] >= 0 ? movement.RotationTrackInterpolate(turning[i], time) : body.Skeleton.GetBoneRest(i).Basis.GetRotationQuaternion()).Normalized();
            if (hips >= 0) clip.Hips[p] = place >= 0 ? movement.PositionTrackInterpolate(place, time) : body.Skeleton.GetBoneRest(hips).Origin; // a mere arm has none
        }
        return clip;
    }

    /// Metres one full cycle of steps covers: as fast as the foot on the ground goes back, the body goes ahead.
    /// Taken from the movement itself, so the feet do not slide however it is changed.
    public static float StrideOf(Clip clip, Figure body) =>
        StrideOf(clip, body, Vector3.Up, Mathx.Ahead, body.IndexOf(Bone.LeftFoot), body.IndexOf(Bone.LeftToes), body.IndexOf(Bone.RightFoot), body.IndexOf(Bone.RightToes));

    /// off: away from what it holds on to, the ground or a wall. way: where it goes. soles: the bones it does that with.
    public static float StrideOf(Clip clip, Figure body, Vector3 off, Vector3 way, params int[] soles)
    {
        var height = new float[soles.Length, clip.Pictures];
        var ahead = new float[soles.Length, clip.Pictures];
        for (int s = 0; s < soles.Length; s++)
            for (int p = 0; p < clip.Pictures; p++)
            {
                Vector3 at = PlaceOf(clip, body, soles[s], p);
                (height[s, p], ahead[s, p]) = (at.Dot(off), at.Dot(way));
            }
        float[] lowest = new float[soles.Length];
        for (int s = 0; s < soles.Length; s++)
        {
            lowest[s] = float.MaxValue;
            for (int p = 0; p < clip.Pictures; p++) lowest[s] = Mathf.Min(lowest[s], height[s, p]);
        }
        const float Down = 0.03f; // metres above the lowest it gets
        var paces = new List<float>();
        for (int p = 0; p < clip.Pictures - 1; p++)
            for (int s = 0; s < soles.Length; s++)
                if (height[s, p] < lowest[s] + Down && height[s, p + 1] < lowest[s] + Down && ahead[s, p] > ahead[s, p + 1]) paces.Add(ahead[s, p] - ahead[s, p + 1]);
        if (paces.Count == 0) return 0f;
        paces.Sort(); // a toe that just comes down or leaves is slower, one that slips is faster
        return paces[(int)(paces.Count * 0.65f)] * (clip.Pictures - 1);
    }

    /// Where a bone is in one picture, seen from the feet.
    public static Vector3 PlaceOf(Clip clip, Figure body, int bone, int picture)
    {
        int hips = body.IndexOf(Bone.Hips);
        Vector3 at = Vector3.Zero;
        for (int i = bone; i >= 0; i = body.Joints[i].Parent.Index)
            at = clip.Turns[picture * clip.Bones + i] * at + (i == hips ? clip.Hips[picture] : body.Skeleton.GetBoneRest(i).Origin);
        return at;
    }

    static Resource human;
    /// As it is played: where the engine would lead a joint between two poses in a way no man can go, a copy in which it goes another. See human.gd.
    public static Animation AsPlayed(Animation movement, Skeleton3D body) =>
        IsEmpty(movement) ? movement : (human ??= GD.Load<Resource>("res://Data/Human.tres")).Call("played", movement, body).As<Animation>();

    static Animation Find(AnimationPlayer player, string name)
    {
        if (player.HasAnimation(name)) return player.GetAnimation(name);
        // The engine takes the word off that tells it to loop.
        string bare = name.Replace("_Loop", "");
        return bare != name && player.HasAnimation(bare) ? player.GetAnimation(bare) : null;
    }

    /// finely: so many times as many pictures as usual.
    public static Clip Fit(string name, Animation movement, Skeleton3D model, Figure body, float finely = 1f)
    {
        int theirs = model.GetBoneCount(), own = body.Joints.Length;
        var rest = new Transform3D[theirs];
        var turning = new int[theirs];
        var moving = new int[theirs];
        for (int i = 0; i < theirs; i++)
        {
            rest[i] = model.GetBoneGlobalRest(i);
            turning[i] = moving[i] = -1;
        }
        for (int t = 0; t < movement.GetTrackCount(); t++)
        {
            int bone = model.FindBone(movement.TrackGetPath(t).GetConcatenatedSubNames());
            if (bone < 0) continue;
            if (movement.TrackGetType(t) == Animation.TrackType.Rotation3D) turning[bone] = t;
            else if (movement.TrackGetType(t) == Animation.TrackType.Position3D) moving[bone] = t;
        }

        int waist = body.Find("waist")?.Index ?? -1; // whoever has one stands on something else than two legs: that stays where it is, and what a man does with his hips is done from there up
        var match = new int[own];
        var bend = new Quaternion[own]; // from the rest of this body to that of the mannequin
        for (int i = 0; i < own; i++)
        {
            Joint joint = body.Joints[i];
            match[i] = waist >= 0 && joint.Name == "pelvis" ? -1 : model.FindBone(i == waist ? "pelvis" : joint.Name);
            bend[i] = Quaternion.Identity;
            int limb = Array.FindIndex(limbs, l => l.from == joint.Name);
            if (limb >= 0)
            {
                Joint end = body.Find(limbs[limb].to);
                bend[i] = Mathx.FromTo(body.Rest[end.Index].Origin - body.Rest[i].Origin, rest[model.FindBone(limbs[limb].to)].Origin - rest[match[i]].Origin);
            }
            else if (joint.Parent.Index >= 0 && joint.Name[^2] == '_' && joint.Name[..3] is "ind" or "mid" or "rin" or "pin" or "thu") bend[i] = bend[joint.Parent.Index];
        }

        int hips = body.IndexOf(Bone.Hips), itsHips = model.FindBone("pelvis");
        float size = body.Rest[hips].Origin.Y / rest[itsHips].Origin.Y;
        var clip = new Clip(name, (float)movement.Length, own, Mathf.Max(2, Mathf.CeilToInt(movement.Length * Clip.Rate * finely) + 1));
        var world = new Transform3D[theirs];
        var turned = new Quaternion[own];
        for (int p = 0; p < clip.Pictures; p++)
        {
            float time = (float)movement.Length * p / (clip.Pictures - 1);
            for (int i = 0; i < theirs; i++)
            {
                Transform3D pose = model.GetBoneRest(i);
                Quaternion turn = turning[i] >= 0 ? movement.RotationTrackInterpolate(turning[i], time) : pose.Basis.GetRotationQuaternion();
                Vector3 place = moving[i] >= 0 ? movement.PositionTrackInterpolate(moving[i], time) : pose.Origin;
                int parent = model.GetBoneParent(i);
                world[i] = (parent < 0 ? Transform3D.Identity : world[parent]) * new Transform3D(new Basis(turn), place);
            }
            for (int i = 0; i < own; i++)
            {
                Joint joint = body.Joints[i];
                int parent = joint.Parent.Index;
                Quaternion above = parent < 0 ? Quaternion.Identity : turned[parent], mine = body.Rest[i].Basis.GetRotationQuaternion();
                turned[i] = match[i] < 0 ? above * body.Skeleton.GetBoneRest(i).Basis.GetRotationQuaternion()
                    : (world[match[i]].Basis.GetRotationQuaternion() * rest[match[i]].Basis.GetRotationQuaternion().Inverse() * bend[i] * mine).Normalized();
                clip.Turns[p * own + i] = (above.Inverse() * turned[i]).Normalized();
            }
            // The hips go as far as its longer or shorter legs would take them.
            Joint root = body[Bone.Hips].Parent;
            Vector3 off = (world[itsHips].Origin - rest[itsHips].Origin) * size, at = body.Rest[hips].Origin + (waist < 0 ? off : Vector3.Up * (0.5f * off.Y));
            clip.Hips[p] = root.Index < 0 ? at : new Transform3D(new Basis(turned[root.Index]), body.Rest[root.Index].Origin).AffineInverse() * at;
        }
        return clip;
    }
}

/// Plays several clips at once on one figure. Whoever uses it sets the time of every clip himself with each picture.
public sealed class Mixer
{
    readonly Figure body;
    readonly Dictionary<string, int> index = new();
    Clip[] clips;
    float[] times, wanted, weights, strides;
    readonly Vector4[] sum;
    readonly int hips;
    Fitting fitting;

    /// Whoever plays these clips has got other bones than they were made on. Null: he has not.
    public Fitting Fitting { set { fitting = value; Array.Clear(strides); } }
    Vector3 Seat(Vector3 place) => fitting?.Seat(place) ?? place;

    public Mixer(string kind, Figure body, params string[] names)
    {
        this.body = body;
        Dictionary<string, Clip> all = ClipLibrary.For(kind, body, names);
        clips = Array.ConvertAll(names, n => all[n]);
        for (int i = 0; i < names.Length; i++) index[names[i]] = i;
        times = new float[clips.Length];
        wanted = new float[clips.Length];
        weights = new float[clips.Length];
        strides = new float[clips.Length];
        sum = new Vector4[body.Joints.Length];
        hips = body.IndexOf(Bone.Hips);
    }

    /// More than it was made with. kind: as in the beginning.
    public void Learn(string kind, params string[] names)
    {
        names = Array.FindAll(names, n => !index.ContainsKey(n));
        Dictionary<string, Clip> all = ClipLibrary.For(kind, body, names);
        int had = clips.Length, now = had + names.Length;
        Array.Resize(ref clips, now);
        Array.Resize(ref times, now);
        Array.Resize(ref wanted, now);
        Array.Resize(ref weights, now);
        Array.Resize(ref strides, now);
        for (int i = 0; i < names.Length; i++) { clips[had + i] = all[names[i]]; index[names[i]] = had + i; }
    }

    /// Whoever asks for the first gets the second, which it has learnt as well. True: that is not as it was.
    public bool Instead(Dictionary<string, string> of)
    {
        if (of.Count == instead.Count && !of.Except(instead).Any()) return false;
        instead = of;
        return true;
    }
    Dictionary<string, string> instead = new();
    int At(string clip) => index[instead.GetValueOrDefault(clip, clip)];
    public IEnumerable<string> Names => index.Keys;
    /// Times the seconds of the one that was asked for, to be at the same place in what is played.
    public float Fits(string clip) => clips[At(clip)].Length / clips[index[clip]].Length;

    public Clip Clip(string clip) => clips[At(clip)];
    public float Length(string clip) => clips[At(clip)].Length;
    /// Where the hips are in that clip.
    public Vector3 Place(string clip, float time)
    {
        Clip from = clips[At(clip)];
        (int a, int b, float t) = from.At(time);
        return Seat(from.Hips[a].Lerp(from.Hips[b], t));
    }
    /// Metres one cycle of it covers.
    public float Stride(string clip)
    {
        int i = At(clip);
        if (strides[i] == 0f) strides[i] = Mathf.Max(ClipLibrary.StrideOf(clips[i], body), 1f);
        return strides[i];
    }
    /// The same, but as was found out for the one from the library, as long as nobody has made another.
    public float Stride(string clip, float usual) => clips[At(clip)].ByHand ? Stride(clip) : usual;
    public void Clear() => Array.Clear(wanted);
    public void Show(string clip, float time, float weight)
    {
        int i = At(clip);
        times[i] = time;
        wanted[i] += weight;
    }
    /// Anything that goes on by itself, over and over.
    public void Loop(string clip, float time, float weight) => Show(clip, Mathx.Repeat(time, Length(clip)), weight);

    /// step: how far the weights go towards what was asked for, 1 at once. Then the body stands in the mixture.
    public void Pose(float step)
    {
        float all = 0f;
        for (int i = 0; i < clips.Length; i++)
        {
            float weight = Mathx.Lerp(weights[i], wanted[i], step);
            all += weights[i] = weight < 0.001f ? 0f : weight;
        }
        if (all <= 0f) return;
        Array.Clear(sum);
        Vector3 place = Vector3.Zero;
        for (int k = 0; k < clips.Length; k++)
        {
            if (weights[k] <= 0f) continue;
            float share = weights[k] / all;
            Clip clip = clips[k];
            (int a, int b, float t) = clip.At(times[k]);
            place += clip.Hips[a].Lerp(clip.Hips[b], t) * share;
            for (int i = 0; i < sum.Length; i++)
            {
                Quaternion p = clip.Turns[a * clip.Bones + i], q = clip.Turns[b * clip.Bones + i];
                float side = p.Dot(q) < 0f ? -t : t;
                var turn = new Vector4(p.X * (1f - t) + q.X * side, p.Y * (1f - t) + q.Y * side, p.Z * (1f - t) + q.Z * side, p.W * (1f - t) + q.W * side);
                sum[i] += turn * (sum[i].Dot(turn) < 0f ? -share : share);
            }
        }
        for (int i = 0; i < sum.Length; i++) body.Joints[i].LocalRotation = new Quaternion(sum[i].X, sum[i].Y, sum[i].Z, sum[i].W).Normalized();
        body.Joints[hips].LocalPosition = Seat(place);
    }

    /// Metres of wall one cycle of it covers. way: where he climbs.
    public float Climbs(string clip, Vector3 way)
    {
        int i = At(clip);
        if (strides[i] == 0f) strides[i] = Mathf.Max(ClipLibrary.StrideOf(clips[i], body, -Mathx.Ahead, way, body.IndexOf(Bone.LeftHand), body.IndexOf(Bone.RightHand)), 0.3f);
        return strides[i];
    }

    /// How this joint is turned in that clip, as the one above sees it.
    public Quaternion Local(string clip, float time, Joint joint)
    {
        Clip from = clips[At(clip)];
        (int a, int b, float t) = from.At(time);
        return Mathx.Between(from.Turns[a * from.Bones + joint.Index], from.Turns[b * from.Bones + joint.Index], t);
    }

    /// The same as seen from the feet.
    public Quaternion Within(string clip, float time, Joint joint)
    {
        Quaternion turn = Quaternion.Identity;
        for (; joint.Index >= 0; joint = joint.Parent) turn = Local(clip, time, joint) * turn;
        return turn.Normalized();
    }

    /// Lays one clip over all that is there.
    public void Over(string name, float time, float weight)
    {
        if (weight < 0.001f) return;
        Clip clip = clips[At(name)];
        (int a, int b, float t) = clip.At(time);
        weight = Mathx.Clamp01(weight);
        for (int i = 0; i < clip.Bones; i++)
            body.Joints[i].LocalRotation = Mathx.Between(body.Joints[i].LocalRotation, Mathx.Between(clip.Turns[a * clip.Bones + i], clip.Turns[b * clip.Bones + i], t), weight);
        body.Joints[hips].LocalPosition = body.Joints[hips].LocalPosition.Lerp(Seat(clip.Hips[a].Lerp(clip.Hips[b], t)), weight);
    }

    /// Adds only what moves in this clip, seen from its first picture: a breath on top of any pose.
    public void Add(string name, float time, float weight = 1f)
    {
        Clip clip = clips[At(name)];
        (int a, int b, float t) = clip.At(time);
        for (int i = 0; i < clip.Bones; i++)
            body.Joints[i].LocalRotation *= Mathx.Part(clip.Turns[i].Inverse() * Mathx.Between(clip.Turns[a * clip.Bones + i], clip.Turns[b * clip.Bones + i], t), weight);
        body.Joints[hips].LocalPosition += (clip.Hips[a].Lerp(clip.Hips[b], t) - clip.Hips[0]) * (weight * (fitting?.Stature.Legs ?? 1f));
    }

    /// Lays one clip over what is there, on these joints only.
    public void Over(string name, float time, float weight, int[] joints)
    {
        if (weight < 0.001f) return;
        Clip clip = clips[At(name)];
        (int a, int b, float t) = clip.At(time);
        foreach (int i in joints)
        {
            Quaternion turn = clip.Turns[a * clip.Bones + i].Slerp(clip.Turns[b * clip.Bones + i], t);
            body.Joints[i].LocalRotation = body.Joints[i].LocalRotation.Slerp(turn, Mathx.Clamp01(weight)).Normalized();
        }
    }
}
