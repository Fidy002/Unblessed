using Godot;

namespace Unblessed;

/// How the ground turns into something else and back again, over time. Edit the files in Data/Grounds in the inspector: from left to right is
/// from the moment it reaches a place until it is gone there.
///   Sign: before something bursts out of the ground. It takes as long as that attack gives.
///   Burst: afterwards. Path: where an attack runs along a line. Wave: where a wave has run through.
[GlobalClass]
public sealed partial class GroundCourse : Resource
{
    /// Seconds all of it takes.
    [Export(PropertyHint.Range, "0.1,10")] public float Seconds = 2f;
    /// How far it has spread, as a share of its full width.
    [Export] public Curve Spread;
    /// How much of the ground it covers. It comes and goes along its own relief.
    [Export] public Curve Cover;
    /// How plainly its cracks are seen, also without the rest.
    [Export] public Curve Open;
    /// How much it glows.
    [Export] public Curve Glow;

    public Color At(float age) => new(Of(Spread, age), Of(Cover, age), Of(Open, age), Of(Glow, age));
    static float Of(Curve curve, float age) => curve?.Sample(age) ?? 1f;
}
