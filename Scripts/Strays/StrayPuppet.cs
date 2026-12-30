using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// The body of a stray as something to move by hand. In its mesh all bones lie side by side; here each hangs on the one before, as in
/// anything that lives, and as long as this kind has them. The movements in Animations are made on this one.
static class StrayPuppet
{
    /// flat: the skeleton of its mesh. halves: also the bones that only round off its joints, see HalfJoints.
    public static Skeleton3D Make(Skeleton3D flat, StrayShape shape, StrayStance stance, bool halves = false)
    {
        var made = new Skeleton3D { Name = "Skeleton3D" };
        var turned = new Dictionary<string, Quaternion>();
        Add("pelvis", null, flat.GetBoneRest(flat.FindBone("pelvis")).Origin);
        Add("chest", "pelvis", Vector3.Zero);
        Add("neck", "chest", shape.Neck * stance.trunk);
        Add("head", "neck", shape.Nape);
        if (flat.FindBone("jaw") >= 0) Add("jaw", "head", shape.Jaw);
        for (int i = 1; flat.FindBone("tail" + i) >= 0; i++) Add("tail" + i, i == 1 ? "pelvis" : "tail" + (i - 1), i == 1 ? shape.Tail : Vector3.Down * shape.TailLink);
        for (int i = 0; i < StrayMoves.Limbs.Length; i++)
        {
            bool arm = i < 2;
            string limb = StrayMoves.Limbs[i], on = arm ? "chest" : "pelvis";
            Vector3 socket = arm ? shape.Shoulder * stance.trunk : shape.Hip, lengths = (arm ? shape.Arm : shape.Leg) * (arm ? stance.arms : stance.legs);
            Add(limb + "upper", on, i % 2 == 0 ? socket : socket with { X = -socket.X });
            Add(limb + "lower", limb + "upper", Vector3.Down * lengths.X);
            Add(limb + "end", limb + "lower", Vector3.Down * lengths.Y);
            if (!halves) continue;
            Add(limb + "root", limb + "upper", Vector3.Zero);
            Add(limb + "bend1", limb + "lower", Vector3.Zero);
            Add(limb + "bend2", limb + "end", Vector3.Zero);
        }
        made.ResetBonePoses();
        return made;

        void Add(string bone, string on, Vector3 at)
        {
            int like = flat.FindBone(bone), i = made.AddBone(bone);
            Quaternion above = on == null ? Quaternion.Identity : turned[on], turn = like < 0 ? above : flat.GetBoneRest(like).Basis.GetRotationQuaternion();
            turned[bone] = turn;
            if (on != null) made.SetBoneParent(i, made.FindBone(on));
            made.SetBoneRest(i, new Transform3D(new Basis((above.Inverse() * turn).Normalized()), at));
        }
    }
}
