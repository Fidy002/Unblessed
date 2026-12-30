using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// When a blow comes. Straight: as drawn. Quick: hardly drawn back, only good in the middle of a row.
/// Held and Late: begun exactly like any other, but the weapon stays up there, for a moment or for far too long.
public enum Timing : byte { Straight, Quick, Held, Late }

/// What a blow sends out besides its steel. See WarlordArts.
public enum Art : byte
{
    None,
    Hurl,     // the cleaver itself, out and back again
    Furrow,   // the ground bursts open, all the way to its prey
    Boulder,  // torn out of the ground and struck like a ball
    Quake,    // wave after wave
    Javelin,  // the ghost of its spear
    Hail,     // spears out of the sky
    Crescent, // the cut goes on without the blade
    Sown,     // rings of fire around it
    Rite      // what only this one can do
}

/// One blow of a row.
public readonly struct Beat
{
    public readonly byte Move;
    public readonly Timing Timing;
    public Beat(int move, Timing timing) { Move = (byte)move; Timing = timing; }
}

/// How far a blow reaches is up to the weapon and the arm that swings it: FiendRig.Reach.
public static class WarlordMoves
{
    // The tables below are written for a body as large as a man. A giant takes so many times as long to draw back, to swing
    // and to recover, and its steps and waves go so many times as far.
    const float Draws = 1.6f, Swings = 2.6f, Rests = 1.55f, Steps = 1.6f, Waves = 1.9f;
    const int LongestCalm = 3, LongestFurious = 4;

    readonly struct Move
    {
        public readonly AttackDef Blow;
        public readonly Art Art;
        public Move(AttackDef blow, Art art = Art.None) { Blow = blow; Art = art; }
    }

    /// What it throws and tears out of the ground has not moved over from the old engine yet. Whoever brings one names it here;
    /// until then the rows in the tables simply go without.
    static bool Taught(Art art) => art == Art.None;

    /// Everything one can do with this weapon. calm and furious: rows of blows, one word each: the number of the move,
    /// and then q for Quick, h for Held, l for Late.
    sealed class School
    {
        public readonly AttackDef[] Blows;
        public readonly Art[] Arts;
        public readonly Beat[][] Rows;
        public readonly int Calm;

        public School(Move[] moves, string[] calm, string[] furious)
        {
            Blows = System.Array.ConvertAll(moves, m => m.Blow);
            Arts = System.Array.ConvertAll(moves, m => m.Art);
            var rows = new List<Beat[]>();
            foreach (string row in calm) if (Read(row, LongestCalm) is { Length: > 0 } beats) rows.Add(beats);
            Calm = rows.Count;
            foreach (string row in furious) if (Read(row, LongestFurious) is { Length: > 0 } beats) rows.Add(beats);
            Rows = rows.ToArray();
        }

        /// Of a row that is too long for so much mass only the beginning and the last blow are left.
        Beat[] Read(string row, int longest)
        {
            string[] words = System.Array.FindAll(row.Split(' '), word => Taught(Arts[word[0] - '0']));
            if (words.Length == 0) return System.Array.Empty<Beat>();
            if (words[0].EndsWith('q')) words[0] = words[0][..1]; // nothing comes before it that it could follow quickly
            if (words.Length > longest) { words[longest - 1] = words[^1]; words = words[..longest]; }
            return System.Array.ConvertAll(words, word => new Beat(word[0] - '0',
                word.Length == 1 ? Timing.Straight : word[1] == 'q' ? Timing.Quick : word[1] == 'h' ? Timing.Held : Timing.Late));
        }
    }

    /// A butcher: broad cuts from both sides, and at last he throws the thing.
    static readonly School Cleaver = new(new Move[]
    {
        new(new AttackDef(Swing.Side, 0.6f, 0.16f, 0.7f, 22f, 1.4f)),
        new(new AttackDef(Swing.Back, 0.5f, 0.15f, 0.65f, 20f, 1.4f)),
        new(new AttackDef(Swing.Overhead, 0.95f, 0.15f, 0.95f, 36f, 1.7f, true)),
        new(new AttackDef(Swing.Spin, 0.8f, 0.28f, 1f, 26f, 2f)),
        new(new AttackDef(Swing.Side, 0.9f, 0.2f, 1f, 30f, 6f, true)),
        new(new AttackDef(Swing.Side, 0.8f, 0.16f, 1.5f, 28f, 0.4f, true), Art.Hurl)
    },
    new[] { "0 1q 2h", "0 1q 0q 3h", "2l 1q 0q", "1 0q 3h", "4 1q 2h", "5 4", "2h 0q 1q 4h", "3 0q 2l", "0h 1q 5", "5h 0q 1q" },
    new[] { "0 1q 0q 1q 2l", "4 1q 0q 3q 2h", "5 4q 0q 2l", "2l 3q 1q 0q 5" });

    /// Few blows, and the ground pays for each of them.
    static readonly School Maul = new(new Move[]
    {
        new(new AttackDef(Swing.Side, 0.8f, 0.19f, 0.9f, 28f, 1.2f)),
        new(new AttackDef(Swing.Back, 0.75f, 0.18f, 0.85f, 26f, 1.2f)),
        new(new AttackDef(Swing.Overhead, 1.1f, 0.16f, 1.15f, 46f, 2f, true, 3.4f)),
        new(new AttackDef(Swing.Spin, 1.05f, 0.34f, 1.2f, 34f, 2.5f, true)),
        new(new AttackDef(Swing.Overhead, 1.15f, 0.16f, 1.1f, 36f, 0.6f, true), Art.Furrow),
        new(new AttackDef(Swing.Side, 1.15f, 0.2f, 1f, 28f, 0f, true), Art.Boulder),
        new(new AttackDef(Swing.Overhead, 1.3f, 0.16f, 1.3f, 36f, 0.6f, true), Art.Quake)
    },
    new[] { "0 1q 2h", "2l 1q", "1 0q 3h", "4 2h", "5 4", "6 0h", "2 4q 1q", "0h 1q 6", "5h 5q", "4l 0q 2" },
    new[] { "0 1q 3q 2l", "4 4q 6h", "2 2q 2l", "5 5q 4 0q" });

    /// Always at the edge of its reach, and beyond it.
    static readonly School Spear = new(new Move[]
    {
        new(new AttackDef(Swing.Thrust, 0.55f, 0.16f, 0.6f, 24f, 1.8f)),
        new(new AttackDef(Swing.Thrust, 0.85f, 0.24f, 1f, 34f, 6f, true)),
        new(new AttackDef(Swing.Side, 0.7f, 0.18f, 0.75f, 20f, 1f)),
        new(new AttackDef(Swing.Back, 0.6f, 0.16f, 0.7f, 18f, 1f)),
        new(new AttackDef(Swing.Spin, 0.75f, 0.28f, 0.95f, 22f, 1f)),
        new(new AttackDef(Swing.Thrust, 0.75f, 0.14f, 0.7f, 24f, 0f), Art.Javelin),
        new(new AttackDef(Swing.Cast, 1.25f, 0.16f, 0.9f, 28f, 0f, true), Art.Hail)
    },
    new[] { "0 0q 0h", "0 0q 1l", "2 3q 0q 1h", "1 2q 3q", "5 5q 5h", "6 1", "3 0q 0q 4h", "0l 1q", "5 1", "5h 5q 2" },
    new[] { "0 0q 0q 2q 1l", "5 5q 5q 1h", "1 4q 0q 0q 0h", "6 5q 1 2q 0l" });

    /// Never still.
    static readonly School TwinBlades = new(new Move[]
    {
        new(new AttackDef(Swing.Side, 0.42f, 0.14f, 0.4f, 14f, 1.5f)),
        new(new AttackDef(Swing.Back, 0.4f, 0.14f, 0.4f, 14f, 1.5f)),
        new(new AttackDef(Swing.Spin, 0.6f, 0.28f, 0.8f, 20f, 2.2f)),
        new(new AttackDef(Swing.Overhead, 0.75f, 0.14f, 0.8f, 30f, 4.5f, true)),
        new(new AttackDef(Swing.Side, 0.6f, 0.14f, 0.55f, 18f, 0.5f), Art.Crescent),
        new(new AttackDef(Swing.Back, 0.5f, 0.14f, 0.55f, 18f, 0.5f), Art.Crescent),
        new(new AttackDef(Swing.Spin, 0.8f, 0.28f, 0.9f, 22f, 0f), Art.Sown)
    },
    new[] { "0 1q 0q 2h", "0 1q 3h", "4 5q 4q", "2 0q 1q 3l", "3l 1q 0q", "5 4q 3", "6 0h 1q", "0h 1q 0q 1h", "3 2q 4h", "4h 5q 2" },
    new[] { "0 1q 0q 1q 2q 3l", "4 5q 4q 5q 3h", "2 1q 0q 2q 6", "3 0q 1q 3q 0q 2l" });

    static School Of(Weapon weapon) => weapon switch
    {
        Weapon.Cleaver => Cleaver,
        Weapon.Maul => Maul,
        Weapon.Spear => Spear,
        _ => TwinBlades
    };

    public static AttackDef[] Base(Weapon weapon) => Of(weapon).Blows;
    public static Beat[][] Rows(Weapon weapon) => Of(weapon).Rows;
    public static Art ArtOf(Weapon weapon, int move) => move == RiteIndex ? Art.Rite : move == LeapIndex ? Art.None : Of(weapon).Arts[move];

    /// Good for whoever is out of reach: it comes flying itself, or something else does.
    public static bool Flies(Art art) => art is Art.Hurl or Art.Furrow or Art.Boulder or Art.Javelin or Art.Hail or Art.Crescent;
    static bool Leaps(Weapon weapon, int move) => Of(weapon).Blows[move].Lunge >= 4f;
    static bool Bridges(Weapon weapon, int move) => Leaps(weapon, move) || Flies(ArtOf(weapon, move));

    // ---------- what this one knows ----------

    const int KnownCalm = 5, KnownFurious = 3;

    /// No two with the same weapon have learnt the same rows. The last KnownFurious of them are only for the wounded.
    public static Beat[][] Known(WarlordGenome g)
    {
        School school = Of(g.Weapon);
        var rng = new Rng(unchecked(g.Seed * 92821 + 13));
        var order = new List<Beat[]>();
        var left = new List<Beat[]>(school.Rows[..school.Calm]);
        while (left.Count > 0) { int i = rng.Range(0, left.Count); order.Add(left[i]); left.RemoveAt(i); }
        // Everyone has an answer to those who keep away, and to those who do not.
        var known = new List<Beat[]>
        {
            order.Find(r => Flies(school.Arts[r[0].Move])),
            order.Find(r => !Bridges(g.Weapon, r[0].Move))
        };
        known.RemoveAll(r => r == null);
        foreach (Beat[] row in order) if (known.Count < KnownCalm && !known.Contains(row)) known.Add(row);
        left.AddRange(school.Rows[school.Calm..]);
        while (known.Count < KnownCalm + KnownFurious && left.Count > 0) { int i = rng.Range(0, left.Count); known.Add(left[i]); left.RemoveAt(i); }
        return known.ToArray();
    }

    /// What it does next, or null if nothing it knows would get that far. known: see Known. distance: metres to its prey.
    /// last: what it did before, which does not come twice running.
    public static Beat[] Choose(WarlordGenome g, Beat[][] known, bool enraged, float distance, float reach, Beat[] last)
    {
        bool far = distance > reach + 1.6f, away = distance > reach + 5.5f;
        var fit = new List<Beat[]>();
        for (int i = 0; i < (enraged ? known.Length : KnownCalm); i++)
        {
            int first = known[i][0].Move;
            bool good = away ? Flies(ArtOf(g.Weapon, first)) : far ? Bridges(g.Weapon, first) : !Leaps(g.Weapon, first);
            if (good) for (int weight = i < KnownCalm ? 1 : 2; weight > 0; weight--) fit.Add(known[i]);
        }
        if (fit.Count == 0) return null;
        if (fit.Exists(r => r != last)) fit.RemoveAll(r => r == last);
        Beat[] row = fit[Chance.Range(0, fit.Count)];
        // Sometimes only one blow, and it takes its time.
        float single = g.Has(Strength.Relentless) || enraged ? 0.06f : g.Weakness == Weakness.ShortWinded ? 0.5f : 0.2f - 0.04f * g.Tier;
        if (Chance.Value >= single) return row;
        float mood = Chance.Value;
        return new[] { new Beat(row[0].Move, mood < 0.3f ? Timing.Straight : mood < 0.65f ? Timing.Held : Timing.Late) };
    }

    /// The blow that goes all around it, for whoever stands behind it. -1: it has none.
    public static int Around(Weapon weapon) => System.Array.FindIndex(Base(weapon), b => b.Swing == Swing.Spin);

    // ---------- blows ----------

    /// The step that brings the weapon to where its prey stands: forward if it is far, back if it is too close to swing at.
    public static float Step(in AttackDef blow, float distance, float reach) =>
        Mathf.Clamp(distance - reach * 0.64f, -Mathf.Max(1.4f, reach * 0.25f), blow.Lunge * 1.2f);

    /// It steps back while it draws back, and forward into the blow.
    public static float StepSpeed(in AttackDef blow, float time)
    {
        float draw = blow.Windup - blow.Hold;
        float start = blow.Lunge < 0f ? draw * 0.1f : blow.Windup - draw * 0.3f, end = blow.Lunge < 0f ? draw * 0.7f : blow.Windup + blow.Active;
        return blow.LungeSpeed(time - start, end - start);
    }

    public const int LeapIndex = 255, RiteIndex = 254;
    /// The crouch before a leap, and the time in the air. The blow lands with the feet.
    public const float LeapCrouch = 1.25f, LeapFlight = 0.95f, LeapHigh = 14f;

    /// Nobody can dodge what comes faster than this.
    public const float Fastest = 0.62f;

    /// When whatever it sends out leaves it.
    public static float Release(in AttackDef blow) => blow.Swing is Swing.Overhead or Swing.Cast ? blow.Lands : blow.Windup;

    /// The base move bent by temperament and timing. linked: another one follows at once, so it hardly recovers.
    /// Damage never changes with rage, only tempo does.
    public static AttackDef Get(WarlordGenome g, int index, bool enraged, Timing timing = Timing.Straight, bool linked = false)
    {
        if (index == LeapIndex)
            return new AttackDef(Swing.Overhead, LeapCrouch + LeapFlight, 0.35f, 2f, 30f * g.DamageScale, 0f, true, 5f + g.Bulk);
        if (index == RiteIndex)
            return new AttackDef(Swing.Cast, 2.5f, 0.4f, 2.1f, 34f * g.DamageScale, 0f, true, 5f + g.Bulk);
        return Bend(g, Base(g.Weapon)[index], index, enraged, timing, linked);
    }

    /// Any blow, done the way this one does things. index: its number, see Beat.Move.
    public static AttackDef Bend(WarlordGenome g, in AttackDef a, int index, bool enraged, Timing timing, bool linked)
    {
        float tempo = enraged ? g.Has(Strength.Frenzied) ? 0.8f : 0.92f : 1f;
        // Whoever has thrown his weapon has to wait for it.
        bool empty = ArtOf(g.Weapon, index) == Art.Hurl;
        float rest = a.Recovery * Rests;
        float recovery = empty ? rest : linked ? tempo * Mathf.Max(0.3f, rest * 0.4f) : Mathf.Max(0.7f, tempo * rest * (g.Weakness == Weakness.ShortWinded ? 1.6f : 1f));
        bool thunder = a.Heavy && g.Has(Strength.Thunderous);
        float windup = Mathf.Max(Fastest, a.Windup * Draws * tempo * (timing == Timing.Quick ? 0.75f : 1f));
        // How long it waits must not be learnt by heart: every one of them has its own patience.
        float hold = timing switch
        {
            Timing.Held => Mathx.Lerp(0.4f, 0.8f, Patience(g, index)),
            Timing.Late => Mathx.Lerp(0.95f, 1.5f, Patience(g, index + 7)),
            _ => 0f
        };
        return new AttackDef(a.Swing, windup + hold, a.Active * Swings, recovery,
            a.Damage * g.DamageScale * (linked ? 0.88f : 1f), a.Lunge * Steps, a.Heavy, a.Shock * Waves * (thunder ? 1.3f : 1f), thunder ? 0.3f : 0f, hold);
    }

    static float Patience(WarlordGenome g, int index) => (uint)unchecked(g.Seed * 7919 + index * 104729) % 101 / 100f;
}
