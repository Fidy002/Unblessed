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
    Quake,    // a wave all around. For each one after the first it strikes again: Aftershock
    Javelin,  // the ghost of its spear
    Hail,     // spears out of the sky
    Crescent, // the cut goes on without the blade
    Sown,     // rings of fire around it
    Charge,   // itself, with all its weight, right through whoever stands in its way
    Rite,     // what only this one can do
    Fan       // three arrows side by side
}

/// One blow of a row.
public readonly struct Beat
{
    public readonly byte Move;
    public readonly Timing Timing;
    public Beat(int move, Timing timing) { Move = (byte)move; Timing = timing; }
}

/// How far a blow reaches is up to the weapon and the arm that swings it: WarlordBody.Reach.
public static class WarlordMoves
{
    // The movements and their numbers are made for a body as large as a man. A giant takes so many times as long to draw back, to swing
    // and to recover, and its steps and waves go so many times as far.
    const float Draws = 1.6f, Swings = 2.6f, Rests = 1.55f, Steps = 1.6f, Waves = 1.9f;

    public static School Of(WarlordGenome g) => g.Breed.School(g);

    public static AttackDef[] Base(WarlordGenome g) => Of(g).Blows;
    static bool Own(int move) => move is not (RiteIndex or LeapIndex) && !ArmMoves.Is(move);
    public static Art ArtOf(WarlordGenome g, int move) => move == RiteIndex ? Art.Rite : Own(move) ? Of(g).Arts[move] : Art.None;
    /// What a blow is called, and so is the movement that shows it: Animations/Movesets/<weapon>/<name>.
    public static string NameOf(WarlordGenome g, int move)
    {
        if (move == LeapIndex) return "Leap";
        return Own(move) ? Of(g).Names[move] : "Rite";
    }
    /// All that can be done with the weapon of this one.
    public static IEnumerable<string> Names(WarlordGenome g)
    {
        for (int move = 0; move < Base(g).Length; move++) yield return NameOf(g, move);
        yield return "Leap";
        yield return "Rite";
        yield return "Threaten";
    }
    /// Which way it goes, seen from the way the warlord looks.
    public static float BearingOf(WarlordGenome g, int move) => Own(move) ? Of(g).Bearings[move] : 0f;

    /// Good for whoever is out of reach: it comes flying itself, or something else does.
    public static bool Flies(Art art) => art is Art.Hurl or Art.Furrow or Art.Boulder or Art.Javelin or Art.Fan or Art.Hail or Art.Crescent or Art.Charge;
    /// The ground bursts in many places. No row has two of these one right after the other.
    static bool Bursts(Art art) => art is Art.Furrow or Art.Boulder or Art.Quake or Art.Hail or Art.Sown;
    /// What is left of a row before the ground would burst.
    public static Beat[] Quiet(WarlordGenome g, Beat[] row)
    {
        int cut = System.Array.FindIndex(row, b => Bursts(ArtOf(g, b.Move)));
        return cut < 0 ? row : row[..cut];
    }
    public const string Aftershock = "Aftershock";
    public static bool Again(WarlordGenome g, int move) => Own(move) && Of(g).Names[move] == Aftershock;
    /// The same row, with every blow that makes the ground quake struck once more, by the wounded twice.
    public static Beat[] Pounding(WarlordGenome g, Beat[] row, bool enraged)
    {
        var all = new List<Beat>();
        foreach (Beat beat in row)
        {
            all.Add(beat);
            if (ArtOf(g, beat.Move) != Art.Quake || Again(g, beat.Move)) continue;
            int more = System.Array.IndexOf(Of(g).Names, Aftershock, beat.Move);
            for (int i = enraged ? 2 : 1; i > 0 && more >= 0; i--) all.Add(new Beat(more, Timing.Straight));
        }
        return all.ToArray();
    }
    static bool Leaps(WarlordGenome g, int move) => Of(g).Blows[move].Lunge >= 4f;
    static bool Bridges(WarlordGenome g, int move) => Leaps(g, move) || Flies(ArtOf(g, move));

    // ---------- what this one knows ----------

    const int KnownCalm = 5, KnownFurious = 3;

    /// No two with the same weapon have learnt the same rows. The last KnownFurious of them are only for the wounded.
    public static Beat[][] Known(WarlordGenome g)
    {
        School school = Of(g);
        var rng = new Rng(unchecked(g.Seed * 92821 + 13));
        var order = new List<Beat[]>();
        var left = new List<Beat[]>(school.Rows[..school.Calm]);
        while (left.Count > 0) { int i = rng.Range(0, left.Count); order.Add(left[i]); left.RemoveAt(i); }
        // Everyone has an answer to those who keep away, and to those who do not.
        var known = new List<Beat[]>
        {
            order.Find(r => Flies(school.Arts[r[0].Move])),
            order.Find(r => !Bridges(g, r[0].Move))
        };
        known.RemoveAll(r => r == null);
        // And whoever has a body like nobody else uses it.
        foreach (Beat[] row in order) if (known.FindAll(r => r[0].Move < school.Bodily).Count < 3 && known.Count < KnownCalm && row[0].Move < school.Bodily && !known.Contains(row)) known.Add(row);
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
        for (int i = 0; i < (enraged ? known.Length : Mathf.Min(KnownCalm, known.Length)); i++)
        {
            int first = known[i][0].Move;
            bool good = away ? Flies(ArtOf(g, first)) : far ? Bridges(g, first) : !Leaps(g, first);
            if (good) for (int weight = i < KnownCalm ? 1 : 2; weight > 0; weight--) fit.Add(known[i]);
        }
        if (fit.Count == 0) return null;
        if (fit.Exists(r => r != last)) fit.RemoveAll(r => r == last);
        Beat[] row = fit[Chance.Range(0, fit.Count)];
        // Sometimes only one blow, and it takes its time.
        float single = g.Has(Strength.Relentless) || enraged ? 0.06f : g.Weakness == Weakness.ShortWinded ? 0.5f : 0.2f - 0.04f * WarlordGenome.Climb(g.Tier);
        if (Chance.Value >= single) return row;
        float mood = Chance.Value;
        return new[] { new Beat(row[0].Move, mood < 0.3f ? Timing.Straight : mood < 0.65f ? Timing.Held : Timing.Late) };
    }

    /// The blow that goes all around it, for whoever stands behind it. -1: it has none.
    public static int Around(WarlordGenome g) => System.Array.FindIndex(Of(g).Blows, b => b.Swing == Swing.Spin);

    // ---------- blows ----------

    /// So much of its reach is a warlord away from whom it strikes at.
    public const float Close = 0.64f;

    /// The step that brings the weapon to where its prey stands: forward if it is far, back if it is too close to swing at.
    public static float Step(in AttackDef blow, float distance, float reach) =>
        Mathf.Clamp(distance - reach * Close, -Mathf.Max(1.4f, reach * 0.25f), blow.Lunge * 1.2f);

    /// How far a charge carries it: past its prey, but no further than there is room.
    public static float Run(float distance, float room) => Mathf.Clamp(distance + 11f, 18f, Mathf.Max(18f, Mathf.Min(room, 44f)));

    /// It steps back while it draws back, and forward into the blow.
    public static float StepSpeed(in AttackDef blow, float time)
    {
        float draw = blow.Windup - blow.Hold;
        float start = blow.Lunge < 0f ? draw * 0.1f : blow.Windup - draw * 0.3f, end = blow.Lunge < 0f ? draw * 0.7f : blow.Windup + blow.Active;
        return blow.LungeSpeed(time - start, end - start);
    }

    public const int LeapIndex = 255, RiteIndex = 254;
    /// The crouch before a leap, and the time in the air. The blow lands with the feet.
    public const float LeapHigh = 14f;

    /// Nobody can dodge what comes faster than this.
    public const float Fastest = 0.62f;

    /// When whatever it sends out leaves it.
    public static float Release(in AttackDef blow) => blow.Swing is Swing.Overhead or Swing.Cast ? blow.Lands : blow.Windup;

    /// The base move bent by temperament and timing. linked: another one follows at once, so it hardly recovers.
    /// Damage never changes with rage, only tempo does.
    public static AttackDef Get(WarlordGenome g, int index, bool enraged, Timing timing = Timing.Straight, bool linked = false)
    {
        if (index == LeapIndex)
            return Lasts(Of(g).Leap, Swing.Overhead, 30f * g.DamageScale, 5f + g.Bulk);
        if (index == RiteIndex)
            return Lasts(Of(g).Rite, Swing.Cast, 34f * g.DamageScale, 5f + g.Bulk);
        return Bend(g, Base(g)[index], index, enraged, timing, linked);
    }

    static AttackDef Lasts(Stroke it, Swing swing, float damage, float shock) => new(swing, it.Way.Hit, it.Way.HitEnd - it.Way.Hit, it.Way.To - it.Way.HitEnd, damage, 0f, true, shock);
    /// Seconds from when it goes down until it leaves the ground, and from there until it lands.
    public static float Crouch(WarlordGenome g) => Of(g).Leap.Way.Draw;
    public static float Flight(WarlordGenome g) => Mathf.Max(0.1f, Of(g).Leap.Way.Hit - Of(g).Leap.Way.Draw);

    /// Any blow, done the way this one does things. index: its number, see Beat.Move.
    public static AttackDef Bend(WarlordGenome g, in AttackDef a, int index, bool enraged, Timing timing, bool linked)
    {
        float tempo = enraged ? g.Has(Strength.Frenzied) ? 0.8f : 0.92f : 1f;
        // Whoever has thrown his weapon has to wait for it.
        bool empty = ArtOf(g, index) == Art.Hurl;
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
