using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;

namespace Unblessed;

/// Everything the player on this machine has found over all hunts, and what he wears of it. Every change is saved at once.
public sealed class Stash
{
    sealed class Place { public string Slot, Id; }
    sealed class Kept
    {
        public readonly List<Item> Items = new();
        public readonly List<Place> Worn = new();
    }

    const string Bare = "none";

    static Stash mine;
    public static Stash Mine => mine ??= new Stash();

    static string Folder => ProjectSettings.GlobalizePath("user://");
    static string Home => Path.Combine(Folder, "items.json");
    static string Before => Home + ".bak";
    static string AdminMark => Path.Combine(Folder, "admin");
    /// Where the game kept them before it moved to this engine. Only read, and only as long as there is nothing here.
    static string OldHome => Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile), "AppData", "LocalLow", "DefaultCompany", "The Unblessed", "items.json");

    readonly Kept kept;
    readonly Dictionary<Slot, List<Item>> offered = new();
    static IReadOnlyList<Wardrobe.Part> parts => Wardrobe.Parts;

    Stash()
    {
        kept = Read(Home) ?? Read(Before) ?? Read(OldHome, false) ?? new Kept();
        Admin = File.Exists(AdminMark);
    }

    // ---------- what he has ----------

    /// Everything he may wear there, what he has from the beginning first. In admin mode every look there is, once, and without boons.
    public IReadOnlyList<Item> Of(Slot slot)
    {
        if (offered.TryGetValue(slot, out List<Item> known)) return known;
        var items = new List<Item>();
        List<Wardrobe.Part> here = parts.Where(p => p.Slot == slot).ToList();
        if (here.Find(p => !p.Earned) is { } basic) items.Add(Item.Basic(slot, basic.Title));
        if (Admin) items.AddRange(here.Where(p => !items.Exists(i => i.Title == p.Title)).Select(p => new Item(slot, p.Title, Array.Empty<Boon>(), $"admin:{slot}:{p.Title}")));
        else foreach (Wardrobe.Part part in here) items.AddRange(kept.Items.Where(i => i.Slot == slot && i.Title == part.Title));
        return offered[slot] = items;
    }

    public bool AnyNew => kept.Items.Exists(i => i.New);

    /// He has looked at it.
    public void See(Item item)
    {
        if (item == null || !item.New) return;
        item.New = false;
        Save();
    }

    /// What a slain warlord could leave for him. lies: what already lies there for him. Null only if there is nothing to find at all.
    public Item Roll(bool together, IEnumerable<Item> lies) => Finds.Roll(parts.Where(p => !p.Secret).ToList(), kept.Items.Concat(lies).ToList(), together);

    /// He has picked it up, it is his for good.
    public void Keep(Item found)
    {
        if (kept.Items.Contains(found)) return;
        found.New = true;
        kept.Items.Add(found);
        offered.Remove(found.Slot);
        Save();
    }

    // ---------- what he wears ----------

    /// Null: nothing there.
    public Item Worn(Slot slot)
    {
        IReadOnlyList<Item> items = Of(slot);
        string id = kept.Worn.Find(p => p.Slot == slot.ToString())?.Id;
        if (id == Bare && Wardrobe.MayBeBare(slot)) return null;
        foreach (Item item in items) if (item.Id == id) return item;
        // Admin mode does not list what he has found, but it does not take it off him either.
        if (Admin && kept.Items.Find(i => i.Id == id && i.Slot == slot) is { } own && parts.Any(p => p.Slot == slot && p.Title == own.Title)) return own;
        return items.Count > 0 && items[0].IsBasic ? items[0] : null;
    }

    /// What gives him its boons.
    public IEnumerable<Item> AllWorn => Enum.GetValues<Slot>().Select(Worn).Where(i => i != null);

    public void Wear(Item item) { if (item != null) Put(item.Slot, item.Id); }
    public void TakeOff(Slot slot) { if (Wardrobe.MayBeBare(slot)) Put(slot, Bare); }

    void Put(Slot slot, string id)
    {
        Place place = kept.Worn.Find(p => p.Slot == slot.ToString());
        if (place == null) kept.Worn.Add(place = new Place { Slot = slot.ToString() });
        if (place.Id == id) return;
        place.Id = id;
        Save();
    }

    public BoonSet Gained
    {
        get
        {
            var set = new BoonSet();
            foreach (Item item in AllWorn) foreach (Boon boon in item.Boons) set.Add(boon);
            return set;
        }
    }

    // ---------- admin mode ----------

    /// Everything may be worn, found or not. What he has found is untouched by it.
    public bool Admin { get; private set; }

    public void SetAdmin(bool on)
    {
        Admin = on;
        try { if (on) File.WriteAllText(AdminMark, ""); else File.Delete(AdminMark); }
        catch (Exception e) { GD.PushWarning(e.Message); }
        offered.Clear();
    }

    // ---------- keeping it ----------

    /// rescue: keep a copy of what cannot be read, perhaps something can still be saved from it.
    static Kept Read(string path, bool rescue = true)
    {
        if (!File.Exists(path)) return null;
        try
        {
            if (Json.ParseString(File.ReadAllText(path)).Obj is Godot.Collections.Dictionary all && all.ContainsKey("items") && all.ContainsKey("worn"))
            {
                var read = new Kept();
                foreach (Godot.Collections.Dictionary it in all["items"].AsGodotArray<Godot.Collections.Dictionary>())
                {
                    var boons = new List<Boon>();
                    foreach (Godot.Collections.Dictionary boon in it["boons"].AsGodotArray<Godot.Collections.Dictionary>()) boons.Add(new Boon(boon["kind"].AsString(), boon["rank"].AsInt32()));
                    read.Items.Add(new Item(it["slot"].AsString(), it["title"].AsString(), boons, it["id"].AsString()) 
                    {
                        New = it["fresh"].AsBool(),
                        Rarity = it.TryGetValue("rarity", out Variant told) && Enum.TryParse(told.AsString(), out Rarity rarity) && Enum.IsDefined(rarity) ? rarity : Rarities.Guess(boons)
                    });
                }
                foreach (Godot.Collections.Dictionary at in all["worn"].AsGodotArray<Godot.Collections.Dictionary>()) read.Worn.Add(new Place { Slot = at["slot"].AsString(), Id = at["id"].AsString() });
                return read;
            }
        }
        catch (Exception e) { GD.PushWarning($"{path}: {e.Message}"); }
        if (rescue) try { File.Copy(path, path + ".broken", true); } catch (Exception e) { GD.PushWarning(e.Message); }
        return null;
    }

    static string Written(Kept kept)
    {
        var items = new Godot.Collections.Array();
        foreach (Item item in kept.Items)
        {
            var boons = new Godot.Collections.Array();
            foreach (Boon boon in item.Boons) boons.Add(new Godot.Collections.Dictionary { ["kind"] = boon.Kind, ["rank"] = boon.Rank });
            items.Add(new Godot.Collections.Dictionary { ["id"] = item.Id, ["slot"] = item.Place, ["title"] = item.Title, ["fresh"] = item.New, ["rarity"] = item.Rarity.ToString(), ["boons"] = boons });
        }
        var worn = new Godot.Collections.Array();
        foreach (Place place in kept.Worn) worn.Add(new Godot.Collections.Dictionary { ["slot"] = place.Slot, ["id"] = place.Id });
        return Json.Stringify(new Godot.Collections.Dictionary { ["version"] = 1, ["items"] = items, ["worn"] = worn }, "    ", false);
    }

    void Save()
    {
        // Another game on this machine may have found something meanwhile.
        if (Read(Home) is { } there)
            foreach (Item item in there.Items)
                if (!kept.Items.Exists(i => i.Id == item.Id)) { kept.Items.Add(item); offered.Remove(item.Slot); }
        try
        {
            string fresh = Home + ".new";
            File.WriteAllText(fresh, Written(kept));
            if (File.Exists(Home)) File.Replace(fresh, Home, Before); else File.Move(fresh, Home);
        }
        catch (Exception e) { GD.PushError("The finds could not be saved: " + e.Message); }
    }
}
