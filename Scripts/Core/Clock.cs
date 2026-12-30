using Godot;

namespace Unblessed;

/// The time of this picture, the same for everybody who asks. Session sets it before anything else moves.
public static class Clock
{
    public static float Now { get; private set; }
    public static float Delta { get; private set; }
    /// Seconds of the real world since the last picture, also while the game stands still. For the interface.
    public static float Real { get; private set; }
    static ulong last;

    public static void Tick(double delta)
    {
        Delta = Mathf.Min((float)delta, 0.1f);
        Now += Delta;
        ulong now = Time.GetTicksUsec();
        Real = Mathf.Clamp((now - last) * 1e-6f, 1e-5f, 0.1f);
        last = now;
    }
}
