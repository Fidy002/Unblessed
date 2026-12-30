using Godot;
namespace Unblessed;

/// What a god made of a man, or of a beast. Each has a folder of the same name in Art, and a breed: see Breed.
public enum Kind : byte { Bell, Saint, Root, Wax, Veil, Koloss, Lamb }
/// What a Koloss wears in place of a face.
public enum Mask : byte { Bell, Furnace, Sun, Skull, Diver, Comb }
public enum Weapon : byte { Cleaver, Maul, Spear, TwinBlades }

/// Strengths double as loot: whoever fells the warlord takes the power.
public enum Strength : byte { Ironhide, Frenzied, Bloodthirsty, Thunderous, Relentless, Unshakable }
public enum Weakness : byte { SoftBack, GlassJaw, ShortWinded, HalfBlind, Craven }

public static class TraitText
{
    public const int StrengthCount = 6;
    public const int WeaknessCount = 5;
}
