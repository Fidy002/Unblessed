using System;
using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// An arm nobody is born with.
public readonly record struct SpareLimb(Joint Upper, Joint Fore, Joint Hand);

/// What becomes of a body when it dies: every limb falls as it will, whatever it held drops, and a blade takes limbs off.
/// Works on any figure with human bones. A limb comes off without touching the mesh: the body is copied, and in the original
/// the limb shrinks into its joint, in the copy everything but the limb does. Purely for the eye, so every machine
/// may let it fall differently. Rise() makes it whole again.
/// Whoever has one adds it as a child, and calls Follow() with every picture instead of posing the figure, as long as it Lies.
public sealed partial class Corpse : Node3D
{
    const float Nothing = 0.001f;

    enum Tied { Loose, Firm, Hinge }

    /// One piece that moves for itself: a capsule from its joint to its end.
    struct Part
    {
        public Joint Bone, Above;
        public Vector3 From, To;
        public float Radius, Mass, Swing, Twist;
        public Tied Tie;
        public Vector3 Bend; // the axis it folds about, if it hangs straight right now
    }

    struct Cut { public Joint Bone; public Vector3 Along; public float Radius; public int Limb; }

    /// A piece in motion, and the bone that goes with it.
    sealed class Mover
    {
        public Joint Bone;
        public Remnant Body;
        public Vector3 Place;
        public Quaternion Turn;
        public void Pose()
        {
            Transform3D seen = Body.Seen;
            Bone.Position = seen * Place;
            Bone.Rotation = seen.Basis.GetRotationQuaternion() * Turn;
        }
    }

    /// A limb that has come off: a copy of the whole body of which nothing else is left.
    sealed class Severed
    {
        public Figure Figure;
        public Joint Limb;
        public List<Mover> Movers;
    }

    readonly Figure figure;
    readonly float size, girth;
    readonly List<Node> made = new();
    readonly List<Node3D> stumps = new();
    readonly List<Joint> lost = new();
    readonly List<Severed> severed = new();
    readonly List<(Joint joint, Vector3 place, Quaternion turn, Vector3 scale)> whole = new();
    List<Mover> movers = new();

    public bool Lies { get; private set; }

    public Corpse() { }
    /// size: how much larger than a man of 1.8 m. girth: how much thicker its limbs are.
    public Corpse(Figure figure, float size, float girth)
    {
        Name = "Corpse";
        this.figure = figure;
        this.size = size;
        this.girth = girth;
    }

    /// push: metres per second the last blow gives it. pieces: how many limbs come off. held: what it lets go of. more: arms it was not born with.
    public void Fall(Vector3 push, int pieces, IEnumerable<Node3D> held, IReadOnlyList<SpareLimb> more = null)
    {
        if (Lies) return;
        Lies = true;
        whole.Clear();
        foreach (Joint joint in figure.Joints) whole.Add((joint, joint.LocalPosition, joint.LocalRotation, joint.LocalScale));
        foreach (Node3D thing in held) Drop(thing, push);

        var parts = new List<Part>();
        var cuts = new List<Cut>();
        Survey(parts, cuts);
        if (more != null) foreach (SpareLimb arm in more) Spare(arm, parts);
        var fallen = new List<(Severed limb, Vector3 way)>();
        for (int i = 0; i < pieces && cuts.Count > 0; i++)
        {
            Cut cut = cuts[Chance.Range(0, cuts.Count)];
            cuts.RemoveAll(c => c.Limb == cut.Limb);
            fallen.Add((Sever(cut, parts), cut.Along));
            lost.Add(cut.Bone);
        }

        float floor = figure.Root.Position.Y;
        movers = Loosen(parts.FindAll(p => !IsLost(p.Bone)), j => j);
        foreach (Mover mover in movers)
        {
            // The higher up, the further it is thrown: so it topples instead of sliding.
            float high = Mathx.Clamp01((mover.Body.Position.Y - floor) / (1.7f * size));
            mover.Body.LinearVelocity = push * Mathx.Lerp(0.3f, 1.15f, high);
            mover.Body.AngularVelocity = Vector3.Up.Cross(push) * (0.5f / size);
        }
        foreach ((Severed limb, Vector3 way) in fallen)
        {
            Vector3 fling = push * Chance.Range(0.6f, 1.3f) + way * Chance.Range(1f, 2.4f) + Vector3.Up * Chance.Range(2.2f, 4.2f), spin = Chance.OnSphere() * Chance.Range(4f, 9f);
            foreach (Mover mover in limb.Movers) { mover.Body.LinearVelocity = fling; mover.Body.AngularVelocity = spin; }
        }

        Joint thigh = figure[Bone.LeftUpperLeg]; // some skeletons have their hips on the floor
        Vector3 heart = thigh.Position.Lerp(figure[Bone.Head].Position, 0.6f);
        Blood.Burst(heart, push, (pieces > 0 ? 1.6f : 1f) * Mathf.Min(size, 3f));
        if (pieces > 0) Blood.Scraps(heart, push, size, 3 + pieces * 2);
        if (pieces > 0 && size >= Player.GutFrom) Bowel.Throw(heart, push, size, Chance.Range(2, 4));
        if (pieces > 0) Player.Local?.Gutted(heart, size);
        Blood.Pool(this, thigh, size * (pieces > 0 ? 1.25f : 0.85f));
        Follow();
    }

    /// Every part in its place again, and what it held can be taken up.
    public void Rise()
    {
        if (!Lies) return;
        Lies = false;
        foreach (Node one in made)
        {
            if (one is Remnant body) body.Shows = null;
            one.QueueFree();
        }
        foreach (Node3D stump in stumps) { figure.Drop(stump); stump.QueueFree(); }
        foreach (Severed limb in severed) limb.Figure.Pass(null, figure, j => figure.Joints[j.Index]);
        made.Clear();
        stumps.Clear();
        severed.Clear();
        lost.Clear();
        movers.Clear();
        foreach ((Joint joint, Vector3 place, Quaternion turn, Vector3 scale) in whole)
            (joint.LocalPosition, joint.LocalRotation, joint.LocalScale) = (place, turn, scale);
    }

    /// With every picture, as long as it lies.
    public void Follow()
    {
        foreach (Mover mover in movers) mover.Pose();
        figure.Show();
        foreach (Severed limb in severed)
        {
            // Skin that belongs to both sides of the cut must not stretch between them: what is left of the rest goes along.
            Transform3D seen = limb.Movers[0].Body.Seen;
            limb.Figure[Bone.Hips].Position = seen * limb.Movers[0].Place;
            foreach (Mover mover in limb.Movers) mover.Pose();
            limb.Figure.Show();
        }
    }

    static bool Under(Joint joint, Joint top)
    {
        for (; joint != null; joint = joint.Parent) if (joint == top) return true;
        return false;
    }

    bool IsLost(Joint bone) => lost.Exists(l => Under(bone, l));

    // ---------- anatomy ----------

    void Survey(List<Part> parts, List<Cut> cuts)
    {
        Joint B(Bone bone) => figure[bone];
        Joint hips = B(Bone.Hips), chest = B(Bone.Chest) ?? B(Bone.Spine), head = B(Bone.Head), neck = B(Bone.Neck) ?? head;
        Joint legL = B(Bone.LeftUpperLeg), legR = B(Bone.RightUpperLeg);
        Vector3 pelvis = (legL.Position + legR.Position) * 0.5f, ahead = figure.Root.Forward, up = (neck.Position - chest.Position).Normalized();
        void Add(Joint bone, Joint above, Vector3 from, Vector3 to, float radius, float mass, Tied tie, float swing = 0f, float twist = 0f, Vector3 bend = default) =>
            parts.Add(new Part { Bone = bone, Above = above, From = from, To = to, Radius = radius * size, Mass = mass, Tie = tie, Swing = swing, Twist = twist, Bend = bend });

        Add(hips, null, legL.Position, legR.Position, 0.115f * girth, 14f, Tied.Loose);
        Add(chest, hips, pelvis.Lerp(chest.Position, 0.8f), neck.Position - up * (0.06f * size), 0.14f * girth, 24f, Tied.Firm, 24f, 14f);
        Vector3 skull = (head.Position - neck.Position).Normalized();
        Add(head, chest, head.Position, head.Position + skull * (0.17f * size), 0.1f, 5f, Tied.Firm, 38f, 35f);
        cuts.Add(new Cut { Bone = head, Along = skull, Radius = 0.062f * size * girth, Limb = 0 });

        void Arm(Joint upper, Joint fore, Joint hand, int limb)
        {
            Vector3 along = (fore.Position - upper.Position).Normalized(), down = hand.Position - fore.Position;
            Add(upper, chest, upper.Position, fore.Position, 0.047f * girth, 3f, Tied.Firm, 80f, 45f);
            Add(fore, upper, fore.Position, fore.Position + down * 1.45f, 0.04f * girth, 2.2f, Tied.Hinge, bend: along.Cross(ahead));
            cuts.Add(new Cut { Bone = upper, Along = along, Radius = 0.066f * size * girth, Limb = limb });
            cuts.Add(new Cut { Bone = fore, Along = down.Normalized(), Radius = 0.047f * size * girth, Limb = limb });
        }
        void Leg(Joint thigh, Joint calf, Joint foot, int limb)
        {
            Vector3 down = foot.Position - calf.Position;
            Add(thigh, hips, thigh.Position, calf.Position, 0.075f * girth, 8f, Tied.Firm, 60f, 20f);
            Add(calf, thigh, calf.Position, calf.Position + down * 1.1f, 0.052f * girth, 5f, Tied.Hinge, bend: down.Cross(-ahead));
            cuts.Add(new Cut { Bone = calf, Along = down.Normalized(), Radius = 0.062f * size * girth, Limb = limb });
        }
        Arm(B(Bone.LeftUpperArm), B(Bone.LeftLowerArm), B(Bone.LeftHand), 1);
        Arm(B(Bone.RightUpperArm), B(Bone.RightLowerArm), B(Bone.RightHand), 2);
        Leg(legL, B(Bone.LeftLowerLeg), B(Bone.LeftFoot), 3);
        Leg(legR, B(Bone.RightLowerLeg), B(Bone.RightFoot), 4);
    }

    /// It hangs on whatever piece of the body it has grown out of, and never comes off by itself.
    void Spare(in SpareLimb arm, List<Part> parts)
    {
        Joint on = arm.Upper.Parent;
        while (on != null && !parts.Exists(p => p.Bone == on)) on = on.Parent;
        Vector3 down = arm.Hand.Position - arm.Fore.Position;
        parts.Add(new Part { Bone = arm.Upper, Above = on, From = arm.Upper.Position, To = arm.Fore.Position, Radius = 0.04f * girth * size, Mass = 2.5f, Tie = Tied.Firm, Swing = 80f, Twist = 45f });
        parts.Add(new Part { Bone = arm.Fore, Above = arm.Upper, From = arm.Fore.Position, To = arm.Fore.Position + down * 1.45f, Radius = 0.035f * girth * size, Mass = 1.8f, Tie = Tied.Hinge, Bend = (arm.Fore.Position - arm.Upper.Position).Normalized().Cross(Vector3.Up) });
    }

    // ---------- falling ----------

    /// The engine's capsules stand along y, its cones open along x, its hinges turn about z: turns that axis this way.
    static Basis Toward(Vector3 axis, Vector3 way) => new(Mathx.FromTo(axis, way));

    /// In the copy of a body, `own` finds the bone that stands for the original one.
    List<Mover> Loosen(List<Part> parts, Func<Joint, Joint> own)
    {
        var bodies = new Dictionary<Joint, Remnant>();
        var list = new List<Mover>();
        foreach (Part p in parts)
        {
            Vector3 way = p.To - p.From;
            var body = new Remnant(p.Mass, new Transform3D(Toward(Vector3.Up, way), (p.From + p.To) * 0.5f));
            body.Add(new CapsuleShape3D { Radius = p.Radius, Height = Mathf.Max(way.Length() + p.Radius, p.Radius * 2f) }, Transform3D.Identity);
            AddChild(body);
            made.Add(body);
            if (p.Above != null && bodies.TryGetValue(p.Above, out Remnant above)) Tie(p, body, above);
            bodies[p.Bone] = body;
            Transform3D inverse = body.Transform.AffineInverse();
            list.Add(new Mover { Bone = own(p.Bone), Body = body, Place = inverse * p.Bone.Position, Turn = (inverse.Basis.GetRotationQuaternion() * p.Bone.Rotation).Normalized() });
        }
        return list;
    }

    void Tie(in Part p, Remnant body, Remnant above)
    {
        Vector3 along = (p.To - p.From).Normalized();
        Joint3D tie;
        if (p.Tie == Tied.Hinge)
        {
            // Elbows and knees fold one way only, from almost straight to almost shut.
            Vector3 upper = (p.From - p.Above.Position).Normalized(), axis = upper.Cross(along);
            float bent = Mathx.Angle(upper, along);
            if (bent < 8f) axis = p.Bend;
            var hinge = new HingeJoint3D { Transform = new Transform3D(Toward(Vector3.Back, axis.Normalized()), p.From) };
            hinge.SetFlag(HingeJoint3D.Flag.UseLimit, true);
            hinge.SetParam(HingeJoint3D.Param.LimitLower, Mathf.DegToRad(Mathf.Min(0f, 3f - bent)));
            hinge.SetParam(HingeJoint3D.Param.LimitUpper, Mathf.DegToRad(Mathf.Max(0f, 130f - bent)));
            tie = hinge;
        }
        else
        {
            var cone = new ConeTwistJoint3D { Transform = new Transform3D(Toward(Vector3.Right, along), p.From) };
            cone.SetParam(ConeTwistJoint3D.Param.SwingSpan, Mathf.DegToRad(p.Swing));
            cone.SetParam(ConeTwistJoint3D.Param.TwistSpan, Mathf.DegToRad(p.Twist));
            tie = cone;
        }
        tie.TopLevel = true;
        // The one that moves comes first: then a limit above zero is a turn about the axis by the right hand.
        tie.NodeA = body.GetPath();
        tie.NodeB = above.GetPath();
        AddChild(tie);
        made.Add(tie);
    }

    void Drop(Node3D thing, Vector3 push)
    {
        if (thing == null || !thing.IsVisibleInTree()) return;
        figure.Drop(thing);
        Transform3D at = thing.GlobalTransform, stands = new(new Basis(at.Basis.GetRotationQuaternion()), at.Origin), inverse = stands.AffineInverse();
        var body = new Remnant(3f, stands) { Shows = thing, Offset = inverse * at };
        foreach (Node node in thing.FindChildren("*", "MeshInstance3D", true, false))
        {
            var part = (MeshInstance3D)node;
            if (!part.IsVisibleInTree()) continue;
            Transform3D lies = inverse * part.GlobalTransform;
            Aabb box = part.GetAabb();
            Vector3 scale = lies.Basis.Scale.Abs();
            body.Add(new BoxShape3D { Size = (box.Size * scale).Max(Vector3.One * 0.02f) }, new Transform3D(new Basis(lies.Basis.GetRotationQuaternion()), lies * box.GetCenter()));
        }
        body.LinearVelocity = push * 0.5f + Vector3.Up;
        body.AngularVelocity = Chance.OnSphere() * 3f;
        AddChild(body);
        made.Add(body);
    }

    // ---------- cutting ----------

    Severed Sever(in Cut cut, List<Part> parts)
    {
        Joint bone = cut.Bone;
        var skeleton = (Skeleton3D)figure.Skeleton.Duplicate(0);
        AddChild(skeleton);
        made.Add(skeleton);
        Dye(figure.Skeleton, skeleton);
        var copy = new Figure(skeleton);
        copy.Stand(figure.Root.LocalPosition, figure.Root.LocalRotation, figure.Root.LocalScale.X);
        for (int i = 0; i < copy.Joints.Length; i++)
        {
            Joint from = figure.Joints[i], to = copy.Joints[i];
            (to.LocalPosition, to.LocalRotation, to.LocalScale) = (from.LocalPosition, from.LocalRotation, from.LocalScale);
        }
        Joint Own(Joint joint) => copy.Joints[joint.Index];

        Vector3 at = bone.Position;
        Joint limb = Own(bone), rest = copy[Bone.Hips];
        rest.LocalScale *= Nothing;
        limb.LocalScale /= Nothing;
        figure.Pass(bone, copy, Own); // what burns on it goes on burning there

        var piece = new Severed { Figure = copy, Limb = limb, Movers = Loosen(parts.FindAll(p => Under(p.Bone, bone) && !IsLost(p.Bone)), Own) };
        rest.Position = at;
        foreach (Mover mover in piece.Movers) mover.Pose();
        severed.Add(piece);
        bone.LocalScale *= Nothing;

        Close(figure, bone.Parent, at, cut.Along, cut.Radius);
        Close(copy, limb, at, -cut.Along, cut.Radius * 0.95f);
        Blood.Jet(this, bone.Parent, at, cut.Along, size, 3.2f);
        Blood.Jet(this, limb, at, -cut.Along, size * 0.7f, 1.3f);
        Blood.Burst(at, cut.Along * 2.5f + Vector3.Up, 0.9f * size);
        Sfx.Play(Sound.Gore, at, 0.9f, Mathx.Lerp(1.05f, 0.85f, size - 1f));
        return piece;
    }

    /// Closes the hole where a limb was.
    void Close(Figure body, Joint on, Vector3 at, Vector3 way, float radius)
    {
        Node3D stump = Blood.Stump();
        AddChild(stump);
        var place = new Transform3D(new Basis(Mathx.Look(way, Mathf.Abs(way.Y) > 0.9f ? Mathx.Ahead : Vector3.Up) * Mathx.Turn(Chance.Range(0f, 360f), Mathx.Ahead)).Scaled(Vector3.One * radius), at + way * (radius * 0.25f));
        body.Carry(on, stump, on.World.AffineInverse() * place);
        if (body == figure) stumps.Add(stump);
        else made.Add(stump);
    }

    /// Colours set at run time are not copied along.
    static void Dye(Node from, Node to)
    {
        for (int i = 0; i < from.GetChildCount() && i < to.GetChildCount(); i++)
        {
            if (from.GetChild(i) is GeometryInstance3D was && to.GetChild(i) is GeometryInstance3D now)
            {
                foreach (string name in new[] { "dye", "tint", "coat_tint", "coat_seed", "glow_colour", "heat" })
                    if (was.GetInstanceShaderParameter(name) is { VariantType: not Variant.Type.Nil } value) now.SetInstanceShaderParameter(name, value);
                now.ExtraCullMargin = 16f; // it lies where the engine does not look for it
            }
            Dye(from.GetChild(i), to.GetChild(i));
        }
    }
}
