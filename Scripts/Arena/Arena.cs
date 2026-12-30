using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// One ruin somewhere in the world, with a bell and the warlord that guards it. The last arena is the seat of the mightiest:
/// a ban lies around all of it until the bells of the others have been rung.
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
    /// The grille in its gate. Null: it has none.
    public Portcullis Gate { get; private set; }
    public readonly List<FireLight> Fires = new();
    /// Around the seat of the last one, null everywhere else.
    Ban ban;
    /// The one that can only be entered once all the others are done.
    public bool IsSeat => Number == WorldPlan.Last;
    /// How far its warlord goes.
    public float Reach => IsSeat ? 78f : Radius;
    /// Where its guardian waits: before the bell, on the side of the open middle, and which way it looks.
    public (Vector3 at, float yaw) Post
    {
        get
        {
            Vector3 inward = (GlobalPosition - Bell.GlobalPosition).Flat().Normalized(), at = Bell.GlobalPosition + inward * (IsSeat ? 19f : 15f);
            return (at with { Y = GlobalPosition.Y + 0.1f }, Mathx.YawOf(inward));
        }
    }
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

    public bool Holds(Vector3 at) => (at - GlobalPosition).Flat().LengthSquared() < Reach * Reach;

    public void Settle(int number)
    {
        Number = number;
        Slab = GetNode<Node3D>("Floor");
        Gather(this, false);
        Bell.Settle(this);
        if (IsSeat) AddChild(ban = GD.Load<PackedScene>("res://Scenes/Modules/SeatBan.tscn").Instantiate<Ban>());
        // The light does not turn with the ruin.
        if (GetNodeOrNull<Node3D>("Beams") is Node3D beams) beams.GlobalTransform = new Transform3D(Basis.Identity, GlobalPosition + beams.Position);
    }

    /// The candles and the ban show how many bells are still missing: with each that has rung a candle is lit, and the part of the ban behind it dies down.
    public override void _Process(double delta)
    {
        if (ban == null || Director.Instance is not Director director) return;
        for (int i = 0; i < parts.Length; i++) World.Instance.Candles[i].Burning = director.WatchOf(i) == Watch.Rung;
        ban.Set(director.Hunts && !director.WayOpen, !director.Hunts);
        if (!ban.Visible) return;
        for (int i = 0; i < parts.Length; i++)
            parts[i] = new Vector2(Mathx.YawOf((World.Instance.Candles[i].GlobalPosition - GlobalPosition).Flat()), Mathf.MoveToward(parts[i].Y, director.WatchOf(i) == Watch.Rung ? 0f : 1f, (float)delta * 0.4f));
        ban.Tell(parts);
    }
    readonly Vector2[] parts = new Vector2[WorldPlan.Last];

    void Gather(Node node, bool small)
    {
        small |= node.IsInGroup(Details);
        if (node is Bell bell) Bell = bell;
        if (node is Portcullis gate) (Gate = gate).Number = Number;
        if (node is FireLight fire) Fires.Add(fire);
        if (small && node is GeometryInstance3D part && part.VisibilityRangeEnd == 0f) part.VisibilityRangeEnd = Seen;
        foreach (Node child in node.GetChildren()) Gather(child, small);
    }
}
