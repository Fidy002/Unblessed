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
    /// The place of the greatest of them: on a hill in the middle of the land, the others in a ring around it.
    public const int Last = ArenaCount - 1;
    /// Metres from the middle of that hill to where its level top ends, and to its foot.
    public const float LastLevel = 90f, LastFoot = 140f;
    const float LastHigh = 18f, LastClaims = 45f; // metres; the second: how much farther than its share its land reaches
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
    /// The land around each of them. Every one is there at least once, and none beside its like.
    public readonly Biome[] Biomes;
    /// Where small enemies sit around a fire.
    public readonly Place[] Camps;
    /// Cliffs, pits and jump pads.
    public readonly Wilderness Wilds;

    /// Where the land ends and the sea begins.
    public readonly Coast Coast;

    readonly Vector2 shift;
    readonly Vector2[] spots = new Vector2[ArenaCount]; // the middles of the arenas
    readonly List<(Vector2 from, Vector2 to)> paths = new();

    public WorldPlan(int seed)
    {
        Seed = seed;
        var rng = new Rng(seed);
        shift = new Vector2(rng.Range(200f, 900f), rng.Range(200f, 900f));
        Coast = new Coast(this, rng.Range(50f, 900f));
        float begin = rng.Range(0f, 360f), first = rng.Range(0f, 360f);
        var turns = new float[ArenaCount];
        // From dice of their own.
        var pick = new Rng(seed ^ 0x2545f491);
        Styles = Spread(Shown, ref pick, _ => true);
        Styles[Last] = ArenaStyle.Ruin;
        // Snow and salt are both white, so they lie apart. The start is not at the beach.
        Biomes = Spread(new[] { Biome.Rye, Biome.Forest, Biome.Heath, Biome.Salt, Biome.Snow, Biome.Shore }, ref pick, all =>
        {
            int apart = Mathf.Abs(System.Array.IndexOf(all, Biome.Snow) - System.Array.IndexOf(all, Biome.Salt));
            return apart is not (1 or Last - 1) && all[0] != Biome.Shore && all[Last - 1] != Biome.Shore;
        });
        Biomes[Last] = Biome.Ash;
        for (int i = 0; i < Last; i++)
        {
            spots[i] = Way(first + (i + rng.Range(-0.12f, 0.12f)) * 360f / Last) * (Biomes[i] == Biome.Shore ? rng.Range(256f, 266f) : rng.Range(290f, 330f)); // the beach needs room
            turns[i] = rng.Range(0f, 360f);
        }

        // Between two of the ring, before the hill.
        Vector2 start = Way(first - 180f / Last) * 218f;
        Start = new Place(start, Hills(start), begin);
        Arenas = new Place[ArenaCount];
        for (int i = 0; i < ArenaCount; i++) Arenas[i] = new Place(spots[i], Hills(spots[i]) + (i == Last ? LastHigh : 0f), turns[i]);
        // From the start, around the ring and from everywhere to the middle there is a way without a cliff.
        paths.Add((start, Arenas[0].Flat));
        paths.Add((start, Arenas[Last - 1].Flat));
        paths.Add((start, Arenas[Last].Flat));
        for (int i = 0; i < Last; i++)
        {
            paths.Add((Arenas[Last].Flat, Arenas[i].Flat));
            paths.Add((Arenas[i].Flat, Arenas[(i + 1) % Last].Flat));
            // One leads down to the water.
            if (Biomes[i] == Biome.Shore) paths.Add((Arenas[i].Flat, Arenas[i].Flat.Normalized() * (Edge - 20f)));
        }

        var camps = new List<Place>();
        for (int tries = 0; tries < 2000 && camps.Count < 26; tries++)
        {
            Vector2 at = Way(rng.Range(0f, 360f)) * rng.Range(LastFoot + 8f, Edge - 22f);
            if (camps.Exists(c => (c.Flat - at).Length() < 44f) || (start - at).Length() < 42f || ToArena(at) < Arena.Radius + 35f || !Coast.Dry(at, 16f)) continue;
            camps.Add(new Place(at, Hills(at), rng.Range(0f, 360f)));
        }
        Camps = camps.ToArray();

        Wilds = new Wilderness(this); // asks for everything above
    }

    /// One for each arena of the ring, all kinds about equally often, and never two alike beside each other in the ring.
    static T[] Spread<T>(T[] kinds, ref Rng pick, System.Func<T[], bool> fits)
    {
        var all = new T[Last];
        int turned = pick.Range(0, kinds.Length);
        for (int i = 0; i < Last; i++) all[i] = kinds[(i + turned) % kinds.Length];
        for (int tries = 0; tries < 200; tries++)
        {
            for (int i = 0; i < Last; i++) { int k = pick.Range(i, Last); (all[i], all[k]) = (all[k], all[i]); }
            bool twins = false;
            for (int i = 0; i < Last; i++) twins |= all[i].Equals(all[(i + 1) % Last]);
            if (!twins && fits(all)) break;
        }
        System.Array.Resize(ref all, ArenaCount);
        return all;
    }

    static Vector2 Way(float degrees) => new(-Mathf.Sin(degrees * Mathx.Rad), Mathf.Cos(degrees * Mathx.Rad));
    static float Step(float from, float to, float x) => Mathx.Smooth(0f, 1f, Mathx.Inverse(from, to, x));
    float Noise(Vector2 at, float metres, float offset) => Perlin.Noise((at.X + shift.X + offset) / metres, (at.Y + shift.Y - offset) / metres);

    /// Soft ground that can be walked everywhere. How hilly and how high it is depends on the biome.
    float Hills(Vector2 at)
    {
        System.Span<float> shares = stackalloc float[Unblessed.Biomes.Count];
        Shares(at, 60f, shares);
        float much = 0f, lift = 0f;
        for (int i = 0; i < shares.Length; i++)
        {
            Unblessed.Biomes.Land land = Unblessed.Biomes.Of((Biome)i);
            much += shares[i] * land.Hills;
            lift += shares[i] * land.Lift;
        }
        return lift + ((Noise(at, 95f, 0f) - 0.5f) * 15f + (Noise(at, 38f, 71f) - 0.5f) * 3.6f) * much + (Noise(at, 9f, 133f) - 0.5f) * 0.35f;
    }

    // ---------- biomes ----------

    /// The borders between them are not straight.
    Vector2 Bent(Vector2 at) => at + new Vector2(Noise(at, 46f, 310f) - 0.5f, Noise(at, 46f, 420f) - 0.5f) * 64f + new Vector2(Noise(at, 13f, 610f) - 0.5f, Noise(at, 13f, 640f) - 0.5f) * 14f;

    float To(int spot, Vector2 at) => spots[spot].DistanceTo(at) - (spot == Last ? LastClaims : 0f);

    /// The arena to whose land this belongs.
    public int Region(Vector2 at)
    {
        at = Bent(at);
        int nearest = 0;
        for (int i = 1; i < spots.Length; i++) if (To(i, at) < To(nearest, at)) nearest = i;
        return nearest;
    }

    public Biome BiomeAt(Vector2 at) => Biomes[Region(at)];

    /// How much of each biome there is here, together 1. metres: how wide the border between two of them is.
    public void Shares(Vector2 at, float metres, System.Span<float> shares)
    {
        at = Bent(at);
        System.Span<float> away = stackalloc float[ArenaCount];
        float nearest = float.MaxValue, all = 0f;
        for (int i = 0; i < ArenaCount; i++) nearest = Mathf.Min(nearest, away[i] = To(i, at));
        shares.Clear();
        for (int i = 0; i < ArenaCount; i++)
        {
            float share = Mathx.Smooth(0f, 1f, 1f - (away[i] - nearest) / metres);
            shares[(int)Biomes[i]] += share;
            all += share;
        }
        for (int i = 0; i < shares.Length; i++) shares[i] /= all;
    }

    // ---------- questions ----------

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

    /// How far it is to the nearest arena, from its middle. The hill counts as if it were no wider than the others.
    public float ToArena(Vector2 at)
    {
        float nearest = float.MaxValue;
        for (int i = 0; i < Arenas.Length; i++) nearest = Mathf.Min(nearest, Beside(i, at));
        return nearest;
    }

    /// From the middle of the hill the first metres count as before, those of its slope hardly at all.
    float Beside(int arena, Vector2 at)
    {
        float away = (Arenas[arena].Flat - at).Length();
        return arena != Last || away <= Flat ? away : away < LastFoot ? Mathf.Lerp(Flat, Blend, (away - Flat) / (LastFoot - Flat)) : away - LastFoot + Blend;
    }

    public float ToCamp(Vector2 at)
    {
        float nearest = (Start.Flat - at).Length();
        foreach (Place c in Camps) nearest = Mathf.Min(nearest, (c.Flat - at).Length());
        return nearest;
    }

    public float Height(float x, float z)
    {
        var at = new Vector2(x, z);
        return Wilds.Shape(at, Bare(at));
    }

    /// As it would be without cliffs and pads.
    public float Bare(Vector2 at) => Coast.Shape(at, Land(at));

    /// And as it would be if there were no sea.
    public float Land(Vector2 at)
    {
        float height = Mathf.Max(Hills(at), Coast.Sea + 4f);
        for (int i = 0; i < Arenas.Length; i++)
        {
            Place a = Arenas[i];
            float away = (a.Flat - at).Length(), top = i == Last ? LastLevel : Flat, foot = i == Last ? LastFoot : Blend;
            if (away >= foot) continue;
            // Its own paving lies on top, so the ground makes room below.
            float level = a.At.Y - 0.3f * (1f - Step(Arena.Radius - 2.7f, Arena.Radius + 0.9f, away));
            height = Mathx.Lerp(level, height, Step(top, foot, away));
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
