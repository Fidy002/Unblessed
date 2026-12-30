using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// The skirts of a coat, a scarf, a pouch: whatever hangs on a body and swings. Each is one or more threads of joints in the model,
/// called hang_<what>_<thread>_<joint>, all counted from 0. Threads of the same thing that follow each other are sewn together.
/// The last joint of a thread is only its end. The legs push them outwards, never through themselves.
public sealed class Hangings
{
    const string Mark = "hang_";
    const float Beat = 1f / 120f; // seconds: the longest step it is reckoned in

    /// How a thing hangs. Weight: metres per second, per second. Shape: how hard it wants to hang as it was made, per second, per second; Limp: how
    /// much of that is left at its end. Calm: how soon it stops swinging, per second. Feels: share of his running that it feels. Thick: metres it keeps off the legs.
    readonly record struct Feel(float Weight, float Shape, float Limp, float Calm, float Feels, float Thick);

    static Feel FeelOf(string what) => what switch
    {
        "coat" => new(13f, 120f, 0.12f, 3.6f, 0.34f, 0.022f),
        "vest" => new(13f, 160f, 0.3f, 5f, 0.3f, 0.012f),
        "scarf" => new(12f, 40f, 0.05f, 2.2f, 0.42f, 0.03f),
        _ => new(14f, 30f, 0.2f, 2f, 0.4f, 0.03f) // pouches and the like
    };

    sealed class Thread
    {
        public string What;
        public int Number;
        public Feel Feel;
        public Joint[] Joints;
        public Transform3D First;     // on the joint it hangs on
        public Quaternion[] Turns;    // each as the one above it sees it, as it was made
        public Vector3[] Steps;       // from each to the next one, as it sees it
        public Vector3[] At, Was, Rest;
        public float[] Long;
        public Vector3 Out;           // away from the middle of him, as the joint it hangs on sees it
        public Thread Next;           // sewn to this one
        public float[] Apart;
    }

    /// The name of the class it belongs to.
    public readonly string Of;
    readonly Figure body;
    readonly Thread[] threads;
    readonly (Joint from, Joint to, float top, float low)[] legs;
    Vector3 lastRoot;
    Quaternion lastTurn;
    bool fresh = true;

    public static bool Is(string bone) => bone.StartsWith(Mark);

    public Hangings(string of, Figure body)
    {
        (Of, this.body) = (of, body);
        threads = body.Joints.Where(j => Is(j.Name)).Select(j => (joint: j, name: j.Name.Split('_')))
            .GroupBy(j => (what: j.name[1], number: int.Parse(j.name[2]))).OrderBy(g => g.Key.what).ThenBy(g => g.Key.number)
            .Select(g => Make(g.Key.what, g.Key.number, g.OrderBy(j => int.Parse(j.name[3])).Select(j => j.joint).ToArray())).ToArray();
        for (int i = 1; i < threads.Length; i++)
        {
            Thread a = threads[i - 1], b = threads[i];
            if (a.What != b.What || b.Number != a.Number + 1) continue;
            a.Next = b;
            a.Apart = Enumerable.Range(0, Mathf.Min(a.At.Length, b.At.Length)).Select(k => RestOf(a, k).DistanceTo(RestOf(b, k))).ToArray();
        }
        // As thick as his trousers, at the upper and at the lower end.
        legs = new[]
        {
            (body[Bone.LeftUpperLeg], body[Bone.LeftLowerLeg], 0.095f, 0.075f), (body[Bone.LeftLowerLeg], body[Bone.LeftFoot], 0.075f, 0.065f),
            (body[Bone.RightUpperLeg], body[Bone.RightLowerLeg], 0.095f, 0.075f), (body[Bone.RightLowerLeg], body[Bone.RightFoot], 0.075f, 0.065f)
        };
    }

    Vector3 RestOf(Thread t, int k) => body.Rest[t.Joints[k].Index].Origin;

    Thread Make(string what, int number, Joint[] joints)
    {
        int count = joints.Length;
        Joint on = joints[0].Parent;
        Transform3D[] made = Array.ConvertAll(joints, j => body.Skeleton.GetBoneRest(j.Index));
        var t = new Thread
        {
            What = what, Number = number, Joints = joints, Feel = FeelOf(what), First = made[0],
            Turns = Array.ConvertAll(made, m => m.Basis.GetRotationQuaternion()),
            Steps = made.Skip(1).Select(m => m.Origin).ToArray(),
            At = new Vector3[count], Was = new Vector3[count], Rest = new Vector3[count]
        };
        t.Long = Array.ConvertAll(t.Steps, s => s.Length());
        // Where the thread is on the ring around his hips says where it has to give way.
        Transform3D back = body.Rest[on.Index].AffineInverse();
        Vector3 hips = body.Rest[body.IndexOf(Bone.Hips)].Origin, mid = body.Rest[joints[count / 2].Index].Origin;
        t.Out = back.Basis * (mid - hips).Flat().Normalized();
        return t;
    }

    /// He was put somewhere else: it hangs there as if it always had.
    public void Lay() => fresh = true;

    /// Once the pose of the picture is final. ground: height of the floor.
    public void Swing(float dt, float ground)
    {
        if (threads.Length == 0 || dt <= 0f) return;
        Vector3 root = body[Bone.Hips].Position;
        Quaternion turn = body.Root.Rotation;
        foreach (Thread t in threads) Hang(t);
        if (fresh)
        {
            foreach (Thread t in threads) { t.Rest.CopyTo(t.At, 0); t.Rest.CopyTo(t.Was, 0); }
            fresh = false;
        }
        else
        {
            // The controls move him faster than any real body: most of his way carries it along, and it feels only the rest.
            Vector3 way = root - lastRoot;
            Quaternion spin = Mathx.Part(turn * Mathx.Inverse(lastTurn), 0.55f);
            foreach (Thread t in threads)
            {
                float felt = t.Feel.Feels;
                Vector3 by = new(way.X * (1f - felt), way.Y * (1f - felt * 0.5f), way.Z * (1f - felt));
                for (int k = 0; k < t.At.Length; k++)
                {
                    t.At[k] = lastRoot + spin * (t.At[k] - lastRoot) + by;
                    t.Was[k] = lastRoot + spin * (t.Was[k] - lastRoot) + by;
                }
            }
            int steps = Mathf.CeilToInt(dt / Beat);
            var from = Array.ConvertAll(threads, t => t.At[0]);
            for (int s = 1; s <= steps; s++) Step(dt / steps, (float)s / steps, from, ground);
        }
        (lastRoot, lastTurn) = (root, turn);
        foreach (Thread t in threads) Pose(t);
    }

    /// Where it would be if it were stiff.
    static void Hang(Thread t)
    {
        Joint on = t.Joints[0].Parent;
        Vector3 at = on.TransformPoint(t.First.Origin);
        Quaternion turned = on.Rotation;
        for (int k = 0; k < t.At.Length; k++)
        {
            t.Rest[k] = at;
            turned *= t.Turns[k];
            if (k < t.Steps.Length) at += turned * t.Steps[k];
        }
    }

    void Step(float h, float share, Vector3[] from, float ground)
    {
        var capsules = Array.ConvertAll(legs, l => (a: l.from.Position, b: l.to.Position, l.top, l.low));
        for (int i = 0; i < threads.Length; i++)
        {
            Thread t = threads[i];
            float keep = Mathf.Exp(-t.Feel.Calm * h);
            t.At[0] = t.Was[0] = from[i].Lerp(t.Rest[0], share);
            for (int k = 1; k < t.At.Length; k++)
            {
                float shape = t.Feel.Shape * Mathx.Lerp(1f, t.Feel.Limp, (k - 1f) / Mathf.Max(1f, t.At.Length - 2f));
                Vector3 pace = Mathx.Clamp((t.At[k] - t.Was[k]) / h, 7f) * keep + (Vector3.Down * t.Feel.Weight * 0.4f + (t.Rest[k] - t.At[k]) * shape) * h;
                t.Was[k] = t.At[k];
                t.At[k] += pace * h;
            }
        }
        for (int round = 0; round < 3; round++)
        {
            foreach (Thread t in threads)
            {
                if (t.Next == null) continue;
                for (int k = 1; k < t.Apart.Length; k++)
                {
                    // Folds closer than it was cut, but hardly gives when it is pulled.
                    Vector3 way = t.Next.At[k] - t.At[k];
                    float far = way.Length(), good = Mathf.Clamp(far, t.Apart[k] * 0.55f, t.Apart[k] * 1.12f);
                    if (far < 1e-5f || far == good) continue;
                    way *= (far - good) / far * 0.5f;
                    t.At[k] += way;
                    t.Next.At[k] -= way;
                }
            }
            foreach (Thread t in threads)
            {
                Vector3 out_ = t.Joints[0].Parent.Rotation * t.Out;
                for (int k = 1; k < t.At.Length; k++)
                {
                    Vector3 way = t.At[k] - t.At[k - 1];
                    float far = way.Length();
                    if (far > 1e-5f) t.At[k] = t.At[k - 1] + way * (t.Long[k - 1] / far);
                    // Its end, and the middle of what leads to it.
                    float most = 0f;
                    foreach (var leg in capsules)
                    {
                        most = Mathf.Max(most, Off(t.At[k], out_, leg.a, leg.b, leg.top + t.Feel.Thick, leg.low + t.Feel.Thick));
                        most = Mathf.Max(most, Off((t.At[k] + t.At[k - 1]) * 0.5f, out_, leg.a, leg.b, leg.top + t.Feel.Thick, leg.low + t.Feel.Thick));
                    }
                    if (most > 0f)
                    {
                        t.At[k] += out_ * most;
                        t.Was[k] = t.Was[k].Lerp(t.At[k], 0.35f); // it is laid aside, not kicked away
                    }
                    if (t.At[k].Y < ground + 0.02f) t.At[k].Y = ground + 0.02f;
                }
            }
        }
    }

    /// How far a place has to go along this way until it is outside of the leg. A thing on the outside is never pushed inside, however fast the leg comes.
    static float Off(Vector3 place, Vector3 way, Vector3 a, Vector3 b, float top, float low)
    {
        Vector3 axis = b - a, to = place - a;
        float share = to.Dot(axis) / axis.LengthSquared();
        if (share < -0.05f || share > 1.05f) return 0f;
        float thick = Mathf.Lerp(top, low, Mathx.Clamp01(share));
        axis = axis.Normalized();
        to -= axis * to.Dot(axis);
        if (to.LengthSquared() >= thick * thick) return 0f;
        Vector3 across = way - axis * way.Dot(axis);
        float q = across.LengthSquared();
        if (q < 0.05f) return 0f; // the leg points that way itself
        float half = to.Dot(across) / q;
        return Mathf.Min(-half + Mathf.Sqrt(Mathf.Max(0f, half * half - (to.LengthSquared() - thick * thick) / q)), 0.3f);
    }

    static void Pose(Thread t)
    {
        Quaternion above = t.Joints[0].Parent.Rotation;
        for (int k = 0; k < t.Steps.Length; k++)
        {
            Quaternion made = above * t.Turns[k], now = Mathx.FromTo(made * t.Steps[k], t.At[k + 1] - t.At[k]) * made;
            t.Joints[k].LocalRotation = Mathx.Inverse(above) * now;
            above = now.Normalized();
        }
    }
}
