using System;
using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// Where a man has to stand for a blow to go through him. It is looked up in the movement itself, so it is right for whatever is held,
/// however long the arms are, and still right after the movement has been changed by hand.
public static class Meeting
{
    const int Looks = 40, Points = 16;
    const float Bin = 0.25f, Farthest = 24f, Aside = 0.7f;
    const float Man = 1.5f; // of his height, so much is surely in the way

    /// Metres from its middle; 0: it goes over his head wherever he stands. The body has to stand at the origin, looking ahead, and has to be
    /// posed anew afterwards. bearing: which way the blow goes. edges: all it could strike with, by the names of the grips.
    public static float Of(Mixer mixer, Stroke blow, float bearing, IReadOnlyList<(string name, Func<Edge> now)> edges)
    {
        Vector3 way = Mathx.Way(bearing), side = Mathx.Way(bearing + 90f);
        var met = new int[(int)(Farthest / Bin)];
        foreach ((float from, float to, string[] what) in blow.Cuts)
            for (int look = 0; look <= Looks; look++)
            {
                mixer.Clear();
                mixer.Show(blow.Way.Clip, Mathx.Lerp(from, to, look / (float)Looks), 1f);
                mixer.Pose(1f);
                foreach ((string name, Func<Edge> now) in edges)
                {
                    if (what.Length > 0 && Array.IndexOf(what, name) < 0) continue;
                    Edge edge = now();
                    for (int p = 0; p <= Points; p++)
                    {
                        Vector3 at = edge.Heel.Lerp(edge.Tip, p / (float)Points);
                        if (at.Y > Man || at.Y < -0.6f || at.Dot(way) < 0f || Mathf.Abs(at.Dot(side)) > Aside) continue;
                        // A man is not a point.
                        int bin = (int)(at.Dot(way) / Bin);
                        for (int b = Mathf.Max(0, bin - 1); b <= bin + 1 && b < met.Length; b++) met[b]++;
                    }
                }
            }
        int most = 0;
        foreach (int m in met) most = Mathf.Max(most, m);
        // As far out as it is still good: nobody that large wants a man between his feet.
        return most == 0 ? 0f : (Array.FindLastIndex(met, m => m >= 0.6f * most) + 0.5f) * Bin;
    }
}
