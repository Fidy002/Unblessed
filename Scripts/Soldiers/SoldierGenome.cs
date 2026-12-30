using System;
using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// What a soldier can hold. The names are those of the files in Data/Weapons, the last ones of those in the folder Foes: with them he does
/// what the warlords do, see Data/Movesets.
public enum WeaponKind : byte { SwordAndShield, Club, Bow, Morningstar, Crossbow, Cleaver, Maul, Spear, TwinBlades }

/// One thing a soldier does to somebody. The clip is the player's for the same move, laid over a timeline that is easy to read.
public readonly struct SoldierBlow
{
    public readonly PlayerAction Move;
    public readonly AttackDef Def;
    public readonly float Least, Most; // metres to his prey between which he begins with it
    public readonly bool Cuts, Shoots;
    public readonly bool Follows;      // only ever comes after another one
    public readonly Stroke Learnt;     // null: it is one of the players' own
    public readonly WeaponMove Shown;  // the same as a move
    public readonly int Next;          // what may follow it. -1: whatever Follows

    public SoldierBlow(PlayerAction move, in AttackDef def, float least, float most, bool cuts = true, bool shoots = false, bool follows = false)
    { Move = move; Def = def; Least = least; Most = most; Cuts = cuts; Shoots = shoots; Follows = follows; Next = -1; Learnt = null; Shown = null; }

    /// One out of a moveset. How far it reaches is seen once he holds the weapon.
    public SoldierBlow(Stroke learnt, in AttackDef def, bool cuts, int next, float least, float most) : this(def.Heavy ? PlayerAction.Heavy : PlayerAction.Light1, def, least, most, cuts)
    {
        (Learnt, Next) = (learnt, next);
        Strike way = learnt.Way;
        Shown = new WeaponMove { Clip = way.Clip, From = way.From, Draw = way.Draw, Hit = way.Hit, HitEnd = way.HitEnd, To = way.To };
    }
}

/// What makes one soldier: above all what he holds. His body and his armour come from Soldier.tscn.
public sealed class SoldierGenome
{
    public WeaponKind Holds;
    public float MaxHealth, Balance; // Balance: how many light blows in a row he takes before he staggers
    public float Walk, Run;          // metres per second
    public SoldierBlow[] Blows;
    public float ArrowSpeed, ArrowDrop, Reload;

    public bool Guards => Holds == WeaponKind.SwordAndShield;
    public bool Shoots => Holds is WeaponKind.Bow or WeaponKind.Crossbow;

    /// Weighty rather than quick: every blow is drawn back for at least three quarters of a second, and leaves him open afterwards.
    public static SoldierGenome Create(int seed, int tier, WeaponKind holds)
    {
        var rng = new Rng(seed);
        float hurts = 1f + 0.15f * WarlordGenome.Climb(tier), own = rng.Range(0.94f, 1.06f);
        var g = new SoldierGenome { Holds = holds, Walk = 1.45f * own, Run = 3.5f * own };
        (g.MaxHealth, g.Balance) = holds switch
        {
            WeaponKind.Club => (130f, 4.5f),
            WeaponKind.Morningstar => (100f, 3f),
            WeaponKind.Bow => (68f, 1.4f),
            WeaponKind.Crossbow => (78f, 1.8f),
            WeaponKind.Maul => (135f, 4.5f),
            WeaponKind.Cleaver => (112f, 3.6f),
            WeaponKind.TwinBlades => (86f, 2.6f),
            _ => (96f, 3f)
        };
        g.MaxHealth *= rng.Range(0.95f, 1.05f) * (1f + 0.3f * WarlordGenome.Climb(tier));
        if (holds == WeaponKind.Bow) (g.ArrowSpeed, g.ArrowDrop) = (30f, 7f);
        if (holds == WeaponKind.Crossbow) (g.ArrowSpeed, g.ArrowDrop, g.Reload) = (40f, 4f, 2.7f);
        g.Blows = holds >= WeaponKind.Cleaver ? Learnt(Enum.Parse<Weapon>(holds.ToString()), hurts) : holds switch
        {
            WeaponKind.Club => new[]
            {
                new SoldierBlow(PlayerAction.Light3, new AttackDef(Swing.Overhead, 1.25f, 0.17f, 1.35f, 30f * hurts, 1.2f, true, hold: 0.2f), 0f, 2.9f, false),
                new SoldierBlow(PlayerAction.Light2, new AttackDef(Swing.Side, 1f, 0.2f, 1.1f, 22f * hurts, 1f), 0f, 2.5f, false)
            },
            WeaponKind.Morningstar => new[]
            {
                new SoldierBlow(PlayerAction.Light1, new AttackDef(Swing.Side, 0.9f, 0.22f, 0.85f, 16f * hurts, 1f), 0f, 2.7f, false),
                new SoldierBlow(PlayerAction.ChargedHeavy, new AttackDef(Swing.Overhead, 1.2f, 0.2f, 1.15f, 26f * hurts, 1.5f, true, hold: 0.2f), 1.6f, 3.3f, false),
                new SoldierBlow(PlayerAction.Light2, new AttackDef(Swing.Back, 0.75f, 0.22f, 0.95f, 16f * hurts, 0.9f), 0f, 2.9f, false, follows: true)
            },
            WeaponKind.Bow => new[]
            {
                new SoldierBlow(PlayerAction.Draw, new AttackDef(Swing.Thrust, 1.9f, 0.05f, 0.7f, 13f * hurts), 3.5f, 22f, true, true),
                new SoldierBlow(PlayerAction.Bash, new AttackDef(Swing.Thrust, 0.8f, 0.15f, 0.95f, 9f * hurts, 0.8f), 0f, 1.9f, false)
            },
            WeaponKind.Crossbow => new[]
            {
                new SoldierBlow(PlayerAction.Draw, new AttackDef(Swing.Thrust, 1.7f, 0.05f, 0.8f, 21f * hurts, 0f, true), 3.5f, 24f, true, true),
                new SoldierBlow(PlayerAction.Bash, new AttackDef(Swing.Side, 0.85f, 0.14f, 0.95f, 11f * hurts, 0.8f), 0f, 1.9f, false)
            },
            _ => new[]
            {
                new SoldierBlow(PlayerAction.Light1, new AttackDef(Swing.Side, 0.78f, 0.15f, 0.75f, 14f * hurts, 1f), 0f, 2.3f),
                new SoldierBlow(PlayerAction.Light3, new AttackDef(Swing.Overhead, 1f, 0.15f, 0.95f, 21f * hurts, 1.3f), 0f, 2.6f),
                new SoldierBlow(PlayerAction.DashAttack, new AttackDef(Swing.Side, 0.95f, 0.17f, 1f, 17f * hurts, 2.6f), 2.8f, 4.2f),
                new SoldierBlow(PlayerAction.Light2, new AttackDef(Swing.Back, 0.7f, 0.15f, 0.85f, 15f * hurts, 0.9f), 0f, 2.5f, follows: true)
            }
        };
        return g;
    }

    static readonly Dictionary<Weapon, School> schools = new();

    /// What a warlord does with it, as far as that takes nothing but steel. The files are made for somebody of his size, only he is in no hurry.
    static SoldierBlow[] Learnt(Weapon weapon, float hurts)
    {
        if (!schools.TryGetValue(weapon, out School school)) schools[weapon] = school = new School("Hero", (weapon + "/", Moveset.Of(weapon), null, null));
        var known = new List<int>();
        for (int i = 0; i < school.Blows.Length; i++) if (school.Arts[i] == Art.None) known.Add(i);
        return known.ConvertAll(i =>
        {
            AttackDef b = school.Blows[i];
            float hold = b.Heavy ? 0.2f : 0f;
            // The first row that goes on from it says with what.
            Beat[] row = Array.Find(school.Rows, r => r.Length > 1 && r[0].Move == i && known.Contains(r[1].Move) && school.Blows[r[1].Move].Lunge < 3f);
            var def = new AttackDef(b.Swing, Mathf.Max(0.8f, b.Windup * 1.35f) + hold, b.Active * 1.25f, b.Recovery * 1.3f, b.Damage * 0.62f * hurts, Mathf.Min(b.Lunge * 0.8f, 3.2f), b.Heavy, hold: hold);
            return new SoldierBlow(school.Strokes[i], def, Arming.Cuts(weapon), row == null ? -1 : known.IndexOf(row[1].Move), 0f, 0f);
        }).ToArray();
    }
}

/// Who keeps watch at a fire. Soldiers keep to themselves: where they stand there are no strays. While dolls play all parts every fire is theirs.
public static class Patrol
{
    static readonly WeaponKind[][] patrols =
    {
        new[] { WeaponKind.SwordAndShield, WeaponKind.SwordAndShield, WeaponKind.Bow },
        new[] { WeaponKind.SwordAndShield, WeaponKind.Club },
        new[] { WeaponKind.SwordAndShield, WeaponKind.Morningstar, WeaponKind.Crossbow },
        new[] { WeaponKind.Morningstar, WeaponKind.Bow },
        new[] { WeaponKind.Club, WeaponKind.Crossbow },
        new[] { WeaponKind.Spear, WeaponKind.Spear, WeaponKind.SwordAndShield },
        new[] { WeaponKind.Cleaver, WeaponKind.Bow },
        new[] { WeaponKind.Maul, WeaponKind.TwinBlades }
    };

    /// What those at this fire hold. Null: strays sit there. Every third fire is theirs, and no two of them are kept alike.
    public static WeaponKind[] At(int land, int camp)
    {
        var rng = new Rng(land ^ 0x1b873593);
        if (camp % 3 != rng.Range(0, 3) && !Cast.Dolls) return null;
        return patrols[(rng.Range(0, patrols.Length) + (Cast.Dolls ? camp : camp / 3)) % patrols.Length];
    }
}
