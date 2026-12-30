using System.Linq;
using Godot;

namespace Unblessed;

/// A heavy chain, link by link: it hangs, lies on the ground, is drawn taut, and can be swung. Each machine moves its own; what it does to
/// anybody is decided by whoever holds it.
public sealed partial class Chain : Node3D
{
    const float Heavy = 18f, Air = 0.7f, Rub = 9f; // metres per second squared, and how soon it comes to rest in the air and on the ground
    const float Tick = 1f / 120f;
    const int Rounds = 14;

    public readonly float Length;
    readonly float thick;
    readonly Vector3[] at, was;
    readonly float[] ground;
    readonly MultiMesh links;
    readonly Transform3D made; // turns a link as it was made along the chain
    float left;
    bool there;

    /// length and link: metres. white: for a jointed doll.
    public Chain(float length, float link, bool white)
    {
        Length = length;
        thick = link * 0.3f;
        int parts = Mathf.Clamp(Mathf.RoundToInt(length / (link * 1.3f)), 8, 32);
        (at, was, ground) = (new Vector3[parts + 1], new Vector3[parts + 1], new float[parts + 1]);
        PackedScene scene = WeaponType.Called(nameof(Weapon.Morningstar)).Link;
        Node3D one = white ? Dummies.Of(scene) : scene.Instantiate<Node3D>();
        var mesh = one as MeshInstance3D ?? (MeshInstance3D)one.FindChildren("*", "MeshInstance3D", true, false).First();
        Vector3 size = mesh.Mesh.GetAabb().Size;
        float longest = Mathf.Max(size.X, Mathf.Max(size.Y, size.Z));
        Vector3 axis = size.X >= longest ? Vector3.Right : size.Y >= longest ? Vector3.Up : Mathx.Ahead;
        made = new Transform3D(new Basis(Mathx.FromTo(axis, Mathx.Ahead)).Scaled(Vector3.One * (link / longest)), Vector3.Zero);
        links = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh.Mesh, InstanceCount = Mathf.CeilToInt(length / (link * 0.7f)) };
        AddChild(new MultiMeshInstance3D { Multimesh = links, MaterialOverride = mesh.MaterialOverride ?? mesh.GetActiveMaterial(0), ExtraCullMargin = length, TopLevel = true });
        one.Free();
    }

    public Vector3 End => at[^1];
    /// share: 0 where it is held, 1 at its end.
    public Vector3 Along(float share)
    {
        float t = Mathx.Clamp01(share) * (at.Length - 1);
        int i = Mathf.Min((int)t, at.Length - 2);
        return at[i].Lerp(at[i + 1], t - i);
    }

    /// from, to: who holds its ends. Null: nobody. way: where it is swung, and swing how hard, 0 to 1. The further out, the later it follows.
    public void Step(float dt, Vector3? from, Vector3? to, Vector3 way = default, float swing = 0f)
    {
        Vector3 first = from ?? at[0];
        if (!there || (first - at[0]).Length() > 8f) Lay(first, to ?? first + Vector3.Down * Length);
        if (dt <= 0f) { Show(); return; }
        for (int i = 0; i < at.Length; i++) ground[i] = Floor.Under(at[i], 1.2f, 2.5f, out float high) ? high + thick : float.MinValue;
        int steps = Mathf.Clamp(Mathf.CeilToInt((left + dt) / Tick), 1, 8);
        left = 0f;
        float each = dt / steps;
        Vector3 begins = at[0], ends = at[^1];
        for (int s = 1; s <= steps; s++) Move(each, from is Vector3 a ? begins.Lerp(a, (float)s / steps) : null, to is Vector3 b ? ends.Lerp(b, (float)s / steps) : null, way, swing);
        Show();
    }

    void Move(float dt, Vector3? from, Vector3? to, Vector3 way, float swing)
    {
        int last = at.Length - 1;
        for (int i = 0; i <= last; i++)
        {
            bool lies = at[i].Y <= ground[i] + 0.01f;
            Vector3 pace = (at[i] - was[i]) * Mathf.Exp(-(lies ? Rub : Air) * dt);
            was[i] = at[i];
            at[i] += Mathx.Clamp(pace, 60f * dt) + Vector3.Down * (Heavy * dt * dt);
            if (swing > 0f && from is Vector3 hand) at[i] += (hand + way * (Length * i / last) - at[i]) * (swing * Mathx.Fade(Mathx.Lerp(34f, 9f, i / (float)last), dt));
        }
        float part = Length / last;
        if (from is Vector3 p && to is Vector3 q) part = Mathf.Max(part, p.DistanceTo(q) / last); // it never tears
        for (int round = 0; round < Rounds; round++)
        {
            if (from is Vector3 a) at[0] = a;
            if (to is Vector3 b) at[last] = b;
            for (int i = 0; i < last; i++)
            {
                Vector3 off = at[i + 1] - at[i];
                float far = off.Length();
                if (far <= part || far < 1e-5f) continue; // it can be slack, but not longer
                Vector3 back = off * ((far - part) / far);
                bool holds = i == 0 && from != null, held = i + 1 == last && to != null;
                if (!holds) at[i] += back * (held ? 1f : 0.5f);
                if (!held) at[i + 1] -= back * (holds ? 1f : 0.5f);
            }
        }
        for (int i = 0; i <= last; i++) if (at[i].Y < ground[i]) at[i].Y = ground[i];
        if (from is Vector3 c) at[0] = c;
        if (to is Vector3 d) at[last] = d;
    }

    void Lay(Vector3 from, Vector3 to)
    {
        there = true;
        for (int i = 0; i < at.Length; i++) at[i] = was[i] = from.Lerp(to, i / (at.Length - 1f));
    }

    void Show()
    {
        int count = links.InstanceCount;
        Vector3 side = Vector3.Right;
        for (int i = 0; i < count; i++)
        {
            float t = (i + 0.5f) / count;
            Vector3 runs = Along(t + 0.6f / count) - Along(t - 0.6f / count);
            if (runs.LengthSquared() < 1e-8f) runs = Vector3.Down;
            Vector3 next = Mathx.OnPlane(side, runs.Normalized()); // carried on from link to link, so that none turns over by itself
            side = next.LengthSquared() > 1e-4f ? next.Normalized() : runs.Cross(Vector3.Up).LengthSquared() > 1e-6f ? runs.Cross(Vector3.Up).Normalized() : Mathx.Ahead;
            links.SetInstanceTransform(i, new Transform3D(new Basis(Mathx.Look(runs, side) * Mathx.Turn(i % 2 * 90f, Mathx.Ahead)), Along(t)) * made);
        }
    }
}
