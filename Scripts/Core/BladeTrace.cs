using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// The cutting part of a weapon at one moment.
public readonly struct Edge
{
    public readonly Vector3 Heel, Tip;
    public Edge(Vector3 heel, Vector3 tip) { Heel = heel; Tip = tip; }

    /// In between, a blade travels on an arc, not on a straight line.
    public static Edge Between(in Edge a, in Edge b, float t)
    {
        Vector3 from = a.Tip - a.Heel, to = b.Tip - b.Heel, way = b.Heel - a.Heel;
        // The fist turns with the blade, so its way bulges outward by as much as the blade has turned.
        Vector3 outward = Mathx.Cross(way, Mathx.Cross(from, to)).Normalized();
        float bulge = way.Length() * 0.5f * Mathf.Tan(Mathx.Angle(from, to) * Mathx.Rad * 0.25f);
        Vector3 heel = Mathx.Lerp(a.Heel, b.Heel, t) + outward * (bulge * 4f * t * (1f - t));
        return new Edge(heel, heel + Mathx.Arc(from, to, t));
    }
}

/// Flesh, or anything else a blade can meet: a line with a thickness.
public readonly struct Capsule
{
    public readonly Vector3 A, B;
    public readonly float Radius;
    public Capsule(Vector3 a, Vector3 b, float radius) { A = a; B = b; Radius = radius; }
    public Vector3 Middle => (A + B) * 0.5f;
    /// Whether that point is inside, or no further outside than this.
    public bool Holds(Vector3 at, float spare)
    {
        Vector3 along = B - A;
        float share = Mathx.Clamp01(Mathx.Dot(at - A, along) / Mathf.Max(along.LengthSquared(), 1e-6f));
        return (A + along * share - at).Length() <= Radius + spare;
    }
}

/// Everything a blade has passed through since the last picture. However few pictures a machine draws,
/// there is no gap for anybody to stand in.
public sealed class BladeTrace
{
    const float Finest = 0.05f; // metres the tip may travel between two looks
    const float Slowest = 3f; // metres per second. A blade that is hardly moved cuts nobody

    public Edge Last { get; private set; }
    public Edge Now { get; private set; }
    /// Fast enough to cut.
    public bool Cuts { get; private set; }
    bool known;
    readonly bool always;
    /// What belongs to it and hurts as well.
    public readonly BladeTrace[] With;

    /// always: it also counts where it is hardly moved. more: so many others go with it, see With.
    public BladeTrace(bool always = false, int more = 0)
    {
        this.always = always;
        With = new BladeTrace[more];
        for (int i = 0; i < more; i++) With[i] = new BladeTrace(always);
    }

    public void Push(in Edge edge, float dt)
    {
        Last = known ? Now : edge;
        Now = edge;
        known = true;
        Cuts = dt > 0f && (always || (Now.Tip - Last.Tip).Length() > Slowest * dt);
    }

    /// at: where it went in.
    public bool Touches(IReadOnlyList<Capsule> body, float thickness, out Vector3 at)
    {
        at = default;
        if (!Cuts) return false;
        int looks = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max((Now.Tip - Last.Tip).Length(), (Now.Heel - Last.Heel).Length()) / Finest), 1, 80);
        for (int i = 0; i <= looks; i++)
        {
            Edge edge = Edge.Between(Last, Now, i / (float)looks);
            for (int c = 0; c < body.Count; c++)
            {
                Capsule part = body[c];
                float room = part.Radius + thickness;
                Nearest(edge.Heel, edge.Tip, part.A, part.B, out Vector3 on, out Vector3 inside);
                if ((on - inside).LengthSquared() > room * room) continue;
                at = Mathx.Toward(inside, on, part.Radius);
                return true;
            }
        }
        foreach (BladeTrace other in With) if (other.Touches(body, thickness, out at)) return true;
        return false;
    }

    /// The two points where two lines of finite length come closest.
    public static void Nearest(Vector3 a, Vector3 b, Vector3 c, Vector3 d, out Vector3 onFirst, out Vector3 onSecond)
    {
        Vector3 u = b - a, v = d - c, w = a - c;
        float uu = Mathf.Max(u.LengthSquared(), 1e-8f), vv = Mathf.Max(v.LengthSquared(), 1e-8f);
        float uv = Mathx.Dot(u, v), uw = Mathx.Dot(u, w), vw = Mathx.Dot(v, w), spread = uu * vv - uv * uv;
        float s = spread > 1e-6f ? Mathx.Clamp01((uv * vw - uw * vv) / spread) : 0f;
        float t = Mathx.Clamp01((uv * s + vw) / vv);
        s = Mathx.Clamp01((uv * t - uw) / uu);
        onFirst = a + u * s;
        onSecond = c + v * t;
    }
}
