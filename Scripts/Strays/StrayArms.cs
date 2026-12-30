using System.Linq;
using Godot;

namespace Unblessed;

/// The weapon a stray has picked up: in its hand if it walks upright, else between its teeth.
public sealed partial class StrayRig
{
    const float InHand = 0.85f, InTeeth = 0.65f; // of the size it has for a man

    Wielded tool; // null: it has nothing
    Joint wrist, other; // the bone that holds it, and the other hand, as they are in the world
    Bone holds;
    readonly BladeTrace steel = new();

    /// Where its arrows leave from.
    public Vector3 ArrowFrom => tool.Held.Grip.Position;

    /// How a blade lies between its teeth.
    internal static Joint Teeth(Figure body, StrayStance stance, Weapon weapon) => new("weapon", body.Find("head"))
    {
        LocalPosition = ((stance.biteLine.a + stance.biteLine.b) * 0.5f) * new Vector3(1f, 1f, 0.85f), LocalRotation = Arming.Bitten(weapon), LocalScale = Vector3.One * InTeeth
    };

    void Hold()
    {
        if (g.Weapon is not Weapon weapon) return;
        WeaponType type = Arming.Moves(weapon) ? WeaponType.Called(weapon.ToString()) : WeaponType.OfFoes(weapon.ToString());
        string hand = weapon == Weapon.Bow ? "armL_end" : "armR_end";
        Joint fist = g.Bites ? Teeth(moves.Body, stance, weapon) : Shares.Grip(moves.Body, hand), on = fist.Parent;
        holds = bones[g.Bites ? "head" : hand];
        (wrist, other) = (new Joint("", null), new Joint("", null));
        tool = new Wielded(new HeldWeapon(type, moves.Body, this, new Joint("weapon", wrist) { LocalPosition = fist.LocalPosition, LocalRotation = fist.LocalRotation, LocalScale = Vector3.One * (g.Bites ? InTeeth : InHand) }), other);

        moves.Learn(g.Kind, g.Learnt.Select(l => l.Stroke.Way.Clip));
        foreach (StrayBlow blow in g.Learnt)
        {
            if (blow.Shoots) continue;
            float far = moves.Meets(blow.Stroke, () =>
            {
                (wrist.LocalPosition, wrist.LocalRotation) = (on.Position, on.Rotation);
                return tool.Stick();
            });
            blow.Most = (far > 0f ? far * size : 1.6f * size) + 0.2f + 0.8f * blow.Def.Lunge;
        }
    }

    /// Whatever its bones do, also when they only fall.
    void Bear()
    {
        if (tool == null) return;
        (wrist.LocalPosition, wrist.LocalRotation, wrist.LocalScale) = (World(holds.At), facing * holds.Turn, Vector3.One * size);
        Bone right = limbs[0].end ?? limbs[0].lower;
        (other.LocalPosition, other.LocalRotation, other.LocalScale) = (World(right.At), facing * right.Turn, Vector3.One * size);
        tool.Step(Clock.Delta, attacking && !dead ? time : -1f, attack, g.Of(act)?.Shoots == true, here, facing);
    }

    /// It is the weapon that hurts, and not its face or its hands.
    bool Strike(float dt)
    {
        if (tool == null) return false;
        steel.Push(tool.Now(), dt);
        if (g.Of(act) is not StrayBlow learnt) return false;
        bool live = attacking && !learnt.Shoots && time >= attack.Windup && time < attack.Windup + attack.Active;
        trail.Add(steel, live && steel.Cuts ? 0.8f : 0f, dt);
        if (!live) return true;
        Swept?.Invoke(steel, tool.Thick * size);
        Snow.Cut(steel, tool.Thick * size);
        return true;
    }
}
