using Godot;

namespace Unblessed;

/// A blow goes through a body: the trunk is thrown the way it came, the head and arms lag behind, and it all swings
/// back past the middle once or twice before it settles. Lies on top of whatever the clips are doing.
public sealed class Recoil
{
    const float Pace = 10.5f, Damping = 0.3f;

    readonly Joint[] spine, arms;
    readonly Joint head;
    Vector3 lean, speed; // an axis in the world, as long as the angle in degrees

    public Recoil(Joint[] spine, Joint head, params Joint[] arms)
    {
        this.spine = spine;
        this.head = head;
        this.arms = arms;
    }

    /// away: where the blow drives it. degrees: about how far the trunk gives.
    public void Hit(Vector3 away, float degrees)
    {
        away.Y = 0f;
        if (away.LengthSquared() < 0.0001f) return;
        speed += Mathx.Cross(Vector3.Up, away.Normalized()) * (degrees * Pace * 1.5f);
        speed = Mathx.Clamp(speed, 48f * Pace * 1.5f); // many blows at once do not break its back
    }

    public void Apply(float dt)
    {
        if (lean.LengthSquared() + speed.LengthSquared() < 0.01f) { lean = speed = Vector3.Zero; return; }
        for (float left = Mathf.Min(dt, 0.1f); left > 0f; left -= 0.008f)
        {
            float step = Mathf.Min(left, 0.008f);
            speed -= (lean * (Pace * Pace) + speed * (2f * Damping * Pace)) * step;
            lean += speed * step;
        }
        Quaternion each = Turn(lean / spine.Length), lag = Turn(-speed * 0.055f);
        foreach (Joint bone in spine) bone.Rotation = each * bone.Rotation;
        head.Rotation = lag * head.Rotation;
        foreach (Joint arm in arms) arm.Rotation = lag * arm.Rotation;
    }

    static Quaternion Turn(Vector3 by) => Mathx.Turn(by.Length(), by);
}
