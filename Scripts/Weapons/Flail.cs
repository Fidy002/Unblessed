using System.Linq;
using Godot;

namespace Unblessed;

/// The ball of a morning star and its chain. It is a real weight all the time: it hangs, swings and is swung. In a blow the haft
/// drags it along, so it first stays behind, then comes round faster than the hand and flies on past it before it falls back.
/// How hard the haft drags is set by the timeline of the blow, so that the ball is in front of him when the blow has to land.
public sealed class Flail
{
    const float Heavy = 14f; // metres per second squared it falls with
    const float Drag = 19f; // how hard the haft takes it along at the height of a blow. Less: it comes later and flies on further
    const float Calm = 0.3f; // how soon it stops swinging around the haft. 1: at once
    const float WhirlSpeed = 15f; // radians per second
    const float Low = 0.12f; // metres of its middle above the ground it lies on
    const int Links = 10;

    /// How it behaves. Giant: a ball as heavy as a boulder. It comes round late, flies on far, turns slowly over the head, and lies where it fell.
    readonly record struct Nature(float Drag, float Calm, float WhirlSpeed, float Air, float Loose, float Rub, float Ball);
    static readonly Nature Usual = new(Drag, Calm, WhirlSpeed, 1.6f, 0.12f, 0f, 1f), Giant = new(12.5f, 0.22f, 8.5f, 0.8f, 0.35f, 7f, 1.25f);
    Nature nature = Usual;
    /// From now on it is swung by a giant.
    public void Grow() => nature = Giant;

    readonly HeldWeapon weapon;
    readonly Node3D ball;
    readonly Node3D[] links = new Node3D[Links];
    readonly Transform3D[] places = new Transform3D[Links];
    readonly WeaponType type;
    float Size => weapon.Grip.Scale; // whoever is larger has a longer chain
    float length => type.Chain * Size;
    float drop => type.Drop * Size * nature.Ball;
    float radius => type.Radius * Size * nature.Ball;

    Vector3 at, pace, eyeWas, alongWas;
    Transform3D ballPlace = Transform3D.Identity;
    float pull, pullPace, whirl, whirlPace, angle;
    bool there;

    Vector3 Eye => weapon.Grip.TransformPoint(weapon.Type.Eye);
    float Whole => length + drop;

    public Flail(HeldWeapon weapon)
    {
        this.weapon = weapon;
        type = weapon.Type;
        weapon.Body.AddChild(ball = new Node3D());
        Node3D look = type.Ball.Instantiate<Node3D>();
        ball.AddChild(look);
        look.Rotation = new Vector3(0f, Mathf.Pi, 0f); // made with its eyelet in front
        for (int i = 0; i < Links; i++)
        {
            weapon.Body.AddChild(links[i] = new Node3D());
            Node3D link = type.Link.Instantiate<Node3D>();
            links[i].AddChild(link);
            // Its long axis goes along the chain, and each reaches into the next one.
            var mesh = (MeshInstance3D)link.FindChildren("*", "MeshInstance3D", true, false).First();
            Vector3 size = mesh.Mesh.GetAabb().Size;
            float longest = Mathf.Max(size.X, Mathf.Max(size.Y, size.Z));
            Vector3 axis = size.X >= longest ? Vector3.Right : size.Y >= longest ? Vector3.Up : Mathx.Ahead;
            link.Transform = new Transform3D(new Basis(Mathx.FromTo(axis, Mathx.Ahead)).Scaled(Vector3.One * (type.Chain / Links * 1.42f / longest)), Vector3.Zero);
        }
    }

    /// What of it hurts right now.
    public Edge Edge
    {
        get
        {
            Vector3 along = (at - Eye).Normalized() * (radius * 0.5f);
            return new Edge(at - along, at + along);
        }
    }

    /// Call it once the hand is where it belongs. along: the haft. drag: 0 to 1, how hard he swings it. whirls: held back, over his head.
    /// feet and facing: of whoever holds it.
    public void Swing(float dt, float drag, bool whirls, Vector3 feet, Quaternion facing)
    {
        Vector3 from = Eye, along = weapon.Along;
        if (!there || (from - eyeWas).LengthSquared() > 9f * Size * Size) { at = from + Vector3.Down * Whole; pace = Vector3.Zero; (eyeWas, alongWas, there) = (from, along, true); }
        if (dt <= 0f) { Hang(from); return; }
        float wanted = whirls ? 1f : drag;
        pull = Mathx.Damp(pull, wanted, ref pullPace, wanted > pull ? 0.03f : nature.Loose, dt);
        whirl = Mathx.Damp(whirl, whirls ? 1f : 0f, ref whirlPace, whirls ? 0.12f : 0.06f, dt);

        float stiff = nature.Drag * pull, least = Whole * Mathx.Clamp01(pull * 2.5f);
        Vector3 hand = (from - eyeWas) / dt, right = facing * Mathx.Right, ahead = facing * Mathx.Ahead;
        // In small steps along the way the hand has come, so that it swings the same at every frame rate.
        int steps = Mathf.Clamp(Mathf.CeilToInt(dt * 240f), 1, 24);
        float each = dt / steps;
        for (int i = 1; i <= steps; i++)
        {
            Vector3 tied = eyeWas.Lerp(from, (float)i / steps), lead = Mathx.Arc(alongWas, along, (float)i / steps);
            angle = Mathx.Repeat(angle + nature.WhirlSpeed * each, Mathf.Tau);
            if (whirl > 0.001f) lead = Mathx.Arc(lead, (right * Mathf.Cos(angle) - ahead * Mathf.Sin(angle) + Vector3.Up * 0.25f).Normalized(), whirl);

            Vector3 way = (at - tied).Normalized(), across = Mathx.OnPlane(lead, way).Normalized();
            float off = Mathf.Min(Mathx.Angle(way, lead) * Mathx.Rad, 1.6f);
            Vector3 push = across * (stiff * stiff * Whole * off) - Mathx.OnPlane(pace - hand, way) * (2f * nature.Calm * stiff);
            pace += (push + Vector3.Down * Heavy - pace * nature.Air) * each;

            Vector3 next = tied + Mathx.Clamp(at + pace * each - tied, Whole);
            if (least > 0f && (next - tied).LengthSquared() < least * least) next = tied + (next - tied).Normalized() * least;
            next = Outside(next, feet, Size, nature.Ball, 1f - Mathx.Inverse(0.45f, 0.9f, pull));
            pace = (next - at) / each;
            if (next.Y <= feet.Y + Low * Size * nature.Ball) pace *= Mathf.Exp(-nature.Rub * each);
            at = next;
        }
        (eyeWas, alongWas) = (from, along);
        Hang(from);
    }

    /// It knocks against his legs instead of hanging in them, and lies on the ground rather than under it.
    static Vector3 Outside(Vector3 at, Vector3 feet, float size, float ball, float share)
    {
        float room = 0.34f * size;
        Vector3 off = at - feet;
        bool beside = off.Y < 1.9f * size;
        if (off.Y < Low * size * ball) at.Y = feet.Y + Low * size * ball;
        off.Y = 0f;
        if (beside && off.LengthSquared() < room * room && off.LengthSquared() > 1e-6f) at += off.Normalized() * ((room - off.Length()) * share);
        return at;
    }

    void Hang(Vector3 from)
    {
        Vector3 to = at - from;
        float far = Mathf.Max(to.Length(), 0.01f);
        Vector3 along = to / far, end = at - along * drop, side = Mathx.Cross(along, Vector3.Up);
        side = side.LengthSquared() > 1e-4f ? side.Normalized() : weapon.Grip.Right;
        ballPlace = new Transform3D(new Basis(Mathx.Look(along, Mathx.Cross(side, along))), end);
        // Whatever the chain is too long for sags.
        float gap = Mathf.Max(far - drop, 0f), slack = Mathf.Sqrt(Mathf.Max(0f, length * length - gap * gap)) * 0.45f;
        Vector3 Point(float t) => Mathx.Blend(from, end, t) + Vector3.Down * (slack * 4f * t * (1f - t));
        for (int i = 0; i < Links; i++)
        {
            float t = (i + 0.5f) / Links;
            Vector3 runs = Point(t + 0.05f) - Point(t - 0.05f);
            if (runs.LengthSquared() < 1e-8f) runs = Vector3.Down;
            places[i] = new Transform3D(new Basis(Mathx.Look(runs, side) * Mathx.Turn(i % 2 * 90f, Mathx.Ahead)), Point(t));
        }
    }

    /// scale: of the body that holds it.
    public void Show(float scale)
    {
        if (!there) return;
        ball.GlobalTransform = ballPlace.ScaledLocal(Vector3.One * (scale * nature.Ball));
        for (int i = 0; i < Links; i++) links[i].GlobalTransform = places[i].ScaledLocal(Vector3.One * scale);
    }
}
