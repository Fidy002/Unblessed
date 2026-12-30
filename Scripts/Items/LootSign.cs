using Godot;

namespace Unblessed;

/// The sign that stands for everything a warlord has left behind: a twisted flame, pointed above and below.
public static class LootSign
{
    const float High = 1.25f, Ridge = 0.2f, Twist = 3.6f; // metres; share of the radius; radians from foot to top
    const int Rings = 56, Sides = 48, Ridges = 4;

    /// How wide it is at which height, both from 0 to 1 and in metres.
    static readonly (float At, float Wide)[] shape = { (0f, 0f), (0.3f, 0.07f), (0.45f, 0.15f), (0.6f, 0.29f), (0.69f, 0.28f), (0.8f, 0.15f), (0.9f, 0.07f), (1f, 0f) };

    static ArrayMesh made;
    public static ArrayMesh Mesh => made ??= Make();

    static float Radius(float up)
    {
        up = Mathx.Clamp01(up);
        int i = 1;
        while (i < shape.Length - 1 && shape[i].At < up) i++;
        // A soft curve through all of them.
        (float At, float Wide) before = shape[Mathf.Max(0, i - 2)], a = shape[i - 1], b = shape[i], after = shape[Mathf.Min(shape.Length - 1, i + 1)];
        return Mathf.Max(0f, Mathf.CubicInterpolateInTime(a.Wide, b.Wide, before.Wide, after.Wide, up - a.At, b.At - a.At, before.At - a.At, after.At - a.At));
    }

    static Vector3 Point(float up, float around)
    {
        float wide = Radius(up) * (1f + Ridge * Mathf.Cos(Ridges * (around - Twist * up)));
        return new Vector3(Mathf.Cos(around) * wide, (up - 0.5f) * High, Mathf.Sin(around) * wide);
    }

    static ArrayMesh Make()
    {
        var points = new Vector3[(Rings + 1) * (Sides + 1)];
        var normals = new Vector3[points.Length];
        var index = new int[Rings * Sides * 6];
        const float step = 0.004f;
        int n = 0;
        for (int r = 0; r <= Rings; r++)
            for (int s = 0; s <= Sides; s++)
            {
                float up = r / (float)Rings, around = Mathf.Tau * s / Sides, low = Mathf.Clamp(up, 0.01f, 0.99f); // at the very tips there is no way around
                int i = r * (Sides + 1) + s;
                points[i] = Point(up, around);
                normals[i] = (Point(low + step, around) - Point(low - step, around)).Cross(Point(low, around + step) - Point(low, around - step)).Normalized();
                if (r == Rings || s == Sides) continue;
                int above = i + Sides + 1;
                foreach (int corner in new[] { i, i + 1, above, i + 1, above + 1, above }) index[n++] = corner;
            }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Godot.Mesh.ArrayType.Max);
        arrays[(int)Godot.Mesh.ArrayType.Vertex] = points;
        arrays[(int)Godot.Mesh.ArrayType.Normal] = normals;
        arrays[(int)Godot.Mesh.ArrayType.Index] = index;
        var mesh = new ArrayMesh();
        mesh.Fill(arrays);
        return mesh;
    }
}
