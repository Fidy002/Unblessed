using Godot;

namespace Unblessed;

/// Sets a body down on the ground that is seen: each foot on its own stone, the hips as low as the lower foot needs them.
/// The clips only know a flat floor, and Unity keeps every body a few centimetres above it.
public sealed class Footing
{
    const float Near = 0.3f; // metres above the ground within which it counts as standing

    sealed class Leg { public Joint thigh, calf, foot; public float off, pace; }

    readonly Joint root, hips;
    readonly Leg[] legs;
    float share, sharePace, sunk, sunkPace;

    public Footing(Figure body)
    {
        root = body.Root;
        hips = body[Bone.Hips];
        legs = new[]
        {
            new Leg { thigh = body[Bone.LeftUpperLeg], calf = body[Bone.LeftLowerLeg], foot = body[Bone.LeftFoot] },
            new Leg { thigh = body[Bone.RightUpperLeg], calf = body[Bone.RightLowerLeg], foot = body[Bone.RightFoot] }
        };
    }

    /// After everything else has posed the legs. may: false on a wall and in the air.
    public void Apply(float dt, float size, bool may)
    {
        float floor = root.Position.Y;
        bool stands = may && Floor.Under(root.Position, 0.5f, Near, out _);
        float step = Mathf.Max(dt, 1e-5f);
        share = Mathx.Damp(share, stands ? 1f : 0f, ref sharePace, stands ? 0.05f : 0.09f, step);
        if (share < 0.001f && !stands) return;
        float most = 0.3f * size, lower = float.MaxValue, higher = float.MinValue;
        foreach (Leg leg in legs)
        {
            Vector3 at = leg.foot.Position;
            float goal = Floor.Under(new Vector3(at.X, floor, at.Z), 0.45f * size, 0.45f * size, out float ground) ? Mathf.Clamp(ground - floor, -most, most) : 0f;
            leg.off = Mathx.Damp(leg.off, goal, ref leg.pace, 0.055f, step);
            lower = Mathf.Min(lower, leg.off);
            higher = Mathf.Max(higher, leg.off);
        }
        sunk = Mathx.Damp(sunk, Mathf.Max(lower, higher - 0.24f * size), ref sunkPace, 0.07f, step);

        Vector3 left = legs[0].foot.Position, right = legs[1].foot.Position;
        hips.Position += Vector3.Up * (sunk * share);
        Set(legs[0], left + Vector3.Up * (legs[0].off * share));
        Set(legs[1], right + Vector3.Up * (legs[1].off * share));
    }

    void Set(Leg leg, Vector3 goal)
    {
        if ((leg.foot.Position - goal).LengthSquared() < 1e-8f) return;
        Quaternion sole = leg.foot.Rotation;
        Vector3 hip = leg.thigh.Position, line = leg.foot.Position - hip;
        // The knee stays on the side where the clip has it.
        Vector3 knee = Mathx.OnPlane(leg.calf.Position - hip, line);
        if (knee.LengthSquared() < 1e-5f) knee = Mathx.OnPlane(root.Forward, line);
        TwoBone.Bend(leg.thigh, leg.calf, leg.foot, goal, knee, 1f);
        leg.foot.Rotation = sole;
    }
}
