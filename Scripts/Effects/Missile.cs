using System;
using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// Something that flies: a weapon, a stone, the light of a cut. It follows its path exactly, and every machine judges
/// whether it went through its own player.
public sealed partial class Missile : Node3D
{
    static readonly Vector3[] middle = { Vector3.Zero };

    Func<float, Vector3> path;
    float age, rests;

    /// Seconds until it is there.
    public float Life = 1f;
    /// Metres around each of its points that hurt.
    public float Radius = 0.3f;
    /// The points of it that hurt, as it sees them.
    public Vector3[] Points = middle;
    /// Degrees per second around its own axes. Zero: it looks where it flies.
    public Vector3 Spin;
    /// It may strike the same man once more after this many seconds. 0: never.
    public float Again;
    /// Stone stops it, and it sticks in there for a while.
    public bool Sticks;
    public Sting Sting;
    /// Called where it ends, on its own or in the stone.
    public Action<Vector3> Ends;

    bool settled, over;

    /// body: what is seen of it, its point towards +Z. path: where it is after so many seconds.
    public static Missile Throw(Node3D body, Func<float, Vector3> path)
    {
        Missile missile = Stage.Add(new Missile { path = path });
        missile.ProcessPriority = 1040; // after everybody has moved
        missile.GlobalPosition = path(0f);
        missile.Face(path(0.02f) - path(0f));
        if (body.GetParent() != null) body.Reparent(missile, false);
        else missile.AddChild(body);
        body.Position = Vector3.Zero;
        return missile;
    }

    void Face(Vector3 way)
    {
        if (way.LengthSquared() > 1e-8f) Quaternion = Mathx.Look(way, Vector3.Up);
    }

    public override void _Process(double delta)
    {
        float dt = Clock.Delta;
        if (dt <= 0f) return;
        if (over) { if ((rests -= dt) <= 0f) QueueFree(); return; }
        float before = age;
        age = Mathf.Min(age + dt, Life);
        Vector3 from = GlobalPosition, to = path(age);
        Transform3D was = GlobalTransform;
        if (Sticks && Floor.Ray(from, to, out Vector3 at, out Vector3 away, out _))
        {
            GlobalPosition = at;
            Judge(was);
            over = true;
            rests = 2.2f;
            Sparks.Burst(at, away, 0.7f);
            Sfx.Play(Sound.Block, at, 0.35f);
            Ends?.Invoke(at);
            return;
        }
        GlobalPosition = to;
        if (Spin == Vector3.Zero) Face(to - from);
        else Quaternion = (Quaternion * Mathx.Aim(Spin.X * dt, Spin.Y * dt)).Normalized();
        if (Again > 0f && before < Again && age >= Again) settled = false;
        Judge(was);
        if (age < Life) return;
        over = true;
        Ends?.Invoke(to);
        Visible = false;
    }

    void Judge(in Transform3D was)
    {
        Player me = Player.Local;
        if (settled || Sting == null || me == null) return;
        Transform3D now = GlobalTransform;
        foreach (Vector3 point in Points)
        {
            Vector3 a = was * point, b = now * point;
            foreach (Capsule part in me.Flesh.Parts)
            {
                BladeTrace.Nearest(a, b, part.A, part.B, out Vector3 on, out Vector3 inside);
                float room = Radius + part.Radius;
                if ((on - inside).LengthSquared() > room * room) continue;
                // Back towards where it came from: that is the side a shield has to be on.
                settled = Sting(inside - (b - a).Normalized() * 2f, inside);
                return;
            }
        }
    }

    // ---------- bodies ----------

    /// A tail of light. wide: metres.
    public Missile Trailing(Element element, float wide, float seconds)
    {
        Shine shine = Elements.Of(element);
        AddChild(new Wake { Light = shine.Core.Lerp(shine.Rim, 0.4f), Wide = wide, Lasts = seconds });
        return this;
    }

    /// A lamp that flies along.
    public Missile Lit(Element element, float strength)
    {
        Shine shine = Elements.Of(element);
        Color light = shine.Core.Lerp(shine.Rim, 0.6f);
        light /= Mathf.Max(0.01f, Mathf.Max(light.R, Mathf.Max(light.G, light.B)));
        AddChild(new OmniLight3D { LightColor = light with { A = 1f }, LightEnergy = strength * 0.6f, OmniRange = 6f });
        return this;
    }

    static ArrayMesh sickle;

    /// The light of a cut that has left its blade, this wide.
    public static Node3D Crescent(Element element, float wide)
    {
        sickle ??= Sickle();
        Shine shine = Elements.Of(element);
        Color light = shine.Core.Lerp(shine.Rim, 0.5f) * 1.4f;
        var look = new MeshInstance3D { Mesh = sickle, Scale = Vector3.One * wide, MaterialOverride = GD.Load<Material>("res://Art/Effects/Light.tres"), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        look.SetInstanceShaderParameter("shine", new Vector3(light.R, light.G, light.B));
        return look;
    }

    static ArrayMesh Sickle()
    {
        const int steps = 16;
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        for (int i = 0; i <= steps; i++)
        {
            float along = i / (float)steps * 2f - 1f, angle = along * 65f * Mathx.Rad, full = 1f - along * along;
            Vector3 front = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * 0.55f - Mathx.Ahead * 0.55f;
            void Corner(float ahead, float light) { tool.SetColor(new Color(light, light, light)); tool.AddVertex(front + Mathx.Ahead * ahead); }
            Corner(-0.34f * full, 0f);
            Corner(0f, 0.25f + 0.75f * full);
            Corner(0.05f * full, 0f);
        }
        for (int i = 0; i < steps; i++)
            for (int k = 0; k < 2; k++)
                foreach (int c in new[] { 0, 1, 3, 3, 1, 4 }) tool.AddIndex(i * 3 + k + c);
        return tool.Commit();
    }
}

/// The light something leaves behind on its way. It hangs on whatever flies.
public sealed partial class Wake : MeshInstance3D
{
    public Color Light = Colors.White;
    public float Wide = 0.5f, Lasts = 0.3f;

    readonly ImmediateMesh band = new();
    readonly List<(Vector3 at, float when)> been = new();

    public override void _Ready()
    {
        ProcessPriority = 1045; // after what it hangs on has moved
        TopLevel = true;
        GlobalTransform = Transform3D.Identity;
        Mesh = band;
        MaterialOverride = GD.Load<Material>("res://Art/Effects/Light.tres");
        CastShadow = ShadowCastingSetting.Off;
        CustomAabb = new Aabb(Vector3.One * -500f, Vector3.One * 1000f);
        SetInstanceShaderParameter("shine", new Vector3(Light.R, Light.G, Light.B));
    }

    public override void _Process(double delta)
    {
        Vector3 now = GetParent<Node3D>().GlobalPosition;
        if (been.Count == 0 || been[^1].at.DistanceTo(now) > 0.12f) been.Add((now, Clock.Now));
        been.RemoveAll(b => Clock.Now - b.when > Lasts);
        band.ClearSurfaces();
        Camera3D eye = GetViewport().GetCamera3D();
        if (been.Count < 2 || eye == null) return;
        band.SurfaceBegin(Mesh.PrimitiveType.TriangleStrip);
        for (int i = 0; i < been.Count; i++)
        {
            Vector3 at = been[i].at, way = been[Mathf.Min(i + 1, been.Count - 1)].at - been[Mathf.Max(i - 1, 0)].at;
            float left = Mathx.Clamp01(1f - (Clock.Now - been[i].when) / Lasts);
            Vector3 side = way.Cross(eye.GlobalPosition - at).Normalized() * (0.5f * Wide * left);
            var light = new Color(left, left, left);
            band.SurfaceSetColor(light); band.SurfaceAddVertex(at - side);
            band.SurfaceSetColor(light); band.SurfaceAddVertex(at + side);
        }
        band.SurfaceEnd();
    }
}
