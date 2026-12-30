using Godot;

namespace Unblessed;

/// The time of this picture, the same for everybody who asks. Session sets it before anything else moves.
public static class Clock
{
    public static float Now { get; private set; }
    public static float Delta { get; private set; }

    public static void Tick(double delta)
    {
        Delta = Mathf.Min((float)delta, 0.1f);
        Now += Delta;
    }
}
