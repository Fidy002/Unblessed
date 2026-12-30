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
    const float LastClaims = 45f; // metres how much farther than its share its land reaches
    const float HillFoot = 190f;  // metres from its middle: only there the last of its slopes has run out
    const float AboveAll = 9f;    // metres the hill is at least higher than any other arena
    const float Steepest = 0.32f; // metres up for every metre on, that a way to the hill has at most on the whole
    public const float Flat = Arena.Radius + 4f; // around the middle of an arena
    const float Blend = Arena.Radius + 32f, Level = Arena.Radius + 10f, PathWidth = 5f, PathEdge = 15f;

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
    /// The snowed-in fort beside a path in the snow. Its turn is the way out through the gate, to that path.
    public readonly Place Keep;
    /// Cliffs, pits and jump pads.
    public readonly Wilderness Wilds;

    /// Where the land ends and the sea begins.
    public readonly Coast Coast;

    readonly Vector2 shift;
    readonly Vector2[] spots = new Vector2[ArenaCount]; // the middles of the arenas
    readonly List<(Vector2 from, Vector2 to)> paths = new();
    readonly float top = float.NaN; // of the hill. Unknown until the others have their heights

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
        // The hill is higher than everything around it, but not so high that the way up to it would be too steep.
        var heights = new float[ArenaCount];
        float highest = float.MinValue, may = float.MaxValue;
        for (int i = 0; i < Last; i++)
        {
            heights[i] = Hills(spots[i]);
            highest = Mathf.Max(highest, heights[i]);
            may = Mathf.Min(may, heights[i] + Steepest * (spots[i].Length() - LastLevel - Level));
        }
        float above = Mathf.Min(Mathf.Max(highest + AboveAll, 22f), may);
        for (int i = 0; i < Last; i++) heights[i] = Mathf.Min(heights[i], above - AboveAll);
        heights[Last] = top = above;
        Start = new Place(start, Hills(start), begin);
        Arenas = new Place[ArenaCount];
        for (int i = 0; i < ArenaCount; i++) Arenas[i] = new Place(spots[i], heights[i], turns[i]);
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
            if (Uneven(at, 14f) > 5f) continue;
            camps.Add(new Place(at, Hills(at), rng.Range(0f, 360f)));
        }
        Camps = camps.ToArray();
        Keep = Fortified(new Rng(seed ^ 0x6a09e667));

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

    /// A place for the fort in the snow: near a path, away from its arena and from camps, on ground that is not too steep. There is always one:
    /// if none has everything, it is the one that lacks least.
    Place Fortified(Rng dice)
    {
        Vector2 home = spots[System.Array.IndexOf(Biomes, Biome.Snow)], best = home;
        float least = float.MaxValue, turn = 0f;
        for (int tries = 0; tries < 4000 && least > 0f; tries++)
        {
            Vector2 at = home + Way(dice.Range(0f, 360f)) * dice.Range(Arena.Radius + 50f, 185f);
            const float near = 30f, far = 42f, step = 2f; // metres from its middle to the path
            float path = ToPath(at), lacks = Mathf.Max(near - path, 0f) * 3f + Mathf.Max(path - far, 0f);
            lacks += Mathf.Max(Arena.Radius + 10f + Fort.Foot - ToArena(at), 0f) * 3f + Mathf.Max(Fort.Foot + 17f - ToCamp(at), 0f) * 2f;
            if (!Coast.Dry(at, Fort.Foot + 4f)) lacks += 60f;
            if (lacks >= least) continue;
            for (int i = 0; i < 12; i++) if (BiomeAt(at + Way(i * 30f) * 40f) != Biome.Snow) lacks += 5f;
            lacks += Mathf.Max(Uneven(at, 34f) - 6f, 0f) * 3f;
            if (lacks >= least) continue;
            var away = new Vector2(ToPath(at + new Vector2(step, 0f)) - ToPath(at - new Vector2(step, 0f)), ToPath(at + new Vector2(0f, step)) - ToPath(at - new Vector2(0f, step)));
            if (away.LengthSquared() < 0.01f) continue; // in the middle between two
            var place = new Place(at, 0f, Mathx.YawOf(new Vector3(-away.X, 0f, -away.Y)));
            // Neither its cliff nor its tower on any path.
            foreach (Vector2 corner in Fort.Rim) lacks += Mathf.Max(9f - ToPath(Fort.Out(place, corner)), 0f);
            for (int i = 0; i < 6; i++) lacks += Mathf.Max(9f - ToPath(Fort.Out(place, new Vector2(17f, 4.7f) + Way(i * 60f) * 8f)), 0f) * 3f;
            if (lacks >= least) continue;
            least = lacks;
            best = at;
            turn = place.Turn;
        }
        return new Place(best, Hills(best), turn);
    }

    static Vector2 Way(float degrees) => new(-Mathf.Sin(degrees * Mathx.Rad), Mathf.Cos(degrees * Mathx.Rad));
    static float Step(float from, float to, float x) => Mathx.Smooth(0f, 1f, Mathx.Inverse(from, to, x));
    float Noise(Vector2 at, float metres, float offset) => Perlin.Noise((at.X + shift.X + offset) / metres, (at.Y + shift.Y - offset) / metres);

    /// The large shape of the land: heights, lowlands and the hill in the middle. How much of it there is depends on the biome.
    float Broad(Vector2 at, out float much, out float sheer)
    {
        System.Span<float> shares = stackalloc float[Unblessed.Biomes.Count];
        // Bent only a little: with the ragged borders of what grows here the ground would get too steep to walk on.
        Apart(at + new Vector2(Noise(at, 120f, 2170f) - 0.5f, Noise(at, 120f, 2230f) - 0.5f) * 40f, 90f, shares);
        float lift = 0f, wide = 0f;
        much = sheer = 0f;
        for (int i = 0; i < shares.Length; i++)
        {
            Unblessed.Biomes.Land land = Unblessed.Biomes.Of((Biome)i);
            much += shares[i] * land.Hills;
            lift += shares[i] * land.Lift;
            wide += shares[i] * land.Wide;
            sheer += shares[i] * land.Sheer;
        }
        float height = lift + (Noise(at, 95f, 0f) - 0.5f) * 15f * much;
        if (wide > 0f) height += ((Noise(at, 170f, 840f) - 0.5f) * 30f + (Noise(at, 27f, 905f) - 0.5f) * 2.2f) * wide;
        if (float.IsNaN(top)) return height;
        height = Mathf.Min(height, top - 3f);
        float away = at.DistanceTo(spots[Last]);
        return away >= HillFoot ? height : Mathx.Lerp(top, height, Step(LastLevel, HillFoot, away));
    }

    /// Soft ground that can be walked everywhere, without any cliff.
    float Hills(Vector2 at)
    {
        float broad = Broad(at, out float much, out _);
        return broad + Fine(at, much);
    }

    float Fine(Vector2 at, float much) => (Noise(at, 38f, 71f) - 0.5f) * 3.6f * much + (Noise(at, 9f, 133f) - 0.5f) * 0.35f;

    /// Metres between the lowest and the highest ground at this distance around a place.
    public float Uneven(Vector2 at, float around)
    {
        float low = Broad(at, out _, out _), high = low;
        for (int i = 0; i < 8; i++)
        {
            float there = Broad(at + Way(i * 45f) * around, out _, out _);
            low = Mathf.Min(low, there);
            high = Mathf.Max(high, there);
        }
        return high - low;
    }

    // ---------- terraces ----------

    /// Metres from one terrace of the land to the next: he climbs that in one breath.
    public const float Rise = 7.5f;
    /// Metres behind the edge of a terrace where the ground climbs, hidden by the rock of its wall. The same as with every Cliff.
    const float EdgeFrom = 1.5f, EdgeTo = 3.1f;

    /// How the large shape lies at a place. Where Sheer is 1 the land goes up in level terraces with a cliff from one to the next, where it is 0 the
    /// same height is a slope anybody can walk. In between the cliffs get lower and run out into the slope, so there is always a way around.
    public readonly struct Lay
    {
        public readonly float Height, Sheer, Edge, Much; // Edge: metres to the nearest edge of a terrace, above 0 on top of it
        public readonly Vector2 Up; // the way uphill
        public readonly int Terrace;
        public Lay(float height, float sheer, float edge, float much, Vector2 up, int terrace) { Height = height; Sheer = sheer; Edge = edge; Much = much; Up = up; Terrace = terrace; }
    }

    /// The edge between two terraces lies where the large shape has this height.
    public float EdgeHeight(int terrace) => top + (terrace + 0.5f) * Rise;

    public float Broad(Vector2 at) => Broad(at, out _, out _);

    public Lay Lie(Vector2 at)
    {
        const float step = 1.5f;
        float height = Broad(at, out float much, out float sheer);
        if (sheer > 0.02f) sheer *= Step(0.38f, 0.52f, Noise(at, 74f, 1210f));
        if (sheer > 0.02f) sheer *= Step(16f, 42f, -Coast.Out(at));
        if (sheer > 0.02f) sheer *= Step(6f, 17f, ToPath(at));
        if (sheer > 0.02f && Camps != null) sheer *= Step(17f, 28f, ToCamp(at));
        if (sheer > 0.02f && Keep.At != default) sheer *= Step(Fort.Foot, Fort.Foot + 14f, at.DistanceTo(Keep.Flat));
        // The arenas lie level anyhow, the hill has its own slopes.
        if (sheer > 0.02f) sheer *= Step(Level + 2f, Level + 20f, NearRing(at));
        if (sheer <= 0.02f) return new Lay(height, 0f, 99f, much, Vector2.Zero, 0);
        Vector2 rise = new Vector2(Broad(at + new Vector2(step, 0f)) - height, Broad(at + new Vector2(0f, step)) - height) / step;
        float slope = rise.Length();
        // Where it is nearly level nobody could tell where the edge runs.
        sheer *= Step(0.05f, 0.11f, slope);
        float over = (height - top) / Rise;
        int terrace = Mathf.FloorToInt(over);
        return new Lay(height, sheer, (over - terrace - 0.5f) * Rise / Mathf.Max(slope, 0.05f), much, slope > 1e-5f ? rise / slope : Vector2.Zero, terrace);
    }

    float NearRing(Vector2 at)
    {
        float nearest = float.MaxValue;
        for (int i = 0; i < Last; i++) nearest = Mathf.Min(nearest, spots[i].DistanceTo(at));
        return nearest;
    }

    /// Whether the wall of a terrace is so near that nothing this wide should stand here.
    public bool AtEdge(Vector2 at, float room)
    {
        Lay lie = Lie(at);
        return lie.Sheer > 0.1f && lie.Edge > -1.5f - room && lie.Edge < Cliff.Cap + room;
    }

    /// Some stretches of the paths run on a dam above the land, others have been worn down into it. Metres.
    float Swell(Vector2 at)
    {
        float path = ToPath(at);
        if (path >= 15f) return 0f;
        float much = (Noise(at, 64f, 1530f) - 0.5f) * 15f; // more often a little than a lot
        much = Mathf.Sign(much) * Mathf.Clamp(Mathf.Abs(much) - 0.7f, 0f, much > 0f ? 4.2f : 3f);
        if (much == 0f) return 0f;
        much *= Step(LastLevel + 10f, LastLevel + 45f, at.DistanceTo(spots[Last])) * Step(Level + 4f, Level + 34f, NearRing(at)) * Step(20f, 45f, ToCamp(at)) * Step(20f, 60f, -Coast.Out(at));
        System.Span<float> shares = stackalloc float[Unblessed.Biomes.Count];
        Shares(at, 60f, shares);
        return much * (1f - shares[(int)Biome.Snow] - shares[(int)Biome.Shore]) * (1f - Step(3.2f, 14f, path));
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

    /// To which biome whatever stands here belongs. Near a border the two are mixed, fewer and fewer of the one among more and more of the other.
    public Biome Drawn(Vector2 at)
    {
        System.Span<float> shares = stackalloc float[Unblessed.Biomes.Count];
        Shares(at, 80f, shares);
        // Dice of the place itself: whoever asks again gets the same answer.
        float dice = Mathx.Repeat(Mathf.Sin(at.X * 12.9898f + at.Y * 78.233f) * 4375.85f, 1f);
        for (int i = 0; i < shares.Length; i++) if ((dice -= shares[i]) < 0f) return (Biome)i;
        return BiomeAt(at);
    }

    /// How much of each biome there is here, together 1. metres: how wide the border between two of them is.
    public void Shares(Vector2 at, float metres, System.Span<float> shares) => Apart(Bent(at), metres, shares);

    void Apart(Vector2 at, float metres, System.Span<float> shares)
    {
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
        Lay lie = Lie(at);
        float height = lie.Height;
        if (lie.Sheer > 0f) height = Mathx.Lerp(height, top + (lie.Terrace + Mathx.Smooth(0f, 1f, Mathx.Inverse(EdgeFrom, EdgeTo, lie.Edge))) * Rise, lie.Sheer);
        height = Mathf.Max(height + Fine(at, lie.Much) + Swell(at), Coast.Sea + 4f);
        for (int i = 0; i < Arenas.Length; i++)
        {
            Place a = Arenas[i];
            float away = (a.Flat - at).Length(), level = i == Last ? LastLevel : Level;
            if (away >= level + 48f) continue;
            // Here a slope begins close behind the walls, there the land runs out wide. A path always comes in gently.
            float foot = i == Last ? level + 24f : level + Mathx.Lerp(48f, Mathx.Lerp(14f, 44f, Mathx.Inverse(0.3f, 0.7f, Noise(at, 37f, 1750f))), Step(8f, 24f, ToPath(at)));
            height = Mathx.Lerp(a.At.Y, height, Step(level, foot, away));
            if (away < Arena.Radius + 24f) height += Rim(at, away);
        }
        foreach (Place c in Camps) height = Settle(c, at, height);
        height = Settle(Start, at, height);
        height = Settle(Keep, at, height, Fort.Level, Fort.Foot);
        return height;
    }

    /// The paving of an arena lies on top of the land, so the ground makes room below it. Towards its edge earth has been blown
    /// and washed over the stones, in tongues, and nobody sees where they end.
    float Rim(Vector2 at, float away)
    {
        float from = Mathf.Min(Arena.Radius - 6.5f + (Noise(at, 12f, 1810f) - 0.5f) * 15f + (Noise(at, 4.1f, 1870f) - 0.5f) * 5f, Arena.Radius - 3f);
        float drift = (0.05f + 0.2f * Noise(at, 5.5f, 1930f)) * (1f - Step(Arena.Radius + 5f, Arena.Radius + 24f, away));
        return Mathf.Lerp(-0.3f, drift, Step(-2f, 2.6f, away - from));
    }

    /// 0 to 1: how much of the paving of the nearest arena is still there, seen from inside to far outside.
    public float Paved(Vector2 at)
    {
        float away = ToArena(at);
        return away > Arena.Radius + 18f ? 0f : 1f - Step(Arena.Radius - 5f, Arena.Radius + 17f, away + (Noise(at, 15f, 1990f) - 0.5f) * 16f);
    }

    /// 0 to 1: nothing grows, so many feet have gone around the arenas.
    public float Worn(Vector2 at)
    {
        float away = ToArena(at);
        return away > Arena.Radius + 40f ? 0f : 1f - Step(-3f, 9f, away - Arena.Radius - 1f - (Noise(at, 14f, 2050f) - 0.5f) * 24f - (Noise(at, 4.7f, 2110f) - 0.5f) * 8f);
    }

    static float Settle(in Place place, Vector2 at, float height, float level = 7f, float foot = 17f)
    {
        float away = (place.Flat - at).Length();
        return away >= foot ? height : Mathx.Lerp(place.At.Y, height, Step(level, foot, away));
    }
}
