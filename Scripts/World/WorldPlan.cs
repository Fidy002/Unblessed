using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// The kinds of arena there are. World has one prefab for each, in this order.
public enum ArenaStyle { Ruin, Chapel, Carcass, Foundry }

/// The lie of the land, drawn up from one number: where the arenas and camps are, and how high the ground is everywhere.
/// Only numbers, no objects. Every machine gets the same plan from the same seed.
public sealed class WorldPlan
{
    public const int ArenaCount = 7;
    public const float Size = 990f, Edge = 440f; // metres: the whole square, and how far from its middle one can go
    public const float Flat = Arena.Radius + 4f; // around the middle of an arena
    const float Blend = Arena.Radius + 32f, PathWidth = 5f, PathEdge = 15f;

    public readonly struct Place
    {
        public readonly Vector3 At;
        public readonly float Turn;
        public Place(Vector2 at, float height, float turn) { At = new Vector3(at.X, height, at.Y); Turn = turn; }
        public Vector2 Flat => new(At.X, At.Z);
    }

    public readonly int Seed;
    public readonly Place Start;
    public readonly Place[] Arenas;
    /// The kinds a run can get. The carcass stays out until it has better bones.
    public static readonly ArenaStyle[] Shown = { ArenaStyle.Ruin, ArenaStyle.Chapel, ArenaStyle.Foundry };
    /// What each of them looks like: never the same as its neighbours, and all of them about equally often.
    public readonly ArenaStyle[] Styles;
    /// Where small enemies sit around a fire.
    public readonly Place[] Camps;
    /// Cliffs, pits and jump pads, and which kind of land is where.
    public readonly Wilderness Wilds;

    readonly Vector2 shift;
    readonly List<(Vector2 from, Vector2 to)> paths = new();

    public WorldPlan(int seed)
    {
        Seed = seed;
        var rng = new Rng(seed);
        shift = new Vector2(rng.Range(200f, 900f), rng.Range(200f, 900f));
        Start = new Place(Vector2.Zero, Hills(Vector2.Zero), rng.Range(0f, 360f));

        Arenas = new Place[ArenaCount];
        float first = rng.Range(0f, 360f);
        for (int i = 0; i < ArenaCount; i++)
        {
            // In a ring, by turns nearer and farther, so that they never touch and nobody sees a circle in it.
            bool near = i % 2 == 0 && i < ArenaCount - 1;
            Vector2 at = Way(first + (i + rng.Range(-0.09f, 0.09f)) * 360f / ArenaCount) * (near ? rng.Range(175f, 205f) : rng.Range(300f, 335f));
            Arenas[i] = new Place(at, Hills(at), rng.Range(0f, 360f));
        }
        // From the start to every arena, and from each to the next, there is a way without a cliff.
        for (int i = 0; i < ArenaCount; i++)
        {
            paths.Add((Vector2.Zero, Arenas[i].Flat));
            paths.Add((Arenas[i].Flat, Arenas[(i + 1) % ArenaCount].Flat));
        }

        var camps = new List<Place>();
        for (int tries = 0; tries < 2000 && camps.Count < 26; tries++)
        {
            Vector2 at = Way(rng.Range(0f, 360f)) * rng.Range(42f, Edge - 22f);
            if (camps.Exists(c => (c.Flat - at).Length() < 44f) || System.Array.Exists(Arenas, a => (a.Flat - at).Length() < Arena.Radius + 35f)) continue;
            camps.Add(new Place(at, Hills(at), rng.Range(0f, 360f)));
        }
        Camps = camps.ToArray();

        // From dice of their own, so that the same seed keeps its land.
        var pick = new Rng(seed ^ 0x2545f491);
        Styles = new ArenaStyle[ArenaCount];
        int turned = pick.Range(0, Shown.Length);
        for (int i = 0; i < ArenaCount; i++) Styles[i] = Shown[(i + turned) % Shown.Length];
        for (int tries = 0; tries < 200; tries++)
        {
            for (int i = 0; i < ArenaCount; i++) { int k = pick.Range(i, ArenaCount); (Styles[i], Styles[k]) = (Styles[k], Styles[i]); }
            bool twins = false;
            for (int i = 0; i < ArenaCount; i++) twins |= Styles[i] == Styles[(i + 1) % ArenaCount];
            if (!twins) break;
        }
        Wilds = new Wilderness(this); // asks for everything above
    }

    static Vector2 Way(float degrees) => new(-Mathf.Sin(degrees * Mathx.Rad), Mathf.Cos(degrees * Mathx.Rad));
    static float Step(float from, float to, float x) => Mathx.Smooth(0f, 1f, Mathx.Inverse(from, to, x));
    float Noise(Vector2 at, float metres, float offset) => Perlin.Noise((at.X + shift.X + offset) / metres, (at.Y + shift.Y - offset) / metres);

    /// Soft ground that can be walked everywhere.
    float Hills(Vector2 at) => (Noise(at, 95f, 0f) - 0.5f) * 15f + (Noise(at, 38f, 71f) - 0.5f) * 3.6f + (Noise(at, 9f, 133f) - 0.5f) * 0.35f;

    /// 0 on a path, 1 well away from all of them.
    public float OffPath(Vector2 at) => Step(PathWidth, PathEdge, ToPath(at));

    /// How bare feet have trodden the ground, 0 to 1: a narrow line along every path, half grown over again.
    public float Trodden(Vector2 at) => (1f - Step(0.4f, 1.5f, ToPath(at))) * Mathx.Lerp(0.3f, 0.95f, Noise(at, 8f, 211f));

    /// Metres to the middle of the nearest path.
    public float ToPath(Vector2 at)
    {
        Vector2 bent = at + new Vector2(Noise(at, 34f, 501f) - 0.5f, Noise(at, 34f, 733f) - 0.5f) * 26f;
        float nearest = float.MaxValue;
        foreach ((Vector2 from, Vector2 to) in paths)
        {
            Vector2 way = to - from;
            float along = Mathx.Clamp01(Mathx.Dot(bent - from, way) / way.LengthSquared());
            nearest = Mathf.Min(nearest, (bent - from - way * along).Length());
        }
        return nearest;
    }

    /// How far it is to the nearest arena, from its middle.
    public float ToArena(Vector2 at)
    {
        float nearest = float.MaxValue;
        foreach (Place a in Arenas) nearest = Mathf.Min(nearest, (a.Flat - at).Length());
        return nearest;
    }

    public float ToCamp(Vector2 at)
    {
        float nearest = at.Length();
        foreach (Place c in Camps) nearest = Mathf.Min(nearest, (c.Flat - at).Length());
        return nearest;
    }

    public float Height(float x, float z)
    {
        var at = new Vector2(x, z);
        return Wilds.Shape(at, Bare(at));
    }

    /// As it would be without cliffs and pads.
    public float Bare(Vector2 at)
    {
        float out_ = at.Length(), height = Hills(at);
        // Mountains all around, too high to look over.
        height += Step(Edge - 4f, Edge + 31f, out_) * (34f + 16f * Noise(at, 30f, 900f)) * (0.55f + 0.45f * Noise(at, 12f, 77f));
        foreach (Place a in Arenas)
        {
            float away = (a.Flat - at).Length();
            if (away >= Blend) continue;
            // Its own paving lies on top, so the ground makes room below.
            float level = a.At.Y - 0.3f * (1f - Step(Arena.Radius - 2.7f, Arena.Radius + 0.9f, away));
            height = Mathx.Lerp(level, height, Step(Flat, Blend, away));
        }
        foreach (Place c in Camps) height = Settle(c, at, height);
        height = Settle(Start, at, height);
        return height;
    }

    static float Settle(in Place place, Vector2 at, float height)
    {
        float away = (place.Flat - at).Length();
        return away >= 17f ? height : Mathx.Lerp(place.At.Y, height, Step(7f, 17f, away));
    }
}
