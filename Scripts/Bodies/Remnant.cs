using Godot;

namespace Unblessed;

/// Something that lies about: a limb, a dropped weapon, a scrap. It rests on stone and is in nobody's way.
public sealed partial class Remnant : RigidBody3D
{
    public const uint Layer = 4; // see the names of the layers in the project settings
    const float Spin = 14f; // radians per second, at most

    static readonly PhysicsMaterial stony = new() { Friction = 0.6f };

    Transform3D before, now;
    readonly Wade wade = new();

    /// Goes wherever this goes. Null: nothing does.
    public Node3D Shows { get; set; }
    public Transform3D Offset { get; set; } = Transform3D.Identity;

    public Remnant() : this(1f, Transform3D.Identity) { }
    public Remnant(float mass, Transform3D at)
    {
        Mass = mass;
        TopLevel = true;
        Transform = before = now = at;
        CollisionLayer = Layer;
        CollisionMask = Floor.Layer;
        LinearDampMode = AngularDampMode = DampMode.Replace;
        LinearDamp = 0.05f;
        AngularDamp = 0.7f;
        ContinuousCd = true;
        PhysicsMaterialOverride = stony;
    }

    /// Where it is in this picture. The engine moves it less often than there are pictures.
    public Transform3D Seen => before.InterpolateWith(now, (float)Engine.GetPhysicsInterpolationFraction());

    public override void _PhysicsProcess(double delta)
    {
        (before, now) = (now, GlobalTransform);
        if (AngularVelocity.LengthSquared() > Spin * Spin) AngularVelocity = AngularVelocity.Normalized() * Spin;
    }

    public override void _Process(double delta)
    {
        if (Shows != null) Shows.GlobalTransform = Seen * Offset;
        if (!Sleeping) wade.Step(Clock.Delta);
    }

    public void Add(Shape3D shape, Transform3D at)
    {
        AddChild(new CollisionShape3D { Shape = shape, Transform = at });
        // Both its ends drag through the snow.
        (Vector3 end, float round) = shape switch
        {
            CapsuleShape3D c => (Vector3.Up * (c.Height * 0.5f - c.Radius), c.Radius),
            SphereShape3D s => (Vector3.Zero, s.Radius),
            BoxShape3D b => (Longest(b.Size), Mathf.Clamp(b.Size[(int)b.Size.MinAxisIndex()] * 0.5f, 0.05f, 0.4f)),
            _ => (Vector3.Zero, 0.1f)
        };
        wade.Add(() => Seen * (at * end), round);
        if (end != Vector3.Zero) wade.Add(() => Seen * (at * -end), round);
    }

    static Vector3 Longest(Vector3 size)
    {
        Vector3 way = Vector3.Zero;
        way[(int)size.MaxAxisIndex()] = size[(int)size.MaxAxisIndex()] * 0.45f;
        return way;
    }
}
