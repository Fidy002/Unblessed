using System;
using System.Collections.Generic;
using System.Linq;

namespace Unblessed;

/// Places on the hero that something can be worn or held at. Figure: another body in place of his own, only in admin mode. The number is what travels over the network: only add at the end, 24 at most.
public enum Slot : byte { Head, Hood, Neck, Chest, Shoulders, Arms, Hips, Legs, Weapon, Shield, Cape, Figure }

/// One thing to wear: a part of the hero, with boons of its own. The same part can be found many times.
/// Kept by names, so nothing is lost when parts or boons are added.
public sealed class Item
{
    public readonly string Id, Place;
    public Slot Slot => Enum.TryParse(Place, out Slot which) ? which : (Slot)byte.MaxValue;
    /// The part, see Wardrobe.
    public readonly string Title;
    /// He has not had a look at it yet.
    public bool New { get; internal set; }
    /// What he has from the beginning. Never saved, and does nothing.
    public bool IsBasic { get; private init; }
    public Rarity Rarity { get; init; }
    public readonly IReadOnlyList<Boon> Boons;
    /// What it does, one short line for each kind of boon.
    public IReadOnlyList<string> Lines
    {
        get
        {
            var all = new BoonSet();
            foreach (Boon boon in Boons) all.Add(boon);
            return all.Lines;
        }
    }

    public Item(Slot slot, string title, IEnumerable<Boon> boons, string id = null) : this(slot.ToString(), title, boons, id) { }

    /// place: the name of a slot, perhaps of one that only a newer version of the game knows.
    public Item(string place, string title, IEnumerable<Boon> boons, string id)
    {
        Id = id ?? Guid.NewGuid().ToString("N");
        Place = place;
        Title = title;
        Boons = boons.ToArray();
    }

    /// For the way over the network. Whoever gets it has a piece of his own, with its own Id.
    public Godot.Collections.Array Told
    {
        get
        {
            var told = new Godot.Collections.Array { Place, Title, (int)Rarity };
            foreach (Boon boon in Boons) { told.Add(boon.Kind); told.Add(boon.Rank); }
            return told;
        }
    }

    public static Item From(Godot.Collections.Array told)
    {
        var boons = new List<Boon>();
        for (int i = 3; i + 1 < told.Count; i += 2) boons.Add(new Boon(told[i].AsString(), told[i + 1].AsInt32()));
        return new Item(told[0].AsString(), told[1].AsString(), boons, null) { Rarity = (Rarity)told[2].AsInt32() };
    }

    public static Item Basic(Slot slot, string title) => new(slot, title, Array.Empty<Boon>(), "basic:" + slot) { IsBasic = true };
}
