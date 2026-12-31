using Godot;

namespace Unblessed;

/// Everything that makes one class that class. A new one is a new file in Data/Classes, and nothing else.
[Tool, GlobalClass]
public sealed partial class PlayerClass : Resource
{
    [Export] public string Title = "";

    [ExportGroup("Body")]
    [Export] public float Health = 100f, Breath = 100f, Mana = 100f;
    /// Times the damage of his weapon.
    [Export] public float Strength = 1f;
    /// How many blows he takes before they send him to his knees.
    [Export] public float Poise = 100f;

    [ExportGroup("Pace, metres per second")]
    [Export] public float Walk = 1.6f, Run = 5f, Sprint = 9f, Guard = 2.2f, Roll = 9.5f;
    /// Breath that bursting into a sprint takes at once, running on is free; and what a roll and a jump take. 0: it is free.
    [Export] public float BurstBreath = 15f, RollBreath = 8f, JumpBreath = 0f;

    [ExportGroup("Equipment")]
    [Export] public WeaponType Weapon;
    [Export] public int Flasks = 3;
    [Export] public float FlaskHeals = 45f;

    [Export] public int ManaFlasks = 2;
    [Export] public float ManaFlaskGives = 60f, ManaBack = 1f; // back: per second

    /// On the skill button; on the skill button with the event button held; on the strong button with it held.
    [ExportGroup("Abilities")]
    [Export] public Ability Skill, Defiance, Ultimate;
    /// Damage he has to deal until his ultimate is ready.
    [Export] public float UltimateAfter = 420f;

    public Ability Of(PlayerAction a) => a switch
    {
        PlayerAction.Skill => Skill,
        PlayerAction.Defiance => Defiance,
        PlayerAction.Ultimate => Ultimate,
        _ => null
    };
}
