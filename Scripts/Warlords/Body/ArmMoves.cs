using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

public enum ArmStyle : byte
{
    Slap,   // flat hand, from its own side right across
    Stab,   // fingers first, straight ahead
    Slam,   // the fist, from above
    Snatch, // hand wide open, closes around what it finds
    Clap    // all of them at once, from both sides
}

/// How a spare arm grows, seen from the feet of the one it grows on, in metres.
public readonly struct ArmSite
{
    public readonly Vector3 Shoulder;
    public readonly float Bearing, Length, Side; // 0 straight ahead, 90 to its right. Side: -1 a left arm, 1 a right one

    public ArmSite(Vector3 shoulder, float bearing, float length, float side) { Shoulder = shoulder; Bearing = bearing; Length = length; Side = side; }

    /// Which side of a blow it comes from. bearing: where the blow goes.
    public float From(float bearing)
    {
        float x = -(Mathx.Yaw(-bearing) * Shoulder).X;
        return Mathf.Abs(x) > 0.05f ? Mathf.Sign(x) : Mathf.Abs(bearing) > 90f ? -Side : Side;
    }
}

/// One blow with one or more spare arms. bearing: 0 ahead, 180 at whoever stands behind it. reach: metres from its middle.
public readonly struct ArmBlow
{
    public readonly ArmStyle Style;
    public readonly int[] Arms;
    public readonly float Bearing, Reach;
    public readonly AttackDef Blow;

    public ArmBlow(ArmStyle style, int[] arms, float bearing, float reach, AttackDef blow) { Style = style; Arms = arms; Bearing = bearing; Reach = reach; Blow = blow; }
    /// Whoever stands no further away than this is struck, step and all.
    public float Range => Reach * 0.8f + Blow.Lunge * 0.7f;
    public bool Behind => Mathf.Abs(Bearing) > 90f;
}

/// What a warlord can do with the arms that should not be there. Nothing of it is written down for anybody: it follows
/// from where they grow, how long they are and how many. The same on every machine, because all of that comes from the seed.
public static class ArmMoves
{
    /// The number of the first of these blows, see Beat.Move.
    public const int First = 200;
    /// How much an arm swells while it strikes.
    public const float Grow = 1.7f;
    const int Calm = 4, Furious = 2, Rear = 3;

    public static bool Is(int move) => move >= First && move < WarlordMoves.RiteIndex;

    /// Height above the ground at which a blow lands, for a shoulder that high and an arm that long.
    public static float Height(float shoulder, float length) => Mathf.Clamp(shoulder - 0.55f * length * Grow, 1f, 1.5f);

    static float Reach(in ArmSite arm, float bearing)
    {
        float length = arm.Length * Grow, down = arm.Shoulder.Y - Height(arm.Shoulder.Y, arm.Length);
        return (Mathx.Yaw(-bearing) * arm.Shoulder).Z + Mathf.Sqrt(Mathf.Max(length * length - down * down, 0f));
    }

    /// tall: height of its skull. thick: metres from its middle to its skin. What does not get past that is left out.
    public static ArmBlow[] Compose(IReadOnlyList<ArmSite> arms, float tall, float thick, ref Rng rng)
    {
        var blows = new List<ArmBlow>();
        var ahead = new List<int>();
        var behind = new List<int>();
        for (int i = 0; i < arms.Count; i++)
        {
            float away = Mathf.Abs(Mathx.DeltaAngle(0f, arms[i].Bearing));
            bool high = arms[i].Shoulder.Y > 0.72f * tall, once = rng.Chance(0.5f), other = rng.Chance(0.6f);
            if (away < 100f || high && Reach(arms[i], 0f) > thick + 0.6f)
            {
                ArmStyle style = high && once || away >= 100f ? ArmStyle.Slam : away > 50f ? ArmStyle.Slap : once ? ArmStyle.Stab : ArmStyle.Snatch;
                if (Add(style, 0f, i, ref rng)) ahead.Add(i);
                if (other && away < 100f) Add(style == ArmStyle.Slap ? ArmStyle.Snatch : ArmStyle.Slap, 0f, i, ref rng);
            }
            if (away >= 100f && Add(once ? ArmStyle.Slap : ArmStyle.Stab, 180f, i, ref rng)) behind.Add(i);
        }
        if (ahead.Count > 1) Add(ArmStyle.Clap, 0f, -1, ref rng, ahead);
        if (behind.Count > 1) Add(ArmStyle.Clap, 180f, -1, ref rng, behind);
        return blows.ToArray();

        bool Add(ArmStyle style, float bearing, int arm, ref Rng dice, List<int> all = null)
        {
            int[] used = all?.ToArray() ?? new[] { arm };
            float reach = float.MaxValue, slow = dice.Range(0.92f, 1.15f), step = bearing == 0f ? 1f : 0.6f;
            foreach (int i in used) reach = Mathf.Min(reach, Reach(arms[i], bearing));
            if (reach < thick + 0.6f) return false;
            blows.Add(new ArmBlow(style, used, bearing, reach, style switch
            {
                ArmStyle.Slap => new AttackDef(Swing.Side, 0.6f * slow, 0.17f, 0.65f, 18f, 2f * step),
                ArmStyle.Stab => new AttackDef(Swing.Side, 0.55f * slow, 0.15f, 0.6f, 20f, 2.4f * step),
                ArmStyle.Slam => new AttackDef(Swing.Side, 0.85f * slow, 0.16f, 0.85f, 28f, 1.8f * step, true),
                ArmStyle.Snatch => new AttackDef(Swing.Side, 0.7f * slow, 0.17f, 0.8f, 22f, 2.6f * step),
                _ => new AttackDef(Swing.Side, 0.95f * slow, 0.18f, 1f, 32f, 2.2f * step, true)
            }));
            return true;
        }
    }

    // ---------- rows ----------

    /// The rows of blows this one has made up for itself, its weapon joining in. They begin with an arm.
    /// furious: only for the wounded. rear: for whoever stands behind it.
    public static void Rows(WarlordGenome g, ArmBlow[] blows, out Beat[][] calm, out Beat[][] furious, out Beat[][] rear)
    {
        var rng = new Rng(unchecked(g.Seed * 131071 + 29));
        var ahead = new List<int>();
        var behind = new List<int>();
        for (int i = 0; i < blows.Length; i++) (blows[i].Behind ? behind : ahead).Add(First + i);
        // With its weapon only what it does on the spot: those that fly or leap would tear the row apart.
        var steel = new List<int>();
        AttackDef[] own = WarlordMoves.Base(g.Weapon);
        for (int i = 0; i < own.Length; i++) if (own[i].Lunge < 4f && WarlordMoves.ArtOf(g.Weapon, i) == Art.None) steel.Add(i);
        calm = Make(blows, ahead, Calm, 1, 3, steel, ref rng);
        furious = Make(blows, ahead, Furious, 2, 5, steel, ref rng);
        rear = Make(blows, behind, Rear, 1, 3, null, ref rng);
    }

    static Beat[][] Make(ArmBlow[] blows, List<int> arms, int count, int least, int most, List<int> steel, ref Rng rng)
    {
        if (arms.Count == 0) return Array.Empty<Beat[]>();
        var rows = new Beat[count][];
        for (int r = 0; r < count; r++)
        {
            var row = rows[r] = new Beat[rng.Range(least, most)];
            int last = -1;
            for (int i = 0; i < row.Length; i++)
            {
                List<int> from = i > 0 && steel != null && steel.Count > 0 && (arms.Count == 1 && last >= First || rng.Chance(0.35f)) ? steel : arms;
                int move = from[rng.Range(0, from.Count)];
                if (move == last) move = from[(from.IndexOf(move) + 1) % from.Count];
                // The same arm twice running needs the time to draw back again.
                bool same = last >= First && move >= First && blows[last - First].Arms.Intersect(blows[move - First].Arms).Any();
                last = move;
                float mood = rng.Value;
                Timing timing = i == 0 ? mood < 0.7f ? Timing.Straight : Timing.Held
                    : i < row.Length - 1 ? mood < 0.75f ? Timing.Quick : Timing.Straight
                    : mood < 0.45f ? Timing.Quick : mood < 0.85f ? Timing.Held : Timing.Late;
                row[i] = new Beat(move, same && timing == Timing.Quick ? Timing.Straight : timing);
            }
        }
        return rows;
    }

    /// What it does next with them, or null if nothing would get that far.
    public static Beat[] Choose(ArmBlow[] blows, Beat[][] rows, float distance, Beat[] last)
    {
        var fit = new List<Beat[]>();
        foreach (Beat[] row in rows)
        {
            if (distance < blows[row[0].Move - First].Range) fit.Add(row);
        }
        if (fit.Count > 1) fit.Remove(last);
        return fit.Count == 0 ? null : fit[Chance.Range(0, fit.Count)];
    }
}
