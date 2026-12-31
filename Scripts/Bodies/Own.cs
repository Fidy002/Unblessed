using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// Movements of the hero that are only for somebody: a class, a weapon, against one kind of foe, or any two or all of these.
/// The name of the file says it all, nothing is entered anywhere: Animations/Hero/Own/Finisher@Wrath+Club+Koloss.
/// Before the @ is the movement, after it whom it is for, always in the order class, weapon, foe. Whatever is left out is any.
/// The most exact one there is gets played: class, weapon and foe; class and foe; weapon and foe; foe; class and weapon; class; weapon.
/// Only then what the weapon has anyway (Club/Finisher), and last the general one (Finisher).
public static class Own
{
    public const string Set = "Own";
    const string Folder = "res://Animations/Hero/" + Set;

    /// Movement: what a button does is called as in PlayerAction, anything else as its clip, without the folder of a weapon. See Movement().
    public readonly record struct Tag(string Movement, string Class, string Weapon, string Foe)
    {
        public string Clip => $"{Set}/{Movement}@{string.Join('+', new[] { Class, Weapon, Foe }.Where(p => p != ""))}";
    }

    public static string[] Classes => Unblessed.Classes.Names;
    public static string[] Weapons => WeaponType.All.Select(NameOf).ToArray();
    public static string[] Foes => Enum.GetNames<Kind>().Concat(Enum.GetNames<StrayKind>()).Append(nameof(Soldier)).Concat(BodyType.All.Select(b => b.Name)).ToArray();

    public static string NameOf(WeaponType type) => type.ResourcePath.GetFile().GetBaseName();
    /// The folder in Animations/Hero with what was made for it.
    public static string SetOf(WeaponType type) => type == WeaponType.All[0] ? "Sword" : NameOf(type);

    static Dictionary<string, Tag> all;
    static bool foes;

    /// By their clips. In the editor new ones come and go, see Forget.
    static Dictionary<string, Tag> All
    {
        get
        {
            if (all != null) return all;
            all = new Dictionary<string, Tag>();
            foreach (string clip in Files())
                if (Read(clip) is { } tag) all[clip] = tag;
                else GD.PushWarning($"{clip}: this is for nobody. See Own.cs for how such a movement is named");
            foes = all.Values.Any(t => t.Foe != "");
            return all;
        }
    }
    public static IEnumerable<string> Clips => All.Keys;
    public static void Forget() { all = null; moves.Clear(); }

    /// Every file there is, whatever its name.
    public static IEnumerable<string> Files() => !DirAccess.DirExistsAbsolute(Folder) ? Array.Empty<string>()
        : DirAccess.GetFilesAt(Folder).Select(f => f.TrimSuffix(".remap")).Where(f => f.EndsWith(".tres")).Order().Select(f => $"{Set}/{f.GetBaseName()}");

    /// Null: the name says nothing that is known.
    public static Tag? Read(string clip)
    {
        string[] halves = clip.GetFile().Split('@');
        if (halves.Length != 2 || halves[0] == "") return null;
        string[] parts = halves[1].Split('+'), kinds = { "", "", "" };
        int next = 0;
        foreach (string part in parts)
        {
            int kind = Classes.Contains(part) ? 0 : Weapons.Contains(part) ? 1 : Foes.Contains(part) ? 2 : -1;
            if (kind < next) return null;
            kinds[kind] = part;
            next = kind + 1;
        }
        return new Tag(halves[0], kinds[0], kinds[1], kinds[2]);
    }

    /// Club/Idle and Bow/Idle are the same movement, Climb/Up is Climb_Up.
    public static string Movement(string clip)
    {
        int at = clip.IndexOf('/');
        if (at < 0) return clip;
        return WeaponType.All.Any(w => SetOf(w) == clip[..at]) ? clip[(at + 1)..] : clip.Replace('/', '_');
    }

    /// The clip that is most exactly for them. Null: there is none but the usual one. "" is somebody who has none of his own.
    public static string Find(string movement, string kind, string weapon, string foe)
    {
        if (All.Count == 0) return null;
        foreach ((bool c, bool w, bool f) in order)
        {
            if (c && kind == "" || w && weapon == "" || f && foe == "") continue;
            string clip = new Tag(movement, c ? kind : "", w ? weapon : "", f ? foe : "").Clip;
            if (All.ContainsKey(clip)) return clip;
        }
        return null;
    }
    static readonly (bool, bool, bool)[] order =
    {
        (true, true, true), (true, false, true), (false, true, true), (false, false, true), (true, true, false), (true, false, false), (false, true, false)
    };

    static readonly Dictionary<(WeaponMove, string), WeaponMove> moves = new();

    /// The same move, shown by that clip and timed by its markers.
    public static WeaponMove Shown(WeaponMove move, string clip)
    {
        if (moves.TryGetValue((move, clip), out WeaponMove known)) return known;
        var made = (WeaponMove)move.Duplicate();
        (made.Clip, made.Rest) = (clip, "");
        made.From = made.Draw = made.Hit = made.HitEnd = made.To = 0f;
        return moves[(move, clip)] = made;
    }

    /// What it counts as here. "" if nothing is made against anybody, so that nothing changes with whom he looks at.
    public static string Against(Foe foe) => All.Count == 0 || !foes ? "" : foe switch
    {
        Warlord w => w.Genome.Breed.Type?.Name ?? w.Genome.Kind.ToString(),
        Stray s => s.Genome.Kind.ToString(),
        Soldier => nameof(Soldier),
        _ => ""
    };
}
