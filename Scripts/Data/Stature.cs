using System.Linq;
using Godot;

namespace Unblessed;

/// How tall, broad and round one of the classes is, against the hero. One file for each in Data/Statures. The bones stay those of the hero, by name
/// and by turn, and only their lengths differ, so everything he can play fits them all, see Fitting. Tools/build_mannequin.py makes the jointed
/// dolls from the same files: after a change here it has to run again.
[Tool, GlobalClass]
public sealed partial class Stature : Resource
{
    /// How long each part is, times that of the hero.
    [ExportGroup("Bones")]
    [Export] public float Legs = 1f, Hips = 1f, Trunk = 1f, Shoulders = 1f, Arms = 1f, Neck = 1f, Head = 1f, Hands = 1f, Feet = 1f;

    /// How thick, times that of the hero. Of the trunk: across, and from front to back.
    [ExportGroup("Build")]
    [Export] public float Chest = 1f, ChestDepth = 1f, Waist = 1f, WaistDepth = 1f, Seat = 1f, SeatDepth = 1f, ArmGirth = 1f, LegGirth = 1f, NeckGirth = 1f, Jaw = 1f;
    /// Metres it stands out.
    [Export] public float Bust;
    /// A round belly: half of what it measures across, in height and from front to back, in metres, and where its middle is, seen from the bone spine_02.
    /// Arms and weapons keep out of it. 0: none.
    [Export] public Vector3 Belly, BellyAt;

    public static Stature Called(string name) => name == "" ? null : Kept.File<Stature>($"res://Data/Statures/{name}.tres");

    public bool Round => Belly.X > 0f;

    static readonly string[] Fingers = { "thumb", "index", "middle", "ring", "pinky" };

    /// Times what the hero has between this bone and the one above it.
    Vector3 Drawn(string bone)
    {
        string stem = bone.EndsWith("_l") || bone.EndsWith("_r") ? bone[..^2] : bone;
        return stem switch
        {
            "neck_01" => Vector3.One * Trunk,
            "Head" => Vector3.One * (Neck * Trunk),
            "clavicle" or "upperarm" => new Vector3(Shoulders, Trunk, Trunk),
            "lowerarm" or "hand" => Vector3.One * Arms,
            "thigh" => new Vector3(Hips, Trunk, Trunk),
            "calf" or "foot" => Vector3.One * Legs,
            _ => Vector3.One * (stem.StartsWith("spine") ? Trunk : stem.StartsWith("ball") ? Feet : Fingers.Any(stem.StartsWith) ? Hands : 1f)
        };
    }

    /// Where the bones of the hero are on this body at rest. born: his own.
    public Transform3D[] Rests(Figure body, Transform3D[] born)
    {
        var made = (Transform3D[])born.Clone();
        int hips = body.IndexOf(Bone.Hips);
        float ankle = born[body.IndexOf(Bone.LeftFoot)].Origin.Y, thigh = born[body.IndexOf(Bone.LeftUpperLeg)].Origin.Y;
        for (int i = 0; i < made.Length; i++)
        {
            int above = body.Joints[i].Parent.Index;
            if (i == hips) made[i].Origin = new Vector3(0f, ankle * Feet + (thigh - ankle) * Legs - (thigh - born[i].Origin.Y) * Trunk, born[i].Origin.Z * Trunk);
            else if (above >= 0 && body.Joints[above].Parent.Index >= 0) made[i].Origin = made[above].Origin + (born[i].Origin - born[above].Origin) * Drawn(body.Joints[i].Name);
        }
        return made;
    }
}
