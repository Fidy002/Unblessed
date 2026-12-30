using Godot;

namespace Unblessed;

/// How close a body is to being stunned. Blows fill it, a while without any lets it drain. Full means: on the knees.
public sealed class Daze
{
    const float Hold = 3f, Drain = 0.12f; // seconds before it drains, and the share it then loses each second

    public float Limit = 100f;
    /// 0 to 1.
    public float Share => Mathx.Clamp01(value / Limit);

    float value, hold;

    public void Clear() => value = 0f;

    /// True if this was the blow that did it. It then starts again from nothing.
    public bool Add(float amount)
    {
        value += amount;
        hold = Hold;
        if (value < Limit) return false;
        value = 0f;
        return true;
    }

    public void Tick(float dt)
    {
        hold -= dt;
        if (hold <= 0f) value = Mathf.Max(0f, value - Limit * Drain * dt);
    }
}
