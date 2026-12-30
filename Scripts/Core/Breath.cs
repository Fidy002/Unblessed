using Godot;

namespace Unblessed;

/// Stamina. The last bit of it still pays for one whole move, but whoever empties it is spent:
/// no blow, roll, dash, climb or guard until a good part has come back.
public sealed class Breath
{
    /// The share that must have come back before a spent body obeys again.
    public const float Recovered = 0.35f;
    /// Seconds after a move until it comes back.
    public const float Pause = 0.7f;
    const float PerSecond = 40f, LongPause = 1f;

    float max = 100f;
    public float Max { get => max; set { max = value; Left = Mathf.Min(Left, max); } }
    public float Left { get; private set; } = 100f;
    public bool Spent { get; private set; }
    public bool Ready => !Spent && Left > 0f;

    float pause;

    public void Fill()
    {
        Left = Max;
        Spent = false;
        pause = 0f;
    }

    /// Some of it back at once.
    public void Give(float amount)
    {
        if (amount <= 0f) return;
        Left = Mathf.Min(Max, Left + amount);
        if (Left >= Max * Recovered) Spent = false;
    }

    /// Pays for a move. False if there is no breath for it; then nothing is taken.
    public bool Pay(float cost)
    {
        if (cost <= 0f) return true;
        if (!Ready) return false;
        Take(cost, Pause);
        return true;
    }

    /// Takes it, whether he likes it or not: blows on the shield, the burst into a sprint, seconds of hanging on a wall.
    public void Take(float amount, float wait)
    {
        Left = Mathf.Max(0f, Left - amount);
        pause = Mathf.Max(pause, wait);
        if (Left > 0f) return;
        if (!Spent) pause = Mathf.Max(pause, LongPause);
        Spent = true;
    }

    /// share: how fast it comes back, 1 for a body at ease.
    public void Tick(float dt, float share)
    {
        pause -= dt;
        if (pause > 0f || share <= 0f) return;
        Left = Mathf.Min(Max, Left + PerSecond * share * dt);
        if (Left >= Max * Recovered) Spent = false;
    }
}
