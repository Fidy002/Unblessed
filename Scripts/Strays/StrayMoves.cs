using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// The movements of one stray: files in Animations, played on its puppet. How it stands, walks, runs and strikes is all in there.
/// Where its feet then really are, how long its limbs are and what it looks at is up to StrayRig.
sealed class StrayMoves
{
    /// Right arm, left arm, right leg, left leg.
    public static readonly string[] Limbs = { "armR_", "armL_", "beinR_", "beinL_" };

    /// Where a limb is on the whole in one clip. Middle: over a full round. Lift: how much higher than Lowest it gets.
    readonly record struct Way(Vector3 Middle, float Lowest, float Lift);

    sealed class Measured { public float Walk, Run; public readonly Dictionary<string, Way[]> Ways = new(); }

    static readonly Dictionary<StrayKind, Measured> measured = new();
    static readonly string[] paces = { "Still", "Lies", "Walk", "Run" };

    /// What there is for each kind.
    public static string[] Clips(StrayKind kind) => kind switch
    {
        StrayKind.Wolf => paces.Concat(new[] { "Charge", "Snap" }).ToArray(),
        StrayKind.Pilgrim => paces.Append("Dart").ToArray(),
        StrayKind.Sexton => new[] { "Still", "Lies", "Walk", "Stab" }, // nothing makes him run
        _ => paces.Concat(new[] { "Leap", "Slam" }).ToArray()
    };

    /// Which seconds of the clip are which part of the blow.
    static Strike Blow(StrayAct act) => act switch
    {
        StrayAct.Slam => new Strike("Slam", 0f, 0.43f, 0.72f, 0.9f, 1.74f),
        StrayAct.Charge => new Strike("Charge", 0f, 0.51f, 0.85f, 1.6f, 2.29f),
        StrayAct.Snap => new Strike("Snap", 0f, 0.33f, 0.55f, 0.71f, 1.35f),
        StrayAct.Dart => new Strike("Dart", 0f, 0.48f, 0.8f, 1.28f, 2.42f),
        StrayAct.Stab => new Strike("Stab", 0f, 0.57f, 0.95f, 1.12f, 2.16f),
        _ => new Strike("Leap", 0f, 0.4f, 0.66f, 1.12f, 1.91f)
    };

    public readonly Figure Body;
    public readonly Joint Pelvis, Chest, Neck, Head, Jaw;
    public readonly Joint[] Uppers, Lowers, Ends, Tail;
    readonly Mixer mixer;
    readonly Momentum momentum;
    readonly Measured all;
    readonly bool[] ofLimb;
    readonly bool runs;
    readonly Vector3[] stepped = new Vector3[4], tips = new Vector3[4];
    readonly float[] lifted = new float[4], raised = new float[4];
    Strike blow;
    float struck, share, sharePace, doze, dozePace;

    public StrayMoves(StrayKind kind, Skeleton3D puppet, bool upright)
    {
        Body = new Figure(puppet);
        string[] clips = Clips(kind);
        runs = clips.Contains("Run");
        mixer = new Mixer(kind.ToString(), Body, clips);
        momentum = new Momentum(Body);
        (Pelvis, Chest, Neck, Head, Jaw) = (Body.Find("pelvis"), Body.Find("chest"), Body.Find("neck"), Body.Find("head"), Body.Find("jaw"));
        Joint[] Of(string part) => Array.ConvertAll(Limbs, l => Body.Find(l + part));
        (Uppers, Lowers, Ends) = (Of("upper"), Of("lower"), Of("end"));
        Tail = Array.FindAll(Body.Joints, j => j.Name.StartsWith("tail"));
        ofLimb = Array.ConvertAll(Body.Joints, j => Limbs.Any(j.Name.StartsWith));
        if (!measured.TryGetValue(kind, out all)) measured[kind] = all = Measure(upright);
    }

    Measured Measure(bool upright)
    {
        var found = new Measured();
        int[] soles = Ends.Skip(upright ? 2 : 0).Select(e => e.Index).ToArray();
        float Stride(string name) => Mathf.Max(ClipLibrary.StrideOf(mixer.Clip(name), Body, Vector3.Up, Mathx.Ahead, soles), 0.3f);
        found.Walk = Stride("Walk");
        found.Run = runs ? Stride("Run") : found.Walk;
        foreach (string name in runs ? paces : paces[..3])
        {
            Clip clip = mixer.Clip(name);
            found.Ways[name] = Array.ConvertAll(Ends, end =>
            {
                Vector3 sum = Vector3.Zero;
                float least = float.MaxValue, most = float.MinValue;
                for (int p = 0; p < clip.Pictures - 1; p++)
                {
                    Vector3 at = ClipLibrary.PlaceOf(clip, Body, end.Index, p);
                    sum += at;
                    (least, most) = (Mathf.Min(least, at.Y), Mathf.Max(most, at.Y));
                }
                return new Way((sum / (clip.Pictures - 1)).Flat(), least, most - least);
            });
        }
        return found;
    }

    /// Metres one round of all limbs covers. run: from walking, 0, to running, 1.
    public float Stride(float run) => Mathx.Lerp(all.Walk, all.Run, run);

    /// How far the blow has taken over, 0 to 1.
    public float Share => share;
    /// Where the last joint of this limb is, and how far its blow has lifted it off the ground.
    public Vector3 Tip(int limb) => tips[limb];
    public float Raised(int limb) => raised[limb];
    /// The same for the steps alone, whatever the rest of it is doing.
    public Vector3 Stepped(int limb) => stepped[limb];
    public float Lifted(int limb) => lifted[limb];

    /// The blows of a weapon it has found.
    public void Learn(StrayKind kind, IEnumerable<string> clips) => mixer.Learn(kind.ToString(), clips.ToArray());
    /// Metres to a man whom this blow meets best, for one of size 1. 0: nobody.
    public float Meets(Stroke blow, Func<Edge> edge)
    {
        float far = Meeting.Of(mixer, blow, 0f, new[] { ("right", edge) });
        Body.Spread();
        return far;
    }

    /// learnt: null if it is one of its own.
    public void Begin(StrayAct act, Stroke learnt)
    {
        if (share > 0.05f) momentum.Change(0.2f);
        blow = learnt?.Way ?? Blow(act);
    }

    /// moving: how much of its steps is to be seen. reach: how far they go compared to those in the clip, and which way.
    /// time: since its blow began, below 0 if there is none.
    public void Pose(float dt, float beat, float cycle, float moving, float run, bool dozes, float reach, Quaternion way, float time, in AttackDef attack)
    {
        float d = Mathf.Max(dt, 1e-5f);
        doze = Mathx.Damp(doze, dozes ? 1f : 0f, ref dozePace, 0.4f, d);
        share = Mathx.Damp(share, time >= 0f ? 1f : 0f, ref sharePace, time >= 0f ? 0.04f : 0.12f, d);
        if (!runs) run = 0f;
        Span<float> weights = stackalloc float[] { (1f - moving) * (1f - doze), (1f - moving) * doze, moving * (1f - run), moving * run };
        mixer.Clear();
        mixer.Loop("Still", beat, weights[0]);
        mixer.Loop("Lies", beat, weights[1]);
        mixer.Loop("Walk", cycle * mixer.Length("Walk"), weights[2]);
        if (runs) mixer.Loop("Run", cycle * mixer.Length("Run"), weights[3]);
        mixer.Pose(1f);

        for (int l = 0; l < 4; l++)
        {
            Vector3 at = Ends[l].Position, middle = Vector3.Zero;
            float lowest = 0f, lift = 0f;
            for (int c = 0; c < (runs ? 4 : 3); c++)
            {
                Way w = all.Ways[paces[c]][l];
                middle += w.Middle * weights[c];
                lowest += w.Lowest * weights[c];
                lift += w.Lift * weights[c];
            }
            stepped[l] = middle + way * ((at.Flat() - middle) * reach);
            // Between two keys a standing foot is never quite still. What is lower than this counts as standing.
            float stands = Mathf.Max(0.1f * lift, 0.008f);
            lifted[l] = Mathf.Max(0f, at.Y - lowest - stands) * Mathf.Max(lift, 0.02f) / Mathf.Max(lift - stands, 0.008f);
        }

        if (share > 0.001f)
        {
            if (time >= 0f) struck = blow.At(time, attack);
            // Its trunk goes on swaying with its steps while it strikes.
            foreach (Joint j in Body.Joints)
            {
                Quaternion strikes = mixer.Local(blow.Clip, struck, j);
                if (!ofLimb[j.Index]) strikes *= mixer.Local("Still", 0f, j).Inverse() * j.LocalRotation;
                j.LocalRotation = Mathx.Between(j.LocalRotation, strikes.Normalized(), share);
            }
            Pelvis.LocalPosition += (mixer.Place(blow.Clip, struck) - mixer.Place("Still", 0f)) * share;
        }
        momentum.Apply(dt);
        for (int l = 0; l < 4; l++)
        {
            tips[l] = Ends[l].Position;
            if (share <= 0.001f) { raised[l] = 0f; continue; }
            // Not as it is shown: there it rises and falls with a trunk that is on its way.
            (int a, int b, float t) = mixer.Clip(blow.Clip).At(struck);
            float High(int picture) => ClipLibrary.PlaceOf(mixer.Clip(blow.Clip), Body, Ends[l].Index, picture).Y;
            raised[l] = Mathf.Max(0f, Mathx.Lerp(High(a), High(b), t) - all.Ways["Still"][l].Lowest - 0.03f);
        }
    }
}
