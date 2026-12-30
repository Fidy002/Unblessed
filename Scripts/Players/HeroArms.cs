using System;
using Godot;

namespace Unblessed;

/// What he holds, and how: a weapon in one hand or in both, on his shoulder, or drawn and aimed.
public sealed partial class HeroRig
{
    HeldWeapon held;
    WeaponType waits; // until he is on his feet again
    Stance stance; // how he holds what shoots. Null: it does not
    int[] upperBody;
    Vector3 leftFist, palmOut; // of the left hand: the axis of whatever it closes around, and from the wrist to its middle
    bool twoHanded;
    float shouldered, shoulderedPace, helps, helpsPace, bladeBlend, bladePace;

    Joint Sword => held.Grip;
    Joint Shield => held.Guard;
    Vector3 Along => held.Along;
    bool BothHands => twoHanded || Type.Hands is Hands.Both or Hands.One;

    /// The weapon in his hand.
    public WeaponType Type { get; private set; }

    /// Another weapon. He fights with it from now on.
    public void Take(WeaponType type)
    {
        if (corpse is { Lies: true }) { waits = type ?? waits; return; }
        if (type == null || type == Type) return;
        stowed = false;
        held?.Free();
        Type = type;
        held = new HeldWeapon(type, figure, this) { Guards = !twoHanded };
        stance?.Rest();
        stance = Stance.For(type, figure, mixer);
        blood?.Arm(held);
    }

    public void SetTwoHanded(bool value) { twoHanded = value; held.Guards = !value; }

    /// He reaches for an arrow, for so many seconds, and draws it back, for so many more. Then he holds it.
    public void Draw(float nock, float draw)
    {
        Rest();
        cut = 0.25f;
        stance?.Draw(nock, draw);
    }

    public void Loose() => stance?.Loose();

    /// The next bolt, in so many seconds.
    public void Reload(float seconds)
    {
        Rest();
        cut = 0.25f;
        stance?.Reload(seconds);
    }

    /// Whether there is one in already.
    public bool Loaded { set { if (stance != null) stance.Loaded = value; } }
    /// Where he shoots. Null: straight ahead.
    public Vector3? AimWay { get; set; }
    /// Where his arrows leave from.
    public Vector3 ArrowFrom => stance?.From ?? chest.Position;

    /// Still in the bind pose: arms out, palms down.
    void FindLeftHand()
    {
        Vector3 Rest(string name) => figure.Rest[figure.Find(name).Index].Origin;
        Transform3D wrist = figure.Rest[limbs[0].End.Index];
        Quaternion inverse = wrist.Basis.GetRotationQuaternion().Inverse();
        leftFist = inverse * (Rest("index_01_l") - Rest("pinky_01_l"));
        palmOut = inverse * (Rest("middle_01_l") - wrist.Origin).Normalized();
    }

    /// Too heavy to be carried in front of him: it rests on his shoulder until he needs it, and then the left hand helps.
    void Shoulder(float dt)
    {
        bool heavy = Type.Hands == Hands.Both, works = striking || charging || blocking;
        shouldered = Mathx.Damp(shouldered, heavy && actionClip == null && !works && !clinging && kneel.Share < 0.1f ? 1f : 0f, ref shoulderedPace, 0.13f, dt);
        helps = Mathx.Damp(helps, heavy && works ? 1f : 0f, ref helpsPace, works ? 0.08f : 0.14f, dt);
        Vector3 ahead = Mathx.Way(facing), right = Mathx.Yaw(facing) * Mathx.Right, up = Vector3.Up;
        if (shouldered > 0.002f)
        {
            Limb arm = limbs[1];
            Vector3 hand = arm.Upper.Position + (ahead * 0.46f + right * 0.1f - up * 0.34f) * arm.Length;
            TwoBone.Bend(arm.Upper, arm.Lower, arm.End, hand, right * 0.6f - up * 0.9f - ahead * 0.2f, shouldered);
            TwoBone.Aim(arm.End, Along, -ahead * 0.72f + up * 0.6f + right * 0.16f, shouldered);
        }
        if (helps > 0.002f)
        {
            Limb arm = limbs[0];
            Vector3 along = Along, haft = Sword.Position - along * 0.17f;
            // Where it swings out of his reach the left hand lets go, and takes hold again.
            float reaches = helps * Mathx.Smooth(0f, 1f, Mathx.Inverse(1.25f * arm.Length, 0.92f * arm.Length, arm.Upper.Position.DistanceTo(haft)));
            TwoBone.Bend(arm.Upper, arm.Lower, arm.End, haft - arm.End.Rotation * palmOut * 0.07f, -right * 0.7f - up * 0.7f, reaches);
            TwoBone.Aim(arm.End, arm.End.Rotation * leftFist, along, reaches);
        }
    }

    /// How hard he swings what hangs on a chain: a little while he draws back, fully while the blow lands, then he lets it fly on.
    float Drag()
    {
        if (!striking) return 0f;
        float end = attack.Windup + attack.Active;
        return actionTime < end ? Mathx.Lerp(0.42f, 1f, Mathx.Smooth(0f, 1f, Mathx.Inverse(attack.Windup * 0.5f, attack.Windup, actionTime)))
            : Mathx.Smooth(1f, 0f, (actionTime - end) / 0.3f);
    }

    // A club stabs nobody: it comes down twice, once when a blade would go in and once when it would come out.
    const float SecondPound = 0.965f;
    bool pounding, again;
    AttackDef finish;

    void Pound(bool second)
    {
        AttackDef blow = second ? new AttackDef(Swing.Overhead, finish.Windup + finish.Active - SecondPound - 0.105f, 0.15f, finish.Recovery - 0.045f, 0f, 0f, true)
            : new AttackDef(Swing.Overhead, finish.Windup - 0.105f, 0.15f, 0.2f, 0f, 0f, true);
        Begin("Sword_Attack", 0f, 0f, blow.Duration, second ? 0.18f : 0.25f, !second);
        strike = second ? new Strike("Sword_Attack", 0.1f, 0.31f, 0.36f, 0.5f, 1.15f) : new Strike("Sword_Attack", 0f, 0.31f, 0.36f, 0.5f, 0.62f);
        attack = blow;
        striking = pounding = true;
        again = second;
        thudded = false;
    }
}
