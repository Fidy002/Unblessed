using Godot;

namespace Unblessed;

/// What a spare arm feels like doing: it gropes, snatches, kneads, claws, plucks or just hangs, one after the other in no
/// fixed order. Each of them is a clip in Animations/Arm. Every arm has its own seed, its own favourites and its own pace, so no two move alike.
public sealed class ArmWhims
{
    public enum Whim { Dangle, Grope, Grab, Knead, Claw, Pluck }

    const int Whims = 6;
    static readonly string[] names = System.Enum.GetNames<Whim>();
    const float Seam = 0.55f; // seconds one whim takes to turn into the next

    readonly ArmClips clips = ArmClips.All;
    readonly float[] liking = new float[Whims];
    readonly Quaternion[] now, before;
    readonly float pace;
    Rng rng;
    Whim whim = Whim.Dangle;
    float since, length, seam = 1f, high, highPace, aside, asidePace, toHigh, toAside;

    public ArmWhims(int seed)
    {
        rng = new Rng(seed);
        pace = rng.Range(0.8f, 1.25f);
        for (int i = 0; i < Whims; i++) liking[i] = rng.Range(0.4f, 1.6f);
        liking[(int)Whim.Grab] *= 1.8f;
        now = new Quaternion[clips.Joints];
        before = new Quaternion[clips.Joints];
        Choose();
        since = rng.Range(0f, 0.6f) * length; // they do not all begin together
        seam = 1f;
        (high, aside) = (toHigh, toAside);
        Pose();
    }

    /// Degrees it holds itself higher than the clip does, and further ahead: it does not always grope in the same place.
    public float High => high;
    public float Aside => aside;
    /// How far this joint is turned from its rest, see ArmClips.Moved.
    public Quaternion this[int joint] => now[joint];

    public void Step(float dt)
    {
        since += dt * pace;
        seam = Mathf.Min(1f, seam + dt / Seam);
        if (since >= length) Choose();
        high = Mathx.Damp(high, toHigh, ref highPace, 0.4f, dt);
        aside = Mathx.Damp(aside, toAside, ref asidePace, 0.4f, dt);
        Pose();
    }

    void Pose()
    {
        string clip = names[(int)whim];
        float time = Mathx.Repeat(since, clips.Length(clip)), share = Mathx.Smooth(0f, 1f, seam);
        for (int i = 0; i < now.Length; i++) now[i] = share < 1f ? Mathx.Between(before[i], clips.Moved(clip, time, i), share) : clips.Moved(clip, time, i);
    }

    void Choose()
    {
        now.CopyTo(before, 0);
        seam = 0f;
        float sum = 0f;
        for (int i = 0; i < Whims; i++) if (i != (int)whim) sum += liking[i];
        float left = rng.Value * sum;
        Whim next = whim;
        for (int i = 0; i < Whims; i++)
        {
            if (i == (int)whim) continue;
            next = (Whim)i;
            left -= liking[i];
            if (left <= 0f) break;
        }
        whim = next;
        since = 0f;
        bool hangs = whim == Whim.Dangle;
        toHigh = hangs ? 0f : rng.Range(-12f, 12f);
        toAside = hangs ? 0f : rng.Range(-28f, 28f);
        length = whim switch
        {
            Whim.Dangle => rng.Range(1.2f, 2.8f),
            Whim.Grab => clips.Length(nameof(Whim.Grab)) - 0.01f, // from beginning to end
            _ => rng.Range(2.5f, 5f)
        };
    }
}
