using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace Unblessed;

/// A stretch of the edge between two terraces of the land, where it is a cliff. See WorldPlan.Lie. Its ends run out into the slope.
public sealed class Ledge
{
    const float Cell = 4.5f, Apart = 3f; // metres: how finely it is looked for, and from one corner to the next
    const float Seen = 0.1f;  // from this much of a cliff on it gets a wall
    const int Least = 4, Most = 40; // corners

    public readonly Vector2[] Rim, Out; // its corners, and at each of them the way downhill
    public readonly float[] Sheer;

    Ledge(List<Vector2> rim, List<Vector2> out_, List<float> sheer, int from, int count)
    {
        Rim = rim.GetRange(from, count).ToArray();
        Out = out_.GetRange(from, count).ToArray();
        Sheer = sheer.GetRange(from, count).ToArray();
    }

    /// All of a land.
    public static List<Ledge> Find(WorldPlan plan)
    {
        const int cells = (int)(WorldPlan.Size / Cell), row = cells + 1;
        const float half = WorldPlan.Size * 0.5f;
        var heights = new float[row * row];
        Parallel.For(0, row, z =>
        {
            for (int x = 0; x < row; x++) heights[z * row + x] = plan.Broad(new Vector2(x * Cell - half, z * Cell - half));
        });
        float low = Mathf.Inf, high = -Mathf.Inf;
        foreach (float height in heights) { low = Mathf.Min(low, height); high = Mathf.Max(high, height); }

        var all = new List<Ledge>();
        for (int terrace = -20; terrace < 20; terrace++)
        {
            float level = plan.EdgeHeight(terrace);
            if (level > low && level < high) Trace(plan, heights, cells, level, all);
        }
        return all;
    }

    /// Follows one height all over the land.
    static void Trace(WorldPlan plan, float[] heights, int cells, float level, List<Ledge> all)
    {
        int row = cells + 1;
        const float half = WorldPlan.Size * 0.5f;
        // Where it crosses the lines of the grid, and with which other crossings each is connected. A crossing is known by its line.
        var points = new Dictionary<int, Vector2>();
        var links = new Dictionary<int, (int a, int b)>();
        var order = new List<int>();

        int Cross(int x, int z, bool down)
        {
            int key = (z * row + x) * 2 + (down ? 1 : 0);
            if (points.ContainsKey(key)) return key;
            float a = heights[z * row + x], b = down ? heights[(z + 1) * row + x] : heights[z * row + x + 1], share = (level - a) / (b - a);
            points[key] = new Vector2((x + (down ? 0f : share)) * Cell - half, (z + (down ? share : 0f)) * Cell - half);
            links[key] = (-1, -1);
            order.Add(key);
            return key;
        }
        void Join(int a, int b)
        {
            links[a] = links[a].a < 0 ? (b, -1) : (links[a].a, b);
            links[b] = links[b].a < 0 ? (a, -1) : (links[b].a, a);
        }

        for (int z = 0; z < cells; z++)
            for (int x = 0; x < cells; x++)
            {
                bool a = heights[z * row + x] > level, b = heights[z * row + x + 1] > level, c = heights[(z + 1) * row + x] > level, d = heights[(z + 1) * row + x + 1] > level;
                if (a == b && a == c && a == d) continue;
                if (a == d && b == c)
                {
                    // Both ways over a saddle are right.
                    Join(Cross(x, z, false), Cross(x, z, true));
                    Join(Cross(x, z + 1, false), Cross(x + 1, z, true));
                    continue;
                }
                int first = -1;
                void Met(int key) { if (first < 0) first = key; else Join(first, key); }
                if (a != b) Met(Cross(x, z, false));
                if (c != d) Met(Cross(x, z + 1, false));
                if (a != c) Met(Cross(x, z, true));
                if (b != d) Met(Cross(x + 1, z, true));
            }

        var done = new HashSet<int>();
        foreach (int start in order)
        {
            if (done.Contains(start)) continue;
            var line = new LinkedList<Vector2>();
            line.AddLast(points[start]);
            done.Add(start);
            for (int way = 0; way < 2; way++)
                for (int next = way == 0 ? links[start].a : links[start].b, before = start; next >= 0 && done.Add(next);)
                {
                    if (way == 0) line.AddLast(points[next]); else line.AddFirst(points[next]);
                    int on = links[next].a == before ? links[next].b : links[next].a;
                    before = next;
                    next = on;
                }
            // It has come back to where it began.
            int end = links[start].b;
            if (end >= 0 && line.Count > 2 && line.Last.Value == points[end]) line.AddLast(points[start]);
            Cut(plan, line, level, all);
        }
    }

    /// Corners at even distances, exactly on the edge, and of them only the stretches where it is a cliff.
    static void Cut(WorldPlan plan, LinkedList<Vector2> line, float level, List<Ledge> all)
    {
        List<Vector2> rim = new(), out_ = new();
        List<float> sheer = new();
        float left = 0f;
        Vector2 last = line.First.Value;
        foreach (Vector2 next in line)
        {
            float far = last.DistanceTo(next);
            for (; left <= far; left += Apart) Add(far > 0f ? last.Lerp(next, left / far) : next);
            left -= far;
            last = next;
        }

        void Add(Vector2 at)
        {
            Vector2 up = Vector2.Zero;
            for (int i = 0; i < 2; i++)
            {
                float height = plan.Broad(at);
                up = new Vector2(plan.Broad(at + new Vector2(1.5f, 0f)) - height, plan.Broad(at + new Vector2(0f, 1.5f)) - height) / 1.5f;
                float slope = up.Length();
                if (slope < 0.03f) break;
                at += Mathx.Clamp(up * ((level - height) / (slope * slope)), 1.5f);
            }
            rim.Add(at);
            out_.Add(-up.Normalized());
            sheer.Add(plan.Lie(at).Sheer);
        }

        for (int i = 0; i < rim.Count; i++)
        {
            if (sheer[i] < Seen) continue;
            int from = i;
            while (i + 1 < rim.Count && sheer[i + 1] >= Seen) i++;
            if (i - from + 1 < Least) continue;
            // In pieces that share a corner, so that not all of it is drawn when only its end is in sight.
            for (int at = from; at < i; at += Most - 1) all.Add(new Ledge(rim, out_, sheer, at, Mathf.Min(Most, i - at + 1)));
        }
    }
}
