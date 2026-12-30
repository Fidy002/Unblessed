using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// Shows exactly what a blade has cut through: a band from its heel to its tip, drawn from the same edges BladeTrace
/// judges hits by. Where there is no light, there was no blade.
public sealed partial class BladeTrail : MeshInstance3D
{
    struct Rib { public Edge Edge; public float Age, Light; }

    const float Turn = 6f; // degrees between two ribs, so the arc stays round

    readonly List<Rib> ribs = new();
    readonly ImmediateMesh band = new();
    readonly float life;
    Color tint;
    public Color Tint { set => tint = value; }

    public BladeTrail() : this(Colors.White, 0.2f) { }
    /// life: seconds until the light is gone.
    public BladeTrail(Color tint, float life)
    {
        this.tint = tint;
        this.life = life;
        Mesh = band;
        TopLevel = true;
        CastShadow = ShadowCastingSetting.Off;
        MaterialOverride = GD.Load<Material>("res://Art/Effects/Slash.tres");
        CustomAabb = new Aabb(Vector3.One * -500f, Vector3.One * 1000f);
    }

    /// light: how much of it can be seen, 1 for a cutting blade.
    public void Add(BladeTrace blade, float light, float dt) => Add(blade.Last, blade.Now, light, dt);

    /// A stab moves along itself and would leave nothing but a line. So its point draws a band as wide as it cuts.
    public void AddStab(BladeTrace blade, float width, float light, float dt)
    {
        Vector3 side = Mathx.Cross(Vector3.Up, blade.Now.Tip - blade.Now.Heel).Normalized() * width;
        Add(new Edge(blade.Last.Tip - side, blade.Last.Tip + side), new Edge(blade.Now.Tip - side, blade.Now.Tip + side), light, dt);
    }

    void Add(in Edge last, in Edge now, float light, float dt)
    {
        float before = ribs.Count > 0 ? ribs[^1].Light : 0f;
        if (light <= 0f && before <= 0f) return;
        int steps = Mathf.Clamp(Mathf.CeilToInt(Mathx.Angle(last.Tip - last.Heel, now.Tip - now.Heel) / Turn), 1, 24);
        ribs.Add(new Rib { Edge = last, Light = before, Age = dt });
        for (int i = 1; i <= steps; i++)
        {
            float t = i / (float)steps;
            ribs.Add(new Rib { Edge = Edge.Between(last, now, t), Light = Mathf.Lerp(before, light, t), Age = (1f - t) * dt });
        }
    }

    /// Once a picture, after the body has moved.
    public void Draw(float dt)
    {
        for (int i = 0; i < ribs.Count; i++) { Rib rib = ribs[i]; rib.Age += dt; ribs[i] = rib; }
        ribs.RemoveAll(r => r.Age > life);
        band.ClearSurfaces();
        if (ribs.Count < 2) return;
        band.SurfaceBegin(Mesh.PrimitiveType.TriangleStrip);
        foreach (Rib rib in ribs)
        {
            float left = Mathx.Clamp01(1f - rib.Age / life);
            Color color = tint * (rib.Light * left * left);
            color.A = 1f;
            band.SurfaceSetColor(color);
            band.SurfaceSetUV(new Vector2(1f - left, 1f));
            band.SurfaceAddVertex(rib.Edge.Heel);
            band.SurfaceSetColor(color);
            band.SurfaceSetUV(new Vector2(1f - left, 0f));
            band.SurfaceAddVertex(rib.Edge.Tip);
        }
        band.SurfaceEnd();
    }
}
