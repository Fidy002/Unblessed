using Godot;

namespace Unblessed;

/// Steel on steel or stone: glowing splinters, and a flash that lights what is around it.
public sealed partial class Sparks : Node3D
{
    const int Lamps = 4;
    static Sparks shared;

    readonly OmniLight3D[] lamps = new OmniLight3D[Lamps];
    readonly float[] strength = new float[Lamps], age = new float[Lamps];
    Motes splinters;
    int next;

    static Sparks Here => IsInstanceValid(shared) ? shared : shared = Stage.Add(new Sparks());

    public override void _Ready()
    {
        AddChild(splinters = new Motes(260, true, Stage.Texture<Texture2D>("Spark")) { Gravity = 9.8f, Drag = 0.8f, Streak = 0.028f });
        var look = (ShaderMaterial)((QuadMesh)splinters.Multimesh.Mesh).Material;
        look.SetShaderParameter("tint", new Color(1f, 0.72f, 0.38f));
        look.SetShaderParameter("strength", 7f);
        for (int i = 0; i < Lamps; i++) AddChild(lamps[i] = new OmniLight3D { LightColor = new Color(1f, 0.62f, 0.28f), OmniRange = 7f, OmniAttenuation = 2f, Visible = false });
    }

    /// way: where most of them fly. force: 0.4 for a tap, 1 for a heavy blow.
    public static void Burst(Vector3 at, Vector3 way, float force)
    {
        Sparks s = Here;
        way = way.Normalized();
        for (int i = Mathf.RoundToInt(Mathx.Lerp(8f, 46f, force)); i > 0; i--)
        {
            Vector3 off = Chance.InSphere();
            s.splinters.Throw(at + off * 0.05f, (way * Chance.Range(0.4f, 1f) + off * 0.75f + Vector3.Up * 0.25f) * (Chance.Range(2.5f, 8f) * Mathx.Lerp(0.7f, 1.15f, force)), Chance.Range(0.012f, 0.032f), Chance.Range(0.25f, 0.95f));
        }
        int k = s.next = (s.next + 1) % Lamps;
        s.lamps[k].GlobalPosition = at + way * 0.25f;
        s.strength[k] = 14f * force;
        s.age[k] = 0f;
        s.lamps[k].LightEnergy = s.strength[k];
        s.lamps[k].Visible = true;
    }

    /// One glowing crumb torn out of the ground.
    public static void Ember(Vector3 at, Vector3 speed, float size) => Here.splinters.Throw(at, speed, size, Chance.Range(0.3f, 0.8f));

    public override void _Process(double delta)
    {
        for (int i = 0; i < Lamps; i++)
        {
            if (!lamps[i].Visible) continue;
            float left = 1f - (age[i] += Clock.Delta) / 0.16f;
            if (left <= 0f) lamps[i].Visible = false;
            else lamps[i].LightEnergy = strength[i] * left * left;
        }
    }
}
