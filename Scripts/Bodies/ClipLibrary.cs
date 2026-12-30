using System;
using System.Collections.Generic;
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

    public Clip(string name, float length, int bones)
    {
        Name = name; Length = length; Bones = bones;
        Pictures = Mathf.Max(2, Mathf.CeilToInt(length * Rate) + 1);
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

    /// kind: a name for this sort of body. clips: all it will ever play.
    public static Dictionary<string, Clip> For(string kind, Figure body, IReadOnlyList<string> clips)
    {
        if (fitted.TryGetValue(kind, out var known)) return known;
        known = new Dictionary<string, Clip>();
        foreach (string source in sources)
        {
            Node scene = GD.Load<PackedScene>(source).Instantiate();
            var player = (AnimationPlayer)scene.FindChildren("*", "AnimationPlayer", true, false)[0];
            var skeleton = (Skeleton3D)scene.FindChildren("*", "Skeleton3D", true, false)[0];
            foreach (string name in clips)
                if (!known.ContainsKey(name) && Find(player, name) is Animation movement) known[name] = Fit(name, movement, skeleton, body);
            scene.Free();
        }
        foreach (string name in clips) if (!known.ContainsKey(name)) throw new ArgumentException("There is no clip " + name);
        return fitted[kind] = known;
    }

    static Animation Find(AnimationPlayer player, string name)
    {
        if (player.HasAnimation(name)) return player.GetAnimation(name);
        // The engine takes the word off that tells it to loop.
        string bare = name.Replace("_Loop", "");
        return bare != name && player.HasAnimation(bare) ? player.GetAnimation(bare) : null;
    }

    static Clip Fit(string name, Animation movement, Skeleton3D model, Figure body)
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

        var match = new int[own];
        var bend = new Quaternion[own]; // from the rest of this body to that of the mannequin
        for (int i = 0; i < own; i++)
        {
            Joint joint = body.Joints[i];
            match[i] = model.FindBone(joint.Name);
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
        var clip = new Clip(name, (float)movement.Length, own);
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
            Vector3 at = body.Rest[hips].Origin + (world[itsHips].Origin - rest[itsHips].Origin) * size;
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
    readonly Clip[] clips;
    readonly float[] times, wanted, weights;
    readonly Vector4[] sum;
    readonly int hips;

    public Mixer(string kind, Figure body, params string[] names)
    {
        this.body = body;
        Dictionary<string, Clip> all = ClipLibrary.For(kind, body, names);
        clips = Array.ConvertAll(names, n => all[n]);
        for (int i = 0; i < names.Length; i++) index[names[i]] = i;
        times = new float[clips.Length];
        wanted = new float[clips.Length];
        weights = new float[clips.Length];
        sum = new Vector4[body.Joints.Length];
        hips = body.IndexOf(Bone.Hips);
    }

    public float Length(string clip) => clips[index[clip]].Length;
    public void Clear() => Array.Clear(wanted);
    public void Show(string clip, float time, float weight)
    {
        int i = index[clip];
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
        body.Joints[hips].LocalPosition = place;
    }

    /// Lays one clip over what is there, on these joints only.
    public void Over(string name, float time, float weight, int[] joints)
    {
        if (weight < 0.001f) return;
        Clip clip = clips[index[name]];
        (int a, int b, float t) = clip.At(time);
        foreach (int i in joints)
        {
            Quaternion turn = clip.Turns[a * clip.Bones + i].Slerp(clip.Turns[b * clip.Bones + i], t);
            body.Joints[i].LocalRotation = body.Joints[i].LocalRotation.Slerp(turn, Mathx.Clamp01(weight)).Normalized();
        }
    }
}
