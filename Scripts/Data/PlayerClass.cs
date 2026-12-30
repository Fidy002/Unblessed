using System;
using Godot;

namespace Unblessed;

/// Everything that makes one class that class. A new one is a new file in Data/Classes, and nothing else.
[GlobalClass]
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
    [Export] public float Run = 5f, Sprint = 9f, Guard = 2.2f, Roll = 9.5f;
    /// Breath a second of sprinting takes, and what a roll and a jump take.
    [Export] public float SprintBreath = 18f, RollBreath = 20f, JumpBreath = 10f;

    [ExportGroup("Equipment")]
    [Export] public WeaponType Weapon;
    [Export] public int Flasks = 3;
    [Export] public float FlaskHeals = 45f;

    [ExportGroup("Abilities")]
    /// The first one lies on the skill button. Others wait for a place of their own.
    [Export] public Ability[] Abilities = Array.Empty<Ability>();

    public Ability Skill => Abilities.Length > 0 ? Abilities[0] : null;
}
