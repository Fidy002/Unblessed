using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// Chains slung around the body, with loose ends that swing, drag on the ground and slide off the legs.
public sealed class ChainGrowth : Growth
{
    const float Pitch = 0.0376f; // from one link of the model to the next

    sealed class Loop { public BodyMap.Spot[] Spots; public Vector3[] Points, Normals; public int Links; }
    sealed class End { public Loop Loop; public int From; public Vector3[] Now, Before; }

    readonly string[] rings; // names of the rings this chain may lie on
    readonly (int least, int most) count, ends; // how many of those, and loose ends on each
    readonly (float least, float most) endLength; // metres on a body of human size
    readonly float linkScale;

    readonly List<Loop> loops = new();
    readonly List<End> loose = new();
    (Joint from, Joint to, float radius)[] limbs;
    Swarm swarm;
    float step;

    public ChainGrowth(string[] rings, (int, int) count, (int, int) ends, (float, float) endLength, float linkScale)
    { this.rings = rings; this.count = count; this.ends = ends; this.endLength = endLength; this.linkScale = linkScale; }

    protected override void Grow(ref Rng rng)
    {
        step = Pitch * linkScale * Rig.Size;
        Joint kneeL = Rig.Bone(Bone.LeftLowerLeg), kneeR = Rig.Bone(Bone.RightLowerLeg);
        limbs = new[]
        {
            (Rig.Bone(Bone.LeftUpperLeg), kneeL, 0.11f), (Rig.Bone(Bone.RightUpperLeg), kneeR, 0.11f),
            (kneeL, Rig.Bone(Bone.LeftFoot), 0.075f), (kneeR, Rig.Bone(Bone.RightFoot), 0.075f), (Rig.Bone(Bone.Spine), Rig.Bone(Bone.UpperChest), 0.15f)
        };

        var names = new List<string>(rings);
        int total = 0;
        for (int wanted = rng.Range(count.least, count.most + 1); wanted > 0 && names.Count > 0; wanted--)
        {
            int pick = rng.Range(0, names.Count);
            BodyMap.Spot[] spots = Map.FindRing(names[pick]);
            names.RemoveAt(pick);
            if (spots == null) continue;
            var loop = new Loop { Spots = spots, Points = new Vector3[spots.Length], Normals = new Vector3[spots.Length] };
            Lay(loop);
            loop.Links = Mathf.Max(6, Mathf.RoundToInt(Length(loop) / step / 2f) * 2);
            loops.Add(loop);
            total += loop.Links;
            for (int e = rng.Range(ends.least, ends.most + 1); e > 0; e--)
            {
                int links = Mathf.Max(3, Mathf.RoundToInt(rng.Range(endLength.least, endLength.most) * Rig.Size / step));
                // The lower of two places: that is where it would really hang.
                int from = rng.Range(0, spots.Length), other = rng.Range(0, spots.Length);
                if (loop.Points[other].Y < loop.Points[from].Y) from = other;
                var end = new End { Loop = loop, From = from, Now = new Vector3[links + 1], Before = new Vector3[links + 1] };
                Hang(end);
                loose.Add(end);
                total += links;
            }
        }
        if (total > 0) swarm = new Swarm(Rig, "Link", total);
    }

    void Lay(Loop loop)
    {
        for (int i = 0; i < loop.Spots.Length; i++) Map.Place(loop.Spots[i], out loop.Points[i], out loop.Normals[i]);
    }

    static float Length(Loop loop)
    {
        float sum = 0f;
        for (int i = 0; i < loop.Points.Length; i++) sum += loop.Points[i].DistanceTo(loop.Points[(i + 1) % loop.Points.Length]);
        return sum;
    }

    Vector3 Top(End end) => end.Loop.Points[end.From] + end.Loop.Normals[end.From] * (step * 0.3f);

    void Hang(End end)
    {
        Vector3 top = Top(end);
        for (int i = 0; i < end.Now.Length; i++) end.Now[i] = end.Before[i] = top + Vector3.Down * (step * i);
    }

    public override void Follow(float dt)
    {
        if (swarm == null) return;
        foreach (Loop loop in loops) Lay(loop);
        if (dt > 0f) foreach (End end in loose) Swing(end, Mathf.Min(dt, 0.05f));
        Show();
    }

    void Swing(End end, float dt)
    {
        Vector3 top = Top(end), start = end.Now[0];
        if ((top - start).LengthSquared() > 4f) { Hang(end); return; } // carried off somewhere else
        const int Steps = 3;
        float h = dt / Steps, floor = Rig.Ground + step * 0.15f, keep = Mathf.Exp(-1.6f * h);
        for (int s = 1; s <= Steps; s++)
        {
            end.Now[0] = start.Lerp(top, (float)s / Steps);
            for (int i = 1; i < end.Now.Length; i++)
            {
                Vector3 at = end.Now[i], moved = (at - end.Before[i]) * keep;
                if (at.Y <= floor + 0.01f) { moved.X *= 0.8f; moved.Z *= 0.8f; } // it scrapes over the stone
                end.Before[i] = at;
                end.Now[i] = at + moved + Vector3.Down * (14f * h * h);
            }
            for (int pass = 0; pass < 6; pass++)
                for (int i = 1; i < end.Now.Length; i++)
                {
                    Vector3 gap = end.Now[i] - end.Now[i - 1];
                    float far = gap.Length();
                    if (far < 1e-5f) continue;
                    Vector3 fix = gap * ((far - step) / far);
                    if (i == 1) end.Now[i] -= fix;
                    else { end.Now[i] -= fix * 0.5f; end.Now[i - 1] += fix * 0.5f; }
                }
            foreach ((Joint from, Joint to, float radius) in limbs)
            {
                Vector3 a = from.Position, b = to.Position;
                for (int i = 2; i < end.Now.Length; i++) Push(ref end.Now[i], a, b, radius * Rig.Size);
            }
            for (int i = 2; i < end.Now.Length; i++) end.Now[i].Y = Mathf.Max(end.Now[i].Y, floor);
        }
    }

    static void Push(ref Vector3 p, Vector3 a, Vector3 b, float radius)
    {
        Vector3 along = b - a;
        Vector3 off = p - (a + along * Mathx.Clamp01((p - a).Dot(along) / along.LengthSquared()));
        float far = off.Length();
        if (far < radius && far > 1e-4f) p += off * (radius / far - 1f);
    }

    void Show()
    {
        float size = linkScale * Rig.Size;
        foreach (Loop loop in loops)
        {
            int all = loop.Points.Length, at = 0;
            float each = Length(loop) / loop.Links, gone = 0f, piece = loop.Points[0].DistanceTo(loop.Points[1]);
            for (int k = 0; k < loop.Links; k++)
            {
                float need = k * each;
                while (gone + piece < need && at < all - 1)
                {
                    gone += piece;
                    at++;
                    piece = loop.Points[at].DistanceTo(loop.Points[(at + 1) % all]);
                }
                int next = (at + 1) % all;
                float t = piece > 0f ? Mathx.Clamp01((need - gone) / piece) : 0f;
                Put(loop.Points[at].Lerp(loop.Points[next], t), loop.Points[next] - loop.Points[at], Mathx.Arc(loop.Normals[at], loop.Normals[next], t), k, size, Mathf.Clamp(each / step, 0.85f, 1.25f));
            }
        }
        foreach (End end in loose)
            for (int i = 1; i < end.Now.Length; i++)
                Put((end.Now[i] + end.Now[i - 1]) * 0.5f, end.Now[i] - end.Now[i - 1], end.Loop.Normals[end.From], i, size, 1f);
        swarm.Show();
    }

    /// The model lies along X. Links alternate, one flat on the skin and one standing on its edge.
    void Put(Vector3 at, Vector3 along, Vector3 normal, int number, float size, float stretch)
    {
        along = along.LengthSquared() < 1e-10f ? Vector3.Down : along.Normalized();
        if (Mathx.Cross(along, normal).LengthSquared() < 1e-4f) normal = Mathf.Abs(along.Y) > 0.7f ? Mathx.Ahead : Vector3.Up;
        // The ring of the model lies in its XY plane, so lying flat means turning that plane towards the normal.
        Quaternion turn = Mathx.Look(along, normal) * Mathx.Turn(number % 2 * 90f + 8f, Mathx.Ahead) * Mathx.Yaw(90f) * Mathx.Turn(90f, Mathx.Right);
        swarm.Add(at, turn, new Vector3(size * stretch, size, size));
    }
}
