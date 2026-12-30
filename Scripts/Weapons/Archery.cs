using Godot;

namespace Unblessed;

/// How somebody shoots a bow, without a clip: side on to his foe, the left arm where he aims, the right hand over his shoulder for
/// an arrow, onto the string and back to his cheek. Legs and hips keep doing whatever they did. Everything is eased in and
/// out on top of the pose the clips give, so he can walk, jump and be struck meanwhile.
public sealed class Archery : Stance
{
    const float Twist = 58f; // degrees his chest turns side on
    const float Cant = 12f; // degrees the bow leans, as archers hold it

    float hand, handPace, pull, pullPace;

    public Archery(Figure body) : base(body) { }

    public override void Apply(float dt, HeldWeapon bow, Vector3 aim)
    {
        time += dt;
        since += dt;
        weight = Mathx.Damp(weight, on ? 1f : 0f, ref weightPace, on ? 0.075f : 0.13f, dt);
        bool strung = on && !loosed;
        hand = Mathx.Damp(hand, strung || on && since < 0.16f ? 1f : 0f, ref handPace, strung ? 0.06f : 0.12f, dt);
        float reached = strung ? Mathx.Smooth(0f, 1f, (time - nock) / draw) : 0f;
        pull = strung ? Mathx.Damp(pull, reached, ref pullPace, 0.03f, dt) : 0f;
        if (!strung) pullPace = 0f;

        if (weight < 0.002f)
        {
            bow.ShowArrow(false);
            bow.Bend(null, 0f, 0f);
            From = bow.Grip.Position;
            return;
        }

        Vector3 up = Vector3.Up;
        aim = Face(dt, aim, Twist, weight, out Vector3 side);
        Vector3 flat = Mathx.Cross(side, up);

        // The left arm, nearly straight. It gives a little when the string lets go.
        float jolt = loosed ? Mathf.Exp(-9f * since) * Mathf.Sin(Mathf.Min(since * 22f, 6f)) * 0.05f : 0f;
        Vector3 fist = left.Upper.Position + aim * (left.Length * Mathx.Lerp(0.86f, 0.97f, pull) + jolt) - side * 0.02f;
        TwoBone.Bend(left.Upper, left.Lower, left.Hand, fist, -side * 0.7f - up * 0.7f, weight);
        Turn(left.Hand, bow.Grip, Mathx.Look(aim, Mathx.Turn(-Cant, aim) * up), weight);

        // The right hand: behind the shoulder, to the string, to the cheek.
        Vector3 grip = bow.Grip.Position, slack = grip - aim * Mathf.Max(bow.Brace, 0.12f);
        Vector3 cheek = head.Position + aim * 0.05f + side * 0.09f - up * 0.02f;
        // On the line of the shot, however tall he is.
        cheek = grip + aim * Mathx.Dot(cheek - grip, aim) + Mathx.OnPlane(cheek - grip, aim) * 0.35f;
        Vector3 behind = right.Upper.Position + up * 0.2f - flat * 0.16f + side * 0.02f;
        float fetch = Mathx.Smooth(0f, 1f, Mathx.Inverse(0.42f, 1f, time / nock));
        Vector3 arc = up * (0.12f * Mathf.Sin(fetch * Mathf.Pi)); // over the shoulder, not through it
        Vector3 fingers = strung ? Mathx.Lerp(Mathx.Lerp(behind, slack, fetch) + arc, cheek, pull) : cheek - aim * 0.1f + side * 0.05f;
        const float palm = 0.09f; // metres from the wrist to where the fingers hold the string
        TwoBone.Bend(right.Upper, right.Lower, right.Hand, fingers - aim * palm, side * 0.55f + up * Mathx.Lerp(-0.1f, 0.35f, pull) - aim * 0.7f, hand);
        right.Hand.Rotation = Blend(right.Hand.Rotation, Mathx.Look(-side, aim) * right.Palm, hand * (strung ? fetch : 1f));

        Vector3 thread = right.Hand.Position + aim * palm;
        bow.Bend(strung && fetch > 0.94f ? thread : null, pull * weight, loosed ? 0.05f * Mathf.Exp(-11f * since) * Mathf.Cos(since * 95f) : 0f);
        bow.ShowArrow(strung && time > nock * 0.4f);
        // Out of the quiver it stands upright, on the string it lies on the fist.
        bow.Lay(thread, Mathx.Arc((up + aim * 0.4f).Normalized(), (grip + up * 0.02f - thread).Normalized(), fetch));
        From = grip + aim * 0.15f + up * 0.02f;
    }
}
