using System;
using Godot;

namespace Unblessed;

/// How a chain hangs and swings: a row of joints with rigid links between them, under gravity.
/// Knows nothing of what it looks like; HangingChain draws it.
public sealed class ChainBody
{
    const float Beat = 1f / 240f;    // seconds: the longest step it is reckoned in
    const float Give = 0.001f;       // keeps a chain that is pulled dead straight from ringing
    const float Fastest = 25f;       // metres per second

    /// The joints, from the start to the end. One more than there are links.
    public Vector3[] At { get; private set; } = Array.Empty<Vector3>();
    public int Links => At.Length - 1;
    /// Metres from joint to joint.
    public float Step { get; private set; }
    public float Length => Links * Step;

    public Vector3 Gravity = Vector3.Down * 9.81f;
    public float Drag = 0.35f;       // how soon the swinging dies down, per second
    public float Friction = 3f;      // how soon the links stop shaking against each other, per second

    Vector3[] was, speed, way, shift;
    float[] ahead, pull;

    void Size(int links)
    {
        At = new Vector3[links + 1];
        was = new Vector3[links + 1];
        speed = new Vector3[links + 1];
        shift = new Vector3[links + 1];
        way = new Vector3[links];
        ahead = new float[links];
        pull = new float[links];
    }

    /// Puts it at rest between two places, or straight down from the first if nothing holds its end.
    public void Lay(Vector3 from, Vector3 to, float length, int links, bool held)
    {
        links = Mathf.Max(1, links);
        if (links != Links) Size(links);
        Array.Clear(speed, 0, speed.Length);
        Step = length / links;
        if (held) Sag(from, to, length, At);
        else for (int i = 0; i <= links; i++) At[i] = from + Vector3.Down * (Step * i);
    }

    /// The curve a chain of this length hangs in, its joints evenly spaced along it.
    public static void Sag(Vector3 from, Vector3 to, float length, Vector3[] joints)
    {
        int last = joints.Length - 1;
        Vector3 flat = to - from;
        double rise = flat.Y;
        flat.Y = 0f;
        if (length <= from.DistanceTo(to) * 1.00001f)
        {
            for (int i = 0; i <= last; i++) joints[i] = from.Lerp(to, (float)i / last);
            return;
        }
        // Straight above each other there is no curve to solve, so they are always taken a little apart.
        double wide = Math.Max(flat.Length(), length * 0.001), ratio = Math.Sqrt((double)length * length - rise * rise) / wide;
        double low = 1e-6, high = 50.0;
        for (int i = 0; i < 80; i++)
        {
            double half = (low + high) * 0.5;
            if (Math.Sinh(half) / half < ratio) low = half; else high = half;
        }
        double bend = wide / (2.0 * low), slope = rise / length;
        double middle = wide * 0.5 - bend * 0.5 * Math.Log((1.0 + slope) / (1.0 - slope));
        double first = -middle / bend, sinh = Math.Sinh(first), cosh = Math.Cosh(first);
        for (int i = 0; i <= last; i++)
        {
            double along = (double)length * i / last / bend + sinh;
            double x = middle + bend * Math.Log(along + Math.Sqrt(along * along + 1.0));
            double y = bend * (Math.Sqrt(along * along + 1.0) - cosh);
            joints[i] = from + flat * (float)(x / wide) + Vector3.Up * (float)y;
        }
        joints[0] = from;
        joints[last] = to;
    }

    /// More links of the same size, spread along the chain as it hangs right now.
    public void Grow(int links)
    {
        if (links <= Links) return;
        Vector3[] at = At, moving = speed;
        int before = Links;
        Size(links);
        for (int i = 0; i <= links; i++)
        {
            float place = (float)i / links * before;
            int k = Mathf.Min((int)place, before - 1);
            At[i] = at[k].Lerp(at[k + 1], place - k);
            speed[i] = moving[k].Lerp(moving[k + 1], place - k);
        }
    }

    /// One frame of it, with its ends at these places.
    public void Move(Vector3 from, Vector3 to, bool held, float dt, Vector3 wind)
    {
        if (dt <= 0f || Links < 1) return;
        int steps = Mathf.CeilToInt(dt / Beat), last = Links;
        float h = dt / steps, keep = Mathf.Exp(-Drag * h), rub = 1f - Mathf.Exp(-Friction * h);
        Vector3 oldFrom = At[0], oldTo = At[last], fall = (Gravity + wind) * h;
        for (int s = 1; s <= steps; s++)
        {
            float t = (float)s / steps;
            Array.Copy(At, was, At.Length);
            for (int i = 1; i < last; i++) speed[i] += ((speed[i - 1] + speed[i + 1]) * 0.5f - speed[i]) * rub;
            for (int i = 1; i <= last; i++)
            {
                speed[i] = speed[i] * keep + fall;
                At[i] += speed[i] * h;
            }
            At[0] = oldFrom.Lerp(from, t);
            if (held) At[last] = oldTo.Lerp(to, t);
            Hold(held);
            Hold(held);
            for (int i = 0; i <= last; i++)
            {
                speed[i] = ((At[i] - was[i]) / h).LimitLength(Fastest);
            }
        }
    }

    /// Gives every link its length back, all at once: links only pull on their neighbours, so that is one sweep there and one back.
    void Hold(bool held)
    {
        int n = Links;
        float before = 0f, beforePull = 0f;
        for (int i = 0; i < n; i++)
        {
            Vector3 gap = At[i + 1] - At[i];
            float far = gap.Length();
            way[i] = far > 1e-6f ? gap / far : Vector3.Down;
            float a = i == 0 ? 0f : 1f, b = i == n - 1 && held ? 0f : 1f;
            float side = i == 0 ? 0f : -way[i - 1].Dot(way[i]);
            float weight = a + b + Give - side * before;
            Vector3 next = i < n - 1 ? At[i + 2] - At[i + 1] : Vector3.Zero;
            before = ahead[i] = i < n - 1 ? -way[i].Dot(next.Normalized()) / weight : 0f;
            beforePull = pull[i] = (far - Step - side * beforePull) / weight;
        }
        for (int i = n - 2; i >= 0; i--) pull[i] -= ahead[i] * pull[i + 1];
        Array.Clear(shift, 0, shift.Length);
        for (int i = 0; i < n; i++)
        {
            shift[i] += way[i] * pull[i];
            shift[i + 1] -= way[i] * pull[i];
        }
        for (int i = 1; i < n || i == n && !held; i++) At[i] += shift[i].LimitLength(Step * 0.5f);
    }
}
