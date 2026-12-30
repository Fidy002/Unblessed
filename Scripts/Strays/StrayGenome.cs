using Godot;

namespace Unblessed;

/// Croucher: throws itself at you. Wolf: circles at a run and charges through. Pilgrim: creeps up behind your back and darts at your legs.
/// Sexton: comes on slowly, never gives way and stabs from above, from further off than one would think.
public enum StrayKind : byte { Croucher, Wolf, Pilgrim, Sexton }

/// Everything a stray can do to somebody. Which of them it knows: StrayGenome.Acts.
public enum StrayAct : byte { Leap, Slam, Charge, Snap, Dart, Stab }

/// What makes one stray that stray. As with the warlords only a few numbers travel over the network.
public sealed class StrayGenome
{
    public int Seed, Tier;
    public StrayKind Kind;
    /// Which of the bodies of its kind there are: taken modulo how many there are, so that a new one needs nothing here.
    public int Body;
    public int Eyes; // at most, some find no room
    public float Size, Bulk, Skull, Arms, Legs; // Size: of everything, the others of one part only
    public Color Tint;
    public float MaxHealth, Speed, DamageScale;
    /// Seconds a sexton keeps his arm up before it comes down. No two of them wait equally long.
    public float Holds;
    /// The back of a wolf carries candles.
    public bool Crested;

    /// Some crouchers rear up and bring both fists down where they stand, all others throw themselves at you.
    public bool Slams;
    /// Metres a croucher can throw itself.
    public float Jump => 4.6f;
    /// Light blows do not put it off what it has begun.
    public bool Stubborn => Kind == StrayKind.Sexton;

    /// How near one has to be that slams.
    public const float SlamReach = 1.85f;
    /// How high it is on its way through the air. Short leaps are flat, or it would sail over heads.
    public static float Arc(float far, float air) => 4f * Mathf.Min(0.13f * far, 0.8f) * air * (1f - air);

    public static StrayGenome Create(int seed, int tier, StrayKind kind = StrayKind.Croucher)
    {
        var rng = new Rng(seed);
        var g = new StrayGenome
        {
            Seed = seed, Tier = tier, Kind = kind,
            Body = rng.Range(0, 5040), Eyes = rng.Range(8, 20),
            Size = rng.Range(0.95f, 1.25f), Bulk = rng.Range(0.9f, 1.13f), Skull = rng.Range(0.88f, 1.2f),
            Arms = rng.Range(0.96f, 1.1f), Legs = rng.Range(0.94f, 1.08f), Slams = rng.Chance(0.35f)
        };
        g.Tint = Color.FromHsv(rng.Range(0f, 1f), rng.Range(0f, 0.11f), 1f) * rng.Range(0.78f, 1.05f);
        float health = 46f, speed = 4.7f, own = rng.Range(0.92f, 1.08f);
        if (kind == StrayKind.Croucher)
        {
            health *= g.Slams ? 1.2f : 1f;
            speed *= g.Slams ? 0.92f : 1f;
        }
        else
        {
            g.Slams = false;
            g.Holds = rng.Range(0f, 0.5f);
            g.Crested = rng.Chance(0.5f);
            switch (kind)
            {
                case StrayKind.Wolf:
                    (health, speed) = (36f, 7.4f);
                    g.Size = Mathx.Lerp(0.94f, 1.14f, Mathx.Inverse(0.95f, 1.25f, g.Size));
                    g.Bulk = Mathx.Lerp(0.96f, 1.05f, Mathx.Inverse(0.9f, 1.13f, g.Bulk));
                    g.Skull = Mathx.Lerp(0.95f, 1.08f, Mathx.Inverse(0.88f, 1.2f, g.Skull));
                    g.Arms = g.Legs = 1f; // all four have to reach the ground alike
                    break;
                case StrayKind.Pilgrim:
                    (health, speed) = (40f, 3.9f);
                    g.Size *= 0.95f;
                    break;
                case StrayKind.Sexton:
                    (health, speed) = (82f, 2.3f);
                    g.Size = Mathx.Lerp(0.92f, 1.08f, Mathx.Inverse(0.95f, 1.25f, g.Size));
                    break;
            }
        }
        g.MaxHealth = health * g.Size * g.Bulk * (1f + 0.3f * WarlordGenome.Climb(tier));
        g.Speed = speed / g.Size * own;
        g.DamageScale = g.Size * (1f + 0.15f * WarlordGenome.Climb(tier));
        return g;
    }

    // ---------- what it does to people ----------

    /// The first one is what it is known for. Others only for whoever is in their reach and not in that of the first.
    public StrayAct[] Acts => Kind switch
    {
        StrayKind.Wolf => new[] { StrayAct.Charge, StrayAct.Snap },
        StrayKind.Pilgrim => new[] { StrayAct.Dart },
        StrayKind.Sexton => new[] { StrayAct.Stab },
        _ => new[] { Slams ? StrayAct.Slam : StrayAct.Leap }
    };

    public AttackDef Attack => Blow(Acts[0]);

    /// The warning is long, because there are several of them.
    public AttackDef Blow(StrayAct act) => act switch
    {
        StrayAct.Slam => new AttackDef(Swing.Overhead, 0.72f, 0.18f, 0.85f, 15f * DamageScale, 1.1f),
        StrayAct.Charge => new AttackDef(Swing.Thrust, 0.85f, 0.75f, 0.7f, 14f * DamageScale, 7.8f),
        StrayAct.Snap => new AttackDef(Swing.Thrust, 0.55f, 0.16f, 0.65f, 9f * DamageScale, 0.7f),
        StrayAct.Dart => new AttackDef(Swing.Thrust, 0.8f, 0.48f, 1.15f, 11f * DamageScale, 4.4f),
        StrayAct.Stab => new AttackDef(Swing.Overhead, 0.95f + Holds, 0.17f, 1.05f, 19f * DamageScale, 1.0f, hold: Holds),
        _ => new AttackDef(Swing.Thrust, 0.66f, 0.46f, 0.8f, 12f * DamageScale)
    };

    /// From how near to how far off it begins with it, in metres.
    public (float least, float most) Reach(StrayAct act) => act switch
    {
        StrayAct.Slam => (0f, SlamReach),
        StrayAct.Charge => (3.2f, 6.9f),
        StrayAct.Snap => (0f, 1.75f * Size),
        StrayAct.Dart => (0f, 4.3f),
        StrayAct.Stab => (0f, 2.35f * Size),
        _ => (0f, Jump)
    };

    /// How much higher somebody may stand.
    public static float Climbs(StrayAct act) => act switch { StrayAct.Leap => 3.2f, StrayAct.Stab => 1.4f, StrayAct.Dart => 0.6f, _ => 1f };
    /// It cuts rather than bruises.
    public static bool Cuts(StrayAct act) => act is StrayAct.Slam or StrayAct.Charge or StrayAct.Snap or StrayAct.Stab;
}

/// Who sits around a fire, and what all of them have grown over with. The host draws it from the seed of the land.
public readonly struct StrayPack
{
    public readonly StrayKind[] Kinds;
    public readonly CoatKind Coat;

    StrayPack(StrayKind[] kinds, CoatKind coat) { Kinds = kinds; Coat = coat; }

    // Written once per share: what is there twice comes twice as often.
    static readonly StrayKind[][] packs =
    {
        new[] { StrayKind.Croucher, StrayKind.Croucher, StrayKind.Croucher, StrayKind.Croucher },
        new[] { StrayKind.Wolf, StrayKind.Wolf, StrayKind.Wolf },
        new[] { StrayKind.Wolf, StrayKind.Wolf, StrayKind.Wolf },
        new[] { StrayKind.Sexton, StrayKind.Wolf, StrayKind.Wolf },
        new[] { StrayKind.Sexton, StrayKind.Croucher, StrayKind.Croucher },
        new[] { StrayKind.Pilgrim, StrayKind.Pilgrim, StrayKind.Croucher, StrayKind.Croucher },
        new[] { StrayKind.Pilgrim, StrayKind.Pilgrim, StrayKind.Sexton },
        new[] { StrayKind.Croucher, StrayKind.Wolf, StrayKind.Pilgrim, StrayKind.Sexton }
    };

    /// camp: its number. region: the coat of the warlord whose arena is nearest, None if he has none to give.
    public static StrayPack Draw(int land, int camp, CoatKind region)
    {
        // Shuffled over the whole land, so that every kind turns up before one comes again.
        var deck = new Rng(land ^ 0x3c6ef372);
        var order = new int[packs.Length];
        for (int i = 0; i < order.Length; i++) order[i] = i;
        for (int i = 0; i < order.Length; i++)
        {
            int k = deck.Range(i, order.Length);
            (order[i], order[k]) = (order[k], order[i]);
        }
        var rng = new Rng(unchecked(land * 31 + camp * 7919 + 5));
        CoatKind any = Coats.Pick(Element.None, ref rng);
        bool follows = rng.Chance(0.7f), bare = rng.Chance(0.2f);
        CoatKind coat = region != CoatKind.None && follows ? region : bare ? CoatKind.None : any;
        return new StrayPack(packs[order[camp % order.Length]], coat);
    }
}
