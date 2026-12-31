using System;
using Godot;

namespace Unblessed;

/// Which part of a clip shows a blow, in seconds of the clip: where it starts, how far it is drawn back, from where to
/// where the blade cuts, where it has settled. At() lays this over the timeline of an AttackDef as one smooth curve:
/// drawn slowly, held if it is one of those, let go fast, run out softly. Nothing in between starts or stops with a jerk.
public readonly struct Strike
{
    public const float DrawnAt = 0.62f; // share of the windup

    public readonly string Clip, Recovery; // Recovery: the clip that goes on where the first one ends
    public readonly float From, Draw, Hit, HitEnd, To;
    /// Share of the windup at which he is drawn back.
    public float Raised { get; init; } = DrawnAt;
    /// It ends as fast as it was made, rather than running out softly: then it is seen in the game just as in the editor.
    public bool AsMade { get; init; }

    public Strike(string clip, float from, float draw, float hit, float hitEnd, float to, string recovery = null)
    { Clip = clip; From = from; Draw = draw; Hit = hit; HitEnd = hitEnd; To = to; Recovery = recovery; }

    /// by: seconds until it is drawn back. Below 0: as with any other blow.
    public float At(float time, in AttackDef def, float by = -1f)
    {
        float live = def.Windup + def.Active, drawn = by >= 0f ? by : (def.Windup - def.Hold) * Raised, end = live + Mathf.Max(def.Recovery, 0.01f);
        bool holds = def.Hold > 0f; // drawn back it keeps sinking a little: never a statue
        Span<float> x = holds ? stackalloc float[] { 0f, drawn, drawn + def.Hold, def.Windup, live, end } : stackalloc float[] { 0f, drawn, def.Windup, live, end };
        Span<float> y = holds ? stackalloc float[] { From, Mathx.Lerp(From, Draw, 0.93f), Draw, Hit, HitEnd, To } : stackalloc float[] { From, Draw, Hit, HitEnd, To };
        if (time <= 0f) return From;
        if (time >= end) return To;
        int i = 0;
        while (time > x[i + 1]) i++;
        float width = x[i + 1] - x[i], t = (time - x[i]) / width, t2 = t * t, t3 = t2 * t;
        return (2f * t3 - 3f * t2 + 1f) * y[i] + (t3 - 2f * t2 + t) * width * Slope(x, y, i)
            + (3f * t2 - 2f * t3) * y[i + 1] + (t3 - t2) * width * (AsMade && i + 1 == x.Length - 1 ? (y[i + 1] - y[i]) / width : Slope(x, y, i + 1));
    }

    /// Of a curve that never runs backwards (Fritsch and Carlson).
    static float Slope(ReadOnlySpan<float> x, ReadOnlySpan<float> y, int i)
    {
        if (i == x.Length - 1) return 0f;
        float after = (y[i + 1] - y[i]) / (x[i + 1] - x[i]);
        if (i == 0) return after;
        float before = (y[i] - y[i - 1]) / (x[i] - x[i - 1]);
        return before * after <= 0f ? 0f : 2f * before * after / (before + after);
    }
}
