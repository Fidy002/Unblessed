using Godot;

namespace Unblessed;

/// A candle as high as a house at the edge of the hill in the middle, one for each bell of the ring. From afar it shows which of them have rung.
public sealed partial class Votive : StaticBody3D
{
    Node3D flame;
    OmniLight3D light;
    float energy, lit; // 0 to 1
    bool burning;

    /// Whoever rings its bell sets it.
    public bool Burning
    {
        get => burning;
        set
        {
            if (burning == value) return;
            burning = value;
            SetProcess(true);
        }
    }

    public override void _Ready()
    {
        flame = GetNode<Node3D>("Flame");
        light = GetNode<OmniLight3D>("Light");
        energy = light.LightEnergy;
        Show(0f);
        SetProcess(burning);
    }

    public override void _Process(double delta)
    {
        lit = Mathf.MoveToward(lit, burning ? 1f : 0f, (float)delta / 2.5f);
        Show(lit);
        if (!burning && lit <= 0f) SetProcess(false);
    }

    void Show(float much)
    {
        flame.Visible = light.Visible = much > 0f;
        if (much <= 0f) return;
        float time = Time.GetTicksMsec() * 0.001f, flicker = Mathf.Sin(time * 7.3f) * 0.05f + Mathf.Sin(time * 11.9f + 1f) * 0.04f;
        float grown = Mathx.Smooth(0f, 1f, much);
        flame.Scale = new Vector3(grown, grown * (1f + flicker), grown);
        light.LightEnergy = energy * grown * (1f + flicker);
    }
}
