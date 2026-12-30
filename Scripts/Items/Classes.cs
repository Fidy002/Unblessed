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

    const string Doll = "Mannequin ", Kept = "user://class.cfg", Part = "chosen";

    static bool read;
    static string body = "", weapon = ""; // titles of parts, see Wardrobe. Empty: as in the Stash

    /// The name of the class, as in Data/Statures. Empty: he has not chosen yet and looks as before.
    public static string Chosen { get { Read(); return body.StartsWith(Doll) ? body[Doll.Length..] : body; } }

    /// finished: in its own body, not as the doll.
    public static void Choose(string name, bool finished)
    {
        Read();
        body = finished && Wardrobe.Parts.Any(p => p.Whole && p.Title == name) ? name : Doll + name;
        Save();
    }

    /// Only weapons one can fight with: every one in Data/Weapons has its blows.
    static List<Wardrobe.Part> Weapons => Wardrobe.Parts.Where(p => p.Slot == Slot.Weapon).ToList();
    public static WeaponType Weapon => Wardrobe.WeaponOf(Look());

    /// The next one, or the one before.
    public static void Change(int by)
    {
        List<Wardrobe.Part> all = Weapons;
        weapon = all[(all.FindIndex(p => p.Weapon == Weapon) + by + all.Count) % all.Count].Title;
        Save();
    }

    /// He has put on something he has just found. If it is a weapon, he fights with that one.
    public static void Found(Item item)
    {
        Read();
        if (item.Slot != Slot.Weapon || weapon == "") return;
        weapon = "";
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
        Put(Slot.Figure, body);
        Put(Slot.Weapon, weapon);
        return Wardrobe.Dress(on);
    }

    static void Read()
    {
        if (read) return;
        read = true;
        var file = new ConfigFile();
        if (file.Load(Kept) != Error.Ok) return;
        body = file.GetValue(Part, "body", "").AsString();
        weapon = file.GetValue(Part, "weapon", "").AsString();
    }

    static void Save()
    {
        var file = new ConfigFile();
        file.SetValue(Part, "body", body);
        file.SetValue(Part, "weapon", weapon);
        if (file.Save(Kept) is not Error.Ok and var why) GD.PushWarning($"The chosen class could not be saved: {why}");
    }
}
