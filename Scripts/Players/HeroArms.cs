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
    bool BothHands => twoHanded || Type.Hands is Hands.Both or Hands.One || Type.Hands == Hands.Pair && Type.GuardClip != "";

    /// The weapon in his hand.
    public WeaponType Type { get; private set; }

    /// Dolls hold white ones, but only where everything else is white as well.
    bool White => spotless && Draft.On;

    /// The same one, made anew: his hands are others now, or he holds white ones.
    void TakeAgain()
    {
        if (Type is not WeaponType same || corpse.Lies) return;
        Type = null;
        Take(same);
    }

    /// Another weapon. He fights with it from now on.
    public void Take(WeaponType type)
    {
        if (corpse is { Lies: true }) { waits = type ?? waits; return; }
        if (type == null || type == Type) return;
        stowed = false;
        held?.Free();
        Type = type;
        held = new HeldWeapon(type, figure, this, plain: White) { Guards = !twoHanded || type.Hands == Hands.Pair };
        stance?.Rest();
        stance = Stance.For(type, figure, mixer);
        if (stance != null) stance.Raised = share => fitting?.Hands(held, share);
        blood?.Arm(held);
        Resort();
    }

    public void SetTwoHanded(bool value) { twoHanded = value; held.Guards = !value || Type.Hands == Hands.Pair; }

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

    const string Carries = "Shoulder_Loop";

    /// Too heavy to be carried in front of him: it rests on his shoulder until he needs it, and then the left hand helps.
    void Shoulder(float dt)
    {
        bool heavy = Type.Hands == Hands.Both, works = striking || charging || blocking;
        shouldered = Mathx.Damp(shouldered, heavy && actionClip == null && !works && !clinging && kneel.Share < 0.1f ? Type.Idle != "" ? moving : 1f : 0f, ref shoulderedPace, 0.13f, dt);
        helps = Mathx.Damp(helps, heavy && works ? 1f : 0f, ref helpsPace, works ? 0.08f : 0.14f, dt);
        Vector3 right = Mathx.Yaw(facing) * Mathx.Right, up = Vector3.Up;
        string carries = Type.Carry != "" ? Type.Carry : Carries;
        mixer.Over(carries, Mathx.Repeat(Clock.Now, mixer.Length(carries)), shouldered * (1f - (stance?.Share ?? 0f)), rightArm);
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

    // A club stabs nobody: it comes down twice, once when a blade would go in and once when it would come out. Both are in one clip:
    // hit_from and hit_to are the moments at which it lands.
    const float Down = 0.105f, Through = 0.045f, Rebounds = 0.2f; // seconds before and after it lands in which it cuts, and until he lifts it
    bool pounding, again;
    AttackDef finish;
    Strike pounds;

    void Pound(bool second)
    {
        float first = finish.Windup + Through + Rebounds, turns = pounds.Hit + Through + Rebounds;
        AttackDef blow = second ? new AttackDef(Swing.Overhead, finish.Windup + finish.Active - first - Down, Down + Through, finish.Recovery - Through, 0f, 0f, true)
            : new AttackDef(Swing.Overhead, finish.Windup - Down, Down + Through, Rebounds, 0f, 0f, true);
        Begin(pounds.Clip, 0f, 0f, blow.Duration, second ? 0f : 0.25f, !second);
        strike = second ? new Strike(pounds.Clip, turns, (turns + pounds.HitEnd - Down) * 0.5f, pounds.HitEnd - Down, pounds.HitEnd + Through, pounds.To) { Raised = 0.5f }
            : new Strike(pounds.Clip, 0f, pounds.Draw, pounds.Hit - Down, pounds.Hit + Through, turns) { Raised = pounds.Draw / (pounds.Hit - Down) };
        attack = blow;
        striking = pounding = true;
        again = second;
        thudded = false;
    }
}
