using System;
using Godot;

namespace Unblessed;

/// Brings a body to its knees and holds it there: Kneel_Down, then Kneel_Loop, laid over whatever it was doing.
/// The movement is all in the clips. Added here is only the ground, so that knees rest on it whatever the build.
public sealed class Kneel
{
    const string Falls = "Kneel_Down", Sways = "Kneel_Loop";

    struct Leg { public Joint calf, foot; }

    readonly Mixer mixer;
    readonly Joint root, hips;
    readonly Leg[] legs;
    readonly float sole, shin; // how high ankle and knee lie above the floor when they touch it, in sizes of the root
    readonly bool heavy;
    float share, pace, since, low;
    bool wanted, landed;

    /// Called when the knees hit the ground.
    public Action Landed;
    /// 0 standing, 1 on the knees.
    public float Share => share;

    /// While the body still stands in its bind pose. heavy: so much weight takes its time to get up again.
    public Kneel(Figure body, Mixer mixer, bool heavy = false)
    {
        this.mixer = mixer;
        this.heavy = heavy;
        root = body.Root;
        hips = body[Bone.Hips];
        legs = new[]
        {
            new Leg { calf = body[Bone.LeftLowerLeg], foot = body[Bone.LeftFoot] },
            new Leg { calf = body[Bone.RightLowerLeg], foot = body[Bone.RightFoot] }
        };
        float size = root.Scale;
        sole = (legs[0].foot.Position.Y - root.Position.Y) / size;
        shin = (body[Bone.LeftUpperLeg].Position.Y - root.Position.Y) / size * 0.07f;
    }

    public void Set(bool down)
    {
        if (down && !wanted) { landed = false; since = 0f; }
        wanted = down;
    }

    /// ground: the height of the floor under it.
    public void Apply(float dt, float ground)
    {
        share = Mathx.Damp(share, wanted ? 1f : 0f, ref pace, wanted ? 0.09f : heavy ? 0.48f : 0.24f, dt);
        if (!wanted && share < 0.002f) { share = pace = 0f; return; }
        if (share <= 0f) return;
        since += dt;
        float falls = mixer.Length(Falls);
        if (since < falls) mixer.Over(Falls, since, share);
        else mixer.Over(Sways, Mathx.Repeat(since - falls, mixer.Length(Sways)), share);

        // Whatever is lowest rests on the floor: first the soles, then the knees.
        low = Mathx.Smooth(0f, 1f, since / falls) * share;
        float size = root.Scale, lowest = float.MaxValue, knees = float.MaxValue;
        foreach (Leg leg in legs)
        {
            knees = Mathf.Min(knees, leg.calf.Position.Y - shin * size);
            lowest = Mathf.Min(lowest, leg.foot.Position.Y - Mathx.Lerp(sole, shin, low) * size);
        }
        lowest = Mathf.Min(lowest, knees);
        hips.Position += Vector3.Up * ((ground - lowest) * Mathx.Clamp01(share * 4f));
        if (!wanted || landed || since < falls * 0.3f || knees - lowest > 0.05f * size) return;
        landed = true;
        Landed?.Invoke();
    }
}
