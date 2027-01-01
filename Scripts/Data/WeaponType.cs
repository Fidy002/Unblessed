using System;
using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// Either: a shield in the other hand, or both on the grip. One: nothing in the other. Both: too heavy for one.
/// Bow: held in the left, drawn with the right. Crossbow: held in the right, on the left. Pair: OffHand is a second blade.
public enum Hands : byte { Either, One, Both, Bow, Crossbow, Pair }

/// All there is to know about one type of weapon. A new one is a new file in Data/Weapons, and nothing else.
/// Whatever move it does not have is that of his class, or the sword's.
[Tool, GlobalClass]
public sealed partial class WeaponType : Resource
{
    const string Folder = "res://Data/Weapons/";

    [Export] public string Title = "";
    [Export] public PackedScene Model, OffHand;
    [Export] public Hands Hands;
    /// Belongs to a class, see Classes. Nobody finds it.
    [Export] public bool Bound;

    /// Degrees. The grip lies across the palm, so that the weapon leans this far from the line of the knuckles towards the fingers. With 0 the
    /// wrist has to bend by 55 degrees to point straight ahead with the arm, with 25 only by 30. Whoever changes it turns the weapon in every movement.
    [Export(PropertyHint.Range, "0,45,1")] public float Lean;

    [ExportGroup("Steel, in metres")]
    /// From the fist to where it begins to cut, and to its point.
    [Export] public float Heel = 0.12f, Tip = 0.93f;
    [Export] public float Thickness = 0.07f;
    /// What hurts in the hands of a player is thicker than the steel, and goes on beyond its point: metres around it, and metres further. See HitShape.
    [Export] public float HitThick = 0.25f, HitOver = 0.05f;

    [ExportGroup("Feel")]
    /// Times the breath a blocked blow takes: with a shield, and with both hands on the weapon.
    [Export] public float Guard = 1f, GuardBoth = 1.4f;
    /// Of its sounds. Below 1: deeper.
    [Export] public float Pitch = 1f;
    /// Metres from the belly of a stunned warlord to where he stands to finish it.
    [Export] public float StandOff = 0.72f;
    /// How he stands with it when nothing is going on: a clip that goes round. None: as always.
    [Export] public string Ease = "";
    /// How he stands with it otherwise, and how he holds it before him, both for as long as he likes. None: as with a sword.
    [Export] public string Idle = "", GuardClip = "";
    /// How his right arm carries it while he walks, if it takes both hands. None: on his shoulder.
    [Export] public string Carry = "";
    /// See Force.
    [Export] public float Jolt = 1f, Bleed;
    [Export] public bool Blunt;

    /// What a blow with it weighs, each for a light and for a heavy one: seconds for which both stand still when it lands, and how hard it pushes the picture.
    [ExportGroup("Weight")]
    [Export] public float Stop = 0.05f, StopHeavy = 0.09f, Push = 0.15f, PushHeavy = 0.35f;
    /// So many seconds before it cuts the swing is heard. Below 0: as soon as he draws back.
    [Export] public float Heard = -1f;

    /// How he draws back for a strong blow. As long as that takes at most, Player.ChargeFull, and moving until its end: never a statue.
    [ExportGroup("Charge")]
    [Export] public string ChargeClip = "Sword/Charge";

    [Export] public WeaponMove[] Moves = Array.Empty<WeaponMove>();

    /// Null: it does not shoot.
    [ExportGroup("Bows")]
    [Export] public Shot Shot;
    /// Where the string is tied, both the same: there is none. Where it is caught, and where the left hand holds a crossbow.
    [Export] public Vector3 Top, Bottom, Latch, Fore;
    /// By how much of its height it gives when it is drawn, and how thick its string is.
    [Export] public float Gives = 0.09f, String = 0.006f;

    /// Null: nothing hangs on it.
    [ExportGroup("Chains")]
    [Export] public PackedScene Ball;
    [Export] public PackedScene Link;
    /// Where the chain is tied to it.
    [Export] public Vector3 Eye;
    /// Metres from the haft to the ball, from there to its middle, and around that middle with the spikes.
    [Export] public float Chain = 0.4f, Drop = 0.16f, Radius = 0.15f;

    /// Null: it has no such move.
    public WeaponMove Of(PlayerAction action) => Planned(action)?.Made;
    /// As it is written down, also if there is nothing to be seen of it yet. See WeaponMove.Made.
    public WeaponMove Planned(PlayerAction action) => Array.Find(Moves, m => m.Action == action);
    /// The same, or what a sword would do.
    public WeaponMove Show(PlayerAction action) => Of(action) ?? All[0].Of(action);
    /// Shoots with this move, rather than cutting.
    public bool Looses(PlayerAction action) => Shot != null && Of(action) is { Arrows: > 0 };
    public Force ForceOf(PlayerAction action) => action == PlayerAction.Bash ? Force.Bash : Force;
    public Force Force => new(Jolt, Bleed, Blunt);

    static WeaponType[] all;
    /// Every weapon there is, the sword first. The same order on every machine.
    public static IReadOnlyList<WeaponType> All => all ??= Read();

    static WeaponType[] Read()
    {
        var files = new List<string>();
        foreach (string file in DirAccess.GetFilesAt(Folder))
        {
            string name = file.TrimSuffix(".remap");
            if (name.EndsWith(".tres") || name.EndsWith(".res")) files.Add(name);
        }
        files.Sort((a, b) => (b.StartsWith("SwordAndShield") ? 1 : 0) - (a.StartsWith("SwordAndShield") ? 1 : 0) is var first && first != 0 ? first : string.CompareOrdinal(a, b));
        return files.ConvertAll(f => GD.Load<WeaponType>(Folder + f)).ToArray();
    }

    /// name: its title, or that of its file.
    public static WeaponType Called(string name) => Array.Find((WeaponType[])All, w => w.Title.Equals(name, StringComparison.OrdinalIgnoreCase) || w.ResourcePath.GetFile().GetBaseName().Equals(name, StringComparison.OrdinalIgnoreCase));
    /// One no player ever finds, in the folder FoeWeapons.
    public static WeaponType OfFoes(string name) => Kept.File<WeaponType>("res://Data/FoeWeapons/" + name + ".tres");
    public int Number => Mathf.Max(0, Array.IndexOf((WeaponType[])All, this));
}
