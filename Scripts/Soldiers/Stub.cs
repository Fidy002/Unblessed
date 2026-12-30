// Nobody yet: they wait for the weapons and the armour of the branches beside this one.
using Godot;
namespace Unblessed;
public enum WeaponKind : byte { SwordAndShield }
public static class Patrol { public static WeaponKind[] At(int a, int b) => null; }
public sealed partial class Soldier : Node3D { public void Prepare(int a, int b, int c, int d, int e, WeaponKind w, Vector3 at, float yaw) { } }
