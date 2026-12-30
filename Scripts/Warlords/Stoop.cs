using Godot;

namespace Unblessed;

/// The clips strike at somebody of their own height, and men only reach a giant's knees. So for every blow it goes down
/// into its own knees, bends over, and leads fist and blade low over the ground instead of over their heads.
public sealed class Stoop
{
    // Shares of its size, and degrees its trunk leans over all its spine together.
    const float Depth = 0.28f, Back = 0.06f, Lean = 55f;

    struct Leg { public Joint thigh, calf, foot; }

    sealed class Arm
    {
        public Joint upper, fore, hand;
        public float side, low, lowPace;
        public Vector3 shown, off, offPace; // off: left over from the blow before
    }

    readonly Joint root, hips, head;
    readonly Joint[] spine;
    readonly Leg[] legs;
    readonly Arm[] arms;
    float knees, kneesPace, back, backPace;

    public Stoop(Figure body, Joint[] spine)
    {
        this.spine = spine;
        root = body.Root;
        hips = body[Bone.Hips];
        head = body[Bone.Head];
        legs = new[]
        {
            new Leg { thigh = body[Bone.LeftUpperLeg], calf = body[Bone.LeftLowerLeg], foot = body[Bone.LeftFoot] },
            new Leg { thigh = body[Bone.RightUpperLeg], calf = body[Bone.RightLowerLeg], foot = body[Bone.RightFoot] }
        };
        arms = new[]
        {
            new Arm { upper = body[Bone.RightUpperArm], fore = body[Bone.RightLowerArm], hand = body[Bone.RightHand], side = 1f },
            new Arm { upper = body[Bone.LeftUpperArm], fore = body[Bone.LeftLowerArm], hand = body[Bone.LeftHand], side = -1f }
        };
    }

    /// Where something on its trunk is once it has stooped, seen from its feet. over: it also bends forward.
    public static Vector3 Lowered(Vector3 at, float size, bool over)
    {
        var waist = new Vector3(0f, 1.02f * size, 0f);
        if (over && at.Y > waist.Y) at = waist + Mathx.Turn(0.65f * Lean, Mathx.Right) * (at - waist);
        return at + new Vector3(0f, -Depth, over ? -Back : 0f) * size;
    }

    /// The whole body, both feet staying where they are. down and over: how deep it goes, 0 to 1. seconds: how soon.
    public void Bow(float dt, float down, float over, float seconds, float size, Vector3 ahead, Vector3 right)
    {
        if (dt > 0f)
        {
            knees = Mathx.Damp(knees, down, ref kneesPace, seconds, dt);
            back = Mathx.Damp(back, over, ref backPace, seconds, dt);
        }
        if (knees < 0.002f && Mathf.Abs(back) < 0.002f) return;
        Vector3 left = legs[0].foot.Position, other = legs[1].foot.Position;
        hips.Position += (Vector3.Down * (Depth * knees) - ahead * (Back * back)) * size;
        Stand(legs[0], left);
        Stand(legs[1], other);
        foreach (Joint bone in spine) bone.Rotation = Mathx.Turn(Lean * back / spine.Length, right) * bone.Rotation;
        head.Rotation = Mathx.Turn(-0.4f * Lean * back, right) * head.Rotation; // it keeps its eyes on them
    }

    void Stand(in Leg leg, Vector3 at)
    {
        Quaternion sole = leg.foot.Rotation;
        Vector3 hip = leg.thigh.Position, line = leg.foot.Position - hip;
        Vector3 knee = Mathx.OnPlane(leg.calf.Position - hip, line).Normalized() * 0.4f + Mathx.OnPlane(root.Forward, line).Normalized() * 0.1f;
        TwoBone.Bend(leg.thigh, leg.calf, leg.foot, at, knee, 1f);
        leg.foot.Rotation = sole;
    }

    /// The way of an arm's shoulder, in degrees to the right of ahead.
    public float Outward(int which, Vector3 ahead)
    {
        Vector3 way = Mathx.OnPlane(arms[which].upper.Position - arms[1 - which].upper.Position, Vector3.Up);
        return Mathx.SignedAngle(ahead, way, Vector3.Up);
    }

    /// One arm and what it holds. which: 0 the right one. low: 0 to 1, how much of this counts. anew: another blow has begun.
    /// course: where the fist is and where the blade points, in degrees to the right of ahead, and how many metres
    /// above the ground its point runs.
    public void Guide(int which, float dt, float low, float seconds, bool anew, Vector3 course, Vector3 ahead, float ground, float size, Joint blade, Vector3 axis, float tip)
    {
        Arm arm = arms[which];
        if (anew)
        {
            // Out of one blow into the next without a jump.
            arm.off = arm.low < 0.01f ? Vector3.Zero : arm.shown - course;
            arm.off.X = Mathx.DeltaAngle(0f, arm.off.X);
            arm.off.Y = Mathx.DeltaAngle(0f, arm.off.Y);
            arm.offPace = Vector3.Zero;
        }
        if (dt > 0f)
        {
            arm.off = Mathx.Damp(arm.off, Vector3.Zero, ref arm.offPace, 0.22f, dt);
            arm.low = Mathx.Damp(arm.low, low, ref arm.lowPace, seconds, dt);
        }
        arm.shown = course + arm.off;
        if (arm.low < 0.002f) return;

        Vector3 Flat(float degrees) => Mathx.Turn(degrees, Vector3.Up) * ahead;
        Vector3 shoulder = arm.upper.Position, right = Mathx.Cross(Vector3.Up, ahead);
        float reach = Mathx.Distance(shoulder, arm.fore.Position) + Mathx.Distance(arm.fore.Position, arm.hand.Position);
        Vector3 fist = shoulder + (Flat(arm.shown.X) * 0.5f + Vector3.Down * 0.87f) * (0.96f * reach);
        fist.Y = Mathf.Max(fist.Y, ground + 0.22f * size);
        TwoBone.Bend(arm.upper, arm.fore, arm.hand, fist, right * (0.7f * arm.side) - ahead * 0.5f, arm.low);

        Vector3 along = blade.TransformDirection(axis).Normalized() * tip;
        float drop = Mathf.Clamp(ground + arm.shown.Z - blade.Position.Y, -0.92f * tip, 0.3f * tip);
        TwoBone.Aim(arm.hand, along, Flat(arm.shown.Y) * Mathf.Sqrt(tip * tip - drop * drop) + Vector3.Up * drop, arm.low);
    }
}
