using Godot;

namespace Unblessed;

/// While arms that have grown on it strike, it goes on walking, only down in its knees: that is a clip which is added to its walk,
/// Arms_Ahead or Arms_Behind, and here the feet stay where the walk puts them.
public sealed class Stoop
{
    // How deep those two clips go: shares of its size, and degrees its trunk leans over all its spine together.
    const float Depth = 0.28f, Back = 0.06f, Lean = 55f;

    struct Leg { public Joint thigh, calf, foot; }

    readonly Joint root;
    readonly Mixer mixer;
    readonly Leg[] legs;

    public Stoop(Figure body, Mixer mixer)
    {
        this.mixer = mixer;
        root = body.Root;
        legs = new[]
        {
            new Leg { thigh = body[Bone.LeftUpperLeg], calf = body[Bone.LeftLowerLeg], foot = body[Bone.LeftFoot] },
            new Leg { thigh = body[Bone.RightUpperLeg], calf = body[Bone.RightLowerLeg], foot = body[Bone.RightFoot] }
        };
    }

    /// Where something on its trunk is once it has stooped, seen from its feet. over: it also bends forward.
    public static Vector3 Lowered(Vector3 at, float size, bool over)
    {
        var waist = new Vector3(0f, 1.02f * size, 0f);
        if (over && at.Y > waist.Y) at = waist + Mathx.Turn(0.65f * Lean, Mathx.Right) * (at - waist);
        return at + new Vector3(0f, -Depth, over ? -Back : 0f) * size;
    }

    /// Adds that clip to whatever it is doing, but not to its feet.
    public void Add(string clip, float time, float weight)
    {
        if (weight < 0.002f) return;
        Vector3 left = legs[0].foot.Position, right = legs[1].foot.Position;
        Quaternion soleLeft = legs[0].foot.Rotation, soleRight = legs[1].foot.Rotation;
        mixer.Add(clip, time, weight);
        Stand(legs[0], left, soleLeft);
        Stand(legs[1], right, soleRight);
    }

    void Stand(in Leg leg, Vector3 at, Quaternion sole)
    {
        Vector3 hip = leg.thigh.Position, line = leg.foot.Position - hip;
        Vector3 knee = Mathx.OnPlane(leg.calf.Position - hip, line).Normalized() * 0.4f + Mathx.OnPlane(root.Forward, line).Normalized() * 0.1f;
        TwoBone.Bend(leg.thigh, leg.calf, leg.foot, at, knee, 1f);
        leg.foot.Rotation = sole;
    }
}
