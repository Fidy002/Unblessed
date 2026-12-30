using Godot;

namespace Unblessed;

/// Gives a walk its weight: the body sinks into every step and leans over the leg that carries it, while the feet
/// stay where the clip put them. It also notices each foot that comes down.
public sealed class Gait
{
    const float Lifted = 0.26f, Planted = 0.19f; // ankle height in metres at human size, measured in the walk and jog clips
    const float Spring = 9f;

    struct Leg { public Joint thigh, calf, foot; public bool up; }

    readonly Leg[] legs = new Leg[2];
    readonly Joint hips;
    float dip, dipPace, shift, shiftPace;

    /// Degrees the chest leans over the leg that carries the weight.
    public float Roll { get; private set; }

    public Gait(Figure body)
    {
        hips = body[Bone.Hips];
        legs[0] = new Leg { thigh = body[Bone.LeftUpperLeg], calf = body[Bone.LeftLowerLeg], foot = body[Bone.LeftFoot] };
        legs[1] = new Leg { thigh = body[Bone.RightUpperLeg], calf = body[Bone.RightLowerLeg], foot = body[Bone.RightFoot] };
    }

    /// Something heavy happened: the knees give way by this many metres at human size, then push back up.
    public void Give(float depth) => dipPace -= depth * Spring * 2.72f;

    /// Returns the foot that has just come down, or -1. moving goes from 0 at rest to 1 at a walk.
    public int Step(float dt, float root, float size, float heft, float moving, Vector3 right)
    {
        int landed = -1;
        for (int i = 0; i < 2; i++)
        {
            float height = (legs[i].foot.Position.Y - root) / size;
            if (height > Lifted) legs[i].up = true;
            else if (legs[i].up && height < Planted) { legs[i].up = false; landed = i; }
        }
        if (landed >= 0) Give(Mathx.Lerp(0.012f, 0.05f, heft));

        // A damped spring, solved exactly.
        float rest = -0.03f * heft * moving, off = dip - rest, push = dipPace + Spring * off, fall = Mathf.Exp(-Spring * dt);
        dip = Mathf.Max(rest + (off + push * dt) * fall, -0.14f);
        dipPace = (dipPace - Spring * dt * push) * fall;

        // Over whichever foot is lower.
        float lower = Mathf.Clamp((legs[1].foot.Position.Y - legs[0].foot.Position.Y) / (0.2f * size), -1f, 1f);
        Vector3 stance = Mathx.Lerp(legs[0].foot.Position, legs[1].foot.Position, 0.5f - lower * 0.5f);
        float over = Mathf.Clamp(Mathx.Dot(stance - hips.Position, right) / size, -0.15f, 0.15f) * moving;
        shift = Mathx.Damp(shift, over * Mathx.Lerp(0.15f, 0.45f, heft), ref shiftPace, 0.13f, dt);
        Roll = -shift * Mathx.Lerp(40f, 90f, heft);

        Vector3 footL = legs[0].foot.Position, footR = legs[1].foot.Position;
        hips.Position += (Vector3.Up * dip + right * shift) * size;
        Reach(legs[0], footL, right);
        Reach(legs[1], footR, right);
        return landed;
    }

    public Vector3 Foot(int i) => legs[i].foot.Position;

    /// Bends hip and knee until the ankle is back at its place.
    static void Reach(in Leg leg, Vector3 goal, Vector3 right)
    {
        Quaternion sole = leg.foot.Rotation;
        Vector3 a = leg.thigh.Position, b = leg.calf.Position, c = leg.foot.Position;
        float ab = Mathx.Distance(a, b), bc = Mathx.Distance(b, c), ac = Mathx.Distance(a, c);
        float far = Mathf.Clamp(Mathx.Distance(a, goal), Mathf.Abs(ab - bc) + 0.01f, (ab + bc) * 0.999f);
        Vector3 axis = Mathx.Cross(c - a, b - a);
        axis = axis.LengthSquared() > 1e-6f ? axis.Normalized() : -right;
        float hip = Corner(ab, far, bc) - Corner(ab, ac, bc), knee = Corner(ab, bc, far) - Corner(ab, bc, ac);
        leg.thigh.Rotation = Mathx.Turn(hip, axis) * leg.thigh.Rotation;
        leg.calf.Rotation = Mathx.Turn(knee, axis) * leg.calf.Rotation;
        leg.thigh.Rotation = Mathx.FromTo(leg.foot.Position - a, goal - a) * leg.thigh.Rotation;
        leg.foot.Rotation = sole;
    }

    /// The angle between two sides of a triangle.
    static float Corner(float one, float two, float opposite) =>
        Mathf.Acos(Mathf.Clamp((one * one + two * two - opposite * opposite) / (2f * one * two), -1f, 1f)) * Mathx.Deg;
}
