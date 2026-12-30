using Godot;

namespace Unblessed;

/// Everything that makes one warlord that warlord. Only the seed and tier travel over the network;
/// every machine grows the same body, name and temperament from them.
public sealed class WarlordGenome
{
    public int Seed, Tier;
    public string Name, Epithet, Quirk, Taunt;
    public Kind Kind;
    public Breed Breed => Unblessed.Breed.Of(Kind);
    public Weapon Weapon;
    public Strength[] Strengths;
    public Weakness Weakness;

    public float Height, Bulk, HeadScale, ArmLeft, ArmRight, Hunch;
    public int Arms; // more than two only on a Veil
    public bool Adorned, ChestPlate, PauldronLeft, PauldronRight;
    public Mask Mask; // the rest of this line only means something on a Koloss
    public bool Robe, Mantle, BracerLeft, BracerRight;
    public Color Skin, Paint;

    public float MaxHealth, MoveSpeed, DamageScale;
    /// The one attack nobody else has.
    public Rite Rite;
    /// What it strikes with: the colour of all its light, and what comes out of the ground when it calls.
    public Element Element => Rite.Element;

    /// How much harder than the first one of its place in the run it is. The last of a run is at 3, however many there are.
    public static float Climb(int tier) => 3f * tier / Mathf.Max(1, Director.WarlordsPerRun - 1);

    /// They tower over everything: so many times as tall as Shape draws them. All that is theirs grows with it.
    public const float Giant = 3f;
    /// How heavily it treads: 0 for the slightest of them, 1 for the heaviest.
    public float Heft => Mathx.Inverse(1.2f * Giant, 2.3f * Giant, Height * Bulk);
    public string FullName => Name + " " + Epithet.Told();
    /// Which parts of it are worth a blow of their own.
    public bool Exposes(Spot spot) => Breed.Exposes(this, spot);
    public bool Has(Strength s) => System.Array.IndexOf(Strengths, s) >= 0;

    /// From this seed on it is one of those that are files in Data/Bodies, each in its turn.
    const int Trials = 2_000_000_000;

    static readonly string[] Starts = { "Ald", "Ser", "Mor", "Cael", "Ith", "Vesp", "Ans", "Oth", "Lum", "Bene", "Cor", "Isen", "Sanc", "Hal" };
    static readonly string[] Middles = { "", "", "", "a", "e", "ri", "o", "ua" };
    static readonly string[] Ends = { "wyn", "ric", "thiel", "mund", "dras", "vane", "lis", "mar", "gast", "bert", "tus" };

    static readonly string[] Quirks =
    {
        "hums while it hunts", "counts its own teeth", "apologises to its weapon", "laughs at the wrong moments",
        "collects boots", "is afraid of birds", "speaks of itself as a king", "never blinks", "smells of incense"
    };

    static readonly string[] Taunts =
    {
        "No god is watching. I checked.", "Your boots. Mine, soon.", "Kneel. It is quicker.",
        "I buried better than you this morning.", "Did they send you? They must hate you.",
        "Shh. Listen. That is your own heart.", "Unblessed meat tastes the same.", "One of you may leave. Fight over it."
    };

    public static WarlordGenome Create(int seed, int tier)
    {
        var rng = new Rng(seed);
        var g = new WarlordGenome { Seed = seed, Tier = tier };

        g.Name = rng.Pick(Starts) + rng.Pick(Middles) + rng.Pick(Ends);
        BodyType body = seed >= Trials && BodyType.All.Count > 0 ? BodyType.All[(seed - Trials) % BodyType.All.Count] : null;
        // The Koloss alone comes in more shapes than all the others together, so half of them are one.
        g.Kind = rng.Chance(0.5f) ? Kind.Koloss : (Kind)rng.Range(0, 5);
        g.Weapon = (Weapon)rng.Range(0, 7);
        if (body != null) g.Kind = body.Kind;
        if (g.Kind == Kind.Koloss && g.Weapon == Weapon.TwinBlades) g.Weapon = (Weapon)rng.Range(0, 3); // blades made for a man look lost on him, and fall short

        g.Strengths = new Strength[tier >= 1 ? 2 : 1];
        for (int i = 0; i < g.Strengths.Length; i++)
        {
            Strength s;
            do s = (Strength)rng.Range(0, TraitText.StrengthCount);
            while (i > 0 && s == g.Strengths[0]);
            g.Strengths[i] = s;
        }

        do g.Weakness = (Weakness)rng.Range(0, TraitText.WeaknessCount);
        while (Contradicts(g));

        Shape(g, ref rng);
        g.Epithet = MakeEpithet(g, ref rng);
        g.Quirk = rng.Pick(Quirks);
        g.Taunt = rng.Pick(Taunts);

        g.MaxHealth = 260f * g.Bulk * (1f + 0.35f * Climb(tier));
        g.MoveSpeed = 5f / Mathx.Lerp(1f, g.Bulk, 0.7f) * Mathx.Lerp(1f, 0.88f, g.Heft);
        g.DamageScale = Mathx.Lerp(1f, g.Bulk, 0.5f) * (1f + 0.15f * Climb(tier));
        g.Rite = new Rite(seed, g.Breed.Own ?? Own(g));
        g.Breed.Temper(g);
        return g;
    }

    /// What comes out of the ground when this one calls: mostly what it is made of.
    static Element Own(WarlordGenome g) => g.Kind switch
    {
        Kind.Bell => Element.Blood,
        Kind.Saint => Element.Light,
        Kind.Root => Element.Thorn,
        Kind.Wax => Element.Fire,
        Kind.Veil => Element.Frost,
        _ => g.Mask switch { Mask.Furnace => Element.Fire, Mask.Skull => Element.Blood, Mask.Diver => Element.Frost, Mask.Comb => Element.Thorn, Mask.Bell => Element.Blood, _ => Element.Light }
    };

    /// Who comes in a run: every kind once, before any comes again. A Koloss is always among the first two, and he alone returns,
    /// for he has the most shapes.
    public static (Kind kind, Weapon weapon)[] Deal(int seed, int count)
    {
        var rng = new Rng(unchecked(seed * 7901 + 3));
        var kinds = new[] { Kind.Bell, Kind.Saint, Kind.Root, Kind.Wax, Kind.Veil };
        var weapons = new[] { Weapon.Cleaver, Weapon.Maul, Weapon.Spear, Weapon.TwinBlades, Weapon.Morningstar, Weapon.Bow, Weapon.Crossbow };
        for (int i = kinds.Length - 1; i > 0; i--) { int j = rng.Range(0, i + 1); (kinds[i], kinds[j]) = (kinds[j], kinds[i]); }
        for (int i = weapons.Length - 1; i > 0; i--) { int j = rng.Range(0, i + 1); (weapons[i], weapons[j]) = (weapons[j], weapons[i]); }
        int giant = rng.Range(0, 2), next = (giant + 1) % weapons.Length;
        if (weapons[giant] == Weapon.TwinBlades) (weapons[giant], weapons[next]) = (weapons[next], weapons[giant]);
        var all = new (Kind, Weapon)[count];
        for (int i = 0, other = 0; i < count; i++) all[i] = (i == giant || i == giant + 5 ? Kind.Koloss : kinds[other++ % kinds.Length], weapons[i % weapons.Length]);
        return all;
    }

    /// The next seed that grows one like this. Null: any will do. A Koloss never carries twin blades, and some carry nothing: then only the kind counts.
    public static int Find(int seed, int tier, Kind? kind, Weapon? weapon)
    {
        if (kind is Kind made && BodyType.Of(made) != null)
        {
            int count = BodyType.All.Count, at = Trials + seed % (50_000_000 / count) * count + (made - BodyType.All[0].Kind);
            if (Breed.Of(made).Armed) for (int i = 0; i < 500 && weapon != null && Create(at, tier).Weapon != weapon; i++) at += count;
            return at;
        }
        if (kind == Kind.Koloss && weapon == Weapon.TwinBlades || kind is Kind some && !Breed.Of(some).Armed) weapon = null;
        for (int i = 0; i < 5000; i++, seed = unchecked(seed + 1) & int.MaxValue)
        {
            WarlordGenome g = Create(seed, tier);
            if ((kind == null || g.Kind == kind) && (weapon == null || g.Weapon == weapon)) break;
        }
        return seed;
    }

    /// A weakness must never cancel a strength, or the intro card would lie to the player.
    public static bool Contradicts(WarlordGenome g) =>
        (g.Weakness == Weakness.GlassJaw && g.Has(Strength.Unshakable)) ||
        (g.Weakness == Weakness.ShortWinded && (g.Has(Strength.Relentless) || g.Has(Strength.Frenzied)));

    static void Shape(WarlordGenome g, ref Rng rng)
    {
        if (g.Breed.Shape(g, ref rng)) return;
        switch (g.Kind)
        {
            case Kind.Bell:
                g.Height = rng.Range(1.35f, 1.6f); g.Bulk = rng.Range(1.3f, 1.55f); g.Hunch = rng.Range(8f, 18f);
                break;
            case Kind.Saint:
                g.Height = rng.Range(1.45f, 1.7f); g.Bulk = rng.Range(0.8f, 0.95f); g.Hunch = rng.Range(0f, 8f);
                break;
            case Kind.Root:
                g.Height = rng.Range(1.4f, 1.7f); g.Bulk = rng.Range(1.1f, 1.35f); g.Hunch = rng.Range(16f, 30f);
                break;
            case Kind.Wax:
                g.Height = rng.Range(1.25f, 1.5f); g.Bulk = rng.Range(1.15f, 1.45f); g.Hunch = rng.Range(10f, 24f);
                break;
            case Kind.Koloss:
                g.Height = rng.Range(1.72f, 1.92f); g.Bulk = rng.Range(1.35f, 1.6f); g.Hunch = rng.Range(4f, 16f);
                break;
            default:
                g.Height = rng.Range(1.35f, 1.6f); g.Bulk = rng.Range(0.85f, 1f); g.Hunch = rng.Range(0f, 12f);
                break;
        }

        g.Height *= Giant;
        g.HeadScale = rng.Range(0.92f, 1.18f);
        // Now and then one arm has grown out of all proportion.
        float strong = rng.Chance(0.3f) ? rng.Range(1.2f, 1.4f) : rng.Range(0.95f, 1.1f);
        bool leftIsStrong = rng.Chance(0.5f);
        g.ArmLeft = leftIsStrong ? strong : rng.Range(0.92f, 1.05f);
        g.ArmRight = leftIsStrong ? rng.Range(0.92f, 1.05f) : strong;
        g.Arms = g.Kind == Kind.Veil ? rng.Chance(0.5f) ? 6 : 4 : 0;
        g.Adorned = rng.Chance(0.55f);
        // Armour tells the truth: Ironhide is always plated, a Soft Back is plated only if it is also Ironhide.
        g.ChestPlate = g.Has(Strength.Ironhide) || (g.Weakness != Weakness.SoftBack && rng.Chance(0.3f));
        g.PauldronLeft = rng.Chance(0.5f);
        g.PauldronRight = rng.Chance(0.5f);
        g.Skin = Color.FromHsv(rng.Range(0f, 1f), rng.Range(0f, 0.22f), 1f) * rng.Range(0.75f, 1.1f);
        g.Paint = rng.Pick(Palette.WarPaints);
        g.Mask = (Mask)rng.Range(0, 6);
        g.Robe = !g.ChestPlate && rng.Chance(0.5f);
        g.Mantle = !g.PauldronLeft && !g.PauldronRight && rng.Chance(0.6f);
        g.BracerLeft = rng.Chance(0.5f);
        g.BracerRight = rng.Chance(0.5f);
    }

    static string MakeEpithet(WarlordGenome g, ref Rng rng)
    {
        string byStrength = g.Strengths[0] switch
        {
            Strength.Ironhide => rng.Pick(new[] { "the Unpierced", "Ironback", "the Anvil" }),
            Strength.Frenzied => rng.Pick(new[] { "the Rabid", "Froth-Mouth", "the Howling" }),
            Strength.Bloodthirsty => rng.Pick(new[] { "Red-Tongue", "the Leech", "the Thirsting" }),
            Strength.Thunderous => rng.Pick(new[] { "Earthbreaker", "the Loud", "Bell-Ringer" }),
            Strength.Relentless => rng.Pick(new[] { "the Tireless", "Never-Done", "the Tide" }),
            _ => rng.Pick(new[] { "the Unmoved", "Mountain-Born", "the Stubborn" })
        };
        string byWeakness = g.Weakness switch
        {
            Weakness.HalfBlind => rng.Pick(new[] { "One-Eye", "the Squinting" }),
            Weakness.Craven => rng.Pick(new[] { "the Careful", "Last-to-Charge" }),
            Weakness.ShortWinded => rng.Pick(new[] { "the Wheezing", "Short-Breath" }),
            Weakness.GlassJaw => rng.Pick(new[] { "Loose-Tooth", "the Rattled" }),
            _ => rng.Pick(new[] { "the Stabbed", "Watch-My-Back" })
        };
        return rng.Chance(0.65f) ? byStrength : byWeakness;
    }
}
