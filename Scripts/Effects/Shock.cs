using System;
using Godot;

namespace Unblessed;

/// What a warlord's light is made of. Both brighter than white.
public readonly record struct Shine(Color Core, Color Rim);

/// A circle on the ground: a warning that fills up until it bursts, or the front of a wave that runs outwards.
public sealed partial class Omen : Node3D
{
    static BoxMesh box;
    static CylinderMesh tube;

    readonly MeshInstance3D ground, fringe;
    readonly ShaderMaterial below = new() { Shader = GD.Load<Shader>("res://Art/Shaders/omen_ground.gdshader") }, above = new() { Shader = GD.Load<Shader>("res://Art/Shaders/omen_fringe.gdshader") };

    public Omen()
    {
        box ??= new BoxMesh { Size = Vector3.One };
        tube ??= new CylinderMesh { TopRadius = 1f, BottomRadius = 1f, Height = 1f, CapTop = false, CapBottom = false, RadialSegments = 96, Rings = 1 };
        AddChild(ground = new MeshInstance3D { Mesh = box, MaterialOverride = below, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        AddChild(fringe = new MeshInstance3D { Mesh = tube, MaterialOverride = above, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        var pattern = Stage.Texture<Texture2D>("OmenPattern");
        below.SetShaderParameter("pattern", pattern);
        above.SetShaderParameter("pattern", pattern);
        Visible = false;
    }

    /// edge: metres. share: how far the fuse has burnt; below 0 it is a wave. behind: how deep that glows. high: of the flames along the edge.
    public void Show(Vector3 at, float edge, float share, float behind, float high, in Shine shine, float strength)
    {
        Visible = true;
        GlobalPosition = at;
        ground.Scale = new Vector3(2f * edge + 0.1f, 2.4f, 2f * edge + 0.1f);
        fringe.Scale = new Vector3(edge, high, edge);
        fringe.Position = Vector3.Up * (high * 0.5f);
        foreach (ShaderMaterial m in new[] { below, above })
        {
            m.SetShaderParameter("middle", at);
            m.SetShaderParameter("edge", edge);
            m.SetShaderParameter("share", share);
            m.SetShaderParameter("behind", behind);
            m.SetShaderParameter("strength", strength);
            m.SetShaderParameter("core", new Vector3(shine.Core.R, shine.Core.G, shine.Core.B));
            m.SetShaderParameter("rim", new Vector3(shine.Rim.R, shine.Rim.G, shine.Rim.B));
        }
    }
}

/// A wave that runs out over the ground from where a mighty blow has landed. It hurts where its bright front is,
/// and only there: whoever jumps over it is safe. Every machine shows it, and judges it for its own player.
public sealed partial class Shock : Node3D
{
    const float Speed = 15f, High = 0.55f, Behind = 1.1f; // metres per second; how high it stands; how deep it glows

    Omen omen;
    Shine shine;
    Action<Shock> passes;
    float reach, front, before, left = 1f, sparks, dust;

    /// passes: called for every picture while it runs.
    public static void Send(Vector3 at, float reach, in Shine shine, Action<Shock> passes)
    {
        if (Floor.Under(at, 1.5f, 3f, out float ground)) at.Y = ground;
        var shock = Stage.Add(new Shock { reach = reach, shine = shine, passes = passes });
        shock.GlobalPosition = at;
        shock.AddChild(shock.omen = new Omen());
        Dust.Burst(at, 1.2f);
    }

    /// Whether its front has just run through someone standing there, so wide around his middle.
    public bool Touches(Vector3 feet, float width)
    {
        float away = (feet - GlobalPosition).Flat().Length();
        if (away - width > front || away + width < before) return false;
        // What counts is how high he is above the ground.
        if (!Floor.Under(feet, 0.6f, 6f, out float ground)) return feet.Y - GlobalPosition.Y is >= -1f and <= High * 0.8f;
        return feet.Y - ground <= High * 0.8f && Mathf.Abs(ground - GlobalPosition.Y) < 1f + 0.6f * away;
    }

    public override void _Process(double delta)
    {
        float dt = Clock.Delta;
        before = front;
        front = Mathf.Min(reach, front + Speed * dt);
        omen.Show(GlobalPosition, Mathf.Max(front, 0.05f), -1f, Behind, High, shine, left);
        if (before >= reach)
        {
            left *= Mathf.Exp(-9f * dt);
            if (left < 0.02f) QueueFree();
            return;
        }
        passes?.Invoke(this);
        // The longer the front, the more it tears out of the ground.
        for (sparks += front * 14f * dt; sparks >= 1f; sparks--) Sparks.Ember(Somewhere(out Vector3 way), way * 3f + Vector3.Up * Chance.Range(1.5f, 4.5f), Chance.Range(0.014f, 0.034f));
        for (dust += front * 8f * dt; dust >= 1f; dust--) Dust.Puff(Somewhere(out Vector3 way), way * 2.4f + Vector3.Up * Chance.Range(0.5f, 1.4f), Chance.Range(0.5f, 1.1f));
    }

    /// A place on its front. way: outwards.
    Vector3 Somewhere(out Vector3 way)
    {
        way = Mathx.Way(Chance.Range(0f, 360f));
        return GlobalPosition + way * front + Vector3.Up * 0.05f;
    }
}
