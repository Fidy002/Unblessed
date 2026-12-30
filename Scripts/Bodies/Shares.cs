using System;
using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// One movement seen apart from the body it was made on: how far each bone is turned from how it was made, picture by picture.
sealed class Turned
{
    public readonly float Length;
    public readonly int Pictures;
    /// How far the hips have moved, for every metre they are above the ground.
    public readonly Vector3[] Hips;
    readonly Dictionary<string, Quaternion[]> turns = new();
    readonly Dictionary<string, Vector3> places = new();
    readonly bool mirrored;

    /// mirrored: the same with the other hand.
    public Turned(Animation movement, Skeleton3D model, bool mirrored, float finely)
    {
        this.mirrored = mirrored;
        Length = (float)movement.Length;
        Pictures = Mathf.Max(2, Mathf.CeilToInt(Length * Clip.Rate * finely) + 1);
        Hips = new Vector3[Pictures];
        int count = model.GetBoneCount(), hips = model.FindBone("pelvis");
        var turning = new int[count];
        Array.Fill(turning, -1);
        int moving = -1;
        for (int t = 0; t < movement.GetTrackCount(); t++)
        {
            int bone = model.FindBone(movement.TrackGetPath(t).GetConcatenatedSubNames());
            if (bone < 0 || movement.TrackGetKeyCount(t) == 0) continue;
            if (movement.TrackGetType(t) == Animation.TrackType.Rotation3D) turning[bone] = t;
            else if (movement.TrackGetType(t) == Animation.TrackType.Position3D && bone == hips) moving = t;
        }
        var all = new Quaternion[count][];
        for (int i = 0; i < count; i++)
        {
            turns[model.GetBoneName(i)] = all[i] = new Quaternion[Pictures];
            places[model.GetBoneName(i)] = model.GetBoneGlobalRest(i).Origin;
        }
        var now = new Transform3D[count];
        for (int p = 0; p < Pictures; p++)
        {
            double time = Length * p / (Pictures - 1);
            for (int i = 0; i < count; i++)
            {
                Transform3D rest = model.GetBoneRest(i);
                Quaternion turn = turning[i] >= 0 ? movement.RotationTrackInterpolate(turning[i], time) : rest.Basis.GetRotationQuaternion();
                Vector3 at = i == hips && moving >= 0 ? movement.PositionTrackInterpolate(moving, time) : rest.Origin;
                int parent = model.GetBoneParent(i);
                now[i] = (parent < 0 ? Transform3D.Identity : now[parent]) * new Transform3D(new Basis(turn.Normalized()), at);
                all[i][p] = (now[i].Basis.GetRotationQuaternion() * model.GetBoneGlobalRest(i).Basis.GetRotationQuaternion().Inverse()).Normalized();
            }
            Vector3 home = model.GetBoneGlobalRest(hips).Origin, off = (now[hips].Origin - home) / home.Y;
            Hips[p] = mirrored ? off * new Vector3(-1f, 1f, 1f) : off;
        }
    }

    string Name(string bone) => !mirrored ? bone : bone.EndsWith("_l") ? bone[..^1] + "r" : bone.EndsWith("_r") ? bone[..^1] + "l" : bone;

    public Quaternion Of(string bone, int picture)
    {
        Quaternion q = turns[Name(bone)][picture];
        return mirrored ? new Quaternion(q.X, -q.Y, -q.Z, q.W) : q;
    }
    /// Which way a limb runs there, as it was made.
    public Vector3 Way(string from, string to)
    {
        Vector3 way = places[Name(to)] - places[Name(from)];
        return mirrored ? way * new Vector3(-1f, 1f, 1f) : way;
    }
}

/// The blows everybody shares, on bodies that are not built like the one they were made on: with hands at the ends of a stray's arms,
/// with more than two arms, or with the weapon between the teeth. What the blow has nothing to do with stays as it is when the body stands.
///   Maul/Side@low_hand_r    this blow, struck with this hand; one on the left strikes it mirrored
///   Bow/Shot@both           with the first right and the first left hand together
///   MawCut/Side             made on the wolf: only its trunk and its head
public static class Shares
{
    /// Whether the usual way will not do.
    public static bool Special(string clip, Figure body) => clip.Contains('@') || Maw(clip) || body.Find("armR_upper") != null;
    static bool Maw(string clip) => clip.StartsWith("Maw");

    /// known: what this body can do already, among it how it stands.
    public static Clip Fit(string name, Animation movement, Figure body, IReadOnlyDictionary<string, Clip> known, float finely = 2f)
    {
        Clip still = known.TryGetValue("Still", out Clip of) || known.TryGetValue("Idle", out of) ? of : throw new ArgumentException("Nobody knows how this one stands: " + name);
        bool maw = Maw(name), small = body.Find("armR_upper") != null, stray = !maw && small;
        string hand = name.Contains('@') ? name[(name.IndexOf('@') + 1)..] : "armR_end";
        string[] hands = maw ? Array.Empty<string>() : hand != "both" ? new[] { hand } : small ? new[] { "armR_end", "armL_end" } : new[] { "hand_r", "hand_l" };
        bool Lefty(Joint end) => body.Rest[end.Index].Origin.X > 0f;
        bool left = hands.Length == 1 && Lefty(body.Find(hand)); // struck with the left, it is all mirrored
        Turned it = null;
        On(maw, model => it = new Turned(movement, model, left, finely));

        int own = body.Joints.Length, hips = body.IndexOf(Bone.Hips);
        // How it stands, seen from its feet.
        var stands = new Quaternion[own];
        for (int i = 0; i < own; i++) stands[i] = Above(i, stands) * still.Turns[i];
        var source = new string[own];
        var bend = new Quaternion[own];
        var trunk = new (string low, string top, float share)[own];
        var holds = new bool[own]; // legs stay where they are, however the trunk turns

        foreach (Joint[] arm in Array.ConvertAll(hands, h => Arm(body, h)))
        for (int k = 0; k < arm.Length; k++)
        {
            string side = Lefty(arm[2]) ? "_l" : "_r";
            string[] bones = { "upperarm" + side, "lowerarm" + side, "hand" + side, "middle_01" + side };
            int i = arm[k].Index;
            source[i] = bones[k];
            bend[i] = Mathx.FromTo(k < 2 ? body.Rest[arm[k + 1].Index].Origin - body.Rest[i].Origin : Out(body, arm[2]), it.Way(bones[k], bones[k + 1]));
        }
        if (maw || stray)
        {
            foreach ((string bone, string low, string high, float share) in Trunk(body, maw)) trunk[body.Find(bone).Index] = (low, high, share);
            for (int i = 0; i < own; i++) holds[i] = trunk[i].low == null && source[i] == null && body.Joints[i].Parent.Index is var on && on >= 0 && trunk[on].low != null && body.Joints[i].Name != "jaw";
        }
        else
            foreach (string bone in new[] { "pelvis", "spine_01", "spine_02", "spine_03", "neck_01", "Head", "thigh_l", "calf_l", "foot_l", "ball_l", "thigh_r", "calf_r", "foot_r", "ball_r" })
                if (body.Find(bone) is Joint j)
                {
                    source[j.Index] = bone;
                    string next = bone.StartsWith("thigh") ? "calf" + bone[^2..] : bone.StartsWith("calf") ? "foot" + bone[^2..] : null;
                    bend[j.Index] = next == null ? Quaternion.Identity : Mathx.FromTo(body.Rest[body.Find(next).Index].Origin - body.Rest[j.Index].Origin, it.Way(bone, next));
                }

        var clip = new Clip(name, it.Length, own, it.Pictures);
        var turned = new Quaternion[own];
        float tall = body.Rest[hips].Origin.Y;
        for (int p = 0; p < clip.Pictures; p++)
        {
            for (int i = 0; i < own; i++)
            {
                Quaternion above = Above(i, turned);
                if (source[i] != null) turned[i] = it.Of(source[i], p) * bend[i] * body.Rest[i].Basis.GetRotationQuaternion();
                else if (trunk[i].low != null) turned[i] = Since(trunk[i].low, p).Slerp(Since(trunk[i].top, p), trunk[i].share) * stands[i];
                else turned[i] = holds[i] ? stands[i] : above * still.Turns[i];
                turned[i] = turned[i].Normalized();
                clip.Turns[p * own + i] = (above.Inverse() * turned[i]).Normalized();
            }
            Vector3 moved = it.Hips[p] - it.Hips[0];
            clip.Hips[p] = maw ? still.Hips[0] + moved * tall : stray ? still.Hips[0] + Vector3.Up * (0.6f * moved.Y * tall) : body.Rest[hips].Origin + it.Hips[p] * tall;
        }
        return clip;

        Quaternion Above(int i, Quaternion[] all) => body.Joints[i].Parent.Index is var on && on >= 0 ? all[on] : Quaternion.Identity;
        Quaternion Since(string bone, int p) => (it.Of(bone, p) * it.Of(bone, 0).Inverse()).Normalized();
    }

    /// The three joints of the arm this hand belongs to.
    static Joint[] Arm(Figure body, string hand)
    {
        Joint end = body.Find(hand) ?? throw new ArgumentException("There is no hand " + hand);
        return new[] { end.Parent.Parent, end.Parent, end };
    }

    /// Which way a hand runs, as it was made.
    static Vector3 Out(Figure body, Joint hand) =>
        body.Find(hand.Name.Replace("hand", "middle_01")) is Joint finger && finger != hand ? body.Rest[finger.Index].Origin - body.Rest[hand.Index].Origin : body.Rest[hand.Index].Origin - body.Rest[hand.Parent.Index].Origin;

    /// From the hips to the head, and which bones of the model move them. low and high: it goes with something between the two.
    static IEnumerable<(string bone, string low, string high, float share)> Trunk(Figure body, bool maw)
    {
        (string hips, string chest, string neck, string head) = maw ? ("pelvis", "chest", "neck", "head") : ("pelvis", "spine_03", "neck_01", "Head");
        var above = new List<Joint>();
        var below = new List<Joint>();
        Joint at = body.Find("head");
        yield return ("head", head, head, 0f);
        for (at = at.Parent; at.Name != "chest"; at = at.Parent) above.Add(at);
        yield return ("chest", chest, chest, 0f);
        for (at = at.Parent; at.Name != "pelvis"; at = at.Parent) below.Add(at);
        if (maw) yield return ("pelvis", hips, hips, 0f); // whoever holds it in his hand turns above his hips alone
        for (int i = 0; i < above.Count; i++) yield return (above[i].Name, chest, neck, 1f - (float)i / above.Count);
        for (int i = 0; i < below.Count; i++) yield return (below[i].Name, hips, chest, 1f - (i + 1f) / (below.Count + 1f));
    }

    /// Where a hand without fingers holds a blade so that it points where it does in the hand of the model.
    public static Joint Grip(Figure body, string hand)
    {
        Joint[] arm = Arm(body, hand);
        Joint held = null;
        On(false, model =>
        {
            var man = new Figure(model);
            char side = body.Rest[arm[2].Index].Origin.X > 0f ? 'l' : 'r';
            Joint like = FiendRig.Grip(man, side);
            Quaternion mine = body.Rest[arm[2].Index].Basis.GetRotationQuaternion(), his = man.Rest[like.Parent.Index].Basis.GetRotationQuaternion();
            Vector3 along = man.Rest[man.Find("middle_01_" + side).Index].Origin - man.Rest[like.Parent.Index].Origin;
            Quaternion to = mine.Inverse() * Mathx.FromTo(Out(body, arm[2]), along).Inverse() * his;
            held = new Joint("steel", arm[2]) { LocalPosition = to.Normalized() * like.LocalPosition, LocalRotation = to * like.LocalRotation };
        });
        return held;
    }

    /// The body these movements were made on.
    static void On(bool maw, Action<Skeleton3D> does)
    {
        Node scene = maw ? StrayRig.ShapeOf(StrayKind.Wolf).Body.Instantiate() : GD.Load<PackedScene>("res://Animations/UAL1_Standard.glb").Instantiate();
        var skeleton = (Skeleton3D)scene.FindChildren("*", "Skeleton3D", true, false)[0];
        if (maw)
        {
            Skeleton3D puppet = StrayPuppet.Make(skeleton, StrayRig.ShapeOf(StrayKind.Wolf), StrayStance.Of(StrayKind.Wolf));
            does(puppet);
            puppet.Free();
        }
        else does(skeleton);
        scene.Free();
    }
}
