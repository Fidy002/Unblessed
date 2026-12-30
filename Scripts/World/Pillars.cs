using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// Everything round that stands in the way. Foes walk around it instead of into it.
/// A piece belongs to them if it is in the group "pillar"; its metadata say how wide it is ("radius", in metres),
/// and whether it can be entered ("hollow"): then it is only in the way of those who are outside and want to stay there.
public static class Pillars
{
    public const string Group = "pillar";

    const float Square = 16f; // metres

    /// By the square their middle is in: there are thousands of trees.
    static readonly Dictionary<(int, int), List<(Vector3 at, float radius, bool hollow)>> all = new();
    static float widest;

    public static void Forget() { all.Clear(); widest = 0f; }
    public static void Add(Node3D piece) =>
        Add(piece.GlobalPosition, (float)piece.GetMeta("radius", 1f) * piece.GlobalBasis.Scale.X, (bool)piece.GetMeta("hollow", false));
    public static void Add(Vector3 at, float radius, bool hollow = false)
    {
        (int, int) square = (In(at.X), In(at.Z));
        if (!all.TryGetValue(square, out var some)) all[square] = some = new();
        some.Add((at, radius, hollow));
        widest = Mathf.Max(widest, radius);
    }
    static int In(float metres) => Mathf.FloorToInt(metres / Square);

    /// The way to go from here to reach something at this distance straight ahead.
    public static Vector3 Around(Vector3 from, Vector3 straight, float distance, float body)
    {
        float nearest = distance;
        Vector3 way = straight;
        Vector3 to = from + straight * distance;
        float room = widest + body;
        int lastX = In(Mathf.Max(from.X, to.X) + room), lastZ = In(Mathf.Max(from.Z, to.Z) + room);
        for (int x = In(Mathf.Min(from.X, to.X) - room); x <= lastX; x++)
            for (int z = In(Mathf.Min(from.Z, to.Z) - room); z <= lastZ; z++)
            {
                if (!all.TryGetValue((x, z), out var some)) continue;
                foreach ((Vector3 at, float radius, bool hollow) in some)
                    if (Past(from, straight, distance, at, radius + body, hollow, out float ahead, out Vector3 around) && ahead < nearest)
                    {
                        nearest = ahead;
                        way = around;
                    }
            }
        return way;
    }

    /// Along the edge of one circle, on the side that is shorter. False if it is not in the way.
    static bool Past(Vector3 from, Vector3 straight, float distance, Vector3 centre, float radius, bool hollow, out float ahead, out Vector3 way)
    {
        way = straight;
        Vector3 to = (centre - from).Flat();
        ahead = to.Dot(straight);
        if (ahead <= 0f || ahead > distance) return false;
        float away = to.Length();
        if (away < 0.01f) return false;
        float goal = (to - straight * distance).Length();
        if (goal < radius)
        {
            if (hollow) return false; // the goal itself lies in there
            radius = goal * 0.95f; // whoever hides right behind it is not safe there
        }
        if ((to - straight * ahead).Length() >= radius || hollow && away < radius) return false;
        float side = Mathx.Cross(to, straight).Y >= 0f ? 1f : -1f;
        float turn = away <= radius ? 90f : Mathf.Asin(radius / away) * Mathx.Deg;
        way = Mathx.Yaw(side * turn) * (to / away);
        return true;
    }
}
