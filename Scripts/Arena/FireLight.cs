using Godot;

namespace Unblessed;

/// Makes a light breathe like a flame.
public sealed partial class FireLight : OmniLight3D
{
    static readonly FastNoiseLite noise = new() { NoiseType = FastNoiseLite.NoiseTypeEnum.Simplex, Frequency = 1f, FractalType = FastNoiseLite.FractalTypeEnum.None };

    /// 1 while it burns, 0 once it is out.
    public float Dim { get; set; } = 1f;
    float strength, offset;

    /// Burns this strongly from now on.
    public float Strength { set => strength = value; }

    public override void _Ready()
    {
        strength = LightEnergy;
        offset = GlobalPosition.X * 3.7f + GlobalPosition.Z;
    }

    public override void _Process(double delta) => LightEnergy = Dim * strength * (1f + 0.2f * noise.GetNoise2D(Clock.Now * 2f, offset * 7f));
}
