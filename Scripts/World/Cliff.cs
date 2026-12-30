using Godot;

namespace Unblessed;

/// A piece of land with sheer sides all around: a table, a needle, or the other way about a pit. Only numbers, like the WorldPlan it belongs to.
/// The terrain rises behind its wall and the wall itself is a mesh of its own (CliffWall), or the rock would be smeared from top to bottom.
public sealed class Cliff
{
    public const float Cap = 3.8f; // metres the rock of the wall reaches over the edge, on to the ground above
    const float From = 1.5f, To = 3.1f; // where behind the edge the terrain climbs, unseen

    public readonly Vector2 Middle;
    public readonly float Level; // of the ground on top, or of the floor of a pit
    public readonly bool Pit;
    public readonly Vector2[] Rim; // its corners, with the clock seen from above
    public readonly float Reach;
    readonly System.Func<Vector2, float> top; // null: level

    public Cliff(Vector2 middle, float radius, float level, bool pit, ref Rng rng)
    {
        Middle = middle;
        Level = level;
        Pit = pit;
        Rim = new Vector2[Mathf.Clamp(Mathf.RoundToInt(2f * Mathf.Pi * radius / 3.5f), 10, 48)];
        float shift = rng.Range(50f, 900f), along = rng.Range(0f, Mathf.Pi), narrow = rng.Range(0.86f, 1f);
        var axis = new Vector2(Mathf.Cos(along), Mathf.Sin(along));
        for (int i = 0; i < Rim.Length; i++)
        {
            float angle = i * 2f * Mathf.Pi / Rim.Length;
            var way = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            float far = radius * Mathx.Lerp(0.78f, 1.22f, Perlin.Noise(shift + way.X * 1.3f, shift + way.Y * 1.3f));
            // A little drawn out in one direction.
            Rim[i] = middle + way * far - axis * (Mathx.Dot(way, axis) * far * (1f - narrow));
        }
        Reach = Farthest();
    }

    /// The edge of the island, as if it were one large table.
    public Cliff(WorldPlan plan)
    {
        Rim = plan.Coast.Rim(3.5f, 0f, 0f);
        Reach = Farthest();
        top = at => plan.Coast.Top(at, plan.Land(at));
    }

    /// The next step on top of another one: the same outline, smaller.
    public Cliff(Cliff below, float scale, Vector2 off, float level)
    {
        Middle = below.Middle + off;
        Level = level;
        Rim = new Vector2[below.Rim.Length];
        for (int i = 0; i < Rim.Length; i++) Rim[i] = Middle + (below.Rim[i] - below.Middle) * scale;
        Reach = Farthest();
    }

    /// With an edge drawn by hand, and quite level.
    public Cliff(Vector2 middle, Vector2[] rim, float level)
    {
        Middle = middle;
        Level = level;
        Rim = rim;
        Reach = Farthest();
        top = _ => level;
    }

    float Farthest()
    {
        float most = 0f;
        foreach (Vector2 corner in Rim) most = Mathf.Max(most, (corner - Middle).Length());
        return most;
    }

    /// Metres to the edge: above 0 within it, below 0 outside.
    public float Depth(Vector2 at)
    {
        float nearest = float.MaxValue;
        bool within = false;
        for (int i = 0, k = Rim.Length - 1; i < Rim.Length; k = i++)
        {
            Vector2 a = Rim[k], b = Rim[i], way = b - a, to = at - a;
            nearest = Mathf.Min(nearest, (to - way * Mathx.Clamp01(Mathx.Dot(to, way) / way.LengthSquared())).LengthSquared());
            if (a.Y > at.Y != b.Y > at.Y && at.X < (b.X - a.X) * (at.Y - a.Y) / (b.Y - a.Y) + a.X) within = !within;
        }
        return within ? Mathf.Sqrt(nearest) : -Mathf.Sqrt(nearest);
    }

    /// Whether it is worth asking for more: closer than this many metres to the whole thing.
    public bool Near(Vector2 at, float metres) => (at - Middle).LengthSquared() < (Reach + metres) * (Reach + metres);

    /// The ground on top, or the floor, not quite even.
    public float Ground(Vector2 at) => top != null ? top(at) :
        Level + (Perlin.Noise(at.X / 31f + 400f, at.Y / 31f + 400f) - 0.5f) * 1.2f + (Perlin.Noise(at.X / 7f + 700f, at.Y / 7f + 700f) - 0.5f) * 0.35f;

    /// The height of the terrain here, if it were this without the cliff.
    public float Shape(Vector2 at, float height)
    {
        if (!Near(at, To)) return height;
        float depth = Depth(at), share = Pit ? Mathx.Inverse(-To, -From, depth) : Mathx.Inverse(From, To, depth);
        return share <= 0f ? height : Mathx.Lerp(height, Ground(at), Mathx.Smooth(0f, 1f, share));
    }

    /// Which way is out, at a corner.
    public Vector2 Out(int corner)
    {
        Vector2 way = Rim[(corner + 1) % Rim.Length] - Rim[(corner + Rim.Length - 1) % Rim.Length];
        return new Vector2(way.Y, -way.X).Normalized();
    }
}
