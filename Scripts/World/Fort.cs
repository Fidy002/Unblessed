using Godot;

namespace Unblessed;

/// The snowed-in fort: a wall with a gate, a tower, and behind them a cliff. What stands there is Scenes/Fort/SnowFort.tscn. Here is only what
/// the land has to know of it: level ground, and where it goes up. As the scene has it: x along the wall, +z out through the gate.
public static class Fort
{
    public const string Scene = "res://Scenes/Fort/SnowFort.tscn";
    /// Metres from its middle: so far the ground is level, and from there on it has come back to its own height.
    public const float Level = 27f, Foot = 46f;
    /// Metres from the ground to the top of its cliff.
    public const float Rise = 9f;
    /// Before the gate.
    public static readonly Vector2 Gate = new(-8f, 16f);

    /// The corners of the cliff, with the clock seen from above. The first ones are the side one sees from the yard.
    static readonly Vector2[] corners =
    {
        new(20f, -13f), new(-17.5f, -13f), new(-17.5f, 11f), new(-20f, 12.3f), new(-29f, 11.5f), new(-35f, 3f), new(-36f, -12f), new(-29f, -26f), new(-13f, -32f), new(8f, -33f), new(23f, -28f), new(26f, -19f)
    };

    /// The same with a point every few metres, not quite straight.
    public static readonly Vector2[] Rim = Drawn();

    static Vector2[] Drawn()
    {
        var all = new System.Collections.Generic.List<Vector2>();
        for (int i = 0; i < corners.Length; i++)
        {
            Vector2 from = corners[i], way = corners[(i + 1) % corners.Length] - from;
            int parts = Mathf.Max(1, Mathf.RoundToInt(way.Length() / 3.5f));
            var aside = new Vector2(way.Y, -way.X).Normalized();
            for (int k = 0; k < parts; k++)
            {
                Vector2 at = from + way * (k / (float)parts);
                all.Add(k == 0 ? at : at + aside * ((Perlin.Noise(at.X * 0.21f + 40f, at.Y * 0.21f + 40f) - 0.5f) * 1.4f));
            }
        }
        return all.ToArray();
    }

    /// From the fort into the land, and back.
    public static Vector2 Out(in WorldPlan.Place fort, Vector2 at) => fort.Flat + at.Rotated(fort.Turn * Mathx.Rad);
    public static Vector2 In(in WorldPlan.Place fort, Vector2 at) => (at - fort.Flat).Rotated(-fort.Turn * Mathx.Rad);

    /// Whether something this wide would stand in its yard, in its walls or in the way to its gate.
    public static bool Holds(in WorldPlan.Place fort, Vector2 at, float radius)
    {
        at = In(fort, at);
        return at.X > -19f - radius && at.X < 26f + radius && at.Y > -13f - radius && at.Y < 14f + radius
            || Mathf.Abs(at.X - Gate.X) < 4.5f + radius && at.Y > 0f && at.Y < Foot;
    }

    public static Cliff Cliff(in WorldPlan.Place fort)
    {
        var rim = new Vector2[Rim.Length];
        for (int i = 0; i < rim.Length; i++) rim[i] = Out(fort, Rim[i]);
        return new Cliff(Out(fort, new Vector2(-6f, -14f)), rim, fort.At.Y + Rise);
    }
}
