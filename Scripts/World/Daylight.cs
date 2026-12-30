using Godot;

namespace Unblessed;

/// Gives sun, sky, haze and picture what a Mood says. A biome sets Here to its own mood while the player is in it; the light then goes over to it slowly.
/// To try another hour: start with -- --mood=Dawn, or set Mood in Daylight.tscn.
public sealed partial class Daylight : Node3D
{
    const float Takes = 4f; // seconds from one mood to the next

    [Export] public Mood Mood;

    public static Daylight Instance { get; private set; }

    /// What holds where the player is. Null: what holds everywhere.
    public Mood Here
    {
        get => here;
        set
        {
            if (here == value) return;
            here = value;
            before.Mix(now, now, 0f);
            gone = 0f;
        }
    }
    /// The mood that holds has been mixed anew, a little different than before: it is taken on at once.
    public void Again() { if (gone >= 1f) { now.Mix(here ?? Mood, here ?? Mood, 0f); Apply(); } }
    /// As it is at this moment. Fires look at it.
    public Mood Now => now;

    readonly Mood now = new(), before = new();
    Mood here;
    float gone = 1f;
    DirectionalLight3D sun;
    Environment air;
    ShaderMaterial sky, corners;

    public override void _EnterTree() => Instance = this;
    public override void _ExitTree() { if (Instance == this) Instance = null; }

    public override void _Ready()
    {
        foreach (string order in OS.GetCmdlineUserArgs())
            if (order.StartsWith("--mood=") && GD.Load<Mood>($"res://Data/Moods/{order["--mood=".Length..]}.tres") is Mood asked) Mood = asked;
        sun = GetNode<DirectionalLight3D>("Sun");
        air = GetNode<WorldEnvironment>("Sky").Environment;
        sky = (ShaderMaterial)air.Sky.SkyMaterial;
        corners = (ShaderMaterial)GetNode<ColorRect>("Lens/Corners").Material;

        float height = Mathf.DegToRad(Mood.Height), from = Mathf.DegToRad(Mood.From);
        var towards = new Vector3(-Mathf.Sin(from) * Mathf.Cos(height), Mathf.Sin(height), Mathf.Cos(from) * Mathf.Cos(height));
        sun.LookAtFromPosition(Vector3.Up * 30f, Vector3.Up * 30f - towards, Vector3.Up);
        RenderingServer.GlobalShaderParameterSet("sun_way", towards);
        now.Mix(Mood, Mood, 0f);
        Apply();
    }

    public override void _Process(double delta)
    {
        if (gone >= 1f) return;
        gone = Loading.Runs ? 1f : Mathf.Min(gone + (float)delta / Takes, 1f); // nobody sees it
        now.Mix(before, here ?? Mood, Mathf.SmoothStep(0f, 1f, gone));
        Apply();
    }

    void Apply()
    {
        sun.LightColor = now.Sun;
        sun.LightEnergy = now.Strength;
        sun.ShadowOpacity = now.ShadowDepth;

        sky.SetShaderParameter("zenith", now.Zenith);
        sky.SetShaderParameter("cold", now.Horizon);
        sky.SetShaderParameter("glow", now.Glow);
        sky.SetShaderParameter("core", now.Core);
        sky.SetShaderParameter("halo", now.Halo);
        sky.SetShaderParameter("disc", now.Disc);
        sky.SetShaderParameter("cloud", now.Cloud);
        sky.SetShaderParameter("cloud_shade", now.CloudShade);
        sky.SetShaderParameter("cloud_depth", now.CloudDepth);
        sky.SetShaderParameter("lit", now.CloudEdge);
        sky.SetShaderParameter("cover", now.Cover);
        sky.SetShaderParameter("haze", now.Haze);
        sky.SetShaderParameter("fill_above", now.FromAbove);
        sky.SetShaderParameter("fill_side", now.FromAside);
        sky.SetShaderParameter("fill_below", now.FromBelow);

        air.FogLightColor = now.Haze;
        air.FogDepthBegin = now.HazeFrom;
        air.FogDepthEnd = now.HazeFull;
        air.FogDensity = now.HazeMost;
        air.VolumetricFogDensity = now.Dust;
        air.VolumetricFogAlbedo = now.DustColour;
        RenderingServer.GlobalShaderParameterSet("mist_share", now.Mist);

        air.TonemapExposure = now.Exposure;
        air.AdjustmentContrast = now.Contrast;
        air.AdjustmentSaturation = now.Saturation;
        air.GlowIntensity = now.Bloom;
        air.GlowHdrThreshold = now.BloomFrom;
        corners.SetShaderParameter("strength", now.Corners);
    }
}
