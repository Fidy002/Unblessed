using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// One ruin with a bell in the middle. Exactly one warlord answers it.
public sealed partial class Arena : Node3D
{
    /// Its warlord neither leaves this circle nor cares for anyone outside of it.
    public const float Radius = 60f;
    /// How much larger than the 33 metres it was drawn up for. Its buildings and its bell are too.
    public const float Larger = Radius / 33f;

    /// Heights of the stones that are seen, baked byte by byte.
    [Export(PropertyHint.File, "*.bytes")] public string GroundMap = "res://Art/Ruins/Ground.bytes";

    /// The one that is being played in.
    public static Arena Current { get; private set; }

    public Node3D Slab { get; private set; }
    public Bell Bell { get; private set; }
    public readonly List<FireLight> Fires = new();
    /// Where the warlord appears.
    public Vector3 Gate => GetNode<Node3D>("WarlordGate").GlobalPosition;
    readonly List<(Vector3 at, float radius)> pillars = new();

    public override void _EnterTree() => Current = this;
    public override void _ExitTree() { if (Current == this) Current = null; }

    public override void _Ready()
    {
        Slab = GetNode<Node3D>("Floor");
        Gather(this);
        Bell?.Settle(this);
    }

    void Gather(Node node)
    {
        if (node is Bell bell) Bell = bell;
        if (node is FireLight fire) Fires.Add(fire);
        if (node is Node3D thing && node.IsInGroup("pillar")) pillars.Add((thing.GlobalPosition, (float)node.GetMeta("radius", 1f)));
        foreach (Node child in node.GetChildren()) Gather(child);
    }

    /// Where the player with that number begins, and which way he looks.
    public (Vector3 at, float yaw) StartOf(int number)
    {
        Vector3 start = GetNode<Node3D>("Start").GlobalPosition;
        float aside = number == 0 ? 0f : (number % 2 == 1 ? 1f : -1f) * 2f * ((number + 1) / 2);
        start += Mathx.Right * aside;
        return (start, Mathx.YawOf((GlobalPosition - start).Flat()));
    }

    /// The way to go from here to reach something at this distance straight ahead, around whatever stands in between.
    public Vector3 Around(Vector3 from, Vector3 straight, float distance, float body)
    {
        float nearest = distance;
        Vector3 way = straight;
        foreach ((Vector3 at, float radius) in pillars)
            if (Past(from, straight, distance, at, radius + body, out float ahead, out Vector3 around) && ahead < nearest)
            {
                nearest = ahead;
                way = around;
            }
        return way;
    }

    /// Along the edge of one circle, on the side that is shorter. False if it is not in the way.
    static bool Past(Vector3 from, Vector3 straight, float distance, Vector3 centre, float radius, out float ahead, out Vector3 way)
    {
        way = straight;
        Vector3 to = (centre - from).Flat();
        ahead = to.Dot(straight);
        float away = to.Length();
        if (ahead <= 0f || away < 0.01f) return false;
        float goal = (to - straight * distance).Length();
        if (goal < radius) radius = goal * 0.95f; // whoever hides right behind it is not safe there
        if (ahead > distance || (to - straight * ahead).Length() >= radius) return false;
        float side = Mathx.Cross(to, straight).Y >= 0f ? 1f : -1f;
        float turn = away <= radius ? 90f : Mathf.Asin(radius / away) * Mathx.Deg;
        way = Mathx.Yaw(side * turn) * (to / away);
        return true;
    }
}
