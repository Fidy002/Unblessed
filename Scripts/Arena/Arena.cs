using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// One ruin somewhere in the world, with a bell in the middle. Exactly one warlord answers it.
public sealed partial class Arena : Node3D
{
    /// Its warlord neither leaves this circle nor cares for anyone outside of it.
    public const float Radius = 60f;
    /// How much larger than the 33 metres it was drawn up for. Its buildings and its bell are too.
    public const float Larger = Radius / 33f;
    /// What is too small to be seen from afar is in this group, and gone this many metres away.
    const string Details = "detail";
    const float Seen = 116f;

    /// Heights of the stones that are seen, baked byte by byte.
    [Export(PropertyHint.File, "*.bytes")] public string GroundMap = "res://Art/Ruins/Ground.bytes";
    /// 0 to 1: how much of the stone has grass between it.
    [Export(PropertyHint.Range, "0,1")] public float Overgrown;

    public Node3D Slab { get; private set; }
    public Bell Bell { get; private set; }
    public readonly List<FireLight> Fires = new();
    /// Where the warlord appears.
    public Vector3 Gate => GetNode<Node3D>("WarlordGate").GlobalPosition;
    /// Its place in World.Arenas, the same on every machine.
    public int Number { get; private set; }

    /// The one that is closest to this place, or null.
    public static Arena Nearest(Vector3 to)
    {
        Arena best = null;
        if (World.Instance == null) return null;
        foreach (Arena arena in World.Instance.Arenas)
            if (best == null || arena.GlobalPosition.DistanceSquaredTo(to) < best.GlobalPosition.DistanceSquaredTo(to)) best = arena;
        return best;
    }

    public bool Holds(Vector3 at) => (at - GlobalPosition).Flat().LengthSquared() < Radius * Radius;

    public void Settle(int number)
    {
        Number = number;
        Slab = GetNode<Node3D>("Floor");
        Gather(this, false);
        Bell.Settle(this);
        // The light does not turn with the ruin.
        if (GetNodeOrNull<Node3D>("Beams") is Node3D beams) beams.GlobalTransform = new Transform3D(Basis.Identity, GlobalPosition + beams.Position);
    }

    void Gather(Node node, bool small)
    {
        small |= node.IsInGroup(Details);
        if (node is Bell bell) Bell = bell;
        if (node is FireLight fire) Fires.Add(fire);
        if (small && node is GeometryInstance3D part && part.VisibilityRangeEnd == 0f) part.VisibilityRangeEnd = Seen;
        foreach (Node child in node.GetChildren()) Gather(child, small);
    }
}
