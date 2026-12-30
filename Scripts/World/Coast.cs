using Godot;

namespace Unblessed;

/// Where the island ends: cliffs all around, and on the side of the shore a beach that runs out into the water. Only numbers.
public sealed class Coast
{
    public const float Sea = -20f;   // the height of the water at rest
    public const float Bed = Sea - 6f; // of the ground below the cliffs
    public const float Wading = 1.1f; // metres of water that reach to a man's hips: nobody gets any deeper
    const float Wide = 46f;          // metres the border between cliffs and beach takes
    const float Inland = 80f;        // farther from the water than this nobody asks about it

    readonly WorldPlan plan;
    readonly float shift;

    public Coast(WorldPlan plan, float shift) { this.plan = plan; this.shift = shift; }

    /// From the middle of the island to its edge, that way.
    public float Radius(Vector2 way) =>
        WorldPlan.Edge + 9f + (Perlin.Noise(way.X * 3.1f + shift, way.Y * 3.1f + shift) - 0.5f) * 34f + (Perlin.Noise(way.X * 15f + shift, way.Y * 15f - shift) - 0.5f) * 8f;

    /// Metres beyond the edge; below 0 on the island. Not asked for exactly where it does not matter.
    public float Out(Vector2 at)
    {
        float away = at.Length();
        return away < WorldPlan.Edge - 14f - Inland ? -Inland : away - Radius(at / away);
    }

    /// 0 where there are cliffs, 1 where there is a beach.
    public float Beach(Vector2 at)
    {
        System.Span<float> shares = stackalloc float[Biomes.Count];
        plan.Shares(at, Wide, shares);
        return Mathx.Smooth(0f, 1f, Mathx.Inverse(0.35f, 0.65f, shares[(int)Biome.Shore]));
    }

    /// Whether something that needs so much room around it stands safe from the water.
    public bool Dry(Vector2 at, float room)
    {
        float inside = -Out(at);
        return inside >= room && (inside >= Inland || inside >= 34f + room || Beach(at) < 0.02f);
    }

    /// Up and down the beach: dunes, wet sand, a long shallow, and at last the drop.
    static float Slope(float out_, float land)
    {
        if (out_ < -30f) return Mathx.Lerp(land, Sea + 1.9f, Mathx.Smooth(0f, 1f, Mathx.Inverse(-76f, -30f, out_)));
        if (out_ < -14f) return Mathf.Lerp(Sea + 1.9f, Sea, (out_ + 30f) / 16f);
        if (out_ < 3f) return Mathf.Lerp(Sea, Sea - 1f, (out_ + 14f) / 17f);
        if (out_ < 12f) return Mathf.Lerp(Sea - 1f, Sea - 1.2f, (out_ - 3f) / 9f);
        return Mathf.Lerp(Sea - 1.2f, Bed, Mathx.Inverse(12f, 42f, out_));
    }

    /// The height of the terrain, if the island went on forever at this one.
    public float Shape(Vector2 at, float land)
    {
        float out_ = Out(at);
        if (out_ <= -Inland + 2f) return land;
        float beach = Beach(at);
        // Behind the edge it falls unseen, below the rock of the wall.
        float sheer = beach < 1f ? Mathx.Lerp(land, Bed, Mathx.Smooth(0f, 1f, Mathx.Inverse(-3.1f, -1.5f, out_))) : 0f;
        return Mathx.Lerp(sheer, beach > 0f ? Slope(out_, land) : 0f, beach);
    }

    /// The upper edge of the cliffs. Along the beach it lies buried in the sand.
    public float Top(Vector2 at, float land)
    {
        float beach = Beach(at);
        return beach > 0f ? Mathx.Lerp(land, Slope(Out(at), land) - 3f, beach) : land;
    }

    /// Its corners, with the clock seen from above, so many metres farther out than it is.
    public Vector2[] Rim(float metres, float cliffs, float beach)
    {
        var rim = new Vector2[Mathf.RoundToInt(Mathf.Tau * WorldPlan.Edge / metres)];
        for (int i = 0; i < rim.Length; i++)
        {
            float angle = i * Mathf.Tau / rim.Length;
            var way = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            Vector2 edge = way * Radius(way);
            rim[i] = edge + way * (cliffs == beach ? cliffs : Mathx.Lerp(cliffs, beach, Beach(edge)));
        }
        return rim;
    }
}
