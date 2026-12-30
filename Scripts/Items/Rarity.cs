using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// How rare a find is. Saved by name, sent by number: rename nothing.
public enum Rarity : byte { Common, Better, Epic, Legendary, Supreme }

/// What each of them means. Tune it here. Seen only while a piece lies on the ground and in its card, never on whoever wears it.
public static class Rarities
{
    /// Chance: of a hundred finds, together 100. Count, Rank: how many boons it carries, and how strong each of them is.
    static readonly (float Chance, int Count, int Rank)[] all =
    {
        (50f, 1, 1),
        (30f, 2, 1),
        (14f, 2, 2),
        (5f, 3, 2),
        (1f, 4, 3)
    };

    public static int Count(Rarity rarity) => all[(int)rarity].Count;
    public static int Rank(Rarity rarity) => all[(int)rarity].Rank;

    public static Rarity Roll()
    {
        float at = Chance.Value * all.Sum(r => r.Chance);
        for (int i = all.Length - 1; i > 0; i--)
            if ((at -= all[i].Chance) < 0f) return (Rarity)i;
        return Rarity.Common;
    }

    /// Of something found before there were any: by how much it did then. The highest is only for new finds.
    public static Rarity Guess(IEnumerable<Boon> boons) => boons.Sum(b => b.Weight) switch { <= 1 => Rarity.Common, <= 3 => Rarity.Better, <= 5 => Rarity.Epic, _ => Rarity.Legendary };
}
