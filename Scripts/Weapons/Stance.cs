using System;
using System.Linq;
using Godot;

namespace Unblessed;

/// How somebody holds what shoots. The movements are clips of their own; from the hips up they are laid over whatever the legs do.
/// Added here is only what no clip can know: where he aims, how high and how low.
public abstract class Stance
{
    /// An arm: upper arm, forearm, hand.
    protected readonly struct Arm
    {
        public readonly Joint Upper, Lower, Hand;
        public Arm(Figure body, Bone upper, Bone lower, Bone hand) => (Upper, Lower, Hand) = (body[upper], body[lower], body[hand]);
    }

    // Of the height he aims at so much is done by the chest and by the head. The arms do what is left.
    const float ByChest = 0.55f, ByHead = 0.8f;

    protected readonly Mixer mixer;
    protected readonly Joint spine, chest, head;
    protected readonly Arm left, right;
    readonly Joint[] upper; // the spine first
    readonly Quaternion[] pose, before;
    string playing;
    float seam = 1f, seamTakes = 1f;

    protected bool on, loosed;
    protected float nock = 0.3f, draw = 0.6f, time, since; // since: seconds after the last shot
    protected float weight, weightPace, tilt, tiltPace;

    /// Both arms are raised, by this share, and nothing has been measured on them yet: for whoever has longer or shorter ones than the clips.
    public Action<float> Raised { get; set; }

    /// How much of him it has, 0 to 1.
    public float Share => weight;

    /// Where the arrow leaves from.
    public Vector3 From { get; protected set; }

    protected Stance(Figure body, Mixer mixer)
    {
        this.mixer = mixer;
        (spine, chest, head) = (body[Bone.Spine], body[Bone.UpperChest] ?? body[Bone.Chest], body[Bone.Head]);
        left = new Arm(body, Bone.LeftUpperArm, Bone.LeftLowerArm, Bone.LeftHand);
        right = new Arm(body, Bone.RightUpperArm, Bone.RightLowerArm, Bone.RightHand);
        upper = body.Joints.Where(Above).ToArray(); // whoever carries another comes first
        pose = new Quaternion[upper.Length];
        before = new Quaternion[upper.Length];
        Array.Fill(pose, Quaternion.Identity);

        bool Above(Joint joint)
        {
            for (; joint != null; joint = joint.Parent) if (joint == spine) return true;
            return false;
        }
    }

    /// Everything that is played from here.
    public static readonly string[] Clips = Archery.Own.Concat(Arbalest.Own).Concat(Casting.Own).ToArray();

    /// The right one for this weapon. Null: it does not shoot.
    public static Stance For(WeaponType type, Figure body, Mixer mixer) => type.Hands switch
    {
        Hands.Bow => new Archery(body, mixer),
        Hands.Crossbow => new Arbalest(body, mixer),
        _ => type.Shot != null ? new Casting(body, mixer) : null
    };

    public virtual void Draw(float nockTime, float drawTime)
    {
        on = true;
        loosed = false;
        time = 0f;
        nock = Mathf.Max(nockTime, 0.05f);
        draw = Mathf.Max(drawTime, 0.05f);
        own = null;
    }

    string own; // a shot with a movement of its own, instead of the usual ones
    float ownPace, ownHit;

    /// One that is not shot like all others. windup: seconds until it flies. The arrow lies on the string where the clip has him drawn back.
    public void Draw(in Strike special, float windup)
    {
        float pace = special.Hit / Mathf.Max(windup, 0.05f);
        Draw(special.Draw / pace, (special.Hit - special.Draw) * 0.85f / pace);
        (own, ownPace, ownHit) = (special.Clip, pace, special.Hit);
    }

    protected bool PlayOwn(float dt)
    {
        if (own == null) return false;
        Play(dt, own, loosed ? Mathf.Min(ownHit + since * ownPace, mixer.Length(own)) : Mathf.Min(time * ownPace, ownHit), 0.12f);
        return true;
    }

    /// The next arrow, for something that has to be loaded.
    public virtual void Reload(float seconds) { }
    /// One lies in there already.
    public virtual bool Loaded { set { } }
    public virtual void Loose() { if (!on || loosed) return; loosed = true; since = 0f; }
    public virtual void Rest() => on = false;

    /// aim: where he shoots. Call it once all other parts of him are in place, but before his feet are.
    public abstract void Apply(float dt, HeldWeapon weapon, Vector3 aim);

    /// This clip at this moment. Another one than before takes over within so many seconds.
    protected void Play(float dt, string clip, float at, float within)
    {
        if (clip != playing)
        {
            pose.CopyTo(before, 0);
            (seam, seamTakes) = (weight < 0.02f ? 1f : 0f, within);
            playing = clip;
        }
        seam = Mathf.Min(1f, seam + dt / seamTakes);
        float share = Mathx.Smooth(0f, 1f, seam);
        for (int i = 0; i < upper.Length; i++)
        {
            Quaternion now = i == 0 ? mixer.Within(clip, at, spine) : mixer.Local(clip, at, upper[i]);
            pose[i] = share < 1f ? Mathx.Between(before[i], now, share) : now;
        }
    }

    /// Lays it over the body, the way he aims. Returns the aim, eased.
    protected Vector3 Lay(float dt, Vector3 aim)
    {
        Vector3 flat = aim.Flat().Normalized(), side = Mathx.Cross(Vector3.Up, flat);
        tilt = Mathx.Damp(tilt, Mathf.Asin(Mathf.Clamp(aim.Y, -1f, 1f)) * Mathx.Deg, ref tiltPace, 0.04f, dt);
        // From the hips up he keeps to his aim, however his legs run and his hips sway.
        spine.Rotation = Mathx.Between(spine.Rotation, Mathx.Yaw(Mathx.YawOf(flat)) * pose[0], weight);
        for (int i = 1; i < upper.Length; i++) upper[i].LocalRotation = Mathx.Between(upper[i].LocalRotation, pose[i], weight);

        float up = -tilt * weight;
        chest.Rotation = Mathx.Turn(ByChest * up, side) * chest.Rotation;
        head.Rotation = Mathx.Turn((ByHead - ByChest) * up, side) * head.Rotation;
        // Both arms at once, about the middle between the shoulders: what they hold between them stays as it is.
        Quaternion rest = Mathx.Turn((1f - ByChest) * up, side);
        Vector3 middle = (left.Upper.Position + right.Upper.Position) * 0.5f;
        Raise(left);
        Raise(right);
        Raised?.Invoke(weight);
        return Mathx.Turn(-tilt, side) * flat;

        void Raise(in Arm arm)
        {
            if (Mathf.Abs(up) < 0.05f) return;
            Quaternion hand = rest * arm.Hand.Rotation;
            Vector3 goal = middle + rest * (arm.Hand.Position - middle), elbow = rest * (arm.Lower.Position - arm.Upper.Position);
            TwoBone.Bend(arm.Upper, arm.Lower, arm.Hand, goal, elbow, 1f);
            arm.Hand.Rotation = hand;
        }
    }
}
