using Godot;

namespace Unblessed;

/// The yellow part of a bar: it stays where the bar was before a loss, and then shrinks down to it.
public sealed class LossTrail
{
    const float Holds = 0.5f, Shrinks = 0.16f; // seconds
    const float Blow = 0.01f; // a loss of this share at once is a new one; less is a slow drain, which it follows

    public float Share { get; private set; } = 1f;

    float last = 1f, wait, pace;

    public void Follow(float now, float dt)
    {
        now = Mathx.Clamp01(now);
        if (last - now >= Blow || Share <= last && now < last) (wait, pace) = (Holds, 0f);
        last = now;
        if (Share <= now) { (Share, pace) = (now, 0f); return; }
        if ((wait -= dt) > 0f) return;
        Share = Mathx.Damp(Share, now, ref pace, Shrinks, dt);
        if (Share - now < 0.001f) (Share, pace) = (now, 0f);
    }
}
