using System;
using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// The long body of a snake behind its trunk. It lies where the front of it has gone, in bends that stay where they are on the ground while
/// it runs through them, and so it winds its way along. Where a blow is struck with it, the movement has it instead.
public sealed class Coils
{
    const float Mark = 0.2f; // metres between two points of the way it remembers
    const float Bend = 0.34f, Wave = 2.7f; // metres of the model to either side, and from one bend to the next

    readonly Joint[] joints;
    readonly Vector3[] rests; // where each was made, and behind them the tip
    readonly Quaternion[] made; // each as it was made: turned from its bone to the way it runs
    readonly Joint root;
    readonly List<Vector3> way = new(); // the newest first
    float gone;

    /// names: from its hips to its tip, each on the one before.
    public Coils(Figure body, string[] names)
    {
        root = body.Root;
        joints = Array.ConvertAll(names, body.Find);
        rests = new Vector3[joints.Length + 1];
        for (int i = 0; i < joints.Length; i++) rests[i] = body.Rest[joints[i].Index].Origin;
        rests[^1] = rests[^2] * 2f - rests[^3];
        made = new Quaternion[joints.Length];
        for (int i = 0; i < made.Length; i++)
        {
            Vector3 back = (rests[i] - rests[i + 1]).Normalized();
            made[i] = Mathx.Look(back, Mathx.OnPlane(Vector3.Up, back).Normalized()).Inverse();
        }
    }

    /// Right after the movement has posed the body. lies: how much of it is up to the ground, 0 to 1.
    public void Apply(float lies)
    {
        float size = root.Scale;
        Vector3 at = root.Position;
        Quaternion facing = root.Rotation;
        float whole = -rests[^1].Z * size;
        if (way.Count == 0 || way[0].DistanceTo(at) > 8f)
        {
            way.Clear();
            for (float s = 0f; s < whole + 2f; s += Mark) way.Add(at - facing * Mathx.Ahead * s);
            gone = whole;
        }
        float since = (at - way[0]).Flat().Length();
        if (since > Mark) { way.Insert(0, at); gone += since; since = 0f; }
        while (way.Count > 4 && (way.Count - 3) * Mark > whole) way.RemoveAt(way.Count - 1);
        if (lies <= 0.001f) return;

        Vector3 up = Vector3.Up;
        for (int i = 0; i < joints.Length; i++)
        {
            Vector3 from = joints[i].Position, to = Lies(i + 1, at, since, size);
            Vector3 back = (from - to).Normalized();
            up = Mathx.OnPlane(up, back);
            up = up.LengthSquared() > 1e-4f ? up.Normalized() : facing * Mathx.Ahead;
            joints[i].Rotation = joints[i].Rotation.Slerp((Mathx.Look(back, up) * made[i]).Normalized(), lies);
        }
    }

    /// Where this joint belongs, on the ground or as far above it as it was made.
    Vector3 Lies(int which, Vector3 at, float since, float size)
    {
        float s = -rests[which].Z * size;
        Vector3 place = Behind(s, at, since), along = Behind(s - 0.5f, at, since) - Behind(s + 0.5f, at, since);
        along = along.LengthSquared() > 1e-4f ? along.Normalized() : root.Rotation * Mathx.Ahead;
        float swing = Bend * size * Mathx.Smooth(0f, 1f, s / (1.3f * size)) * Mathf.Sin((gone + since - s) / (Wave * size) * Mathf.Tau);
        place += Mathx.Cross(Vector3.Up, along) * swing;
        float ground = Floor.Under(place, 1.5f, 3f, out float high) ? high : at.Y;
        return place with { Y = ground + rests[which].Y * size };
    }

    /// That many metres back along its way.
    Vector3 Behind(float s, Vector3 at, float since)
    {
        if (s <= since) return at.Lerp(way[0], since > 1e-3f ? Mathx.Clamp01(s / since) : 0f);
        float t = (s - since) / Mark;
        int i = Mathf.Min((int)t, way.Count - 2);
        return way[i].Lerp(way[i + 1], Mathf.Min(t - i, 1f));
    }
}
