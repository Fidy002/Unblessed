using Godot;

namespace Unblessed;

/// The rock face of a Cliff. A coarse mesh, the same for the eye and for whoever climbs it: the layers and cracks of the stone
/// come from the picture.
public static class CliffWall
{
    const float Repeat = 7f;  // metres one repeat of the picture covers
    const float Ring = 2.2f;  // metres between two rows of points
    const float Bulge = 0.9f, Foot = 0.7f; // metres it is uneven by, and how much wider it stands on the ground. More, and it could not be climbed any more
    const float Sunk = 1.5f, Over = 0.12f, Under = 0.3f; // metres below the ground, above the edge, and below the ground again behind it

    /// faces: every triangle once more, for the body.
    public static ArrayMesh Build(Cliff cliff, WorldPlan plan, out Vector3[] faces)
    {
        int corners = cliff.Rim.Length;
        var ways = new Vector2[corners];
        var low = new float[corners];
        var high = new float[corners];
        var back = new Vector3[corners];
        for (int i = 0; i < corners; i++)
        {
            Vector2 rim = cliff.Rim[i], face = ways[i] = Face(cliff, i), foot = rim + face * 1.2f, behind = rim - face * Cliff.Cap;
            low[i] = plan.Height(foot.X, foot.Y) - Sunk;
            high[i] = (cliff.Pit ? plan.Height(behind.X, behind.Y) : cliff.Ground(rim)) + Over;
            back[i] = new Vector3(behind.X, (cliff.Pit ? plan.Height(behind.X, behind.Y) : cliff.Ground(behind)) - Under, behind.Y);
        }
        return Build(cliff.Rim, ways, low, high, back, true, out faces);
    }

    /// The wall below the edge of a terrace. Where the cliff gets low it sinks into the slope.
    public static ArrayMesh Build(Ledge ledge, WorldPlan plan, out Vector3[] faces)
    {
        int corners = ledge.Rim.Length;
        var low = new float[corners];
        var high = new float[corners];
        var back = new Vector3[corners];
        for (int i = 0; i < corners; i++)
        {
            Vector2 rim = ledge.Rim[i], face = ledge.Out[i], foot = rim + face * 1.2f, behind = rim - face * Cliff.Cap;
            float below = plan.Height(foot.X, foot.Y), above = plan.Height(behind.X, behind.Y);
            float shows = Mathx.Smooth(0f, 1f, Mathx.Inverse(1.8f, 3.4f, above - below)) * Mathx.Inverse(0.1f, 0.3f, ledge.Sheer[i]);
            low[i] = Mathf.Min(below, above) - Sunk;
            high[i] = Mathf.Lerp(low[i] + 0.4f, above + Over, shows);
            back[i] = new Vector3(behind.X, Mathf.Lerp(low[i], above - Under, shows), behind.Y);
        }
        return Build(ledge.Rim, ledge.Out, low, high, back, false, out faces);
    }

    /// ways: where it looks at each corner. closed: it runs around and meets itself.
    static ArrayMesh Build(Vector2[] rims, Vector2[] ways, float[] low, float[] high, Vector3[] back, bool closed, out Vector3[] faces)
    {
        int count = rims.Length, across = closed ? count + 1 : count, corners = across - 1; // if closed the last column lies on the first, with the picture run on
        var along = new float[across];
        float tall = 0f;
        for (int i = 0; i < across; i++)
        {
            if (i > 0) along[i] = along[i - 1] + (rims[i % count] - rims[i - 1]).Length();
            tall += (high[i % count] - low[i % count]) / across;
        }
        int rows = Mathf.Clamp(Mathf.RoundToInt(tall / Ring), 3, 14) + 1, wall = rows * across;
        // The picture goes around a whole number of times, or it would not meet itself.
        float turns = closed ? Mathf.Max(1f, Mathf.Round(along[corners] / Repeat)) / along[corners] : 1f / Repeat;

        var points = new Vector3[wall + 2 * across];
        var places = new Vector2[points.Length];
        for (int i = 0; i < across; i++)
        {
            int c = i % count;
            Vector2 rim = rims[c], face = ways[c];
            for (int k = 0; k < rows; k++)
            {
                float up = k / (rows - 1f), y = Mathf.Lerp(low[c], high[c], up);
                float rough = (Perlin.Noise(rim.X * 0.17f + y * 0.31f + 300f, rim.Y * 0.17f - y * 0.23f + 300f) - 0.5f) * Bulge;
                Vector2 at = rim + face * ((k == rows - 1 ? 0f : rough) + Foot * (1f - up) * (1f - up));
                int p = k * across + i;
                points[p] = new Vector3(at.X, y, at.Y);
                places[p] = new Vector2(along[i] * turns, -y / Repeat);
            }
            // The edge once more, for the rock on top has a side of its own to the light.
            points[wall + i] = points[wall - across + i];
            points[wall + across + i] = back[c];
            places[wall + i] = new Vector2(along[i] * turns, -high[c] / Repeat);
            places[wall + across + i] = new Vector2(along[i] * turns, -(high[c] + Cliff.Cap) / Repeat);
        }

        var sides = new int[rows * corners * 6];
        int n = 0;
        void Quad(int a, int b, int up, Vector3 seen)
        {
            // Seen from outside the corners of every triangle run with the clock.
            bool turned = Side(points[a], points[b], points[up]).Dot(seen) < 0f;
            int over = up + (b - a);
            (int second, int third) = turned ? (up, b) : (b, up);
            sides[n++] = a; sides[n++] = second; sides[n++] = third;
            (second, third) = turned ? (up, over) : (over, up);
            sides[n++] = b; sides[n++] = second; sides[n++] = third;
        }
        for (int i = 0; i < corners; i++)
        {
            Vector2 face = ways[i] + ways[(i + 1) % count];
            for (int k = 0; k < rows - 1; k++) Quad(k * across + i, k * across + i + 1, (k + 1) * across + i, new Vector3(face.X, 0f, face.Y));
            Quad(wall + i, wall + i + 1, wall + across + i, Vector3.Up);
        }

        var normals = new Vector3[points.Length];
        faces = new Vector3[n];
        for (int i = 0; i < n; i += 3)
        {
            Vector3 side = Side(points[sides[i]], points[sides[i + 1]], points[sides[i + 2]]);
            for (int k = 0; k < 3; k++) { normals[sides[i + k]] += side; faces[i + k] = points[sides[i + k]]; }
        }
        var tangents = new float[points.Length * 4];
        for (int row = 0; row < rows + 2; row++)
        {
            int first = row * across, last = first + corners;
            if (closed) normals[first] = normals[last] = normals[first] + normals[last]; // no seam where it closes
            for (int i = 0; i < across; i++)
            {
                Vector3 normal = normals[first + i] = normals[first + i].Normalized();
                Vector3 before = points[first + (i > 0 ? i - 1 : closed ? corners - 1 : 0)], after = points[first + (i < corners ? i + 1 : closed ? 1 : corners)];
                Vector3 way = Mathx.OnPlane(after - before, normal).Normalized(), rise = row >= rows ? back[i % count] - points[wall + i] : Vector3.Up;
                int t = (first + i) * 4;
                (tangents[t], tangents[t + 1], tangents[t + 2]) = (way.X, way.Y, way.Z);
                tangents[t + 3] = normal.Cross(way).Dot(rise) < 0f ? -1f : 1f;
            }
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = points;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.Tangent] = tangents;
        arrays[(int)Mesh.ArrayType.TexUV] = places;
        arrays[(int)Mesh.ArrayType.Index] = sides;
        var mesh = new ArrayMesh();
        mesh.Fill(arrays);
        return mesh;
    }

    /// Where a triangle looks whose corners run with the clock.
    static Vector3 Side(Vector3 a, Vector3 b, Vector3 c) => (c - a).Cross(b - a);

    /// Where the wall looks: away from a table, into a pit.
    static Vector2 Face(Cliff cliff, int corner) => cliff.Pit ? -cliff.Out(corner) : cliff.Out(corner);
}
