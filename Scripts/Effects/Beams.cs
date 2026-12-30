using Godot;

namespace Unblessed;

/// Rays of light over an arena, in moods that have them.
public sealed partial class Beams : GpuParticles3D
{
    public override void _Ready() => Visible = Daylight.Instance?.Mood.Beams ?? true;
}
