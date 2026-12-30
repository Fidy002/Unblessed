using Godot;

namespace Unblessed;

/// The camera on a rubber band: while an enemy holds the view it can be pulled aside a little, ever harder, and glides back.
public struct Elastic
{
    public const float Side = 13f, Tilt = 8f; // degrees it gives at most
    const float Give = 0.4f, Return = 5f;     // share of the pull that gets through, and how strongly it draws back

    const float AtEnd = 0.45f, Lapse = 0.12f; // share of the way out that counts as its end; seconds without a push that are forgiven, a mouse does not report with every picture

    Vector2 pull, pace;
    float lapse;
    /// Seconds he has kept pushing against the end of it. Letting up or steering back starts it anew.
    public float Strained { get; private set; }
    /// Degrees the view is pulled aside right now: to the right, and up.
    public Vector2 Off { get; private set; }

    public void Tick(Vector2 look, float dt)
    {
        bool out_ = new Vector2(pull.X / Side, pull.Y / Tilt).Length() > AtEnd, back = Mathx.Dot(look, pull) < 0f;
        lapse = out_ && !back && look.LengthSquared() > 1e-6f ? 0f : lapse + dt;
        Strained = back || lapse > Lapse ? 0f : Strained + dt;
        pull.X += Stretch(pull.X, look.X * Give, Side);
        pull.Y += Stretch(pull.Y, look.Y * Give, Tilt);
        pull *= Mathf.Exp(-Return * dt);
        Off = Mathx.Damp(Off, pull, ref pace, 0.07f, Mathf.Max(dt, 1e-5f));
    }

    /// The further it is pulled out already, the less it gives. Back towards the middle it is free.
    static float Stretch(float now, float by, float most)
    {
        float room = now * by > 0f ? Mathx.Clamp01(1f - Mathf.Abs(now) / most) : 1f;
        return Mathf.Clamp(now + by * room, -most, most) - now;
    }

    public void Release()
    {
        pull = pace = Off = Vector2.Zero;
        Strained = lapse = 0f;
    }
}
