using Godot;

namespace Unblessed;

/// An hour of the day: sun, sky, haze and how the picture is developed. What a file leaves out is as at noon, so the mood of a biome only names what is different there.
[GlobalClass]
public sealed partial class Mood : Resource
{
    [ExportGroup("Sun")]
    /// Degrees above the horizon, and where it comes from. The same everywhere in a land: a biome cannot change these two.
    [Export(PropertyHint.Range, "5,85")] public float Height = 48f;
    [Export(PropertyHint.Range, "0,360")] public float From = 75f;
    [Export] public Color Sun = new(1f, 0.95f, 0.87f);
    [Export] public float Strength = 2f;
    [Export(PropertyHint.Range, "0,1")] public float ShadowDepth = 0.9f;

    [ExportGroup("Light in the shadows")]
    [Export] public Color FromAbove = new(0.62f, 0.72f, 0.86f);
    [Export] public Color FromAside = new(0.62f, 0.66f, 0.72f);
    [Export] public Color FromBelow = new(0.42f, 0.39f, 0.34f);

    [ExportGroup("Sky")]
    [Export] public Color Zenith = new(0.2f, 0.37f, 0.62f);
    [Export] public Color Horizon = new(0.58f, 0.7f, 0.84f);
    /// Beyond 1 they glow: along the horizon below the sun, close to it, and around the sun itself.
    [Export] public Vector3 Glow, Core;
    [Export] public Vector3 Halo = new(0.35f, 0.32f, 0.26f);
    [Export] public Vector3 Disc = new(12f, 10.5f, 8f);
    [Export] public Color Cloud = new(0.93f, 0.94f, 0.96f);
    [Export] public Color CloudShade = new(0.62f, 0.67f, 0.74f);
    [Export] public Vector3 CloudEdge = new(0.15f, 0.13f, 0.1f);
    [Export(PropertyHint.Range, "0,1")] public float Cover = 0.5f;
    /// How far the clouds straight above take on the colour of the sky.
    [Export(PropertyHint.Range, "0,1")] public float CloudDepth = 0.15f;

    [ExportGroup("Haze")]
    [Export] public Color Haze = new(0.6f, 0.68f, 0.76f);
    [Export] public float HazeFrom = 70f, HazeFull = 650f; // metres
    [Export(PropertyHint.Range, "0,1")] public float HazeMost = 0.85f;
    /// What hangs in the air near by and catches the light, per metre.
    [Export] public float Dust = 0.0008f;
    [Export] public Color DustColour = new(0.9f, 0.93f, 1f);
    /// Of the mist on the ground.
    [Export(PropertyHint.Range, "0,2")] public float Mist = 0.3f;
    /// Rays of light over an arena. They are drawn for a low sun.
    [Export] public bool Beams;

    [ExportGroup("Fire")]
    /// How strongly fires light what is around them, and the haze.
    [Export] public float Fires = 0.25f;
    [Export] public float FiresInHaze = 0.1f;

    [ExportGroup("Picture")]
    [Export] public float Exposure = 1f;
    [Export] public float Contrast = 1.06f;
    [Export] public float Saturation = 1.04f;
    [Export] public float Bloom = 0.3f;
    /// Only what is brighter than this shines beyond its edges.
    [Export] public float BloomFrom = 1.8f;
    [Export] public float Corners = 0.14f;

    /// Between two moods, all but the way of the sun and the beams.
    public void Mix(Mood a, Mood b, float t)
    {
        float F(float x, float y) => Mathf.Lerp(x, y, t);
        Sun = a.Sun.Lerp(b.Sun, t);
        Strength = F(a.Strength, b.Strength);
        ShadowDepth = F(a.ShadowDepth, b.ShadowDepth);
        FromAbove = a.FromAbove.Lerp(b.FromAbove, t);
        FromAside = a.FromAside.Lerp(b.FromAside, t);
        FromBelow = a.FromBelow.Lerp(b.FromBelow, t);
        Zenith = a.Zenith.Lerp(b.Zenith, t);
        Horizon = a.Horizon.Lerp(b.Horizon, t);
        Glow = a.Glow.Lerp(b.Glow, t);
        Core = a.Core.Lerp(b.Core, t);
        Halo = a.Halo.Lerp(b.Halo, t);
        Disc = a.Disc.Lerp(b.Disc, t);
        Cloud = a.Cloud.Lerp(b.Cloud, t);
        CloudShade = a.CloudShade.Lerp(b.CloudShade, t);
        CloudEdge = a.CloudEdge.Lerp(b.CloudEdge, t);
        Cover = F(a.Cover, b.Cover);
        CloudDepth = F(a.CloudDepth, b.CloudDepth);
        Haze = a.Haze.Lerp(b.Haze, t);
        HazeFrom = F(a.HazeFrom, b.HazeFrom);
        HazeFull = F(a.HazeFull, b.HazeFull);
        HazeMost = F(a.HazeMost, b.HazeMost);
        Dust = F(a.Dust, b.Dust);
        DustColour = a.DustColour.Lerp(b.DustColour, t);
        Mist = F(a.Mist, b.Mist);
        Fires = F(a.Fires, b.Fires);
        FiresInHaze = F(a.FiresInHaze, b.FiresInHaze);
        Exposure = F(a.Exposure, b.Exposure);
        Contrast = F(a.Contrast, b.Contrast);
        Saturation = F(a.Saturation, b.Saturation);
        Bloom = F(a.Bloom, b.Bloom);
        BloomFrom = F(a.BloomFrom, b.BloomFrom);
        Corners = F(a.Corners, b.Corners);
    }
}
