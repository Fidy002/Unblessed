using Godot;

namespace Unblessed;

/// Something only some can do: an art of the body or a spell.
[Tool, GlobalClass]
public sealed partial class Ability : Resource
{
    [Export] public string Title = "";
    [Export] public WeaponMove Move;
    [Export] public float Mana;
    /// Seconds until he can do it again.
    [Export] public float Cooldown;
}
