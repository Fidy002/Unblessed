using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// Beats a mesh out of shape for good. The same blows in the same order give the same wreck on every machine.
public sealed class Dents
{
    const float Deepest = 0.62f; // of the way to the middle a point can be driven in

    readonly ArrayMesh mesh;
    readonly List<Godot.Collections.Array> surfaces = new();
    readonly List<Material> looks = new();
    readonly List<int> firsts = new(); // where the points of each surface begin
    readonly Vector3[] whole, points, normals;
    readonly float[] tangents, soft; // soft: 0 where it hangs from its chains, 1 where it gives

    /// Gives this part a mesh of its own. Its axis is its Y. Between these two heights it gets firm.
    public Dents(MeshInstance3D part, float softBelow, float firmAbove)
    {
        var all = new List<Vector3>();
        var sides = new List<Vector3>();
        var along = new List<float>();
        for (int s = 0; s < part.Mesh.GetSurfaceCount(); s++)
        {
            Godot.Collections.Array one = part.Mesh.SurfaceGetArrays(s);
            surfaces.Add(one);
            looks.Add(part.GetActiveMaterial(s));
            firsts.Add(all.Count);
            all.AddRange(one[(int)Mesh.ArrayType.Vertex].AsVector3Array());
            sides.AddRange(one[(int)Mesh.ArrayType.Normal].AsVector3Array());
            along.AddRange(one[(int)Mesh.ArrayType.Tangent].AsFloat32Array());
        }
        whole = all.ToArray();
        points = all.ToArray();
        normals = sides.ToArray();
        tangents = along.Count == all.Count * 4 ? along.ToArray() : null;
        soft = new float[whole.Length];
        for (int i = 0; i < soft.Length; i++) soft[i] = 1f - Mathx.Smooth(0f, 1f, Mathx.Inverse(softBelow, firmAbove, whole[i].Y));
        part.Mesh = mesh = new ArrayMesh();
        Show();
    }

    /// at: anywhere near the struck place, in the space of the mesh. force: 1 for a heavy blow.
    /// show: false while many are made up for at once, except for the last.
    public void Beat(Vector3 at, float force, bool show = true)
    {
        var dice = new Rng(unchecked(Mathf.RoundToInt(at.X * 911f) * 31 + Mathf.RoundToInt(at.Y * 577f) * 17 + Mathf.RoundToInt(at.Z * 733f)));
        Vector3 outward = at.Flat().Normalized(), along = Mathx.Cross(Vector3.Up, outward), centre = Skin(outward, at.Y);
        float size = Mathf.Lerp(0.3f, 0.46f, force), deep = Mathf.Lerp(0.16f, 0.32f, force);

        Press(centre, -outward, size, deep);
        // Around it the metal buckles.
        for (int i = 0; i < 4; i++)
        {
            float turn = dice.Range(0f, Mathf.Tau), far = size * dice.Range(0.7f, 1.25f);
            Vector3 beside = centre + (along * Mathf.Cos(turn) + Vector3.Up * Mathf.Sin(turn)) * far, there = beside.Flat().Normalized();
            Press(Skin(there, beside.Y), -there, size * dice.Range(0.3f, 0.5f), deep * dice.Range(-0.18f, 0.4f));
        }
        float lean = dice.Range(-70f, 70f) * Mathx.Rad;
        Fold(centre, -outward, Vector3.Up * Mathf.Cos(lean) + along * Mathf.Sin(lean), size * 1.3f, deep * 0.45f);
        // And the whole of it goes a little out of round.
        Press(centre, -outward, 1.7f, deep * 0.22f);
        if (show) Show();
    }

    void Show()
    {
        mesh.ClearSurfaces();
        for (int s = 0; s < surfaces.Count; s++)
        {
            int from = firsts[s], to = s + 1 < firsts.Count ? firsts[s + 1] : points.Length;
            surfaces[s][(int)Mesh.ArrayType.Vertex] = points[from..to];
            surfaces[s][(int)Mesh.ArrayType.Normal] = normals[from..to];
            if (tangents != null) surfaces[s][(int)Mesh.ArrayType.Tangent] = tangents[(from * 4)..(to * 4)];
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, surfaces[s]);
            mesh.SurfaceSetMaterial(s, looks[s]);
        }
    }

    /// The outermost point of the body in this direction and at this height.
    Vector3 Skin(Vector3 outward, float height)
    {
        float far = 0f;
        foreach (Vector3 p in points)
        {
            if (Mathf.Abs(p.Y - height) > 0.12f) continue;
            float o = p.X * outward.X + p.Z * outward.Z;
            if (o > far && Mathf.Abs(p.X * outward.Z - p.Z * outward.X) < 0.14f) far = o;
        }
        return outward * far + Vector3.Up * height;
    }

    /// A bowl with a raised rim.
    void Press(Vector3 centre, Vector3 way, float size, float deep)
    {
        float reach = 7f * size * size, per = 1f / (size * size);
        for (int i = 0; i < points.Length; i++)
        {
            Vector3 from = points[i] - centre;
            float far = from.LengthSquared();
            if (far > reach || soft[i] <= 0f) continue;
            float x = far * per, bell = Mathf.Exp(-x);
            Move(i, way, deep * soft[i] * (1f - x) * bell, from * (deep * soft[i] * -2f * per * (2f - x) * bell));
        }
    }

    /// A sharp crease through the middle of a dent.
    void Fold(Vector3 centre, Vector3 way, Vector3 line, float size, float deep)
    {
        Vector3 across = line.Cross(way).Normalized();
        float per = 1f / (size * size), sharp = 1f / (0.22f * size);
        for (int i = 0; i < points.Length; i++)
        {
            Vector3 from = points[i] - centre;
            float far = from.LengthSquared() * per;
            if (far > 5f || soft[i] <= 0f) continue;
            float side = from.Dot(across), h = deep * soft[i] * Mathf.Exp(-far - Mathf.Abs(side) * sharp);
            Move(i, way, h, from * (-2f * per * h) - across * (Mathf.Sign(side) * sharp * h));
        }
    }

    /// Pushes one point, and turns its surface the way the metal around it now runs. slope: how the push grows from place to place.
    void Move(int i, Vector3 way, float by, Vector3 slope)
    {
        Vector3 p = points[i], w = whole[i];
        if (by > 0f)
        {
            // Metal that has been driven in far gives less and less.
            float round = w.Flat().Length(), left = p.Flat().Length() - round * (1f - Deepest), give = Mathx.Clamp01(left / (round * Deepest * 0.6f + 1e-4f));
            by *= give;
            slope *= give;
        }
        points[i] = p + way * by;
        Vector3 n = normals[i];
        normals[i] = (n - slope * (way.Dot(n) / Mathf.Max(0.35f, 1f + way.Dot(slope)))).Normalized();
        if (tangents == null) return;
        var t = new Vector3(tangents[i * 4], tangents[i * 4 + 1], tangents[i * 4 + 2]);
        t = (t + way * slope.Dot(t)).Normalized();
        (tangents[i * 4], tangents[i * 4 + 1], tangents[i * 4 + 2]) = (t.X, t.Y, t.Z);
    }
}
