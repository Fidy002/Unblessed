using Godot;

namespace Unblessed;

/// One body a stray can have, and what its mesh does not say. Made by Tools/convert_strays.py. Metres at size 1.
[GlobalClass]
public sealed partial class StrayShape : Resource
{
    [Export] public PackedScene Body;
    /// What sits on its back, seen from the chest. Only some have it.
    [Export] public PackedScene Crest;
    /// Where the crest burns, seen from the chest.
    [Export] public Vector3[] Wicks = System.Array.Empty<Vector3>();

    /// Places on the skin with room for an eye, seen from their bone. Ways: out of the flesh. Rooms: the widest radius.
    [Export] public int[] SpotBones = System.Array.Empty<int>();
    [Export] public Vector3[] SpotPlaces = System.Array.Empty<Vector3>(), SpotWays = System.Array.Empty<Vector3>();
    [Export] public float[] SpotRooms = System.Array.Empty<float>();

    /// Where the next bone sits, seen from the one before; right ones. Jaw and Tail only mean something if there are such bones.
    [Export] public Vector3 Neck, Shoulder, Hip, Nape, Jaw, Tail;
    /// Of a limb: its first bone, its second, and how high its last joint is above the sole.
    [Export] public Vector3 Arm, Leg;
    /// From one bone of the tail to the next.
    [Export] public float TailLink;
}
