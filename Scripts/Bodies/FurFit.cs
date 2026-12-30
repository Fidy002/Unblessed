using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace Unblessed;

/// Measures a human figure for the pelt over its cape: a ring around the neck that lies over both shoulders, chest and back and is
/// closed all the way round. It is stretched over everything he wears there, and every place of it goes with the same bones as
/// what lies under it. Belongs to a CapeFit.
public sealed class FurFit
{
    /// Places around the neck, the first one in front, and from the neck to the lower edge.
    public const int Around = 72, Along = 16, Count = Around * Along;
    const int Four = 4;


    /// The bones that move it.
    public int[] Bones;
    /// How much each of them does, place by place.
    public float[] Shares;
    public Vector3[] Places; // while he stands as he was made, arms out
    public Transform3D[] Back; // from there to each bone
    /// The size of a tile of hair, from the neck to the edge, and how far down it a row lies, in tiles.
    public float[] Tiles;


    /// pieces: all that lies under it. cloth: the upper rows of the cape.
    public FurFit(Figure body, IEnumerable<(Vector3[] at, int[] corners, int[] bones, float[] weights)> pieces, IEnumerable<(Vector3 at, int bone, float share, int other)> cloth, Vector3 right, Vector3 up, Vector3 back)
    {
        Vector3 left = body[Bone.LeftUpperArm].Position, other = body[Bone.RightUpperArm].Position, neck = body[Bone.Neck].Position;
        Vector3 ahead = -back, core = (left + other) * 0.5f - up * 0.05f;
        float half = left.DistanceTo(other) * 0.5f, wide = half * 0.8f;

        // ---------- what lies under it ----------

        var index = new Dictionary<int, int>();
        var list = new List<int>();
        int Known(int bone)
        {
            if (index.TryGetValue(bone, out int k)) return k;
            list.Add(bone);
            return index[bone] = list.Count - 1;
        }
        var at = new List<Vector3>();
        var on = new List<(int bone, float much)[]>();
        var taken = new HashSet<Vector3I>(); // one for every few millimetres is enough
        float low = core.Y - 0.24f, high = neck.Y + 0.22f;
        foreach ((Vector3[] places, int[] corners, int[] bones, float[] weights) in pieces)
            for (int i = 0; i < corners.Length; i += 3)
            {
                int ia = corners[i], ib = corners[i + 1], ic = corners[i + 2];
                Vector3 a = places[ia], b = places[ib] - a, c = places[ic] - a;
                float y = a.Y + (b.Y + c.Y) / 3f;
                if (y < low || y > high || Mathf.Abs((a - core).Dot(right)) > half + 0.3f) continue;
                int cuts = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(b.Length(), c.Length()) / 0.012f), 1, 30);
                for (int u = 0; u <= cuts; u++)
                    for (int v = 0; v <= cuts - u; v++)
                    {
                        float s = (float)u / cuts, t = (float)v / cuts;
                        Vector3 place = a + b * s + c * t;
                        if (!taken.Add((Vector3I)(place * 200f).Round())) continue;
                        var moved = new List<(int, float)>(Four * 3);
                        foreach ((int corner, float share) in new[] { (ia, 1f - s - t), (ib, s), (ic, t) })
                            for (int w = 0; w < Four; w++)
                                if (share > 0f && weights[corner * Four + w] > 0f && bones[corner * Four + w] >= 0) moved.Add((Known(bones[corner * Four + w]), weights[corner * Four + w] * share));
                        at.Add(place);
                        on.Add(moved.ToArray());
                    }
            }
        foreach ((Vector3 held, int bone, float share, int second) in cloth)
        {
            at.Add(held);
            on.Add(new[] { (Known(bone), share), (Known(second), 1f - share) });
        }
        int all = at.Count, many = list.Count;
        Bones = list.ToArray();
        Vector3[] seen = at.ToArray();

        // ---------- its shape ----------

        // Everything is seen from a line between his shoulders: the pelt lies as far out from it as the outermost thing.
        Vector3 Heart(Vector3 p) => core + right * Mathf.Clamp((p - core).Dot(right), -wide, wide);

        const int fine = 40;
        var ways = new Vector3[Around * fine];
        var hearts = new Vector3[Around * fine];
        var far = new float[Around * fine];
        var hem = new float[Around];
        float side = half + 0.17f, front = 0.2f, rear = 0.26f;
        for (int c = 0; c < Around; c++)
        {
            float turn = c * Mathf.Tau / Around, sin = Mathf.Sin(turn), cos = Mathf.Cos(turn);
            float shoulder = sin * sin;
            Vector3 inner = neck + right * (0.112f * sin) + ahead * (0.125f * cos) + up * (Mathx.Lerp(0.03f, 0f, cos));
            // The lower edge has corners, or the arms would leave too little of it for his chest.
            float x = Mathf.Sign(sin) * Mathf.Pow(Mathf.Abs(sin), 0.8f) * side, z = Mathf.Sign(cos) * Mathf.Pow(Mathf.Abs(cos), 0.8f) * (cos > 0f ? front : rear);
            hem[c] = core.Y - 0.075f + 0.012f * shoulder - 0.02f * Mathf.Max(0f, cos) * cos * cos + 0.007f * Mathf.Sin(turn * 5f + 0.6f) + 0.005f * Mathf.Sin(turn * 11f + 2f);
            Vector3 outer = core + right * x + ahead * z - up * 0.16f, top = core + right * (x * 0.8f) + ahead * (z * 0.8f) + up * 0.16f;
            for (int a = 0; a < fine; a++)
            {
                float t = a / (fine - 1f);
                Vector3 p = inner.Lerp(top, t).Lerp(top.Lerp(outer, t), t); // over the shoulder in an arc
                int i = a * Around + c;
                hearts[i] = Heart(p);
                ways[i] = (p - hearts[i]).Normalized();
            }
        }
        const float beside = 0.017f;
        Parallel.For(0, far.Length, i =>
        {
            Vector3 heart = hearts[i], way = ways[i];
            float most = 0.05f;
            foreach (Vector3 p in seen)
            {
                Vector3 off = p - heart;
                float t = off.Dot(way);
                if (t > most && off.LengthSquared() - t * t < beside * beside) most = t;
            }
            far[i] = most;
        });
        // Thick hide spans from one high place to the next instead of following every edge.
        var raw = (float[])far.Clone();
        var even = new float[far.Length];
        for (int round = 0; round < 24; round++)
        {
            for (int a = 0; a < fine; a++)
                for (int c = 0; c < Around; c++)
                {
                    int i = a * Around + c, l = a * Around + (c + Around - 1) % Around, r = a * Around + (c + 1) % Around, u = a > 0 ? i - Around : i, d = a < fine - 1 ? i + Around : i;
                    even[i] = Mathf.Max(raw[i], (far[l] + far[r] + far[u] + far[d]) * 0.25f);
                }
            (far, even) = (even, far);
        }

        // From the neck to the edge in even steps. The first and the last row are turned in: that makes the edges thick.
        Places = new Vector3[Count];
        var line = new Vector3[fine];
        for (int c = 0; c < Around; c++)
        {
            int last = fine - 1;
            for (int a = 0; a < fine; a++)
            {
                line[a] = hearts[a * Around + c] + ways[a * Around + c] * (far[a * Around + c] + Off);
                if (a > fine / 2 && line[a].Y < hem[c]) { last = a; break; }
            }
            if (line[last].Y < hem[c]) line[last] = line[last - 1].Lerp(line[last], Mathf.Clamp((line[last - 1].Y - hem[c]) / (line[last - 1].Y - line[last].Y + 1e-5f), 0f, 1f));
            float length = 0f;
            for (int a = 1; a <= last; a++) length += line[a].DistanceTo(line[a - 1]);
            float gone = 0f;
            int k = 0;
            for (int a = 1; a < Along - 1; a++)
            {
                float goal = length * (a - 1f) / (Along - 3f);
                while (k < last - 1 && gone + line[k].DistanceTo(line[k + 1]) < goal) { gone += line[k].DistanceTo(line[k + 1]); k++; }
                Places[a * Around + c] = line[k].Lerp(line[k + 1], Mathf.Clamp((goal - gone) / Mathf.Max(line[k].DistanceTo(line[k + 1]), 1e-5f), 0f, 1f));
            }
            Vector3 first = Places[Around + c], end = Places[(Along - 2) * Around + c];
            Places[c] = first + (neck + up * (first - neck).Dot(up) - first).Normalized() * 0.012f - up * 0.028f;
            Places[(Along - 1) * Around + c] = end + (Heart(end) - end).Flat().Normalized() * 0.022f - up * 0.006f;
        }

        // ---------- what moves it ----------

        Shares = new float[Count * many];
        Parallel.For(0, Count, i =>
        {
            Vector3 p = Places[i], way = (p - Heart(p)).Normalized();
            // The outermost things count, not what is hidden below them.
            float most = 0f;
            foreach (Vector3 q in seen)
            {
                Vector3 off = q - p;
                float sq = off.LengthSquared(), high = off.Dot(way);
                if (sq < 0.06f * 0.06f && sq - high * high < 0.02f * 0.02f) most = Mathf.Max(most, high + 1f);
            }
            float sum = 0f;
            for (int k = 0; k < all; k++)
            {
                Vector3 off = seen[k] - p;
                float sq = off.LengthSquared();
                if (most > 0f ? sq > 0.06f * 0.06f || off.Dot(way) + 1f < most - 0.03f : sq > 0.2f * 0.2f) continue;
                float high = off.Dot(way), below = most > 0f ? most - 1f - high : 0f;
                float much = Mathf.Exp(-(sq - high * high) / (2f * 0.02f * 0.02f) - below / 0.004f) + 1e-9f / (sq + 1e-4f);
                foreach ((int bone, float share) in on[k]) { Shares[i * many + bone] += much * share; sum += much * share; }
            }
            if (sum > 0f) for (int b = 0; b < many; b++) Shares[i * many + b] /= sum;
        });
        var soft = new float[Shares.Length];
        for (int round = 0; round < 8; round++)
        {
            for (int a = 0; a < Along; a++)
                for (int c = 0; c < Around; c++)
                {
                    int i = a * Around + c, l = a * Around + (c + Around - 1) % Around, r = a * Around + (c + 1) % Around, u = a > 0 ? i - Around : i, d = a < Along - 1 ? i + Around : i;
                    for (int b = 0; b < many; b++) soft[i * many + b] = Shares[i * many + b] * 0.4f + (Shares[l * many + b] + Shares[r * many + b] + Shares[u * many + b] + Shares[d * many + b]) * 0.15f;
                }
            (Shares, soft) = (soft, Shares);
        }
        Back = Array.ConvertAll(Bones, b => body.Rest[b].AffineInverse());
        Transform3D[] stands = Array.ConvertAll(Bones, b => body.Joints[b].World * body.Rest[b].AffineInverse());

        // ---------- its hair ----------

        // Fine at the neck, coarse at the edge, so that it is of one piece all the way round.
        
        Tiles = new float[Along];
        float Round(int a)
        {
            float sum = 0f;
            for (int c = 0; c < Around; c++) sum += Places[a * Around + c].DistanceTo(Places[a * Around + (c + 1) % Around]);
            return sum;
        }
        for (int a = 1; a < Along; a++)
        {
            float step = 0f;
            for (int c = 0; c < Around; c++) step += Places[a * Around + c].DistanceTo(Places[(a - 1) * Around + c]) / Around;
            Tiles[a] = Tiles[a - 1] + step * Turns / ((Round(a) + Round(a - 1)) * 0.5f);
        }
        for (int i = 0; i < Count; i++) Places[i] = Unposed(Places[i], Shares, i);

        // He stood with his arms down. But the bones bend his armour from the pose it was made in, arms out: only from there
        // the pelt is bent just as what lies under it.
        Vector3 Unposed(Vector3 p, float[] shares, int i)
        {
            var sum = new Transform3D(new Basis(Vector3.Zero, Vector3.Zero, Vector3.Zero), Vector3.Zero);
            for (int b = 0; b < many; b++)
            {
                float share = shares[i * many + b];
                sum.Basis = new Basis(sum.Basis.X + stands[b].Basis.X * share, sum.Basis.Y + stands[b].Basis.Y * share, sum.Basis.Z + stands[b].Basis.Z * share);
                sum.Origin += stands[b].Origin * share;
            }
            return sum.AffineInverse() * p;
        }
    }

    /// Tiles of hair once around him.
    public const int Turns = 6;
    /// How far above everything the hide lies.
    const float Off = 0.012f;
}
