using System;
using Godot;

namespace Unblessed;

/// Puts any human skeleton on its knees: the legs give way, the trunk sags, the arms hang and the head lolls.
/// No clip needed, so it fits every proportion. Lies on top of whatever the clips are doing.
public sealed class Kneel
{
    struct Leg { public Joint thigh, calf, foot, toes; }

    readonly Joint root, pivot, hips, head;
    readonly Joint[] spine, upper, fore, hand;
    readonly Leg[] legs;
    readonly float sole, shin; // how high ankle and knee lie above the floor when they touch it, in sizes of the root
    float share, pace, own;
    readonly bool deep;
    bool wanted, landed;

    /// Called when the knees hit the ground.
    public Action Landed;
    /// 0 standing, 1 on the knees.
    public float Share => share;

    /// While the body still stands in its bind pose. deep: it sinks down on its heels, knees wide apart, so that men reach its
    /// belly; and so much weight takes its time.
    public Kneel(Figure body, Joint[] spine, bool deep = false)
    {
        this.deep = deep;
        root = pivot = body.Root;
        this.spine = spine;
        hips = body[Bone.Hips];
        head = body[Bone.Head];
        upper = new[] { body[Bone.LeftUpperArm], body[Bone.RightUpperArm] };
        fore = new[] { body[Bone.LeftLowerArm], body[Bone.RightLowerArm] };
        hand = new[] { body[Bone.LeftHand], body[Bone.RightHand] };
        legs = new[]
        {
            new Leg { thigh = body[Bone.LeftUpperLeg], calf = body[Bone.LeftLowerLeg], foot = body[Bone.LeftFoot], toes = body[Bone.LeftToes] },
            new Leg { thigh = body[Bone.RightUpperLeg], calf = body[Bone.RightLowerLeg], foot = body[Bone.RightFoot], toes = body[Bone.RightToes] }
        };
        float size = root.Scale;
        sole = (legs[0].foot.Position.Y - root.Position.Y) / size;
        shin = (legs[0].thigh.Position.Y - root.Position.Y) / size * 0.07f;
    }

    public void Set(bool down)
    {
        if (down && !wanted) landed = false;
        wanted = down;
    }

    /// ground: the height of the floor under it.
    public void Apply(float dt, float ground)
    {
        share = Mathx.Damp(share, wanted ? 1f : 0f, ref pace, (wanted ? 0.13f : 0.24f) * (deep ? 2f : 1f), dt);
        if (!wanted && share < 0.002f) { share = pace = 0f; return; }
        if (share <= 0f) return;
        if (wanted && !landed && share > 0.8f) { landed = true; Landed?.Invoke(); }
        own += dt;

        Vector3 ahead = pivot.Forward, right = pivot.Right;
        // It cannot hold itself upright: the trunk slowly circles over the knees.
        float roll = Mathf.Sin(own * 2.1f), nod = Mathf.Sin(own * 1.6f + 1f), each = 1f / spine.Length;
        Quaternion sag = Mathx.Turn(share * (20f + 5f * nod) * each, right) * Mathx.Turn(share * 6f * roll * each, ahead);
        foreach (Joint bone in spine) bone.Rotation = sag * bone.Rotation;
        head.Rotation = Mathx.Turn(share * (24f + 9f * nod), right) * Mathx.Turn(share * 11f * Mathf.Sin(own * 2.1f - 0.7f), ahead) * head.Rotation;
        for (int i = 0; i < 2; i++)
        {
            Vector3 side = right * (i == 0 ? -1f : 1f);
            Aim(upper[i], fore[i].Position - upper[i].Position, Vector3.Down + side * 0.3f + ahead * (0.12f + 0.05f * nod));
            Aim(fore[i], hand[i].Position - fore[i].Position, Vector3.Down + side * 0.12f + ahead * 0.3f);
            Leg leg = legs[i];
            Aim(leg.thigh, leg.calf.Position - leg.thigh.Position, deep ? Vector3.Down * 0.35f + ahead * 0.8f + side * 0.55f : Vector3.Down + ahead * 0.16f + side * 0.2f);
            Aim(leg.calf, leg.foot.Position - leg.calf.Position, -ahead + Vector3.Down * 0.04f + side * 0.06f);
            if (leg.toes != null) Aim(leg.foot, leg.toes.Position - leg.foot.Position, -ahead * 0.8f + Vector3.Down * 0.35f);
        }

        // Whatever is lowest rests on the floor: first the soles, then the knees.
        float size = root.Scale, lowest = float.MaxValue;
        foreach (Leg leg in legs)
        {
            lowest = Mathf.Min(lowest, leg.calf.Position.Y - shin * size);
            lowest = Mathf.Min(lowest, leg.foot.Position.Y - Mathx.Lerp(sole, shin, share) * size);
        }
        hips.Position += Vector3.Up * ((ground - lowest) * Mathx.Clamp01(share * 4f));
    }

    void Aim(Joint bone, Vector3 from, Vector3 to) =>
        bone.Rotation = Mathx.Part(Mathx.FromTo(from, to), share) * bone.Rotation;
}
