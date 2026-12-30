using Godot;

namespace Unblessed;

/// Makes a light breathe like a flame. By day it counts for less, and only a little of it hangs in the haze: a large fire would veil everything around it.
public sealed partial class FireLight : OmniLight3D
{
    static readonly FastNoiseLite noise = new() { NoiseType = FastNoiseLite.NoiseTypeEnum.Simplex, Frequency = 1f, FractalType = FastNoiseLite.FractalTypeEnum.None };

    /// 1 while it burns, 0 once it is out.
    public float Dim { get; set; } = 1f;
    float strength, offset, inHaze = 1f;
    bool casts, casting;
    int far; // pictures until it asks again

    /// Burns this strongly from now on.
    public float Strength { set => strength = value; }

    public override void _Ready()
    {
        strength = LightEnergy * (!Blocks.On ? 1f : OmniRange > 30f ? 0.2f : 0.35f); // meant for dark stone: white blocks would burn out in it
        casts = casting = ShadowEnabled;
        offset = GlobalPosition.X * 3.7f + GlobalPosition.Z;
    }

    public override void _Process(double delta)
    {
        // Where it is faded out nobody sees it breathe. There are hundreds in the land.
        if (far > 0) { far--; return; }
        if (DistanceFadeEnabled && GetViewport().GetCamera3D() is Camera3D eye)
        {
            float gone = DistanceFadeBegin + DistanceFadeLength + 5f;
            if (eye.GlobalPosition.DistanceSquaredTo(GlobalPosition) > gone * gone) far = 12;
        }
        Mood mood = Daylight.Instance?.Now;
        LightEnergy = (mood?.Fires ?? 1f) * Dim * strength * (1f + 0.2f * noise.GetNoise2D(Clock.Now * 2f, offset * 7f));
        if (mood != null && mood.FiresInHaze != inHaze) LightVolumetricFogEnergy = inHaze = mood.FiresInHaze;
        // Something always moves in its light, so every one of its shadows costs a thousand draws in every picture. In bright daylight nobody sees them.
        if (casts && mood != null && mood.Fires >= 0.6f != casting) ShadowEnabled = casting = !casting;
    }
}
