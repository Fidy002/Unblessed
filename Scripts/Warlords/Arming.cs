using Godot;

namespace Unblessed;

/// What there is to know about the weapons everybody can fight with, whoever holds them, and with whatever.
public static class Arming
{
    /// How many of them are nothing but steel: the first ones. The others are those of the players, see WeaponType and Wielded.
    public const int Swung = 4;
    public static bool Moves(Weapon weapon) => (int)weapon >= Swung;
    public static bool Shoots(Weapon weapon) => weapon is Weapon.Bow or Weapon.Crossbow;
    /// This blow sends out an arrow.
    public static bool Shoots(Weapon weapon, Art art) => Shoots(weapon) && art is Art.Javelin or Art.Fan or Art.Hail;

    /// Metres of the model from the fist to where it begins to hurt, and how thick it is there.
    public static (float heel, float thick) Steel(Weapon weapon) => weapon switch
    {
        Weapon.Cleaver => (0.15f, 0.1f),
        Weapon.Maul => (0.25f, 0.17f),
        Weapon.Spear => (0.2f, 0.07f),
        _ => (0.12f, 0.07f)
    };

    /// It tears open rather than crushes.
    public static bool Cuts(Weapon weapon) => weapon is not (Weapon.Maul or Weapon.Morningstar or Weapon.Bow or Weapon.Crossbow);

    /// Which weapon is in this grip of somebody who is drawn with that one. Null: the other hand needs this one too.
    public static Weapon? In(BodyGrip grip, Weapon drawn)
    {
        if (grip.Kind == GripKind.Maw) return Shoots(drawn) ? (Weapon)((int)drawn % Swung) : drawn;
        if (!Moves(drawn)) return (Weapon)(((int)drawn + grip.Next) % Swung);
        return grip.Next == 0 ? drawn : grip.Next == 1 && Shoots(drawn) ? null : (Weapon)(grip.Next % Swung);
    }

    /// Between the teeth there are only three ways to use anything.
    public static string Maw(Weapon weapon) => weapon switch { Weapon.Spear => "MawThrust", Weapon.Maul or Weapon.Morningstar => "MawBlow", _ => "MawCut" };
        /// From how a blade lies in a fist, along Up, to how one of the players' weapons does.
    public static Quaternion Seat(Hands hands) => hands switch
    {
        Hands.Bow => Mathx.Look(Vector3.Left, Vector3.Up),
        Hands.Crossbow => Mathx.Look(Vector3.Up, new Vector3(-0.5f, 0f, 0.85f)),
        _ => Mathx.Look(Vector3.Up, Vector3.Forward)
    };

    /// How it lies there, seen from the head: across, out to the right with the edge ahead. A spear points ahead.
    public static Quaternion Bitten(Weapon weapon)
    {
        Vector3 up = (weapon == Weapon.Spear ? new Vector3(-0.22f, -0.08f, 1f) : new Vector3(-1f, -0.05f, 0.35f)).Normalized();
        Vector3 edge = Mathx.OnPlane(weapon == Weapon.Spear ? Vector3.Down : Mathx.Ahead, up).Normalized();
        return new Basis(edge, up, edge.Cross(up)).GetRotationQuaternion().Normalized();
    }
}
