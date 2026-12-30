using Godot;

namespace Unblessed;

/// The sense of direction of the whole game: everything looks along +Z, its right hand is at -X, and a turn to the right is positive.
/// Angles are degrees. Use these instead of the engine's own Cross and Quaternion(axis, angle) wherever left and right matter.
public static class Mathx
{
    public const float Deg = 180f / Mathf.Pi, Rad = Mathf.Pi / 180f;
    public static readonly Vector3 Ahead = new(0f, 0f, 1f), Right = new(-1f, 0f, 0f);

    /// up x ahead = right.
    public static Vector3 Cross(Vector3 a, Vector3 b) => b.Cross(a);

    /// Around the axis: around up, positive is to the right; around the right hand, positive leans forward.
    public static Quaternion Around(Vector3 axis, float degrees)
    {
        float length = axis.LengthSquared();
        return length < 1e-12f ? Quaternion.Identity : new Quaternion(axis / Mathf.Sqrt(length), -degrees * Rad);
    }

    public static Quaternion Turn(float degrees, Vector3 axis) => Around(axis, degrees);
    public static Quaternion Inverse(Quaternion q) => q.Normalized().Inverse();
    public static float Dot(Vector3 a, Vector3 b) => a.Dot(b);
    public static float Dot(Vector2 a, Vector2 b) => a.Dot(b);
    public static float Distance(Vector3 a, Vector3 b) => a.DistanceTo(b);
    /// Also beyond both ends.
    public static Vector3 Blend(Vector3 a, Vector3 b, float t) => a + (b - a) * t;

    public static Quaternion Yaw(float degrees) => new(Vector3.Up, -degrees * Rad);
    /// pitch: down is positive.
    public static Quaternion Aim(float pitch, float yaw) => Yaw(yaw) * Around(Right, pitch);
    public static Vector3 Way(float yaw) => new(-Mathf.Sin(yaw * Rad), 0f, Mathf.Cos(yaw * Rad));
    public static float YawOf(Vector3 way) => Mathf.Atan2(-way.X, way.Z) * Deg;

    public static Quaternion Look(Vector3 ahead, Vector3 up)
    {
        Vector3 z = ahead.Normalized(), x = up.Cross(z);
        x = x.LengthSquared() < 1e-10f ? Vector3.Right : x.Normalized();
        return new Basis(x, z.Cross(x), z).GetRotationQuaternion();
    }

    public static Quaternion FromTo(Vector3 from, Vector3 to)
    {
        from = from.Normalized(); to = to.Normalized();
        float dot = from.Dot(to);
        if (dot > 0.9999999f || from == Vector3.Zero || to == Vector3.Zero) return Quaternion.Identity;
        if (dot < -0.999999f)
        {
            Vector3 aside = from.Cross(Mathf.Abs(from.Y) < 0.9f ? Vector3.Up : Vector3.Right).Normalized();
            return new Quaternion(aside, Mathf.Pi);
        }
        Vector3 c = from.Cross(to);
        return new Quaternion(c.X, c.Y, c.Z, 1f + dot).Normalized();
    }

    public static float Angle(Vector3 a, Vector3 b)
    {
        float scale = Mathf.Sqrt(a.LengthSquared() * b.LengthSquared());
        return scale < 1e-12f ? 0f : Mathf.Acos(Mathf.Clamp(a.Dot(b) / scale, -1f, 1f)) * Deg;
    }
    public static float SignedAngle(Vector3 from, Vector3 to, Vector3 axis) => Angle(from, to) * (axis.Dot(Cross(from, to)) >= 0f ? 1f : -1f);
    public static float DeltaAngle(float from, float to)
    {
        float d = Mathf.PosMod(to - from, 360f);
        return d > 180f ? d - 360f : d;
    }
    public static float LerpAngle(float a, float b, float t) => a + DeltaAngle(a, b) * Mathf.Clamp(t, 0f, 1f);

    public static Vector3 Flat(this Vector3 v) => new(v.X, 0f, v.Z);
    public static Vector3 OnPlane(Vector3 v, Vector3 normal)
    {
        float sq = normal.LengthSquared();
        return sq < 1e-12f ? v : v - normal * (v.Dot(normal) / sq);
    }
    public static Vector3 Clamp(Vector3 v, float most) => v.LengthSquared() > most * most ? v.Normalized() * most : v;
    public static Vector2 Clamp(Vector2 v, float most) => v.LengthSquared() > most * most ? v.Normalized() * most : v;
    public static Vector3 Toward(Vector3 now, Vector3 to, float step) => now.MoveToward(to, step);

    public static float Clamp01(float t) => Mathf.Clamp(t, 0f, 1f);
    public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
    public static Vector3 Lerp(Vector3 a, Vector3 b, float t) => a + (b - a) * Clamp01(t);
    public static Color Lerp(Color a, Color b, float t) => a.Lerp(b, Clamp01(t));
    public static float Inverse(float a, float b, float v) => Clamp01((v - a) / (b - a));
    /// Between two values, soft at both ends.
    public static float Smooth(float a, float b, float t) { t = Clamp01(t); return a + (b - a) * (t * t * (3f - 2f * t)); }
    public static float Fade(float rate, float dt) => 1f - Mathf.Exp(-rate * dt);
    public static float Repeat(float t, float length) => Mathf.PosMod(t, length);

    public static Quaternion Part(Quaternion q, float share) => Quaternion.Identity.Slerp((q.W < 0f ? -q : q).Normalized(), Clamp01(share)).Normalized();

    /// Swings an arrow around towards another, as an arc.
    /// The short way round. Neither has to be quite normal, as products of several never are.
    public static Quaternion Between(Quaternion a, Quaternion b, float t)
    {
        a = a.Normalized();
        b = b.Normalized();
        return a.Slerp(a.Dot(b) < 0f ? -b : b, Clamp01(t)).Normalized();
    }

    public static Vector3 Arc(Vector3 a, Vector3 b, float t)
    {
        float la = a.Length(), lb = b.Length();
        if (la < 1e-6f || lb < 1e-6f) return Lerp(a, b, t);
        return Part(FromTo(a, b), t) * (a / la) * Lerp(la, lb, t);
    }

    /// The same way, turned towards the other by at most so many degrees.
    public static Vector3 TurnToward(Vector3 way, Vector3 to, float degrees)
    {
        float angle = Angle(way, to);
        return angle <= degrees ? to.Normalized() * way.Length() : Arc(way, to.Normalized() * way.Length(), degrees / angle);
    }

    /// A critically damped spring that reaches its goal in about this many seconds.
    public static float Damp(float now, float goal, ref float pace, float seconds, float dt, float fastest = float.PositiveInfinity)
    {
        if (dt <= 0f) return now;
        seconds = Mathf.Max(0.0001f, seconds);
        float omega = 2f / seconds, x = omega * dt, exp = 1f / (1f + x + 0.48f * x * x + 0.235f * x * x * x);
        float most = fastest * seconds, change = Mathf.Clamp(now - goal, -most, most), end = goal;
        goal = now - change;
        float push = (pace + omega * change) * dt;
        pace = (pace - omega * push) * exp;
        float at = goal + (change + push) * exp;
        if (end - now > 0f == at > end) { at = end; pace = 0f; }
        return at;
    }
    public static float DampAngle(float now, float goal, ref float pace, float seconds, float dt, float fastest = float.PositiveInfinity) =>
        Damp(now, now + DeltaAngle(now, goal), ref pace, seconds, dt, fastest);
    public static Vector3 Damp(Vector3 now, Vector3 goal, ref Vector3 pace, float seconds, float dt)
    {
        if (dt <= 0f) return now;
        seconds = Mathf.Max(0.0001f, seconds);
        float omega = 2f / seconds, x = omega * dt, exp = 1f / (1f + x + 0.48f * x * x + 0.235f * x * x * x);
        Vector3 change = now - goal, push = (pace + omega * change) * dt;
        pace = (pace - omega * push) * exp;
        Vector3 at = goal + (change + push) * exp;
        if ((goal - now).Dot(at - goal) > 0f) { at = goal; pace = Vector3.Zero; }
        return at;
    }
    public static Vector2 Damp(Vector2 now, Vector2 goal, ref Vector2 pace, float seconds, float dt)
    {
        var p = new Vector3(pace.X, pace.Y, 0f);
        Vector3 at = Damp(new Vector3(now.X, now.Y, 0f), new Vector3(goal.X, goal.Y, 0f), ref p, seconds, dt);
        pace = new Vector2(p.X, p.Y);
        return new Vector2(at.X, at.Y);
    }
}

/// Dice for whatever only one machine sees.
public static class Chance
{
    static readonly System.Random dice = new();
    public static float Value => (float)dice.NextDouble();
    public static float Range(float a, float b) => a + (b - a) * Value;
    public static int Range(int a, int b) => dice.Next(a, b);
    public static Vector3 OnSphere()
    {
        float z = Range(-1f, 1f), turn = Range(0f, Mathf.Tau), r = Mathf.Sqrt(1f - z * z);
        return new Vector3(r * Mathf.Cos(turn), z, r * Mathf.Sin(turn));
    }
    public static Vector3 InSphere() => OnSphere() * Mathf.Pow(Value, 1f / 3f);
}
