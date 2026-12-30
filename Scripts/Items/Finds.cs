using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// What the fallen leave behind: a part and its boons, all by chance.
public static class Finds
{
    const float NewPart = 0.6f; // how often it is a part he does not have yet, while there are any
    const float RareShare = 3f; // how likely a rare part is, times any other in the same place; only epic finds and better can be one
    const float TogetherAlone = 0.15f; // how likely boons for allies are for somebody who hunts alone, times the others

    /// together: there are others in the hunt.
    public static Item Roll(IReadOnlyList<Wardrobe.Part> parts, IReadOnlyList<Item> owned, bool together)
    {
        Rarity rarity = Rarities.Roll();
        parts = parts.Where(p => !p.Rare || rarity >= Rarity.Epic).ToList();
        List<Wardrobe.Part> unknown = parts.Where(p => p.Earned && !owned.Any(i => i.Slot == p.Slot && i.Title == p.Title)).ToList();
        IReadOnlyList<Wardrobe.Part> from = unknown.Count > 0 && Chance.Value < NewPart ? unknown : parts;
        if (from.Count == 0) return null;
        Item found = null;
        for (int i = 0; i < 12; i++)
        {
            // First where he wears it: a place with many parts must not drown the others.
            Slot[] slots = from.Select(p => p.Slot).Distinct().ToArray();
            Slot slot = slots[Chance.Range(0, slots.Length)];
            List<Wardrobe.Part> there = from.Where(p => p.Slot == slot).ToList();
            float Weight(Wardrobe.Part p) => p.Rare ? RareShare : 1f;
            float at = Chance.Value * there.Sum(Weight);
            Wardrobe.Part part = there.Find(p => (at -= Weight(p)) <= 0f) ?? there[^1];
            found = new Item(part.Slot, part.Title, RollBoons(part.Slot, together, Rarities.Count(rarity), Rarities.Rank(rarity))) { Rarity = rarity };
            if (!owned.Any(o => Same(o, found))) break;
        }
        return found;
    }

    static bool Same(Item a, Item b) => a.Slot == b.Slot && a.Title == b.Title && a.Lines.SequenceEqual(b.Lines);

    /// rank: of each of them, unless it cannot get that strong.
    public static List<Boon> RollBoons(Slot slot, bool together, int count, int rank)
    {
        List<Boons.Def> open = Fitting(slot).ToList();
        var boons = new List<Boon>();
        while (boons.Count < count && open.Count > 0)
        {
            float Weight(Boons.Def def) => def.Together && !together ? TogetherAlone : 1f;
            float at = Chance.Value * open.Sum(Weight);
            Boons.Def drawn = open.Find(def => (at -= Weight(def)) <= 0f) ?? open[^1];
            open.Remove(drawn);
            boons.Add(new Boon(drawn.Kind, Mathf.Min(drawn.Most, rank)));
        }
        return boons;
    }

    /// The boons that belong to such a piece. A place nobody has thought of yet takes all of them.
    public static IReadOnlyList<Boons.Def> Fitting(Slot slot)
    {
        List<Boons.Def> fitting = Boons.Rolled.Where(d => d.On.Length == 0 || d.On.Contains(slot)).ToList();
        return fitting.Count > 0 ? fitting : Boons.Rolled.ToList();
    }
}
