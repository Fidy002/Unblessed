using System;
using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// An arrow or a bolt in flight. It falls as it flies, goes into the first foe or stone in its way and stays there for a while.
/// Everything it has passed since the last picture is looked at, so it can neither skip a thin wall nor a small foe.
public sealed partial class Arrow : Node3D
{
    public const float Thick = 0.09f; // metres around it that hit
    const float Life = 5f, Stays = 12f, Deep = 0.16f; // seconds; seconds; metres it goes in

    readonly BladeTrace trace = new();
    readonly HashSet<Foe> struck = new();
    Action<Foe, Vector3, Vector3> hits;
    Func<BladeTrace, bool> meets;
    Vector3 velocity, tip, at;
    Color dye;
    float gravity, age, length;
    bool pierces, spares, sticks, light;

    Foe host; // whom it sits in
    Joint bone;
    Func<Transform3D> grip; // the same for those without a figure
    Transform3D seat;
    float grown;

    /// chest: from where it is judged, so that nobody stands too close to be hit; from: where it is seen.
    /// hits: foe, where, which way. meets: anything else in its way, true if that stops it. Both only for the one who shot it.
    /// foes: whether it hits them. Those of soldiers do not. gravity: metres per second squared, null: that of the shot.
    public static void Shoot(Shot shot, Vector3 chest, Vector3 from, Vector3 velocity, Element element, bool pierces,
        Action<Foe, Vector3, Vector3> hits, Func<BladeTrace, bool> meets, bool foes = true, float? gravity = null)
    {
        Vector3 way = velocity.Normalized();
        var arrow = new Arrow
        {
            Name = "Arrow", velocity = velocity, gravity = gravity ?? shot.Gravity, pierces = pierces, spares = !foes, hits = hits, meets = meets, light = shot.Magic, length = shot.Length, tip = chest,
            ProcessPriority = 1000, // after everybody has moved
            Transform = new Transform3D(new Basis(Mathx.Look(way, Vector3.Up)), from)
        };
        arrow.trace.Push(new Edge(chest - way * 0.2f, chest), 0f);
        arrow.AddChild(shot.Arrow.Instantiate());
        arrow.dye = element < Element.None ? Elements.Of(element).Rim : shot.Light;
        if (shot.Magic) arrow.AddChild(new Tail(arrow.dye, 0.2f, 0.2f, true));
        Color light = element < Element.None ? Elements.Of(element).Rim : new Color(0.5f, 0.55f, 0.6f) * (pierces ? 1.6f : 0.6f);
        if (!shot.Magic) arrow.AddChild(new Tail(light, pierces ? 0.3f : 0.14f, pierces ? 0.16f : 0.045f));
        Stage.Add(arrow);
    }

    /// Which way it has to leave, so that it comes down there.
    public static Vector3 Arch(Vector3 from, Vector3 to, float speed, float gravity)
    {
        Vector3 way = to - from;
        for (int i = 0; i < 3; i++)
        {
            float seconds = way.Length() / speed;
            way = to + Vector3.Up * (0.5f * gravity * seconds * seconds) - from;
        }
        return way.Normalized();
    }

    /// One of several side by side. fan: degrees from the first to the last.
    public static Vector3 Fanned(Vector3 velocity, int which, int count, float fan) =>
        count < 2 ? velocity : Mathx.Turn((which / (count - 1f) - 0.5f) * fan, Vector3.Up) * velocity;

    public override void _Process(double delta)
    {
        float dt = Clock.Delta;
        if (dt <= 0f) return;
        if ((age += dt) > (sticks ? Stays : Life)) { QueueFree(); return; }
        if (sticks) { Ride(); return; }
        Vector3 move = velocity * dt + Vector3.Down * (0.5f * gravity * dt * dt);
        velocity += Vector3.Down * (gravity * dt);
        Vector3 way = velocity.Normalized(), to = GlobalPosition + move + way * length;
        bool stone = Floor.Ray(tip, to, out Vector3 wall, out Vector3 normal, out _);
        if (stone) to = wall;
        trace.Push(new Edge(to - way * 0.2f, to), dt);
        Vector3 from = tip;
        tip = to;
        GlobalTransform = new Transform3D(new Basis(Mathx.Look(way, Vector3.Up)), to - way * length);

        while (!spares && First(from) is Foe foe)
        {
            struck.Add(foe);
            hits?.Invoke(foe, at, way);
            if (pierces) continue;
            Stick(at, way, foe);
            return;
        }
        if (meets != null && meets(trace)) { QueueFree(); return; }
        if (!stone) return;
        if (!light) { Sparks.Burst(wall, normal, 0.3f); Sfx.Play(Sound.Stick, wall, 0.5f); }
        Snow.Blow(wall, 0.2f, 0.25f);
        Stick(wall, way, null);
    }

    /// Of all it has touched in this picture, the one it came to first.
    Foe First(Vector3 from)
    {
        Foe best = null;
        float least = float.MaxValue;
        foreach (Foe foe in Foe.All)
        {
            if (!foe.IsAlive || struck.Contains(foe) || !trace.Touches(foe.Flesh, Thick, out Vector3 there)) continue;
            float far = (there - from).LengthSquared();
            if (far >= least) continue;
            (best, least, at) = (foe, far, there);
        }
        return best;
    }

    void Stick(Vector3 where, Vector3 way, Foe into)
    {
        if (light)
        {
            Sparks.Burst(where, -way, 0.35f, dye);
            Sfx.Play(Sound.Kindle, where, 0.45f, 1.5f);
            QueueFree();
            return;
        }
        GlobalPosition = where + way * (Deep - length);
        sticks = true;
        age = 0f;
        host = into;
        if (into?.Body is not Figure body)
        {
            grip = into?.Grip(where);
            if (grip != null) seat = grip().AffineInverse() * GlobalTransform;
            return;
        }
        float least = float.MaxValue;
        foreach (Joint joint in body.Joints)
        {
            float far = (joint.Position - where).LengthSquared();
            if (far < least) (bone, least) = (joint, far);
        }
        grown = bone.Scale;
        seat = bone.World.AffineInverse() * GlobalTransform;
    }

    /// It goes on with whatever it sits in.
    void Ride()
    {
        if (host == null) return;
        if (!IsInstanceValid(host)) { QueueFree(); return; }
        if (grip != null) GlobalTransform = grip() * seat;
        if (bone == null) return;
        GlobalTransform = bone.World * seat;
        Visible = bone.Scale > grown * 0.5f; // not if that limb is gone
    }
}

/// A thin band of light behind something that flies.
public sealed partial class Tail : MeshInstance3D
{
    const float Apart = 0.2f; // metres between two points

    readonly List<(Vector3 at, float age)> points = new();
    readonly ImmediateMesh band = new();
    readonly float life, wide;
    readonly bool soft;

    public Tail() : this(Colors.White, 0.1f, 0.05f) { }
    /// life: seconds until the light is gone. wide: metres at its head. soft: it fades towards both sides.
    public Tail(Color tint, float life, float wide, bool soft = false)
    {
        (this.life, this.wide, this.soft) = (life, wide, soft);
        Mesh = band;
        TopLevel = true;
        ProcessPriority = 1001; // after what it follows
        CastShadow = ShadowCastingSetting.Off;
        CustomAabb = new Aabb(Vector3.One * -500f, Vector3.One * 1000f);
        MaterialOverride = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, BlendMode = BaseMaterial3D.BlendModeEnum.Add, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled, VertexColorUseAsAlbedo = true, AlbedoColor = tint with { A = 1f }
        };
    }

    public override void _Process(double delta)
    {
        GlobalTransform = Transform3D.Identity;
        for (int i = 0; i < points.Count; i++) points[i] = (points[i].at, points[i].age + Clock.Delta);
        points.RemoveAll(p => p.age > life);
        Vector3 head = GetParent<Node3D>().GlobalPosition;
        if (points.Count == 0 || points[^1].at.DistanceTo(head) > Apart) points.Add((head, 0f));
        band.ClearSurfaces();
        Vector3? eye = GetViewport().GetCamera3D()?.GlobalPosition;
        if (eye == null || points.Count < 2) return;
        if (soft) { Strip(eye.Value, -1f, 0f); Strip(eye.Value, 0f, 1f); }
        else Strip(eye.Value, -1f, 1f);
    }

    /// From one side to the other: -1 and 1 are the rims, 0 is the middle.
    void Strip(Vector3 eye, float one, float other)
    {
        band.SurfaceBegin(Mesh.PrimitiveType.TriangleStrip);
        for (int i = 0; i < points.Count; i++)
        {
            Vector3 at = points[i].at, along = points[Mathf.Min(i + 1, points.Count - 1)].at - points[Mathf.Max(i - 1, 0)].at;
            float left = 1f - points[i].age / life;
            Vector3 side = along.Cross(eye - at).Normalized() * (wide * 0.5f * (soft && i == points.Count - 1 ? 0f : left)); // a soft one begins in a point, inside what flies
            foreach (float across in new[] { one, other })
            {
                float lit = soft ? left * left * (1f - Mathf.Abs(across)) : left;
                band.SurfaceSetColor(new Color(lit, lit, lit));
                band.SurfaceAddVertex(at + side * across);
            }
        }
        band.SurfaceEnd();
    }
}
