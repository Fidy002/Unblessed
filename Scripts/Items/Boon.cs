using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;

namespace Unblessed;

/// What an item does for whoever wears it. Saved by name, sent by number: rename nothing, only add at the end, 64 at most.
public enum BoonKind : byte
{
    FireFeeds, ThornFeeds, LightFeeds, FrostFeeds, BloodFeeds, BornMarked, Cruel, Suffering, Shifting, Shed, LongOil, SaltMends,
    AfterRoll, NarrowBreath, NarrowArt,
    JustInTime, GuardArt, Grudge, CounterMends,
    TwoHanded, ThirdBlow, Spots, Plunge, FinishMends, LastStand, Reckless, Anvil, QuickDefiance, LightSkill,
    SharedFlask, SmallSips, RunningSips,
    Climber, OffTheWall,
    Toll, TollArt,
    OldPower, Hoard, TwicePower, NotYet,
    Shelter, Rouser, Wrath, Kinship
}

/// One boon on one item.
public readonly struct Boon
{
    /// As it is saved.
    public readonly string Kind;
    readonly int rank;

    public Boon(BoonKind kind, int rank) : this(kind.ToString(), rank) { }
    public Boon(string kind, int rank) { Kind = kind; this.rank = rank; }

    /// False: from a newer version of the game. It is kept, but does nothing.
    public bool Known(out BoonKind which) => Enum.TryParse(Kind, out which) && Enum.IsDefined(which);
    public int Rank => Mathf.Max(1, rank);
}

/// Every boon there is, and every number behind them. Tune them here. What they do in a fight: PlayerBoons.
/// The same boon on several items adds up, to rank 3 at most.
public static class Boons
{
    public const int MostRank = 3;
    /// However well everything fits together: this much more damage at most, as a share.
    public const float MostDamage = 0.6f;

    // The numbers that belong to a boon but do not grow with it.
    public const float RollWindow = 1f, TollLasts = 40f, WallLasts = 8f, WrathLasts = 15f; // seconds
    public const float InTime = 0.2f, Rested = 0.4f; // a guard raised this shortly before the blow, after it has been down this long
    public const float Beside = 7f; // metres: what counts as next to an ally
    public const float LastStandBelow = 0.34f, MostGrudge = 45f; // share of health; damage
    public const float RecklessHurts = 1.2f, AnvilHurts = 0.88f, AnvilRoll = 1.5f, SipShare = 0.8f; // times

    public sealed class Def
    {
        public readonly BoonKind Kind;
        public readonly float Per; // for each rank
        public readonly int Most; // rank
        public readonly bool Together; // only does anything with others in the hunt
        public readonly string Says; // {0}: the number
        public readonly Slot[] On;

        public Def(BoonKind kind, float per, string says, params Slot[] on) : this(kind, per, MostRank, false, says, on) { }
        public Def(BoonKind kind, float per, int most, bool together, string says, params Slot[] on)
        { Kind = kind; Per = per; Most = most; Together = together; Says = says; On = on; }
    }

    const int Once = 1; // more than one of them would do nothing

    // On weapons only what works with every type of them: bows cannot block, and only the sword changes hands.

    public static readonly IReadOnlyList<Def> All = new Def[]
    {
        // Elements
        new(BoonKind.FireFeeds, 15f, "Fire fills foes {0}% faster", Slot.Arms, Slot.Head, Slot.Cape, Slot.Weapon),
        new(BoonKind.ThornFeeds, 15f, "Thorn fills foes {0}% faster", Slot.Arms, Slot.Head, Slot.Legs, Slot.Weapon),
        new(BoonKind.LightFeeds, 15f, "Light fills foes {0}% faster", Slot.Arms, Slot.Head, Slot.Neck, Slot.Weapon),
        new(BoonKind.FrostFeeds, 15f, "Frost fills foes {0}% faster", Slot.Arms, Slot.Head, Slot.Hood, Slot.Weapon),
        new(BoonKind.BloodFeeds, 15f, "Blood fills foes {0}% faster", Slot.Arms, Slot.Head, Slot.Chest, Slot.Weapon),
        new(BoonKind.BornMarked, 0f, Once, false, "Start with an element on your blade", Slot.Head, Slot.Cape, Slot.Weapon),
        new(BoonKind.Cruel, 6f, "+{0}% damage for each element holding the foe", Slot.Head, Slot.Hood, Slot.Arms, Slot.Weapon),
        new(BoonKind.Suffering, 10f, "+{0}% damage while an element holds you", Slot.Chest, Slot.Neck),
        new(BoonKind.Shifting, 40f, "First blow with another element fills {0}% more", Slot.Arms, Slot.Hood, Slot.Shoulders, Slot.Weapon),
        new(BoonKind.Shed, 0f, Once, false, "Rolling sheds every element", Slot.Cape, Slot.Legs),
        new(BoonKind.LongOil, 10f, "Ember Oil lasts {0} s longer", Slot.Hips, Slot.Arms, Slot.Weapon),
        new(BoonKind.SaltMends, 10f, "Grave Salt heals {0} and sheds elements", Slot.Hips, Slot.Neck),
        // Rolling
        new(BoonKind.AfterRoll, 10f, "+{0}% damage right after a roll", Slot.Legs, Slot.Cape, Slot.Hips, Slot.Weapon),
        new(BoonKind.NarrowBreath, 10f, "Rolling through a blow returns {0} stamina", Slot.Legs, Slot.Cape),
        new(BoonKind.NarrowArt, 5f, "Rolling through a blow charges the ultimate {0}%", Slot.Legs, Slot.Hood),
        // Guard
        new(BoonKind.JustInTime, 0f, Once, false, "A guard raised just in time costs no stamina", Slot.Shoulders, Slot.Arms),
        new(BoonKind.GuardArt, 3f, "Blocking charges the ultimate {0}%", Slot.Shoulders, Slot.Chest),
        new(BoonKind.Grudge, 35f, "Next heavy blow returns {0}% of what you blocked", Slot.Shoulders, Slot.Chest, Slot.Head),
        new(BoonKind.CounterMends, 4f, "Guard counters heal {0}", Slot.Shoulders, Slot.Arms),
        // The way he fights
        new(BoonKind.TwoHanded, 6f, "+{0}% damage two-handed", Slot.Arms, Slot.Shoulders),
        new(BoonKind.ThirdBlow, 12f, "+{0}% damage on the third light attack", Slot.Arms, Slot.Hips),
        new(BoonKind.Spots, 6f, "+{0}% damage to head and feet", Slot.Head, Slot.Hood, Slot.Weapon),
        new(BoonKind.Plunge, 12f, "+{0}% damage from the air", Slot.Legs, Slot.Cape),
        new(BoonKind.FinishMends, 10f, "Finishing a warlord heals you and allies {0}", Slot.Chest, Slot.Neck),
        new(BoonKind.LastStand, 9f, "+{0}% damage below a third of health", Slot.Chest, Slot.Head),
        new(BoonKind.Reckless, 20f, Once, false, "+{0}% damage, but blows hurt 20% more", Slot.Chest, Slot.Head, Slot.Weapon),
        new(BoonKind.Anvil, 0f, Once, false, "Blows hurt 12% less, but rolls cost half more", Slot.Chest, Slot.Shoulders),
        new(BoonKind.QuickDefiance, 2f, "Defiance returns {0} s sooner", Slot.Neck, Slot.Hood),
        new(BoonKind.LightSkill, 5f, "Weapon skill costs {0} less stamina", Slot.Hips, Slot.Arms, Slot.Weapon),
        // Flask
        new(BoonKind.SharedFlask, 9f, MostRank, true, "Your flask heals allies beside you {0}", Slot.Neck, Slot.Hips),
        new(BoonKind.SmallSips, 1f, Once, false, "One more flask, but each heals a fifth less", Slot.Hips, Slot.Neck),
        new(BoonKind.RunningSips, 0f, Once, false, "You can run while drinking", Slot.Legs, Slot.Hips),
        // Walls
        new(BoonKind.Climber, 20f, "Climbing costs {0}% less stamina", Slot.Legs, Slot.Arms),
        new(BoonKind.OffTheWall, 9f, "+{0}% damage for 8 s after climbing", Slot.Legs, Slot.Shoulders),
        // Bells
        new(BoonKind.Toll, 6f, "+{0}% damage for 40 s after a bell calls", Slot.Hood, Slot.Neck),
        new(BoonKind.TollArt, 20f, "A bell's call charges the ultimate {0}%", Slot.Hood, Slot.Neck, Slot.Cape),
        // Warlords. The names are in the saved games.
        new(BoonKind.OldPower, 0f, Once, false, "Start with a warlord's power", Slot.Head, Slot.Cape),
        new(BoonKind.Hoard, 2f, "+{0}% damage for each warlord slain", Slot.Shoulders, Slot.Cape),
        new(BoonKind.TwicePower, 12f, "{0}% chance that a warlord leaves one more item", Slot.Cape, Slot.Head),
        new(BoonKind.NotYet, 0f, Once, false, "Survive one deadly blow until you rest", Slot.Chest, Slot.Hood),
        // Together
        new(BoonKind.Shelter, 5f, MostRank, true, "Blows hurt allies beside you {0}% less", Slot.Shoulders, Slot.Chest, Slot.Cape),
        new(BoonKind.Rouser, 25f, MostRank, true, "You raise the fallen {0}% faster", Slot.Arms, Slot.Hood),
        new(BoonKind.Wrath, 10f, MostRank, true, "+{0}% damage for 15 s after an ally falls", Slot.Head, Slot.Chest),
        new(BoonKind.Kinship, 5f, MostRank, true, "+{0}% damage beside an ally", Slot.Neck, Slot.Shoulders)
    };

    static readonly Dictionary<BoonKind, Def> byKind = All.ToDictionary(d => d.Kind);
    public static Def Of(BoonKind kind) => byKind[kind];

    /// The number a player reads.
    public static float Value(BoonKind kind, int rank) => Of(kind).Per * Mathf.Min(rank, Of(kind).Most);

    public static string Text(BoonKind kind, int rank) =>
        string.Format(CultureInfo.InvariantCulture, Of(kind).Says, Value(kind, rank));
}

/// Everything a player's items do for him together: a rank for every kind. Small enough to send as it is.
public struct BoonSet : IEquatable<BoonSet>
{
    ulong a, b; // two bits each

    public BoonSet(long first, long second) { a = (ulong)first; b = (ulong)second; }
    /// For the way over the network.
    public readonly long First => (long)a;
    public readonly long Second => (long)b;

    public int this[BoonKind kind]
    {
        readonly get => (int)(((int)kind < 32 ? a : b) >> ((int)kind % 32 * 2) & 3);
        private set
        {
            int shift = (int)kind % 32 * 2;
            ulong mask = 3UL << shift, bits = (ulong)value << shift;
            if ((int)kind < 32) a = a & ~mask | bits; else b = b & ~mask | bits;
        }
    }

    public void Add(in Boon boon)
    {
        if (boon.Known(out BoonKind kind)) this[kind] = Mathf.Min(this[kind] + boon.Rank, Boons.Of(kind).Most);
    }

    public readonly bool Has(BoonKind kind) => this[kind] > 0;
    /// As written on the item: 12 for "12%".
    public readonly float Value(BoonKind kind) => Boons.Value(kind, this[kind]);
    public readonly float Share(BoonKind kind) => Value(kind) * 0.01f;

    /// One line for each, in the order of the table.
    public readonly IReadOnlyList<string> Lines
    {
        get
        {
            var lines = new List<string>();
            foreach (Boons.Def def in Boons.All) if (Has(def.Kind)) lines.Add(Boons.Text(def.Kind, this[def.Kind]));
            return lines;
        }
    }

    public readonly bool Equals(BoonSet other) => a == other.a && b == other.b;
    public override readonly bool Equals(object other) => other is BoonSet set && Equals(set);
    public override readonly int GetHashCode() => HashCode.Combine(a, b);
}
