using System;
using Godot;

namespace Unblessed;

/// The parts of one body that can meet the snow. Step() with every picture is all a body has to do: whatever of it dips in leaves its trail,
/// and whatever comes down hard throws it up.
public sealed class Wade
{
    const float Least = 0.04f; // metres it has to move to leave another mark
    const float Hard = 3.2f; // metres per second downwards, from which on it splashes
    const float Placed = 3f; // farther than that in one picture nobody walks

    struct Part { public Func<Vector3> At; public float Radius; public Vector3 Last, Seen; public bool Known, Under; }

    Part[] parts = Array.Empty<Part>();

    /// Another part: where it is at any moment, and its radius in metres.
    public Wade Add(Func<Vector3> at, float radius)
    {
        Array.Resize(ref parts, parts.Length + 1);
        parts[^1] = new Part { At = at, Radius = radius };
        return this;
    }

    static readonly (Bone, float)[] human =
    {
        (Bone.LeftFoot, 0.14f), (Bone.RightFoot, 0.14f), (Bone.LeftLowerLeg, 0.09f), (Bone.RightLowerLeg, 0.09f),
        (Bone.Hips, 0.2f), (Bone.Head, 0.14f), (Bone.LeftHand, 0.08f), (Bone.RightHand, 0.08f)
    };

    /// A body with human bones, so many times as large as a man.
    public static Wade Of(Figure body, float size)
    {
        var wade = new Wade();
        foreach ((Bone bone, float radius) in human)
        {
            Joint joint = body[bone];
            wade.Add(() => joint.Position, radius * size);
        }
        return wade;
    }

    public void Step(float dt)
    {
        if (dt <= 0f) return;
        for (int i = 0; i < parts.Length; i++)
        {
            ref Part p = ref parts[i];
            Vector3 at = p.At();
            if (!p.Known || at.DistanceSquaredTo(p.Last) > Placed * Placed) { p.Last = p.Seen = at; p.Known = true; continue; }
            Vector3 speed = (at - p.Seen) / dt;
            p.Seen = at;
            float deep = Snow.Depth(at + Vector3.Down * p.Radius);
            bool under = deep > 0f;
            if (under && !p.Under && speed.Y < -Hard) Snow.Blow(at + Vector3.Down * p.Radius, p.Radius * 3.2f, Mathf.Min(-speed.Y * 0.09f * (0.6f + p.Radius * 2f), 2f));
            p.Under = under;
            if (at.DistanceSquaredTo(p.Last) < Least * Least) continue;
            if (under) Snow.Press(p.Last, at, p.Radius, speed);
            p.Last = at;
        }
    }
}
