using Godot;

namespace Unblessed;

/// Colours that belong to nobody in particular.
public static class Palette
{
    public static readonly Color Floor = new(0x6E6973FF), Stone = new(0x4C4A58FF), Iron = new(0x6B6A72FF), Shadow = new(0x17161FFF);
    public static readonly Color Cloth = new(0x8FA3B8FF), Bone = new(0xE6DCC3FF), Ember = new(0xFF7A2EFF), Ban = new(0x8E7CFFFF);
    /// Of a bell on the maps.
    public static Color Of(Watch bell) => bell switch { Watch.Guarded => Ban, Watch.Freed => Ember, _ => Iron };
    /// Of what lies on the ground.
    public static Color Of(Rarity rarity) => finds[(int)rarity];
    static readonly Color[] finds = { new(0xF2F5FFFF), new(0x1F6BFFFF), new(0x9A2BFFFF), new(0xFFB400FF), new(0xFF1212FF) };
    /// Of the bars.
    public static readonly Color Blood = new(0xA3202AFF), Breath = new(0x6E9B5EFF), Mana = new(0x4A6FA8FF), Daze = new(0xE8C860FF), Lost = new(0xFBEA9CFF); // Lost: what a blow or a move has just taken

    public static readonly Color[] WarPaints = { new(0xC23B2EFF), new(0xE0B040FF), new(0x3E8FB0FF), new(0xD8D2C4FF), new(0x8C4BB0FF) };
}
