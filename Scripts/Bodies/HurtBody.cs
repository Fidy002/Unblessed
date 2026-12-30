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
        public readonly Spot Spot;
        public readonly bool Core; // of its trunk
        public Limb(Joint from, Joint to, float radius, float beyond, Spot spot, bool core) { From = from; To = to; Radius = radius; Beyond = beyond; Spot = spot; Core = core; }
    }

    readonly List<Limb> limbs = new();
    readonly List<Capsule> parts = new();

    /// size: how much larger than a man of 1.8 m. girth: how much thicker. stature: where he is thicker or thinner than the hero.
    public HurtBody(Figure body, float size, float girth, Stature stature = null)
    {
        void Add(Bone from, Bone to, float radius, float beyond = 1f, Spot spot = Spot.Body, bool core = false)
        {
            Joint a = body[from], b = body[to];
            if (a != null && b != null) limbs.Add(new Limb(a, b, radius * size * girth, beyond, spot, core));
        }
        float trunk = stature == null ? 1f : (stature.Chest + stature.ChestDepth + stature.Waist + stature.WaistDepth) * 0.25f, skull = stature?.Head ?? 1f, arm = stature?.ArmGirth ?? 1f, leg = stature?.LegGirth ?? 1f;
        // The trunk from both thighs up: the hips of these models lie on the floor.
        Add(Bone.LeftUpperLeg, Bone.Head, 0.18f * trunk, 0.8f, core: true);
        Add(Bone.RightUpperLeg, Bone.Head, 0.18f * trunk, 0.8f, core: true);
        Add(Bone.Neck, Bone.Head, 0.13f * skull, 2.1f, Spot.Head);
        Add(Bone.LeftUpperLeg, Bone.LeftLowerLeg, 0.1f * leg);
        Add(Bone.RightUpperLeg, Bone.RightLowerLeg, 0.1f * leg);
        Add(Bone.LeftLowerLeg, Bone.LeftFoot, 0.08f * leg, 1f, Spot.Feet);
        Add(Bone.RightLowerLeg, Bone.RightFoot, 0.08f * leg, 1f, Spot.Feet);
        Add(Bone.LeftUpperArm, Bone.LeftLowerArm, 0.08f * arm);
        Add(Bone.RightUpperArm, Bone.RightLowerArm, 0.08f * arm);
        if (stature is { Round: true }) Add(Bone.Hips, Bone.Chest, (stature.Belly.X + stature.Belly.Z) * 0.5f, core: true);
    }

    /// A body that is not built like a man.
    public HurtBody(Figure body, float size, IEnumerable<BodyPart> parts)
    {
        foreach (BodyPart p in parts) limbs.Add(new Limb(body.Find(p.From), body.Find(p.To), p.Radius * size, p.Beyond, p.Spot, p.Core));
    }

    readonly List<Capsule> some = new();

    /// Only that part of it, as it stands right now.
    public IReadOnlyList<Capsule> Of(Spot spot)
    {
        if (spot == Spot.Body) return Parts;
        some.Clear();
        foreach (Limb limb in limbs) if (limb.Spot == spot) some.Add(At(limb));
        return some;
    }

    /// The middle of that part. Of the whole body: its chest, where a blow goes that is aimed at nothing else.
    public Vector3 Middle(Spot spot)
    {
        Vector3 sum = Vector3.Zero;
        int count = 0;
        foreach (Limb limb in limbs)
            if (spot == Spot.Body ? limb.Core : limb.Spot == spot) { sum += At(limb).Middle; count++; }
        return count > 0 ? sum / count : At(limbs[0]).Middle;
    }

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
        Capsule left = At(limbs[0]), right = At(limbs[1]); // the trunk comes first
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
