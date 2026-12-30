using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// Whatever can be hit, bleeds and burns.
public interface IFlesh
{
    IReadOnlyList<Capsule> Parts { get; }
    /// Only that part of it. Of the feet: its shins.
    IReadOnlyList<Capsule> Of(Spot spot);
}

/// Where a body can be hit: capsules on its real bones. Whoever ducks, leans or kneels is hit where he then is.
public sealed class HurtBody : IFlesh
{
    readonly struct Limb
    {
        public readonly Joint From, To;
        public readonly float Radius, Beyond;
        public Limb(Joint from, Joint to, float radius, float beyond) { From = from; To = to; Radius = radius; Beyond = beyond; }
    }

    readonly List<Limb> limbs = new();
    readonly List<Capsule> parts = new();

    /// size: how much larger than a man of 1.8 m. girth: how much thicker.
    public HurtBody(Figure body, float size, float girth)
    {
        void Add(Bone from, Bone to, float radius, float beyond = 1f)
        {
            Joint a = body[from], b = body[to];
            if (a != null && b != null) limbs.Add(new Limb(a, b, radius * size * girth, beyond));
        }
        // The trunk from both thighs up: the hips of these models lie on the floor.
        Add(Bone.LeftUpperLeg, Bone.Head, 0.18f, 0.8f);
        Add(Bone.RightUpperLeg, Bone.Head, 0.18f, 0.8f);
        Add(Bone.Neck, Bone.Head, 0.13f, 2.1f);
        Add(Bone.LeftUpperLeg, Bone.LeftLowerLeg, 0.1f);
        Add(Bone.RightUpperLeg, Bone.RightLowerLeg, 0.1f);
        Add(Bone.LeftLowerLeg, Bone.LeftFoot, 0.08f);
        Add(Bone.RightLowerLeg, Bone.RightFoot, 0.08f);
        Add(Bone.LeftUpperArm, Bone.LeftLowerArm, 0.08f);
        Add(Bone.RightUpperArm, Bone.RightLowerArm, 0.08f);
    }

    // The order in which the limbs are added: the trunk twice, the skull, two thighs, two shins, two arms.
    const int Trunk = 0, Skull = 2, Shin = 5;
    readonly List<Capsule> some = new();

    /// Only that part of it, as it stands right now.
    public IReadOnlyList<Capsule> Of(Spot spot)
    {
        if (spot == Spot.Body) return Parts;
        some.Clear();
        if (spot == Spot.Head) some.Add(At(limbs[Skull]));
        else for (int i = 0; i < 2; i++) some.Add(At(limbs[Shin + i]));
        return some;
    }

    /// The middle of that part. Of the whole body: its chest, where a blow goes that is aimed at nothing else.
    public Vector3 Middle(Spot spot) => spot switch
    {
        Spot.Head => At(limbs[Skull]).Middle,
        Spot.Feet => (At(limbs[Shin]).Middle + At(limbs[Shin + 1]).Middle) * 0.5f,
        _ => (At(limbs[Trunk]).Middle + At(limbs[Trunk + 1]).Middle) * 0.5f
    };

    /// The middle of whichever of these is closest: a blow from above would come down between two feet.
    public static Vector3 Nearest(IReadOnlyList<Capsule> parts, Vector3 from)
    {
        Vector3 best = parts[0].Middle;
        for (int i = 1; i < parts.Count; i++)
            if ((parts[i].Middle - from).LengthSquared() < (best - from).LengthSquared()) best = parts[i].Middle;
        return best;
    }

    /// In front of its belly: where a body on its knees is open.
    public Vector3 Belly(Vector3 ahead)
    {
        Capsule left = At(limbs[Trunk]), right = At(limbs[Trunk + 1]);
        return Mathx.Lerp((left.A + right.A) * 0.5f, (left.B + right.B) * 0.5f, 0.32f) + ahead * (left.Radius * 1.25f);
    }

    static Capsule At(in Limb limb) => new(limb.From.Position, Mathx.Blend(limb.From.Position, limb.To.Position, limb.Beyond), limb.Radius);

    /// As it stands right now.
    public IReadOnlyList<Capsule> Parts
    {
        get
        {
            parts.Clear();
            foreach (Limb limb in limbs) parts.Add(At(limb));
            return parts;
        }
    }
}
