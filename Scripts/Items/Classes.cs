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
    static string name = "";
    static string found = ""; // the title of a weapon he has put on in this run

    /// The name of the class, as in Data/Statures. Empty: he has not chosen yet.
    public static string Chosen { get { Read(); return name; } }

    public static void Choose(string one)
    {
        Read();
        name = one;
        found = "";
        Save();
    }

    /// The white dolls and the white things they hold are for the admin mode. Otherwise every class wears the hero, as he is dressed.
    public static bool Dolls => Draft.On;

    /// Weapon: the title of one in Data/Weapons, the only one this class fights with. The stats are only shown so far, they change no blow yet.
    public readonly record struct Kind(string Weapon, int Dex, int Str, int Mag);

    /// This is the one place to change them. What a class lives by is 8, the rest 5, until there are real numbers.
    static readonly Dictionary<string, Kind> kinds = new()
    {
        ["Greed"] = new("Sword and shield", 8, 8, 8),
        ["Wrath"] = new("Club", 5, 8, 5),
        ["Envy"] = new("Bow", 8, 5, 5),
        ["Pride"] = new("Staff", 5, 5, 8),
        ["Gluttony"] = new("Morning star", 5, 8, 8),
        ["Lust"] = new("Two daggers", 8, 5, 8),
        ["Sloth"] = new("Katana", 8, 8, 5)
    };

    public static string[] Names => kinds.Keys.ToArray();
    public static Kind Of(string one) => kinds.GetValueOrDefault(one, kinds["Greed"]);
    public static WeaponType WeaponOf(string one) => WeaponType.Called(Of(one).Weapon) ?? WeaponType.All[0];

    /// He has put on something he has just found. A weapon he fights with until this run is over, then with that of his class again.
    public static void Found(Item item) { if (item.Slot == Slot.Weapon) found = item.Title; }
    public static void NewRun() => found = "";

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
        if (name != "") Put(Slot.Weapon, found != "" ? found : WeaponOf(name).Title);
        return Wardrobe.Dress(on);
    }

    static void Read()
    {
        if (read) return;
        read = true;
        var file = new ConfigFile();
        if (file.Load(Kept) != Error.Ok) return;
        name = file.GetValue(Part, "body", "").AsString().TrimPrefix(Doll); // once it was the title of the doll
    }

    static void Save()
    {
        var file = new ConfigFile();
        file.SetValue(Part, "body", name);
        if (file.Save(Kept) is not Error.Ok and var why) GD.PushWarning($"The chosen class could not be saved: {why}");
    }
}
