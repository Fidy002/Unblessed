using System;
using System.Linq;
using Godot;

namespace Unblessed;

/// Carries what was made on the hero over to a body of another stature, picture by picture, without touching the clips. The turns of all bones are
/// kept. Added is what longer or shorter bones change: how high the hips are, soles that stay on the ground, two hands that stay on one weapon,
/// and arms that go round a belly instead of through it.
public sealed class Fitting
{
    readonly struct Limb
    {
        public readonly Joint Upper, Lower, End;
        public readonly float Side; // -1 left, 1 right
        public Limb(Figure body, Bone upper, Bone lower, Bone end, float side) => (Upper, Lower, End, Side) = (body[upper], body[lower], body[end], side);
    }

    const float Together = 0.5f, Apart = 0.75f; // metres between two hands that hold one thing, and that have nothing to do with each other
    static readonly float[] places = { -0.26f, -0.12f, 0.1f, 0.24f, 0.4f, 0.56f }; // along a weapon, from the fist

    public readonly Stature Stature;
    /// Times the height of the hero.
    public readonly float Tall;

    readonly Figure body;
    readonly Transform3D[] born;
    readonly Vector3[] steps; // from each bone to the next, as the hero has them
    readonly Vector3[] at;
    readonly Quaternion[] turned;
    readonly int hips;
    readonly Limb[] arms, legs;
    readonly int[] toes;
    readonly Joint spine;
    readonly Vector3 palm; // from the right wrist to the middle of its fist

    /// The body has its new bones already. born: where those of the hero are.
    public Fitting(Figure body, Stature stature, Transform3D[] born)
    {
        (this.body, Stature, this.born) = (body, stature, born);
        steps = new Vector3[born.Length];
        for (int i = 0; i < born.Length; i++)
        {
            int above = body.Joints[i].Parent.Index;
            steps[i] = above < 0 ? born[i].Origin : born[above].AffineInverse() * born[i].Origin;
        }
        at = new Vector3[born.Length];
        turned = new Quaternion[born.Length];
        hips = body.IndexOf(Bone.Hips);
        arms = new[] { new Limb(body, Bone.LeftUpperArm, Bone.LeftLowerArm, Bone.LeftHand, -1f), new Limb(body, Bone.RightUpperArm, Bone.RightLowerArm, Bone.RightHand, 1f) };
        legs = new[] { new Limb(body, Bone.LeftUpperLeg, Bone.LeftLowerLeg, Bone.LeftFoot, -1f), new Limb(body, Bone.RightUpperLeg, Bone.RightLowerLeg, Bone.RightFoot, 1f) };
        toes = new[] { body.IndexOf(Bone.LeftToes), body.IndexOf(Bone.RightToes) };
        spine = body.Find("spine_02");
        Transform3D wrist = body.Rest[body.IndexOf(Bone.RightHand)];
        palm = wrist.Basis.GetRotationQuaternion().Inverse() * ((body.Rest[body.IndexOf(Bone.RightMiddle)].Origin - wrist.Origin) * 0.8f);
        int head = body.IndexOf(Bone.Head);
        const float skull = 0.208f;
        Tall = (body.Rest[head].Origin.Y + skull * stature.Head) / (born[head].Origin.Y + skull);
    }

    /// Where the hips of the hero would be on this body, both as their own bone has it.
    public Vector3 Seat(Vector3 place) => body.Skeleton.GetBoneRest(hips).Origin + (place - steps[hips]) * Stature.Legs;
    Vector3 Unseat(Vector3 place) => steps[hips] + (place - body.Skeleton.GetBoneRest(hips).Origin) / Stature.Legs;

    /// How the hero would stand with the same turns, seen from the feet.
    void Recall()
    {
        for (int i = 0; i < at.Length; i++)
        {
            Joint joint = body.Joints[i];
            int above = joint.Parent.Index;
            Vector3 step = i == hips ? Unseat(joint.LocalPosition) : steps[i];
            (at[i], turned[i]) = above < 0 ? (step, joint.LocalRotation) : (at[above] + turned[above] * step, (turned[above] * joint.LocalRotation).Normalized());
        }
    }

    /// Right after the clips have posed the body. Soles and toes are as far above the ground as his would be.
    public void Feet()
    {
        Recall();
        Joint root = body.Root;
        for (int i = 0; i < legs.Length; i++)
        {
            Limb leg = legs[i];
            int heel = leg.End.Index, toe = toes[i];
            float High(int bone) => born[bone].Origin.Y * Stature.Feet + (at[bone].Y - born[bone].Origin.Y) * Stature.Legs;
            // With the heel up he stands on the ball of his foot, and that has to be right.
            float down = at[toe].Y - at[heel].Y, level = born[toe].Origin.Y - born[heel].Origin.Y;
            float goal = down < level ? High(toe) - down * Stature.Feet : High(heel);
            Vector3 now = leg.End.Position, there = root.InverseTransformPoint(now);
            if (Mathf.Abs(there.Y - goal) < 1e-4f) continue;
            Quaternion sole = leg.End.Rotation;
            Vector3 line = now - leg.Upper.Position, knee = Mathx.OnPlane(leg.Lower.Position - leg.Upper.Position, line);
            if (knee.LengthSquared() < 1e-5f) knee = Mathx.OnPlane(root.Forward, line);
            TwoBone.Bend(leg.Upper, leg.Lower, leg.End, root.TransformPoint(there with { Y = goal }), knee, 1f);
            leg.End.Rotation = sole;
        }
    }

    /// Once the arms are where the clips have them. held: what is in his fists, or nothing.
    public void Hands(HeldWeapon held, float share = 1f)
    {
        if (share < 0.001f) return;
        Vector3? along = held == null || held.Type.Hands == Unblessed.Hands.Bow ? null : held.Along; // from the right fist
        Recall();
        Limb left = arms[0], right = arms[1];
        Vector3 between = body.Root.TransformDirection(at[left.End.Index] - at[right.End.Index]);
        float both = 1f - Mathx.Smooth(0f, 1f, Mathx.Inverse(Together, Apart, between.Length()));
        // The weapon is as long as ever: where the hero keeps its head just off the ground, whoever is smaller has to lift it.
        float hang = (along?.Y ?? 0f) * (held?.Type.Tip ?? 0f), his = at[right.End.Index].Y + (turned[right.End.Index] * palm).Y + hang;
        float Low(Vector3 wrist) => along == null ? 0f : Mathf.Max(0f, Mathf.Min(his, 0.25f) - (body.Root.InverseTransformPoint(wrist + right.End.Rotation * palm).Y + hang)) * share;
        if (both < 0.001f && Low(right.End.Position) < 0.001f && !Stature.Round) return;

        Vector3 goalL = left.End.Position, goalR = right.End.Position, middle = (goalL + goalR) * 0.5f;
        goalL = goalL.Lerp(middle + between * 0.5f, both * share);
        goalR = goalR.Lerp(middle - between * 0.5f, both * share);
        Quaternion fistL = left.End.Rotation, fistR = right.End.Rotation;
        Vector3 poleL = Pole(left), poleR = Pole(right);
        for (int round = 0; round < 3; round++)
        {
            Reach(left, goalL, poleL, fistL);
            Reach(right, goalR, poleR, fistR);
            Vector3 offL = Vector3.Zero, offR = Vector3.Zero;
            if (Stature.Round)
            {
                (offL, Vector3 outL) = Clear(left, null);
                (offR, Vector3 outR) = Clear(right, along);
                poleL += outL * 6f;
                poleR += outR * 6f;
                // What they hold together goes along with both.
                Vector3 whole = offL.LengthSquared() > offR.LengthSquared() ? offL : offR;
                offL = offL.Lerp(whole, both);
                offR = offR.Lerp(whole, both);
            }
            // Where one arm is too short the other one comes to meet it.
            Vector3 lackL = left.End.Position - goalL, lackR = right.End.Position - goalR;
            goalL += (offL + lackR * both) * share;
            goalR += (offR + lackL * both) * share;
        }
        float lift = Low(goalR); // the way round a belly may have lifted it already
        Reach(left, goalL + Vector3.Up * (lift * both), poleL, fistL);
        Reach(right, goalR + Vector3.Up * lift, poleR, fistR);
    }

    static Vector3 Pole(in Limb arm) => arm.Lower.Position - (arm.Upper.Position + arm.End.Position) * 0.5f;

    static void Reach(in Limb arm, Vector3 goal, Vector3 pole, Quaternion fist)
    {
        if ((arm.End.Position - goal).LengthSquared() < 1e-8f && pole.IsEqualApprox(Pole(arm))) return;
        TwoBone.Bend(arm.Upper, arm.Lower, arm.End, goal, pole, 1f);
        arm.End.Rotation = fist;
    }

    /// How far this hand has to go for the arm and what it holds to be out of the belly, and which way the elbow has to.
    (Vector3 hand, Vector3 elbow) Clear(in Limb arm, Vector3? along)
    {
        float thick = 0.045f * Stature.ArmGirth, side = arm.Side;
        Vector3 fist = arm.End.Position + arm.End.Rotation * palm, most = Vector3.Zero;
        void Push(Vector3 point, float room, float times)
        {
            Vector3 push = Out(point, room, side) * times;
            if (push.LengthSquared() > most.LengthSquared()) most = push;
        }
        Push(arm.End.Position, thick, 1f);
        Push(fist, 0.05f, 1f);
        Push(arm.Lower.Position.Lerp(arm.End.Position, 0.5f), thick, 1.5f);
        if (along is Vector3 way) foreach (float far in places) Push(fist + way * far, 0.035f, 1f);
        return (most, Out(arm.Lower.Position, thick, side) + Out(arm.Upper.Position.Lerp(arm.Lower.Position, 0.6f), thick, side));
    }

    /// From a point in the belly the way out of it, rather forwards and to the side than up. Outside of it: none.
    Vector3 Out(Vector3 point, float room, float side)
    {
        Vector3 size = Stature.Belly + Vector3.One * room;
        Quaternion turn = spine.Rotation * body.Rest[spine.Index].Basis.GetRotationQuaternion().Inverse();
        Vector3 off = turn.Inverse() * (point - spine.Position) - Stature.BellyAt;
        Vector3 share = off / size;
        float deep = share.Length();
        if (deep >= 1f) return Vector3.Zero;
        // In the very middle there is no way out: then it is to his own side.
        Vector3 way = (share with { Y = share.Y * 0.35f }) + new Vector3(-side, 0f, 0.3f) * (0.25f * (1f - deep));
        way = way.Normalized();
        // As far as the skin, along that way.
        Vector3 w = way / size;
        float a = w.Dot(w), b = share.Dot(w), c = share.Dot(share) - 1f;
        return turn * way * ((-b + Mathf.Sqrt(b * b - a * c)) / a);
    }
}
