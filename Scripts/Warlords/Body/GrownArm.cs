using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// What the two arms it was born with have been doing for the last second. Every grown arm looks here for what to do.
public sealed class ArmLead
{
    /// Turns since the rest pose, seen from the chest: the whole arm, the elbow and the wrist.
    public struct Turns
    {
        public Quaternion shoulder, elbow, wrist;
        public static Turns Between(in Turns a, in Turns b, float t) => new()
        {
            shoulder = Mathx.Between(a.shoulder, b.shoulder, t), elbow = Mathx.Between(a.elbow, b.elbow, t), wrist = Mathx.Between(a.wrist, b.wrist, t)
        };
        /// The same movement by an arm on the other side.
        public Turns Mirrored => new() { shoulder = Mirror(shoulder), elbow = Mirror(elbow), wrist = Mirror(wrist) };
        static Quaternion Mirror(Quaternion q) => new(q.X, -q.Y, -q.Z, q.W);
    }

    sealed class Side
    {
        public Joint upper, fore, hand;
        public Quaternion upperRest, foreRest, handRest, frame;
        public readonly Turns[] past = new Turns[Kept];
    }

    const int Kept = 64;

    readonly Joint chest;
    readonly Quaternion upright;
    readonly Side left, right;
    readonly float[] when = new float[Kept];
    float now;
    int last;

    /// While the body still stands in its bind pose.
    public ArmLead(FiendRig rig, Joint chest)
    {
        this.chest = chest;
        upright = Mathx.Inverse(chest.Rotation) * rig.Facing;
        left = Make(rig.Bone(Unblessed.Bone.LeftUpperArm), rig.Bone(Unblessed.Bone.LeftLowerArm), rig.Bone(Unblessed.Bone.LeftHand));
        right = Make(rig.Bone(Unblessed.Bone.RightUpperArm), rig.Bone(Unblessed.Bone.RightLowerArm), rig.Bone(Unblessed.Bone.RightHand));
        for (int i = 0; i < Kept; i++) { when[i] = -1f; left.past[i] = right.past[i] = Read(left); }
    }

    /// The way the chest looks: X to its right, Y up along the spine, Z ahead.
    public Quaternion Body => (chest.Rotation * upright).Normalized();

    Side Make(Joint upper, Joint fore, Joint hand)
    {
        Quaternion inverse = Mathx.Inverse(Body);
        return new Side
        {
            upper = upper, fore = fore, hand = hand, upperRest = Mathx.Inverse(inverse * upper.Rotation), foreRest = Mathx.Inverse(inverse * fore.Rotation),
            handRest = Mathx.Inverse(inverse * hand.Rotation), frame = Frame(upper, fore, hand)
        };
    }

    /// How an arm lies: along the upper arm, with the slight bend of its elbow telling which way it is turned.
    public Quaternion Frame(Joint upper, Joint fore, Joint hand)
    {
        Quaternion inverse = Mathx.Inverse(Body);
        Vector3 along = inverse * (fore.Position - upper.Position), bend = Mathx.Cross(along.Normalized(), (inverse * (hand.Position - fore.Position)).Normalized());
        return Mathx.Look(along, bend.LengthSquared() > 1e-5f ? bend : Mathx.Cross(along, Mathx.Ahead));
    }

    public Quaternion FrameOf(float side) => side < 0f ? left.frame : right.frame;

    Turns Read(Side s)
    {
        Quaternion inverse = Mathx.Inverse(Body);
        Quaternion a = (inverse * s.upper.Rotation * s.upperRest).Normalized(), b = (inverse * s.fore.Rotation * s.foreRest).Normalized(), c = (inverse * s.hand.Rotation * s.handRest).Normalized();
        return new Turns { shoulder = a, elbow = Mathx.Inverse(a) * b, wrist = Mathx.Inverse(b) * c };
    }

    /// Once both arms have been posed.
    public void Record(float dt)
    {
        if (dt <= 0f) return;
        now += dt;
        last = (last + 1) % Kept;
        when[last] = now;
        left.past[last] = Read(left);
        right.past[last] = Read(right);
    }

    /// side: -1 for the left arm, 1 for the right one. ago: seconds.
    public Turns At(float side, float ago)
    {
        Turns[] past = (side < 0f ? left : right).past;
        float wanted = now - ago;
        int i = last;
        for (int n = 0; n < Kept - 1; n++)
        {
            int older = (i + Kept - 1) % Kept;
            if (when[older] <= wanted || when[older] < 0f)
                return when[older] < 0f ? past[i] : Turns.Between(past[older], past[i], Mathx.Inverse(when[older], when[i], wanted));
            i = older;
        }
        return past[i];
    }
}

/// An arm that should not be there, but works like the others: it swings when it walks, strikes when it strikes, a little
/// later than the arm it takes after, and in between it gropes for things on its own.
public sealed class GrownArm
{
    public readonly Joint Upper, Fore, Hand;

    readonly Joint[] fingers;
    readonly Quaternion upperRest, foreRest, handRest, swing;
    readonly Quaternion[] fingerRest;
    readonly Vector3 curl; // the axis the fingers close about, in the hand's own space
    readonly float side, delay, lift;
    readonly bool crossed; // walks in step with the arm on the other side
    float own;

    /// While it still stretches out in its rest pose. side: -1 left, 1 right.
    public GrownArm(ArmLead lead, Joint upper, Joint fore, Joint hand, Joint[] fingers, float side, float delay, float lift, bool crossed, float own)
    {
        Upper = upper;
        Fore = fore;
        Hand = hand;
        this.fingers = fingers;
        this.side = side;
        this.delay = delay;
        this.lift = lift;
        this.crossed = crossed;
        this.own = own;
        Quaternion inverse = Mathx.Inverse(lead.Body), mine = lead.Frame(upper, fore, hand), born = lead.FrameOf(side);
        // Laid over the arm it was born with; `swing` then turns it back out to where it grows, without the twist it was stuck on with.
        Quaternion over = born * Mathx.Inverse(mine);
        upperRest = over * inverse * upper.Rotation;
        foreRest = over * inverse * fore.Rotation;
        handRest = over * inverse * hand.Rotation;
        swing = Mathx.FromTo(born.Normalized() * Mathx.Ahead, mine.Normalized() * Mathx.Ahead);
        curl = Mathx.Inverse(hand.Rotation) * (lead.Body * (Mathx.Inverse(over) * Mathx.Ahead));
        fingerRest = Array.ConvertAll(fingers, f => f.LocalRotation);
    }

    /// strike, open and limp run from 0 to 1: it attacks, it threatens, it is stunned.
    public void Pose(ArmLead lead, float dt, float strike, float open, float limp)
    {
        own += dt * (1f + open);
        ArmLead.Turns same = lead.At(side, delay), other = lead.At(-side, delay).Mirrored;
        ArmLead.Turns calm = ArmLead.Turns.Between(same, other, crossed ? 1f : 0f), blow = side > 0f ? same : other; // the right arm leads every blow
        ArmLead.Turns t = ArmLead.Turns.Between(ArmLead.Turns.Between(calm, same, open), blow, strike);

        float idle = (1f - strike) * (1f - 0.7f * open) * (1f - 0.8f * limp);
        float reach = Mathf.Sin(own * 0.9f), raise = Mathf.Sin(own * 0.63f + 1f), wring = Mathf.Sin(own * 1.7f + 2f);
        // Now and then it stretches out and snatches at something.
        float grab = Mathx.Smooth(0f, 1f, Mathx.Inverse(0.55f, 0.95f, Mathf.Sin(own * 0.71f + 4f))) * idle;
        float up = Mathx.Lerp(lift, lift * 0.4f, Mathf.Max(strike, limp)) + raise * 11f * idle + grab * 34f;
        Quaternion shoulder = Mathx.Turn(side * up, Mathx.Ahead) * Mathx.Turn(-side * (reach * 13f * idle + grab * 38f), Vector3.Up)
            * t.shoulder * Mathx.Between(swing, Quaternion.Identity, Mathf.Max(0.45f * strike, 0.85f * limp));
        Quaternion fold = Mathx.Turn(-side * ((16f + 13f * wring) * idle - 12f * grab), Vector3.Up);
        Quaternion elbow = shoulder * t.elbow * fold, wrist = elbow * t.wrist * Mathx.Turn(side * 16f * wring * idle, Mathx.Ahead);

        Quaternion body = lead.Body;
        Upper.Rotation = body * shoulder * upperRest;
        Fore.Rotation = body * elbow * foreRest;
        Hand.Rotation = body * wrist * handRest;
        float close = Mathx.Lerp(18f + 10f * Mathf.Sin(own * 1.9f) - 14f * grab, 52f, strike) * (1f - 0.85f * open);
        for (int i = 0; i < fingers.Length; i++) fingers[i].LocalRotation = fingerRest[i];
        Vector3 axis = Hand.TransformDirection(curl);
        for (int i = 0; i < fingers.Length; i++) fingers[i].Rotation = Mathx.Turn(-side * (close + 5f * Mathf.Sin(own * 2.3f + i * 0.4f) * idle), axis) * fingers[i].Rotation;
    }
}
