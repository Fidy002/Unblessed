using Godot;

namespace Unblessed;

/// What blood looks like everywhere: on the players, in the air, on the ground and on torn flesh. Data/Blood.tres is the one place to change it.
[GlobalClass]
public sealed partial class BloodLook : Resource
{
    /// Where it lies as a thin film. What is below shows through at its edges.
    [Export] public Color Thin = new(0.19f, 0.03f, 0.021f);
    /// Where it is thick or has clotted.
    [Export] public Color Thick = new(0.08f, 0.015f, 0.012f);
    /// How rough its surface is: 0 shines like lacquer, 1 is dull and dry.
    [Export(PropertyHint.Range, "0,1")] public float Rough = 0.52f;
    /// How strongly it mirrors the light. 0.5 is water.
    [Export(PropertyHint.Range, "0,1")] public float Shine = 0.35f;
    /// How much of the cloth or metal below still shows where it lies thin.
    [Export(PropertyHint.Range, "0,1")] public float Through = 0.6f;

    /// Seconds a piece of gut stays on somebody before it falls off, from and to.
    [Export] public Vector2 GutStays = new(8f, 15f);
    /// Seconds it then lies on the ground.
    [Export] public float GutLies = 8f;

    static BloodLook now;
    public static BloodLook Now => now ??= GD.Load<BloodLook>("res://Data/Blood.tres");

    /// For every material with blood on it.
    public void On(ShaderMaterial look)
    {
        look.SetShaderParameter("blood_fresh", Thin);
        look.SetShaderParameter("blood_thick", Thick);
        look.SetShaderParameter("blood_dull", Rough);
        look.SetShaderParameter("blood_shine", Shine);
        look.SetShaderParameter("blood_through", Through);
    }

    /// Between the two: 0 is thin, 1 is thick.
    public Color At(float thick) => Thin.SrgbToLinear().Lerp(Thick.SrgbToLinear(), thick).LinearToSrgb();

    /// What a picture whose mean colour is this must be multiplied by to look like it.
    public Color Over(Color painted, float thick)
    {
        Color wanted = At(thick).SrgbToLinear(), is_ = painted.SrgbToLinear();
        return new Color(wanted.R / is_.R, wanted.G / is_.G, wanted.B / is_.B).LinearToSrgb();
    }
}
