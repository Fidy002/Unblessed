using Godot;

namespace Unblessed;

/// A weapon with something on it that moves by itself, a ball on its chain, a string and an arrow, in the hands of anybody but a hero:
/// their movements are whole blows, so what the weapon does follows from how far the blow has got.
public sealed class Wielded
{
    // Shares of the windup: he has an arrow, it lies on the string, it is drawn.
    const float Taken = 0.2f, Strung = 0.36f, Drawn = 0.72f;
    const float Palm = 0.09f;

    public readonly HeldWeapon Held;
    readonly Joint draws; // the hand on the string

    WeaponType Type => Held.Type;
    float Scale => Held.Grip.Scale;
    public float Thick => Type.Thickness * Held.Grip.LocalScale.X;
    /// Metres from where it is held to its end. What it shoots is measured by the same.
    public float Length => (Type.Shot != null ? Type.Shot.Length * 1.5f : Type.Tip) * Scale;

    public Wielded(HeldWeapon held, Joint draws) { Held = held; this.draws = draws; }

    bool giant;
    /// Whoever holds it is a giant, and one ball is all he has: it is larger for his body than for a man's, and swings as if it weighed tons.
    public void Grow()
    {
        if (Held.Flail == null) return;
        giant = true;
        Held.Grip.LocalScale *= 1.45f;
        Held.Flail.Grow();
    }

    /// The same as a rigid thing: that is how it is looked up where its blows go.
    public Edge Stick(float longer = 1f)
    {
        Vector3 fist = Held.Grip.Position, along = Held.Along * Scale;
        return new Edge(fist + along * Type.Heel, fist + along * (Type.Tip * longer));
    }
    public Edge Now(float longer = 1f) => Held.Flail != null ? Held.Flail.Edge : Stick(longer);

    /// Once a picture, after whoever holds it has moved. time: since the blow began, below 0 if there is none. shoots: this blow is a shot.
    public void Step(float dt, float time, in AttackDef attack, bool shoots, Vector3 feet, Quaternion facing)
    {
        if (Held.Flail != null)
        {
            float end = attack.Windup + attack.Active, drag = 0f;
            // While he draws back it hangs from the haft and is only taken along. With a giant that is all there is to it.
            (float hangs, float from, float runsOut) = giant ? (0.12f, 0.68f, 0.7f) : (0.42f, 0.5f, 0.3f);
            if (time >= 0f)
                drag = time < end ? Mathx.Lerp(hangs, 1f, Mathx.Smooth(0f, 1f, Mathx.Inverse(attack.Windup * from, attack.Windup, time))) : Mathx.Smooth(1f, 0f, (time - end) / runsOut);
            // Only in a blow that takes long enough for it.
            bool whirls = attack.Heavy && attack.Windup > 1.6f && time > attack.Windup * 0.22f && time < attack.Windup * 0.7f;
            Held.Flail.Swing(dt, drag, whirls, feet, facing);
        }
        else if (Type.Hands == Hands.Bow) Bow(time, attack.Windup, shoots);
        else if (Type.Hands == Hands.Crossbow)
        {
            bool loaded = !shoots || time < attack.Windup;
            Held.Bend(loaded ? Held.Latch : null, loaded ? 1f : 0f, loaded ? 0f : Shiver(time - attack.Windup));
            Held.ShowArrow(loaded);
            Held.Lay(Held.Latch, Held.Grip.Forward);
        }
        Held.Show();
    }

    static float Shiver(float since) => 0.05f * Mathf.Exp(-11f * since) * Mathf.Cos(since * 95f);

    void Bow(float time, float windup, bool shoots)
    {
        bool draws = shoots && time >= 0f && time < windup;
        float share = draws ? time / Mathf.Max(windup, 0.01f) : 0f, pull = Mathx.Smooth(0f, 1f, Mathx.Inverse(Strung, Drawn, share));
        Vector3 aim = Held.Grip.Forward, up = Vector3.Up, thread = this.draws.Position + (Held.Grip.Position - this.draws.Position).Normalized() * (Palm * Scale);
        Held.Bend(draws && share > Strung ? thread : null, pull, shoots && time >= windup ? Shiver(time - windup) : 0f);
        Held.ShowArrow(draws && share > Taken);
        Held.Lay(thread, Mathx.Arc((up + aim * 0.4f).Normalized(), (Held.Grip.Position + up * (0.02f * Scale) - thread).Normalized(), Mathx.Smooth(0f, 1f, Mathx.Inverse(Taken, Strung, share))));
    }

    /// One of its arrows once more, to be sent off: the point ahead, its middle where the object is. share: of Length.
    public Node3D Copy(float share)
    {
        var root = new Node3D();
        if (Type.Shot == null) return root;
        float far = share * Length;
        Node3D it = Type.Shot.Arrow.Instantiate<Node3D>();
        root.AddChild(it);
        it.Transform = new Transform3D(Basis.FromScale(Vector3.One * (far / Type.Shot.Length)), Mathx.Ahead * (-0.5f * far));
        return root;
    }
}
