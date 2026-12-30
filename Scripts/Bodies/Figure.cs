using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

public enum Bone : byte
{
    Hips, Spine, Chest, UpperChest, Neck, Head,
    LeftShoulder, LeftUpperArm, LeftLowerArm, LeftHand, RightShoulder, RightUpperArm, RightLowerArm, RightHand,
    LeftUpperLeg, LeftLowerLeg, LeftFoot, LeftToes, RightUpperLeg, RightLowerLeg, RightFoot, RightToes,
    LeftIndex, LeftMiddle, LeftLittle, RightIndex, RightMiddle, RightLittle
}

/// One joint of a figure, or something it holds. Position and Rotation are those in the world; whatever hangs on it comes along.
public sealed class Joint
{
    public readonly Joint Parent;
    public readonly string Name;
    public readonly int Index; // of the bone in the engine's skeleton. -1: none
    public Vector3 LocalPosition, LocalScale = Vector3.One;
    Quaternion turned = Quaternion.Identity;
    /// The engine refuses to turn anything by a quaternion that has drifted ever so little, so each one is set right at once.
    public Quaternion LocalRotation { get => turned; set => turned = value.Normalized(); }

    public Joint(string name, Joint parent, int index = -1) { Name = name; Parent = parent; Index = index; }

    public float Scale => Parent == null ? LocalScale.X : Parent.Scale * LocalScale.X; // the same along all axes, always

    public Vector3 Position
    {
        get => Parent == null ? LocalPosition : Parent.TransformPoint(LocalPosition);
        set => LocalPosition = Parent == null ? value : Parent.InverseTransformPoint(value);
    }

    public Quaternion Rotation
    {
        get => Parent == null ? turned : (Parent.Rotation * turned).Normalized();
        set => LocalRotation = Parent == null ? value : Parent.Rotation.Inverse() * value.Normalized();
    }

    public Vector3 TransformPoint(Vector3 at)
    {
        for (Joint j = this; j != null; j = j.Parent) at = j.LocalRotation * (at * j.LocalScale.X) + j.LocalPosition;
        return at;
    }
    public Vector3 InverseTransformPoint(Vector3 at) => Rotation.Inverse() * (at - Position) / Scale;
    public Vector3 TransformDirection(Vector3 way) => Rotation * way;
    public Vector3 InverseTransformDirection(Vector3 way) => Rotation.Inverse() * way;

    public Vector3 Forward => Rotation * Mathx.Ahead;
    public Vector3 Right => Rotation * Mathx.Right;
    public Vector3 Up => Rotation * Vector3.Up;

    public Transform3D World => new(new Basis(Rotation).Scaled(Vector3.One * Scale), Position);
}

/// A body made of joints. Everything that poses it works on these; once a picture the result goes to the engine's skeleton.
public sealed class Figure
{
    static readonly string[] names =
    {
        "pelvis", "spine_01", "spine_02", "spine_03", "neck_01", "Head",
        "clavicle_l", "upperarm_l", "lowerarm_l", "hand_l", "clavicle_r", "upperarm_r", "lowerarm_r", "hand_r",
        "thigh_l", "calf_l", "foot_l", "ball_l", "thigh_r", "calf_r", "foot_r", "ball_r",
        "index_01_l", "middle_01_l", "pinky_01_l", "index_01_r", "middle_01_r", "pinky_01_r"
    };

    public readonly Skeleton3D Skeleton;
    /// Its feet, turned the way its legs go. Everything else hangs on it.
    public readonly Joint Root;
    public Joint[] Joints { get; private set; } // in the order of the skeleton
    public Transform3D[] Rest { get; private set; } // in the space of the skeleton
    /// How many of them are his own. Those behind belong to what hangs on him, and no movement knows them.
    public int Own { get; }
    readonly Joint[] known = new Joint[names.Length];
    readonly List<(Joint joint, Node3D node, Transform3D offset)> carried = new();
    bool[] grown; // bones whose size is not that of the bind pose

    public Joint this[Bone bone] => known[(int)bone];
    public IEnumerable<Joint> Main => Array.FindAll(known, j => j != null);

    /// on: a joint of another figure that all of this one hangs on.
    public Figure(Skeleton3D skeleton, Joint on = null)
    {
        Skeleton = skeleton;
        skeleton.TopLevel = true;
        Root = new Joint("", on);
        int count = skeleton.GetBoneCount();
        Joints = new Joint[Own = count];
        grown = new bool[count];
        Rest = new Transform3D[count];
        for (int i = 0; i < count; i++)
        {
            int parent = skeleton.GetBoneParent(i);
            Transform3D rest = skeleton.GetBoneRest(i);
            Joints[i] = new Joint(skeleton.GetBoneName(i), parent < 0 ? Root : Joints[parent], i)
            {
                LocalPosition = rest.Origin, LocalRotation = rest.Basis.GetRotationQuaternion()
            };
            Rest[i] = skeleton.GetBoneGlobalRest(i);
        }
        for (int i = 0; i < names.Length; i++) known[i] = Array.Find(Joints, j => j.Name == names[i]);
    }

    /// More joints, for something that hangs on him. Each comes after the one it hangs on. Those that are there already stay as they are.
    public void Grow(IEnumerable<(string name, string on, Transform3D rest)> more)
    {
        foreach ((string name, string on, Transform3D rest) in more)
        {
            if (Find(name) != null) continue;
            Joint above = Find(on);
            int i = Skeleton.AddBone(name);
            Skeleton.SetBoneParent(i, above.Index);
            Skeleton.SetBoneRest(i, rest);
            Skeleton.ResetBonePose(i);
            // Whoever keeps the old lists goes on with the body alone.
            Joints = Joints.Append(new Joint(name, above, i) { LocalPosition = rest.Origin, LocalRotation = rest.Basis.GetRotationQuaternion() }).ToArray();
            Rest = Rest.Append(Rest[above.Index] * rest).ToArray();
            if (born != null) born = born.Append(born[above.Index] * rest).ToArray();
            grown = grown.Append(false).ToArray();
        }
    }

    public Joint Find(string name) => Array.Find(Joints, j => j.Name == name);
    public int IndexOf(Bone bone) => this[bone].Index;

    Transform3D[] born;

    /// Bones as long as those of this stature, or its own again. Returns what carries movements over to it, null if there is nothing to do.
    /// Joints stay the same, whatever else was measured on them has to be measured anew.
    public Fitting Shape(Stature stature)
    {
        if (stature == null && born == null) return null;
        born ??= (Transform3D[])Rest.Clone();
        Transform3D[] now = stature?.Rests(this, born) ?? born;
        for (int i = 0; i < now.Length; i++)
        {
            Rest[i] = now[i];
            int above = Joints[i].Parent.Index;
            Transform3D step = above < 0 ? now[i] : now[above].AffineInverse() * now[i];
            Skeleton.SetBoneRest(i, step);
            Joints[i].LocalPosition = step.Origin;
        }
        return stature == null ? null : new Fitting(this, stature, born);
    }

    /// The feet of the body, and the way it looks.
    public void Stand(Vector3 at, Quaternion facing, float size)
    {
        Root.LocalPosition = at;
        Root.LocalRotation = facing;
        Root.LocalScale = Vector3.One * size;
    }

    /// Back to the pose it was made in, arms out.
    public void Spread()
    {
        for (int i = 0; i < Joints.Length; i++)
        {
            Transform3D rest = Skeleton.GetBoneRest(i);
            Joints[i].LocalPosition = rest.Origin;
            Joints[i].LocalRotation = rest.Basis.GetRotationQuaternion();
        }
    }

    /// From now on this node goes wherever the joint goes.
    public void Carry(Joint joint, Node3D node, Transform3D? offset = null)
    {
        node.TopLevel = true;
        carried.Add((joint, node, offset ?? Transform3D.Identity));
    }

    /// It no longer does.
    public void Drop(Node3D node) => carried.RemoveAll(c => c.node == node);

    /// Whatever hangs under this joint goes along with another body from now on. own: finds the joint there. Null: everything.
    public void Pass(Joint under, Figure to, Func<Joint, Joint> own)
    {
        for (int i = carried.Count - 1; i >= 0; i--)
        {
            (Joint joint, Node3D node, Transform3D offset) = carried[i];
            Joint bone = joint, top = joint;
            while (top != null && top != under) top = top.Parent;
            if (top != under || bone.Index < 0 || !GodotObject.IsInstanceValid(node) || node.IsQueuedForDeletion()) continue;
            carried.RemoveAt(i);
            to.carried.Add((own(bone), node, offset));
        }
    }

    public void Show()
    {
        Skeleton.GlobalTransform = Root.World;
        foreach (Joint j in Joints)
        {
            Skeleton.SetBonePosePosition(j.Index, j.LocalPosition);
            Skeleton.SetBonePoseRotation(j.Index, j.LocalRotation);
            if (j.LocalScale.X == 1f && !grown[j.Index]) continue;
            Skeleton.SetBonePoseScale(j.Index, j.LocalScale);
            grown[j.Index] = j.LocalScale.X != 1f;
        }
        foreach ((Joint joint, Node3D node, Transform3D offset) in carried) node.GlobalTransform = joint.World * offset;
    }
}
