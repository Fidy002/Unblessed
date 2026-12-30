using System;
using Godot;

namespace Unblessed;

/// All there is to know about one type of weapon.
[GlobalClass]
public sealed partial class WeaponType : Resource
{
    [Export] public string Title = "";
    [Export] public PackedScene Model, OffHand;

    [ExportGroup("Steel, in metres")]
    /// From the fist to where it begins to cut, and to its point.
    [Export] public float Heel = 0.12f, Tip = 0.93f;
    [Export] public float Thickness = 0.07f;

    [ExportGroup("Feel")]
    /// Times the breath a blocked blow takes.
    [Export] public float Guard = 1f;
    /// Of its sounds. Below 1: deeper.
    [Export] public float Pitch = 1f;
    /// Metres from the belly of a stunned warlord to where he stands to finish it.
    [Export] public float StandOff = 0.72f;

    /// How he holds back a strong blow.
    [ExportGroup("Charge")]
    [Export] public string ChargeClip = "Sword_Heavy_Combo";
    [Export] public float ChargeFrom = 0.02f, ChargeTo = 0.31f;

    [Export] public WeaponMove[] Moves = Array.Empty<WeaponMove>();

    /// Null: it has no such move.
    public WeaponMove Of(PlayerAction action) => Array.Find(Moves, m => m.Action == action);
}
