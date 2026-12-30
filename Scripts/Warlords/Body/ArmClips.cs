using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// Everything a spare arm can do, one file each in Animations/Arm, made on a right arm. A left one does the same, mirrored.
/// There it stretches out to its right and strikes straight ahead. An arm on a warlord grows in some direction of its own and strikes at
/// somebody, so of a whim it takes how each joint moves, and of a blow where hand and elbow go.
public sealed class ArmClips
{
    /// Where a blow is in its clip, in seconds: drawn back, struck, over.
    static readonly float[] marks = { 0f, 0.6f, 0.8f, 1.4f };

    /// One moment of a blow that comes from the right. Hand: from the shoulder, in lengths of the arm.
    public struct Reach { public Vector3 Hand, Elbow, Point, Palm; }

    static readonly string[] styles = Enum.GetNames<ArmStyle>();

    static ArmClips all;
    public static ArmClips All => all ??= new ArmClips();

    readonly Dictionary<string, Clip> clips;
    readonly Dictionary<ArmStyle, Vector3> ends = new();
    readonly string[] names;
    readonly int[] parents;
    readonly Transform3D[] rest, local;
    readonly int upper, fore, hand;
    readonly Vector3 along;
    readonly float length;

    ArmClips()
    {
        Node scene = GD.Load<PackedScene>("res://Art/Growths/Models/ArmR.glb").Instantiate();
        var skeleton = (Skeleton3D)scene.FindChildren("*", "Skeleton3D", true, false)[0];
        var body = new Figure(skeleton);
        names = body.Joints.Select(j => Bare(j.Name)).ToArray();
        parents = body.Joints.Select(j => j.Parent.Index).ToArray();
        rest = body.Rest;
        local = body.Joints.Select(j => skeleton.GetBoneRest(j.Index)).ToArray();
        clips = ClipLibrary.For("Arm", body, Enum.GetNames<ArmWhims.Whim>().Concat(Enum.GetNames<ArmStyle>()).ToArray());
        scene.Free();
        (upper, fore, hand) = (IndexOf("upperarm"), IndexOf("lowerarm"), IndexOf("hand"));
        along = (rest[IndexOf("middle_01")].Origin - rest[hand].Origin).Normalized();
        length = rest[upper].Origin.DistanceTo(rest[fore].Origin) + rest[fore].Origin.DistanceTo(rest[hand].Origin);
        foreach (ArmStyle how in Enum.GetValues<ArmStyle>()) ends[how] = At(how, 2f).Hand;
    }

    /// Without the side it is on.
    static string Bare(string bone) => bone.EndsWith("_r") || bone.EndsWith("_l") ? bone[..^2] : bone;
    public int IndexOf(string bone) => Array.IndexOf(names, Bare(bone));
    public int Joints => names.Length;
    public float Length(string clip) => clips[clip].Length;

    static Quaternion Turn(Clip clip, float time, int joint)
    {
        (int a, int b, float t) = clip.At(time);
        return Mathx.Between(clip.Turns[a * clip.Bones + joint], clip.Turns[b * clip.Bones + joint], t);
    }

    /// How far this joint has turned from its rest, about the axes of the arm as it was made.
    public Quaternion Moved(string clip, float time, int joint)
    {
        Quaternion made = rest[joint].Basis.GetRotationQuaternion();
        return (made * local[joint].Basis.GetRotationQuaternion().Inverse() * Turn(clips[clip], time, joint) * made.Inverse()).Normalized();
    }

    /// The same on the other side.
    public static Quaternion Mirrored(Quaternion q) => new(q.X, -q.Y, -q.Z, q.W);

    static float Moment(float at)
    {
        int i = Mathf.Clamp((int)at, 0, 2);
        return Mathx.Lerp(marks[i], marks[i + 1], at - i);
    }

    /// at: 0 to 1 it draws back, to 2 it strikes, to 3 it lets go again.
    public Quaternion Moved(ArmStyle how, float at, int joint) => Moved(styles[(int)how], Moment(at), joint);

    /// left: the same blow, coming from the other side.
    public Reach At(ArmStyle how, float at, bool left = false)
    {
        Clip clip = clips[styles[(int)how]];
        float time = Moment(at);
        Transform3D Place(int joint)
        {
            var here = new Transform3D(new Basis(Turn(clip, time, joint)), local[joint].Origin);
            return parents[joint] < 0 ? here : Place(parents[joint]) * here;
        }
        Transform3D end = Place(hand);
        Vector3 root = Place(upper).Origin, bend = Place(fore).Origin;
        Quaternion turned = end.Basis.GetRotationQuaternion() * rest[hand].Basis.GetRotationQuaternion().Inverse();
        Vector3 Side(Vector3 v) => left ? v with { X = -v.X } : v;
        return new Reach { Hand = Side((end.Origin - root) / length), Elbow = Side(bend - (root + end.Origin) * 0.5f), Point = Side(turned * along), Palm = Side(turned * Vector3.Down) };
    }

    /// Where the hand is when the blow is over.
    public Vector3 End(ArmStyle how) => ends[how];
}
