using Godot;

namespace Unblessed;

/// How somebody holds what shoots. There are no clips for it: it is laid over whatever pose the clips give, eased in and out.
public abstract class Stance
{
    /// An arm: upper arm, forearm, hand.
    protected readonly struct Arm
    {
        public readonly Joint Upper, Lower, Hand;
        /// Turns a hand so that its palm looks along ahead, its fingers up.
        public readonly Quaternion Palm;
        public Arm(Figure body, Bone upper, Bone lower, Bone hand)
        {
            (Upper, Lower, Hand) = (body[upper], body[lower], body[hand]);
            Transform3D wrist = body.Rest[Hand.Index]; // the bind pose: arms out, palms down
            Quaternion inverse = wrist.Basis.GetRotationQuaternion().Inverse();
            Palm = Mathx.Look(inverse * Vector3.Down, inverse * (wrist.Origin - body.Rest[Lower.Index].Origin)).Inverse();
        }
        public float Length => Upper.Position.DistanceTo(Lower.Position) + Lower.Position.DistanceTo(Hand.Position);
    }

    protected readonly Joint spine, chest, head;
    protected readonly Arm left, right;

    protected bool on, loosed;
    protected float nock = 0.3f, draw = 0.6f, time, since; // since: seconds after the last shot
    protected float weight, weightPace, tilt, tiltPace;

    /// Where the arrow leaves from.
    public Vector3 From { get; protected set; }

    protected Stance(Figure body)
    {
        (spine, chest, head) = (body[Bone.Spine], body[Bone.UpperChest] ?? body[Bone.Chest], body[Bone.Head]);
        left = new Arm(body, Bone.LeftUpperArm, Bone.LeftLowerArm, Bone.LeftHand);
        right = new Arm(body, Bone.RightUpperArm, Bone.RightLowerArm, Bone.RightHand);
    }

    /// The right one for this weapon. Null: it does not shoot.
    public static Stance For(WeaponType type, Figure body) => type.Hands switch
    {
        Hands.Bow => new Archery(body),
        Hands.Crossbow => new Arbalest(body),
        _ => null
    };

    public virtual void Draw(float nockTime, float drawTime)
    {
        on = true;
        loosed = false;
        time = 0f;
        nock = Mathf.Max(nockTime, 0.05f);
        draw = Mathf.Max(drawTime, 0.05f);
    }

    /// The next arrow, for something that has to be loaded.
    public virtual void Reload(float seconds) { }
    /// One lies in there already.
    public virtual bool Loaded { set { } }
    public virtual void Loose() { if (!on || loosed) return; loosed = true; since = 0f; }
    public virtual void Rest() => on = false;

    /// aim: where he shoots. Call it once all other parts of him are in place, but before his feet are.
    public abstract void Apply(float dt, HeldWeapon weapon, Vector3 aim);

    /// He turns side on by so many degrees and leans with the aim, and his head stays with it. Returns the aim, eased.
    protected Vector3 Face(float dt, Vector3 aim, float twist, float share, out Vector3 side)
    {
        Vector3 up = Vector3.Up, flat = aim.Flat().Normalized();
        side = Mathx.Cross(up, flat);
        tilt = Mathx.Damp(tilt, Mathf.Asin(Mathf.Clamp(aim.Y, -1f, 1f)) * Mathx.Deg, ref tiltPace, 0.04f, dt);
        Quaternion was = head.Rotation;
        spine.Rotation = Mathx.Turn(0.35f * twist * share, up) * spine.Rotation;
        chest.Rotation = Mathx.Turn(-0.55f * tilt * share, side) * Mathx.Turn(0.65f * twist * share, up) * chest.Rotation;
        head.Rotation = Blend(head.Rotation, Mathx.Turn(-0.8f * tilt, side) * was, share);
        return Mathx.Turn(-tilt, side) * flat;
    }

    /// From one way to turn something to another.
    protected static Quaternion Blend(Quaternion from, Quaternion to, float share) => from.Slerp(to.Normalized(), Mathx.Clamp01(share)).Normalized();

    /// Turns the hand so that what it holds is turned as wanted.
    protected static void Turn(Joint hand, Joint thing, Quaternion wanted, float share) =>
        hand.Rotation = Mathx.Part((wanted * thing.Rotation.Inverse()).Normalized(), share) * hand.Rotation;
}
