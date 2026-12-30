using Godot;

namespace Unblessed;

/// One move: its timeline and force, the part of a clip that shows it, and what it costs.
[GlobalClass]
public sealed partial class WeaponMove : Resource
{
    /// The same move carries this name with every weapon.
    [Export] public PlayerAction Action;
    [Export] public Swing Swing;

    [ExportGroup("Seconds")]
    [Export] public float Windup, Active, Recovery;

    [ExportGroup("Blow")]
    [Export] public float Damage;
    /// Metres it carries him.
    [Export] public float Lunge;
    [Export] public bool Heavy;
    /// A light blow does not throw him out of it, until his own has passed.
    [Export] public bool Firm;
    /// Metres its wave runs over the ground. 0: none.
    [Export] public float Shock;
    [Export] public float Breath;

    /// Seconds of the clip: where it begins, where he is drawn back, where the blade begins and ceases to cut, where it ends.
    [ExportGroup("Clip")]
    [Export] public string Clip = "";
    [Export] public float From, Draw, Hit, HitEnd, To;
    /// The clip that goes on where that one ends.
    [Export] public string Rest = "";

    /// How many arrows it looses instead of cutting, 0: none. Fan: degrees from the first to the last.
    [ExportGroup("Volley")]
    [Export] public int Arrows;
    [Export] public float Fan;
    /// Takes none out of the quiver; goes through everybody.
    [Export] public bool Costless, Pierces;

    public AttackDef Blow => new(Swing, Windup, Active, Recovery, Damage, Lunge, Heavy, Shock);
    public Strike Show => new(Clip, From, Draw, Hit, HitEnd, To, Rest == "" ? null : Rest);
}
