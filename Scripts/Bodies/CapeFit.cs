using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// Measures a human figure for its cape: where the collar runs, and how thick body, arms and legs are with everything it wears.
/// Works on any figure with a human skeleton. Takes a moment, so whoever looks the same shares one of these.
public sealed class CapeFit
{
    public const int Stitches = 13; // measured places in every held row

    /// A stretch of the body around a bone. Everything as this bone sees it.
    public struct Barrel
    {
        public int Bone;
        public Vector3 Origin, Axis, Back;
        public float Low, High;
    }

    // Where the held rows of the cloth lie on him, from left to right, row by row from the top.
    public readonly Vector3[] Yoke = new Vector3[CapeCloth.Held * Stitches], YokeOnShoulder = new Vector3[CapeCloth.Held * Stitches];
    public Vector3 ChestBack, ChestUp, HipMiddle, HipBack, HipUp;
    public Barrel[] Barrels;
    public float[] Radii, Most;
    public readonly float[] Lift = new float[CapeCloth.Held * CapeCloth.Columns]; // how much further out than the collar what he wears reaches
    /// How far behind the chest bone the cloth ends when it lies flat on his back.
    public float Depth;
    /// The pelt over it.
    public readonly FurFit Fur;

    readonly Figure body;

    /// The figure has to stand with its arms down, at its true size and looking along +Z. bare: parts of it that no cloth lies on.
    public CapeFit(Figure body, IEnumerable<MeshInstance3D> parts, float length, Func<string, bool> bare)
    {
        this.body = body;
        Joint chest = body[Bone.UpperChest], hip = body[Bone.Hips], armL = body[Bone.LeftUpperArm], armR = body[Bone.RightUpperArm];
        Vector3 up = Vector3.Up, right = Mathx.OnPlane(armR.Position - armL.Position, up).Normalized(), back = Mathx.Cross(up, right).Normalized();
        Vector3 pelvis = (body[Bone.LeftUpperLeg].Position + body[Bone.RightUpperLeg].Position) * 0.5f;
        ChestBack = chest.InverseTransformDirection(back);
        ChestUp = chest.InverseTransformDirection(up);
        HipBack = hip.InverseTransformDirection(back);
        HipUp = hip.InverseTransformDirection(up);
        HipMiddle = hip.InverseTransformPoint(pelvis);
        List<Piece> pieces = parts.Select(p => Skin(body, p)).ToList();
        Collar(pieces, chest, right, up, back, length);
        List<Piece> under = pieces.Where(p => !bare(p.Name)).ToList();
        Wrap(under, chest, hip, pelvis, right, up, back);
        Fur = new FurFit(body, under.Select(p => (p.At, p.Corners, p.Bones, p.Weights)), Held(chest, back), right, up, back);
    }

    /// The outer side of the cloth where it is held, close enough together that nothing fits between. It goes with his chest and his shoulders.
    IEnumerable<(Vector3, int, float, int)> Held(Joint chest, Vector3 back)
    {
        const int wide = CapeCloth.Columns, close = 4;
        Vector3 At(int r, int c)
        {
            float at = c / (wide - 1f) * (Stitches - 1);
            int k = Mathf.Min((int)at, Stitches - 2);
            return chest.TransformPoint(Yoke[r * Stitches + k].Lerp(Yoke[r * Stitches + k + 1], at - k)) + back * (Lift[r * wide + c] + CapeCloth.Thickness * 1.1f + 0.012f * r);
        }
        for (int r = 0; r < CapeCloth.Held - 1; r++)
            for (int k = 0; k <= close; k++)
                for (int c = 0; c < wide; c++)
                {
                    float side = c / (wide - 1f) * 2f - 1f;
                    yield return (At(r, c).Lerp(At(r + 1, c), (float)k / close), chest.Index, 1f - OnShoulder(side), body[side < 0f ? Bone.LeftShoulder : Bone.RightShoulder].Index);
                }
    }

    /// How much of the cloth's upper edge goes with his shoulder. side: -1 to 1, from end to end.
    public static float OnShoulder(float side) => 0.7f * Mathx.Smooth(0f, 1f, Mathx.Inverse(0.3f, 1f, Mathf.Abs(side)));

    // ---------- the surface ----------

    sealed class Piece
    {
        public string Name;
        public Vector3[] At;
        public int[] Corners, Bones; // bones: four for every point, of the figure
        public float[] Weights;
    }

    /// Where every point of this part is right now.
    public static Vector3[] Places(Figure body, MeshInstance3D part) => Skin(body, part).At;

    static Piece Skin(Figure body, MeshInstance3D part)
    {
        var piece = new Piece { Name = part.Name };
        Skin skin = part.Skin;
        var bones = new int[skin.GetBindCount()];
        var pose = new Transform3D[bones.Length];
        for (int i = 0; i < bones.Length; i++)
        {
            string name = skin.GetBindName(i);
            bones[i] = string.IsNullOrEmpty(name) ? skin.GetBindBone(i) : body.Skeleton.FindBone(name);
            pose[i] = body.Joints[bones[i]].World * skin.GetBindPose(i);
        }
        var at = new List<Vector3>();
        var corners = new List<int>();
        var on = new List<int>();
        var much = new List<float>();
        for (int s = 0; s < part.Mesh.GetSurfaceCount(); s++)
        {
            Godot.Collections.Array arrays = part.Mesh.SurfaceGetArrays(s);
            Vector3[] places = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            int[] whose = arrays[(int)Mesh.ArrayType.Bones].AsInt32Array(), index = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            float[] weights = arrays[(int)Mesh.ArrayType.Weights].AsFloat32Array();
            int each = weights.Length / places.Length, first = at.Count;
            for (int v = 0; v < places.Length; v++)
            {
                Vector3 place = Vector3.Zero;
                for (int k = 0; k < 4; k++)
                {
                    float w = weights[v * each + k];
                    int b = whose[v * each + k];
                    if (w > 0f) place += pose[b] * places[v] * w;
                    on.Add(w > 0f ? bones[b] : -1);
                    much.Add(w);
                }
                at.Add(place);
            }
            foreach (int i in index) corners.Add(first + i);
        }
        piece.At = at.ToArray();
        piece.Corners = corners.ToArray();
        piece.Bones = on.ToArray();
        piece.Weights = much.ToArray();
        return piece;
    }

    // ---------- the collar ----------

    /// The upper rows of the cloth lie on him: over shoulders and neck, then down his back.
    void Collar(List<Piece> pieces, Joint chest, Vector3 right, Vector3 up, Vector3 back, float length)
    {
        Vector3 left = body[Bone.LeftUpperArm].Position, other = body[Bone.RightUpperArm].Position, middle = (left + other) * 0.5f;
        float half = left.DistanceTo(other) * 0.5f, top = body[Bone.Neck].Position.Y - middle.Y;
        float Fall(float x) => 0.07f * Mathf.Pow(Mathf.Abs(x) / (1.05f * half), 4f); // its corners are rounded off over the shoulders

        // His surface seen from behind: across, up, and how far back it reaches.
        var seen = new List<Vector3>();
        foreach (Piece p in pieces)
        {
            Vector3[] flat = Array.ConvertAll(p.At, q => new Vector3((q - middle).Dot(right), q.Y - middle.Y, (q - middle).Dot(back)));
            for (int i = 0; i < p.Corners.Length; i += 3)
            {
                Vector3 a = flat[p.Corners[i]], b = flat[p.Corners[i + 1]], c = flat[p.Corners[i + 2]];
                if (Mathf.Max(a.Y, Mathf.Max(b.Y, c.Y)) < top - 1.2f || Mathf.Min(Mathf.Abs(a.X), Mathf.Abs(b.X)) > half * 1.4f) continue;
                seen.Add(a); seen.Add(b); seen.Add(c);
            }
        }
        float Behind(float x, float y)
        {
            float most = float.NegativeInfinity;
            for (int i = 0; i < seen.Count; i += 3)
            {
                Vector3 a = seen[i], b = seen[i + 1], c = seen[i + 2];
                float area = (b.X - a.X) * (c.Y - a.Y) - (c.X - a.X) * (b.Y - a.Y);
                if (Mathf.Abs(area) < 1e-9f) continue;
                float v = ((x - a.X) * (c.Y - a.Y) - (c.X - a.X) * (y - a.Y)) / area, w = ((b.X - a.X) * (y - a.Y) - (x - a.X) * (b.Y - a.Y)) / area;
                if (v >= 0f && w >= 0f && v + w <= 1f) most = Mathf.Max(most, a.Z + v * (b.Z - a.Z) + w * (c.Z - a.Z));
            }
            return most;
        }

        const int rows = CapeCloth.Held;
        const float fine = 0.01f;
        float step = length / (CapeCloth.Rows - 1);
        int deep = Mathf.CeilToInt((step * rows + half) / fine) + 1;
        var yoke = new Vector3[rows * Stitches];
        System.Threading.Tasks.Parallel.For(0, Stitches, i =>
        {
            float x = Mathf.Lerp(-1.05f, 1.05f, i / (Stitches - 1f)) * half;
            var line = new List<Vector2>(); // back and up, from the top down
            for (int k = 0; k < deep; k++)
            {
                float y = top - k * fine, z = Mathf.Max(Behind(x, y), Mathf.Max(Behind(x - 0.012f, y), Behind(x + 0.012f, y)));
                if (z > -half) line.Add(new Vector2(z, y));
            }
            line.RemoveAll(p => p.Y > top - Fall(x));
            // It starts where neck and shoulders turn into his back.
            int first = 0;
            for (int k = 1; k < line.Count && line[k].Y > top - half * 0.9f; k++) if (line[k].X + line[k].Y > line[first].X + line[first].Y) first = k;
            line = line.GetRange(first, line.Count - first);
            for (int k = 1; k < line.Count; k++) line[k] = new Vector2(Mathf.Max(line[k].X, line[k - 1].X), line[k].Y); // cloth hangs, it does not cling under a ledge
            int at = 0;
            float gone = 0f;
            for (int r = 0; r < rows; r++)
            {
                while (at < line.Count - 1 && gone + line[at].DistanceTo(line[at + 1]) < r * step) { gone += line[at].DistanceTo(line[at + 1]); at++; }
                yoke[r * Stitches + i] = new Vector3(x, line[at].Y, line[at].X);
            }
        });
        // Buckles and seams do not show through so thick a cloth, but it never sinks into him.
        for (int r = 0; r < rows; r++)
        {
            Vector3[] raw = yoke[(r * Stitches)..((r + 1) * Stitches)];
            for (int i = 0; i < Stitches; i++)
            {
                Vector3 even = (raw[Mathf.Max(i - 1, 0)] + raw[i] * 2f + raw[Mathf.Min(i + 1, Stitches - 1)]) * 0.25f;
                yoke[r * Stitches + i] = new Vector3(raw[i].X, even.Y, Mathf.Max(even.Z, Behind(raw[i].X, even.Y)));
            }
        }
        for (int i = 0; i < yoke.Length; i++)
        {
            Vector3 place = middle + right * yoke[i].X + up * yoke[i].Y + back * yoke[i].Z;
            Yoke[i] = chest.InverseTransformPoint(place);
            YokeOnShoulder[i] = body[yoke[i].X < 0f ? Bone.LeftShoulder : Bone.RightShoulder].InverseTransformPoint(place);
        }
    }

    // ---------- the barrels ----------

    void Wrap(List<Piece> pieces, Joint chest, Joint hip, Vector3 pelvis, Vector3 right, Vector3 up, Vector3 back)
    {
        float top = body[Bone.Neck].Position.Y + 0.06f;
        // bone, where its barrel begins and where it points
        var barrels = new List<(Joint bone, Vector3 from, Vector3 to)>();
        Joint[] trunk = { hip, body[Bone.Spine], body[Bone.Chest], chest, body[Bone.Neck] };
        for (int i = 0; i < 4; i++) barrels.Add((trunk[i], i == 0 ? pelvis : trunk[i].Position, trunk[i + 1].Position));
        foreach ((Bone from, Bone to) in new[]
        {
            (Bone.LeftUpperArm, Bone.LeftLowerArm), (Bone.RightUpperArm, Bone.RightLowerArm), (Bone.LeftLowerArm, Bone.LeftHand), (Bone.RightLowerArm, Bone.RightHand),
            (Bone.LeftUpperLeg, Bone.LeftLowerLeg), (Bone.RightUpperLeg, Bone.RightLowerLeg), (Bone.LeftLowerLeg, Bone.LeftFoot), (Bone.RightLowerLeg, Bone.RightFoot)
        }) barrels.Add((body[from], body[from].Position, body[to].Position));

        // Bones without a barrel belong to the next one above them. Feet stay out.
        var home = new int[body.Joints.Length];
        for (int i = 0; i < home.Length; i++)
        {
            Joint joint = body.Joints[i];
            int own = barrels.FindIndex(b => b.bone == joint);
            home[i] = joint == body[Bone.LeftFoot] || joint == body[Bone.RightFoot] ? -1 : own >= 0 ? own : joint.Parent.Index >= 0 ? home[joint.Parent.Index] : -1;
        }

        int count = barrels.Count;
        var frames = barrels.Select(b =>
        {
            Vector3 axis = (b.to - b.from).Normalized();
            return (b.from, axis, back: Mathx.OnPlane(Mathf.Abs(axis.Y) > 0.5f ? back : up, axis).Normalized());
        }).ToArray();
        var low = Enumerable.Repeat(9f, count).ToArray();
        var high = Enumerable.Repeat(-9f, count).ToArray();
        var held = new Vector3[Lift.Length];
        for (int r = 0; r < CapeCloth.Held; r++)
            for (int c = 0; c < CapeCloth.Columns; c++)
            {
                float at = c / (CapeCloth.Columns - 1f) * (Stitches - 1);
                int k = Mathf.Min((int)at, Stitches - 2);
                held[r * CapeCloth.Columns + c] = chest.TransformPoint(Yoke[r * Stitches + k].Lerp(Yoke[r * Stitches + k + 1], at - k));
            }

        var points = new List<(int barrel, float along, float far, float way)>();
        var beyond = new float[held.Length];
        Span<float> share = stackalloc float[count * 3];
        foreach (Piece piece in pieces)
            for (int k = 0; k < piece.Corners.Length; k += 3)
            {
                Vector3 a = piece.At[piece.Corners[k]], b = piece.At[piece.Corners[k + 1]], c = piece.At[piece.Corners[k + 2]];
                Over(a, b, c, held, right, up, back, beyond);
                if (Mathf.Min(a.Y, Mathf.Min(b.Y, c.Y)) > top) continue;
                share.Clear();
                for (int corner = 0; corner < 3; corner++)
                    for (int w = 0; w < 4; w++)
                    {
                        int i = piece.Corners[k + corner] * 4 + w, bone = piece.Bones[i];
                        if (bone >= 0 && home[bone] >= 0) share[corner * count + home[bone]] += piece.Weights[i];
                    }
                int cuts = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max((b - a).Length(), (c - a).Length()) / 0.008f), 1, 40);
                for (int barrel = 0; barrel < count; barrel++)
                {
                    // In a joint it moves with both.
                    if (Mathf.Max(share[barrel], Mathf.Max(share[count + barrel], share[2 * count + barrel])) < 0.35f) continue;
                    var f = frames[barrel];
                    Vector3 beside = Mathx.Cross(f.axis, f.back);
                    for (int x = 0; x <= cuts; x++)
                        for (int y = 0; y <= cuts - x; y++)
                        {
                            Vector3 place = a + (b - a) * ((float)x / cuts) + (c - a) * ((float)y / cuts);
                            if (place.Y > top) continue;
                            Vector3 off = place - f.from;
                            float along = off.Dot(f.axis);
                            Vector3 way = off - f.axis * along;
                            points.Add((barrel, along, Mathf.Min(way.Length(), 0.6f), CapeCloth.Body.Way(way.Dot(f.back), way.Dot(beside)) * CapeCloth.Ways));
                            low[barrel] = Mathf.Min(low[barrel], along);
                            high[barrel] = Mathf.Max(high[barrel], along);
                        }
                }
            }

        const int rings = CapeCloth.Rings, ways = CapeCloth.Ways, size = rings * ways;
        var thick = new float[count * size];
        foreach ((int k, float along, float far, float a) in points)
        {
            float h = (along - low[k]) / Mathf.Max(high[k] - low[k], 1e-4f) * (rings - 1);
            int spot = k * size + Mathf.RoundToInt(h) * ways + Mathf.RoundToInt(a) % ways;
            thick[spot] = Mathf.Max(thick[spot], far);
        }
        Radii = new float[thick.Length];
        Most = new float[count];
        for (int i = 0; i < thick.Length; i++)
        {
            // A gap between two places that were measured is no hole.
            int ring = i / ways * ways, a = i % ways;
            Radii[i] = thick[i] > 0f ? thick[i] : Mathf.Min(thick[ring + (a + 1) % ways], thick[ring + (a + ways - 1) % ways]);
            Most[i / size] = Mathf.Max(Most[i / size], Radii[i]);
        }
        Barrels = new Barrel[count];
        for (int i = 0; i < count; i++)
        {
            Joint bone = barrels[i].bone;
            Barrels[i] = new Barrel
            {
                Bone = bone.Index, Origin = bone.InverseTransformPoint(frames[i].from), Axis = bone.InverseTransformDirection(frames[i].axis), Back = bone.InverseTransformDirection(frames[i].back),
                Low = Mathf.Min(low[i], high[i]), High = Mathf.Max(low[i], high[i])
            };
        }

        for (int r = 0; r < CapeCloth.Held; r++)
            for (int c = 0; c < CapeCloth.Columns; c++)
            {
                int row = r * CapeCloth.Columns, i = row + c;
                float even = (beyond[row + Mathf.Max(c - 1, 0)] + beyond[row + Mathf.Min(c + 1, CapeCloth.Columns - 1)]) * 0.5f;
                Lift[i] = Mathf.Max(beyond[i], even);
                Depth = Mathf.Max(Depth, (held[i] - chest.Position).Dot(back) + Lift[i]);
            }
        Depth += 0.042f;
    }

    /// How far behind the held points this triangle reaches, where it is behind them at all.
    static void Over(Vector3 a, Vector3 b, Vector3 c, Vector3[] held, Vector3 right, Vector3 up, Vector3 back, float[] beyond)
    {
        float ax = a.Dot(right), ay = a.Dot(up), bx = b.Dot(right) - ax, by = b.Dot(up) - ay, cx = c.Dot(right) - ax, cy = c.Dot(up) - ay, area = bx * cy - cx * by;
        if (Mathf.Abs(area) < 1e-9f) return;
        for (int i = 0; i < held.Length; i++)
        {
            float x = held[i].Dot(right) - ax, y = held[i].Dot(up) - ay, v = (x * cy - cx * y) / area, w = (bx * y - x * by) / area;
            if (v < 0f || w < 0f || v + w > 1f) continue;
            float far = (a + (b - a) * v + (c - a) * w - held[i]).Dot(back);
            if (far < 0.2f) beyond[i] = Mathf.Max(beyond[i], far); // what stands further off is an arm or a collar, not what it lies on
        }
    }
}
