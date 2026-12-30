using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// Where the cliffs and jump pads of a WorldPlan are. Drawn from the same number, so that every machine has the same.
/// Paths, camps and arenas stay clear of them: whoever does not climb still gets everywhere.
public sealed class Wilderness
{
    /// Metres from the middle of a pad within which it throws.
    public const float PadRadius = 1.25f;
    const float Gap = 6f;   // from a pad to the wall it throws over
    const float Clear = 1f; // that near to the wall he does not get while he rises

    public readonly struct Pad
    {
        public readonly Vector3 At, Throw; // metres per second
        public Pad(Vector3 at, Vector3 thrown) { At = at; Throw = thrown; }
        public Vector2 Flat => new(At.X, At.Z);
    }

    public readonly List<Cliff> Cliffs = new(); // steps come after what they stand on
    public readonly List<Pad> Pads = new();
    /// The walls between the terraces of the land.
    public readonly List<Ledge> Ledges;

    /// The one behind the fort.
    public readonly Cliff Keep;

    readonly WorldPlan plan;
    readonly List<Cliff> feet = new(); // those that stand on the ground themselves
    Rng rng;

    public Wilderness(WorldPlan plan)
    {
        this.plan = plan;
        rng = new Rng(plan.Seed ^ 0x3c6ef35f);
        Ledges = Ledge.Find(plan);
        Cliffs.Add(Keep = Fort.Cliff(plan.Keep));
        feet.Add(Keep);
        // The largest first, while there is room.
        for (int i = 0; i < plan.Arenas.Length; i++) Terraces(Land(i).Terraces, i);
        for (int i = 0; i < plan.Arenas.Length; i++) Pits(Land(i).Pits, i);
        for (int i = 0; i < plan.Arenas.Length; i++) Needles(Land(i).Needles, i);
        for (int i = 0; i < plan.Arenas.Length; i++) Outcrops(Land(i).Outcrops, i);
        Stacks(16);
        Climbs(18);
    }

    Biomes.Land Land(int region) => Biomes.Of(plan.Biomes[region]);

    // ---------- questions ----------

    /// The ground as it is with all cliffs and pads, where it would be this high without them.
    public float Shape(Vector2 at, float height)
    {
        foreach (Pad pad in Pads)
        {
            float away = (pad.Flat - at).LengthSquared();
            if (away < 16f) height = Mathx.Lerp(pad.At.Y, height, Mathx.Smooth(0f, 1f, Mathx.Inverse(1.7f, 4f, Mathf.Sqrt(away))));
        }
        foreach (Cliff cliff in Cliffs) height = cliff.Shape(at, height);
        return height;
    }

    /// Whether something this wide can stand here: not in a wall, not on an edge and on no pad.
    public bool Free(Vector2 at, float radius)
    {
        foreach (Pad pad in Pads) if ((pad.Flat - at).LengthSquared() < (radius + 3f) * (radius + 3f)) return false;
        float room = Cliff.Cap + radius;
        foreach (Cliff cliff in Cliffs) if (cliff.Near(at, room) && Mathf.Abs(cliff.Depth(at)) < room) return false;
        return !plan.AtEdge(at, radius);
    }

    public float ToPad(Vector2 at)
    {
        float nearest = float.MaxValue;
        foreach (Pad pad in Pads) nearest = Mathf.Min(nearest, (pad.Flat - at).LengthSquared());
        return Mathf.Sqrt(nearest);
    }

    // ---------- cliffs ----------

    static Vector2 Way(float degrees) => new(-Mathf.Sin(degrees * Mathx.Rad), Mathf.Cos(degrees * Mathx.Rad));
    Vector2 Anywhere(int region) => plan.Arenas[region].Flat + Way(rng.Range(0f, 360f)) * (region == WorldPlan.Last ? rng.Range(WorldPlan.LastFoot, 230f) : rng.Range(Arena.Radius + 24f, 230f));
    float Ground(Vector2 at) => Shape(at, plan.Bare(at)); // with everything drawn so far

    bool Room(Vector2 at, float reach, float between)
    {
        if (!plan.Coast.Dry(at, reach + 8f)) return false;
        if (plan.ToArena(at) < Arena.Radius + 20f + reach || plan.ToCamp(at) < 22f + reach || plan.Keep.Flat.DistanceTo(at) < Fort.Foot + reach) return false;
        foreach (Cliff other in feet) if ((other.Middle - at).Length() < other.Reach + reach + between) return false;
        // The paths wind: what counts is how close they come to the edge.
        if (plan.ToPath(at) < 6f || plan.AtEdge(at, 2f)) return false;
        // On a slope one side of it would drown in the ground. Snow lies on slopes as it always did.
        if (plan.BiomeAt(at) != Biome.Snow && plan.Uneven(at, reach) > 5f) return false;
        for (int i = 0; i < 16; i++) if (plan.AtEdge(at + Way(i * 22.5f) * reach, 2f)) return false;
        for (int i = 0; i < 16; i++)
            if (plan.ToPath(at + Way(i * 22.5f) * (reach + 2f)) < 6f || plan.ToPath(at + Way(i * 22.5f) * (reach * 0.5f)) < 6f) return false;
        return true;
    }

    Cliff Raise(Vector2 at, float radius, float height, bool pit = false)
    {
        var cliff = new Cliff(at, radius, Ground(at) + height, pit, ref rng);
        feet.Add(cliff);
        Cliffs.Add(cliff);
        return cliff;
    }

    /// Two or three steps, each of them no higher than one breath carries him.
    void Terraces(int count, int where)
    {
        for (int tries = 0; tries < 400 && count > 0; tries++)
        {
            Vector2 at = Anywhere(where);
            // The longer it takes, the smaller it may be.
            float radius = rng.Range(22f, Mathx.Lerp(31f, 23f, tries / 300f));
            if (plan.Region(at) != where || !Room(at, radius * 1.22f, 12f)) continue;
            count--;
            Cliff table = Raise(at, radius, rng.Range(9.5f, 12f));
            Lift(table, null);
            var second = new Cliff(table, 0.55f, Way(rng.Range(0f, 360f)) * (radius * 0.07f), table.Level + rng.Range(9f, 12f));
            Cliffs.Add(second);
            Lift(second, table);
            if (radius < 25f) continue;
            Cliffs.Add(new Cliff(second, 0.5f, Vector2.Zero, second.Level + rng.Range(6f, 9f)));
        }
    }

    void Pits(int count, int where)
    {
        for (int tries = 0; tries < 400 && count > 0; tries++)
        {
            Vector2 at = Anywhere(where);
            float radius = rng.Range(13f, Mathx.Lerp(20f, 14f, tries / 300f));
            if (plan.Region(at) != where || !Room(at, radius * 1.22f + Cliff.Cap, 14f)) continue;
            count--;
            Cliff pit = Raise(at, radius, -rng.Range(8f, 11f), true);
            Escape(pit);
            Cross(pit);
        }
    }

    void Needles(int count, int where)
    {
        var mine = new List<Cliff>();
        for (int tries = 0; tries < 1500 && mine.Count < count; tries++)
        {
            // In flocks, so that one can be reached from the other.
            bool joins = mine.Count > 0 && rng.Chance(0.75f);
            Vector2 at = joins ? mine[rng.Range(0, mine.Count)].Middle + Way(rng.Range(0f, 360f)) * rng.Range(23f, 38f) : Anywhere(where);
            float radius = rng.Range(6.8f, 9f);
            if (plan.Region(at) != where || !Room(at, radius * 1.22f, 7f)) continue;
            mine.Add(Raise(at, radius, rng.Range(13f, 25f)));
        }
        var linked = new HashSet<(int, int)>();
        for (int i = 0; i < mine.Count; i++)
        {
            // Without that nobody would ever get up the high ones. The low ones he can climb.
            Lift(mine[i], null);
            int best = -1;
            float least = 48f;
            for (int k = 0; k < mine.Count; k++)
            {
                float away = (mine[k].Middle - mine[i].Middle).Length();
                if (k == i || away >= least || linked.Contains((k, i)) || mine[k].Level - mine[i].Level > 11f) continue;
                least = away;
                best = k;
            }
            if (best < 0) continue;
            // Beside the middle, for there lands whoever comes from another one.
            Vector2 way = (mine[best].Middle - mine[i].Middle).Normalized(), stand = mine[i].Middle + way * 2.9f;
            if (mine[i].Depth(stand) < 2f) continue;
            linked.Add((i, best));
            Vector3 from = On(stand);
            Pads.Add(new Pad(from, Across(from, On(mine[best].Middle))));
        }
    }

    /// Low ones.
    void Outcrops(int count, int where)
    {
        for (int tries = 0; tries < 400 && count > 0; tries++)
        {
            Vector2 at = Anywhere(where);
            float radius = rng.Range(6.5f, 11.5f);
            if (plan.Region(at) != where || !Room(at, radius * 1.22f, 9f)) continue;
            count--;
            Raise(at, radius, rng.Range(4.5f, 8f));
        }
    }

    /// Needles that the sea has cut off from the island.
    void Stacks(int count)
    {
        for (int tries = 0; tries < 200 && count > 0; tries++)
        {
            Vector2 way = Way(rng.Range(0f, 360f));
            float radius = rng.Range(3.6f, 6.5f);
            Vector2 at = way * (plan.Coast.Radius(way) + radius * 1.22f + rng.Range(2f, 13f));
            if (at.Length() + radius * 1.22f + 3f > WorldPlan.Size * 0.5f || plan.Coast.Beach(at) > 0f) continue;
            if (feet.Exists(other => (other.Middle - at).Length() < other.Reach + radius * 1.22f + 8f)) continue;
            count--;
            Raise(at, radius, rng.Range(9f, 27f));
        }
    }

    // ---------- pads ----------

    Vector3 On(Vector2 at) => new(at.X, Ground(at), at.Y);

    /// At its foot, on the ground or on the step below: throws up on to it. Where a path is near, for there he comes from.
    void Lift(Cliff cliff, Cliff below)
    {
        Pad? best = null;
        float least = float.MaxValue;
        for (int i = 0; i < cliff.Rim.Length; i++)
        {
            Vector2 rim = cliff.Rim[i], face = cliff.Out(i), at = rim + face * Gap;
            if (-cliff.Depth(at) < Gap - 1f) continue;
            if (below != null ? below.Depth(at) < 3.5f : plan.ToCamp(at) < 9f || Crowded(cliff, at)) continue;
            float worth = below != null ? -below.Depth(at) : plan.ToPath(at);
            if (worth >= least) continue;
            Vector3 from = On(at), thrown = Over(from, -face, cliff.Ground(rim), out float lands);
            if (cliff.Depth(at - face * lands) < 2.5f) continue;
            least = worth;
            best = new Pad(from, thrown);
        }
        if (best.HasValue) Pads.Add(best.Value);
    }

    /// At the foot of the terraces: up to the next one without climbing. Not everywhere, but never far from a path.
    void Climbs(int count)
    {
        for (int tries = 0; tries < 700 && count > 0 && Ledges.Count > 0; tries++)
        {
            Ledge ledge = Ledges[rng.Range(0, Ledges.Count)];
            int i = rng.Range(0, ledge.Rim.Length);
            Vector2 face = ledge.Out[i], at = ledge.Rim[i] + face * Gap, over = ledge.Rim[i] - face * (Cliff.Cap + 0.5f);
            if (ledge.Sheer[i] < 0.8f || plan.ToPath(at) is < 5f or > 45f || plan.ToCamp(at) < 9f || ToPad(at) < 60f || plan.AtEdge(at, 0f)) continue;
            if (plan.Keep.Flat.DistanceTo(at) < Fort.Foot) continue;
            float edge = Ground(over);
            Vector3 from = On(at);
            if (edge - from.Y < 4.5f) continue;
            Vector3 thrown = Over(from, -face, edge, out float lands);
            Vector2 down = at - face * lands;
            if (Mathf.Abs(Ground(down) - edge) > 1.5f || Crowded(null, at) || Crowded(null, down)) continue;
            count--;
            Pads.Add(new Pad(from, thrown));
        }
    }

    bool Crowded(Cliff mine, Vector2 at)
    {
        foreach (Cliff other in feet) if (other != mine && other.Near(at, Cliff.Cap + 2f) && other.Depth(at) > -Cliff.Cap - 2f) return true;
        return false;
    }

    /// On the floor of a pit: out of it again.
    void Escape(Cliff pit)
    {
        Pad? best = null;
        float least = float.MaxValue;
        for (int i = 0; i < pit.Rim.Length; i++)
        {
            Vector2 rim = pit.Rim[i], face = pit.Out(i), at = rim - face * Gap;
            if (pit.Depth(at) < Gap - 1f) continue;
            Vector2 edge = rim + face * (Cliff.Cap + 0.5f);
            Vector3 from = On(at), thrown = Over(from, face, Ground(edge), out float lands);
            Vector2 down = at + face * lands;
            if (pit.Depth(down) > -3f || plan.ToPath(down) >= least || Crowded(pit, down)) continue;
            least = plan.ToPath(down);
            best = new Pad(from, thrown);
        }
        if (best.HasValue) Pads.Add(best.Value);
    }

    /// Beside a pit: from one side to the other.
    void Cross(Cliff pit)
    {
        for (int tries = 0; tries < 12; tries++)
        {
            Vector2 way = Way(rng.Range(0f, 360f)), at = pit.Middle - way * (pit.Reach + 5f), to = pit.Middle + way * (pit.Reach + 6f);
            if (Crowded(pit, at) || Crowded(pit, to) || plan.ToCamp(at) < 9f || plan.ToCamp(to) < 9f) continue;
            Vector3 from = On(at);
            Pads.Add(new Pad(from, Across(from, On(to))));
            return;
        }
    }

    // ---------- throws ----------

    const float G = Player.Gravity;

    /// Steeply up in front of a wall and over its edge. lands: metres from the pad.
    static Vector3 Over(Vector3 from, Vector2 way, float edge, out float lands)
    {
        float apex = edge + 3.5f, rise = Mathf.Sqrt(2f * G * (apex - from.Y));
        float over = (rise - Mathf.Sqrt(2f * G * (apex - edge - 0.8f))) / G; // seconds until his feet are above the edge
        float speed = (Gap - Clear) / over;
        lands = speed * (rise / G + Mathf.Sqrt(2f * (apex - edge) / G));
        return new Vector3(way.X * speed, rise, way.Y * speed);
    }

    /// In a high arc from here to there, and not faster than he can still take in.
    static Vector3 Across(Vector3 from, Vector3 to)
    {
        var way = new Vector2(to.X - from.X, to.Z - from.Z);
        float apex = Mathf.Max(from.Y, to.Y) + 5f, rise = 0f, time = 1f;
        for (int tries = 0; tries < 30; tries++, apex += 1.5f)
        {
            rise = Mathf.Sqrt(2f * G * (apex - from.Y));
            time = rise / G + Mathf.Sqrt(2f * (apex - to.Y) / G);
            if (way.Length() / time <= 18f) break;
        }
        return new Vector3(way.X / time, rise, way.Y / time);
    }
}
