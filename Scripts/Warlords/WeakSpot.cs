using Godot;

namespace Unblessed;

/// The light in the belly of a stunned warlord: strike here.
public sealed partial class WeakSpot : Node3D
{
    const float Bright = 6f, Nearer = 0.55f, Size = 4.4f; // metres towards the eye, so that neither chains nor cloth hide it

    readonly OmniLight3D lamp = new() { LightColor = new Color(1f, 0.45f, 0.15f), OmniRange = 4f * Size * 0.7f, Visible = false };
    Motes glow;
    float share, pace, owed;

    public override void _Ready()
    {
        TopLevel = true;
        AddChild(lamp);
        AddChild(glow = new Motes(40, true, Stage.Texture<Texture2D>("Spark")));
        glow.TopLevel = true;
        glow.Look.SetShaderParameter("tint", new Color(1f, 0.42f, 0.12f));
        glow.Look.SetShaderParameter("strength", 1.8f);
    }

    public void Step(float dt, Vector3 at, bool on)
    {
        share = Mathx.Damp(share, on ? 1f : 0f, ref pace, on ? 0.2f : 0.08f, dt);
        lamp.Visible = share > 0.01f;
        lamp.LightEnergy = Bright * share * (0.75f + 0.25f * Mathf.Sin(Clock.Now * 7f));
        lamp.GlobalPosition = at;
        if (!on || GetViewport().GetCamera3D() is not Camera3D eye) return;
        Vector3 near = at.MoveToward(eye.GlobalPosition, Nearer * Size * 0.5f);
        for (owed += 14f * dt; owed >= 1f; owed--) glow.Throw(near + Chance.InSphere() * 0.1f, Vector3.Zero, Chance.Range(0.32f, 0.6f) * Size * 0.6f, Chance.Range(0.35f, 0.6f));
    }
}
