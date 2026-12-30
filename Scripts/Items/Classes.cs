using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// Whom the player on this machine plays, and with which weapon. For now that is chosen in the class choice, see ClassPage, and not put together
/// piece by piece under Appearance. What he has found stays in the Stash, untouched, and whatever he wears of it still gives him its boons.
public static class Classes
{
    /// The one switch. False: Appearance is back in both menus, and he looks as he has dressed himself there.
    public static readonly bool On = true;

    const string Doll = "Mannequin ", Kept = "user://class.cfg", Part = "chosen", Weapons = "weapons";

    static bool read;
    static string name = "";
    static readonly Dictionary<string, string> given = new(); // the titles of the weapons he has chosen, by class

    /// The name of the class, as in Data/Statures. Empty: he has not chosen yet.
    public static string Chosen { get { Read(); return name; } }

    public static void Choose(string one)
    {
        Read();
        name = one;
        Save();
    }

    /// The white dolls and the white things they hold are for the admin mode. Otherwise every class wears the hero, as he is dressed.
    public static bool Dolls => Stash.Mine.Admin;

    /// What each class has in its hands until he gives it something else, by the title of the weapon in Data/Weapons. As in Fidy's picture where the
    /// game has that weapon, otherwise the nearest there is: Wrath waits for a hammer, Pride for magic, Lust for daggers and Sloth for katanas.
    static readonly Dictionary<string, string> Usual = new()
    {
        ["Greed"] = "Sword and shield", ["Wrath"] = "Club", ["Envy"] = "Bow", ["Pride"] = "Crossbow", ["Gluttony"] = "Morning star", ["Lust"] = "Sword and shield", ["Sloth"] = "Sword and shield"
    };

    /// The weapon of this class.
    public static WeaponType WeaponOf(string one)
    {
        Read();
        return WeaponType.Called(given.GetValueOrDefault(one, "")) ?? WeaponType.Called(Usual.GetValueOrDefault(one, "")) ?? WeaponType.All[0];
    }

    /// The next one for this class, or the one before. If he plays it, that counts at once.
    public static void Change(string one, int by)
    {
        IReadOnlyList<WeaponType> all = WeaponType.All; // every one there is has its blows
        given[one] = all[(WeaponOf(one).Number + by + all.Count) % all.Count].Title;
        Save();
    }

    /// He has put on something he has just found. If it is a weapon, his class fights with that one from now on.
    public static void Found(Item item)
    {
        Read();
        if (item.Slot != Slot.Weapon || name == "") return;
        given[name] = item.Title;
        Save();
    }

    /// What he looks like in the game.
    public static Look Look()
    {
        IEnumerable<Item> on = Stash.Mine.AllWorn;
        if (!On) return Wardrobe.Dress(on);
        Read();
        void Put(Slot slot, string title)
        {
            if (Wardrobe.Parts.Any(p => p.Slot == slot && p.Title == title)) on = on.Where(i => i.Slot != slot).Append(new Item(slot, title, Array.Empty<Boon>())).ToList();
        }
        on = on.Where(i => i.Slot != Slot.Figure).ToList();
        if (Dolls && name != "") Put(Slot.Figure, Doll + name);
        if (name != "") Put(Slot.Weapon, WeaponOf(name).Title);
        return Wardrobe.Dress(on);
    }

    static void Read()
    {
        if (read) return;
        read = true;
        var file = new ConfigFile();
        if (file.Load(Kept) != Error.Ok) return;
        name = file.GetValue(Part, "body", "").AsString().TrimPrefix(Doll); // once it was the title of the doll
        if (file.HasSection(Weapons)) foreach (string one in file.GetSectionKeys(Weapons)) given[one] = file.GetValue(Weapons, one, "").AsString();
    }

    static void Save()
    {
        var file = new ConfigFile();
        file.SetValue(Part, "body", name);
        foreach ((string one, string title) in given) file.SetValue(Weapons, one, title);
        if (file.Save(Kept) is not Error.Ok and var why) GD.PushWarning($"The chosen class could not be saved: {why}");
    }
}
