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

    /// Burns this strongly from now on.
    public float Strength { set => strength = value; }

    public override void _Ready()
    {
        strength = LightEnergy;
        casts = casting = ShadowEnabled;
        offset = GlobalPosition.X * 3.7f + GlobalPosition.Z;
    }

    public override void _Process(double delta)
    {
        Mood mood = Daylight.Instance?.Now;
        LightEnergy = (mood?.Fires ?? 1f) * Dim * strength * (1f + 0.2f * noise.GetNoise2D(Clock.Now * 2f, offset * 7f));
        if (mood != null && mood.FiresInHaze != inHaze) LightVolumetricFogEnergy = inHaze = mood.FiresInHaze;
        // Something always moves in its light, so every one of its shadows costs a thousand draws in every picture. In bright daylight nobody sees them.
        if (casts && mood != null && mood.Fires >= 0.6f != casting) ShadowEnabled = casting = !casting;
    }
}
