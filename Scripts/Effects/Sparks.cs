using Godot;

namespace Unblessed;

/// Steel on steel or stone: glowing splinters, and a flash that lights what is around it.
public sealed partial class Sparks : Node3D
{
    const int Lamps = 4;
    static readonly Color glow = new(1f, 0.62f, 0.28f);
    static Sparks shared;

    readonly OmniLight3D[] lamps = new OmniLight3D[Lamps];
    readonly float[] strength = new float[Lamps], age = new float[Lamps];
    Motes splinters, rising, tinted;
    int next;

    static Sparks Here => IsInstanceValid(shared) ? shared : shared = Stage.Add(new Sparks());

    public override void _Ready()
    {
        AddChild(splinters = new Motes(260, true, Stage.Texture<Texture2D>("Spark")) { Gravity = 9.8f, Drag = 0.8f, Streak = 0.028f });
        AddChild(rising = new Motes(80, true, Stage.Texture<Texture2D>("Spark")) { Gravity = -0.15f, Drag = 0.3f });
        foreach (Motes motes in new[] { splinters, rising })
        {
            motes.Look.SetShaderParameter("tint", new Color(1f, 0.72f, 0.38f));
            motes.Look.SetShaderParameter("strength", 7f);
        }
        AddChild(tinted = new Motes(120, true, Stage.Texture<Texture2D>("Spark")) { Gravity = -0.15f, Drag = 0.3f });
        tinted.Look.SetShaderParameter("strength", 7f);
        tinted.Look.SetShaderParameter("cools", Vector3.One * 0.6f); // they keep their colour
        for (int i = 0; i < Lamps; i++) AddChild(lamps[i] = new OmniLight3D { OmniRange = 7f, OmniAttenuation = 2f, Visible = false });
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
        s.Flash(at + way * 0.25f, 14f * force, glow);
    }

    /// Light that bursts, in its own colour: no splinters.
    public static void Burst(Vector3 at, Vector3 way, float force, Color dye)
    {
        Sparks s = Here;
        for (int i = Mathf.RoundToInt(60f * force); i > 0; i--)
            s.tinted.Throw(at, (way.Normalized() * 0.6f + Chance.InSphere()) * Chance.Range(1f, 4.5f), Chance.Range(0.02f, 0.05f), Chance.Range(0.2f, 0.55f), dye);
        s.Flash(at + way.Normalized() * 0.25f, 14f * force, dye);
    }

    void Flash(Vector3 at, float bright, Color dye)
    {
        int k = next = (next + 1) % Lamps;
        lamps[k].GlobalPosition = at;
        lamps[k].LightColor = dye;
        lamps[k].LightEnergy = strength[k] = bright;
        lamps[k].Visible = true;
        age[k] = 0f;
    }

    /// One glowing crumb torn out of the ground.
    public static void Ember(Vector3 at, Vector3 speed, float size) => Here.splinters.Throw(at, speed, size, Chance.Range(0.3f, 0.8f));

    /// One that drifts up, from something that glows.
    public static void Rise(Vector3 at) => Drift(Here.rising, at, Colors.White);
    /// In this colour.
    public static void Rise(Vector3 at, Color dye) => Drift(Here.tinted, at, dye);
    static void Drift(Motes motes, Vector3 at, Color dye) =>
        motes.Throw(at, new Vector3(Chance.Range(-0.12f, 0.12f), Chance.Range(0.5f, 1.1f), Chance.Range(-0.12f, 0.12f)), Chance.Range(0.015f, 0.035f), Chance.Range(1.4f, 2.6f), dye);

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
