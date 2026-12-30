using System;
using System.Collections.Generic;
using System.Linq;

namespace Unblessed;

/// Places on the hero that something can be worn or held at. The number is what travels over the network: only add at the end, 24 at most.
public enum Slot : byte { Head, Hood, Neck, Chest, Shoulders, Arms, Hips, Legs, Weapon, Shield, Cape }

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
    public readonly IReadOnlyList<Boon> Boons;
    /// What it does, one short line for each boon.
    public IReadOnlyList<string> Lines
    {
        get
        {
            var lines = new List<string>();
            foreach (Boon boon in Boons) if (boon.Known(out BoonKind kind)) lines.Add(Unblessed.Boons.Text(kind, boon.Rank));
            return lines;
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

    public static Item Basic(Slot slot, string title) => new(slot, title, Array.Empty<Boon>(), "basic:" + slot) { IsBasic = true };
}
