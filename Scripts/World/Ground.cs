using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace Unblessed;

/// The ground of a WorldPlan: hills, the beach and the tops of cliffs, in pieces that get coarser with distance,
/// what it is painted with, and what one walks on.
public sealed partial class Ground : Node3D
{
    public const int Cells = 1408; // along one side; one point more than that
    const int Pieces = 22, Side = Cells / Pieces;
    const int Zones = Cells / 4;
    public const float Cell = WorldPlan.Size / Cells, Half = WorldPlan.Size * 0.5f; // metres

    [Export] public ShaderMaterial Look;

    float[] heights;
    byte[] paint; // heath, mud, rock and paving, one after the other; the paving lies on the others
    byte[] zones, more; // forest, heath, salt and ash, one after the other; snow and shore; the rest is rye
    ImageTexture picture, map, second, sea;
    StaticBody3D body;

    // ---------- questions, also from other threads ----------

    float At(int x, int z) => heights[Mathf.Clamp(z, 0, Cells) * (Cells + 1) + Mathf.Clamp(x, 0, Cells)];

    /// How high it is, and how much it rises along x and z.
    public float Height(float x, float z, out Vector2 rise)
    {
        float u = Mathf.Clamp((x + Half) / Cell, 0f, Cells - 0.001f), v = Mathf.Clamp((z + Half) / Cell, 0f, Cells - 0.001f);
        int i = (int)u, k = (int)v;
        u -= i; v -= k;
        float a = At(i, k), b = At(i + 1, k), c = At(i, k + 1), d = At(i + 1, k + 1);
        rise = new Vector2(Mathf.Lerp(b - a, d - c, v), Mathf.Lerp(c - a, d - b, u)) / Cell;
        return Mathf.Lerp(Mathf.Lerp(a, b, u), Mathf.Lerp(c, d, u), v);
    }
    public float Height(float x, float z) => Height(x, z, out _);

    /// 0 to 1: how much of it is grown over.
    public float Heath(float x, float z)
    {
        int i = Mathf.FloorToInt((x + Half) / Cell), k = Mathf.FloorToInt((z + Half) / Cell);
        return i < 0 || k < 0 || i >= Cells || k >= Cells ? 0f : paint[(k * Cells + i) * 4] / 255f;
    }

    /// How much of each biome there is, together 1. Seen as coarsely as the ground is painted.
    public void Shares(float x, float z, System.Span<float> shares)
    {
        int i = Mathf.Clamp((int)((x + Half) / (Cell * 4f)), 0, Zones - 1), k = Mathf.Clamp((int)((z + Half) / (Cell * 4f)), 0, Zones - 1);
        shares[0] = 1f;
        for (int b = 1; b < Biomes.Count; b++) shares[0] -= shares[b] = (b < 5 ? zones[(k * Zones + i) * 4 + b - 1] : more[(k * Zones + i) * 2 + b - 5]) / 255f;
    }

    /// Bare rock, not earth or grass.
    public bool Rocky(float x, float z)
    {
        int i = Mathf.FloorToInt((x + Half) / Cell), k = Mathf.FloorToInt((z + Half) / Cell);
        return i >= 0 && k >= 0 && i < Cells && k < Cells && paint[(k * Cells + i) * 4 + 2] > 127;
    }

    /// 0 to 1: how much of it is rock.
    public float Rock(float x, float z)
    {
        int i = Mathf.Clamp((int)((x + Half) / Cell), 0, Cells - 1), k = Mathf.Clamp((int)((z + Half) / Cell), 0, Cells - 1);
        return paint[(k * Cells + i) * 4 + 2] / 255f;
    }

    // ---------- making it ----------

    /// Step by step, see Loading.
    public IEnumerable<Task> Raise(WorldPlan plan)
    {
        const int wide = Cells / 2;
        Task<byte[]> reckoned = Task.Run(() => Reckon(plan, wide));
        yield return reckoned;
        map?.Dispose();
        map = ImageTexture.CreateFromImage(Image.CreateFromData(Zones, Zones, false, Image.Format.Rgba8, zones));
        RenderingServer.GlobalShaderParameterSet("biome_map", map);
        second?.Dispose();
        second = ImageTexture.CreateFromImage(Image.CreateFromData(Zones, Zones, false, Image.Format.Rg8, more));
        RenderingServer.GlobalShaderParameterSet("biome_map_more", second);
        Image water = Image.CreateFromData(wide, wide, false, Image.Format.Rgf, reckoned.Result);
        water.Convert(Image.Format.Rgh);
        sea?.Dispose();
        sea = ImageTexture.CreateFromImage(water);
        RenderingServer.GlobalShaderParameterSet("sea_map", sea);
        RenderingServer.GlobalShaderParameterSet("biome_land", new Vector2(-Half, 1f / WorldPlan.Size));
        yield return null;
        Image colours = Image.CreateFromData(Cells, Cells, false, Image.Format.Rgba8, paint);
        colours.GenerateMipmaps();
        picture?.Dispose();
        picture = ImageTexture.CreateFromImage(colours);
        Look.SetShaderParameter("paint", picture);
        var seats = new Vector4[plan.Arenas.Length]; // so that the stones outside lie like those inside
        var tints = new Vector4[seats.Length];
        for (int i = 0; i < seats.Length; i++)
        {
            float turn = plan.Arenas[i].Turn * Mathx.Rad;
            seats[i] = new Vector4(plan.Arenas[i].At.X, plan.Arenas[i].At.Z, Mathf.Cos(turn), Mathf.Sin(turn));
            // Like the paving of each kind, and in w how many metres one repeat of its picture covers.
            tints[i] = plan.Styles[i] switch { ArenaStyle.Chapel => new Vector4(1.2f, 1.06f, 0.88f, 2.05f), ArenaStyle.Foundry => new Vector4(0.7f, 0.65f, 0.63f, 2.05f), _ => new Vector4(1f, 1f, 1f, 2.9f) };
        }
        Look.SetShaderParameter("seats", seats);
        Look.SetShaderParameter("seat_tints", tints);
        Look.SetShaderParameter("land", new Vector2(-Half, 1f / WorldPlan.Size));

        foreach (Node old in GetChildren()) { RemoveChild(old); old.QueueFree(); }
        yield return null;
        var made = new Godot.Collections.Array[Pieces * Pieces];
        var coarse = new float[Pieces * Pieces][];
        for (int i = 0; i < made.Length; i++)
        {
            if (i % Pieces == 0) // a row of them
            {
                yield return null;
                Parallel.For(i, i + Pieces, k => made[k] = Piece(k % Pieces * Side, k / Pieces * Side, out coarse[k]));
            }
            var levels = new Godot.Collections.Dictionary();
            for (int l = 1; l < faces.Length; l++) levels[coarse[i][l - 1]] = faces[l];
            made[i][(int)Mesh.ArrayType.Index] = faces[0];
            var mesh = new ArrayMesh();
            mesh.Fill(made[i], levels);
            mesh.SurfaceSetMaterial(0, Look);
            AddChild(new MeshInstance3D { Mesh = mesh, Position = new Vector3(i % Pieces * Side * Cell - Half, 0f, i / Pieces * Side * Cell - Half), GIMode = GeometryInstance3D.GIModeEnum.Disabled });
        }

        yield return null;
        // The shape has one metre between two points, so it is made larger as a whole.
        var low = new float[heights.Length];
        for (int i = 0; i < low.Length; i++) low[i] = heights[i] / Cell;
        body = new StaticBody3D { Name = "Body", CollisionLayer = Floor.Layer, CollisionMask = 0 };
        body.AddChild(new CollisionShape3D { Shape = new HeightMapShape3D { MapWidth = Cells + 1, MapDepth = Cells + 1, MapData = low }, Scale = Vector3.One * Cell });
        AddChild(body);
    }

    /// All its numbers, and what the water has to know. Away from the main thread, so nothing of the engine is touched in here.
    byte[] Reckon(WorldPlan plan, int wide)
    {
        heights = new float[(Cells + 1) * (Cells + 1)];
        paint = new byte[Cells * Cells * 4];
        Parallel.For(0, Cells + 1, z =>
        {
            for (int x = 0; x <= Cells; x++) heights[z * (Cells + 1) + x] = plan.Height(x * Cell - Half, z * Cell - Half);
        });
        Parallel.For(0, Cells, z => { for (int x = 0; x < Cells; x++) Paint(plan, x, z); });

        zones = new byte[Zones * Zones * 4];
        more = new byte[Zones * Zones * 2];
        Parallel.For(0, Zones, z =>
        {
            System.Span<float> shares = stackalloc float[Biomes.Count];
            for (int x = 0; x < Zones; x++)
            {
                plan.Shares(new Vector2((x + 0.5f) * Cell * 4f - Half, (z + 0.5f) * Cell * 4f - Half), 76f, shares);
                for (int b = 1; b < 5; b++) zones[(z * Zones + x) * 4 + b - 1] = (byte)(shares[b] * 255f);
                for (int b = 5; b < Biomes.Count; b++) more[(z * Zones + x) * 2 + b - 5] = (byte)(shares[b] * 255f);
            }
        });

        // What the water has to know: how high the ground is, and how far away the edge of the island. Pits are deep, but dry.
        var shore = new float[wide * wide * 2];
        Parallel.For(0, wide, z =>
        {
            for (int x = 0; x < wide; x++)
            {
                float out_ = plan.Coast.Out(new Vector2((x + 0.5f) * Cell * 2f - Half, (z + 0.5f) * Cell * 2f - Half)), high = At(x * 2 + 1, z * 2 + 1);
                shore[(z * wide + x) * 2] = out_ < -45f ? Mathf.Max(high, Coast.Sea + 5f) : high;
                shore[(z * wide + x) * 2 + 1] = out_;
            }
        });
        var told = new byte[shore.Length * sizeof(float)];
        System.Buffer.BlockCopy(shore, 0, told, 0, told.Length);
        return told;
    }

    void Paint(WorldPlan plan, int x, int z)
    {
        var at = new Vector2((x + 0.5f) * Cell - Half, (z + 0.5f) * Cell - Half);
        float dx = At(x + 1, z) - At(x, z), dz = At(x, z + 1) - At(x, z);
        float steep = Mathf.Atan(Mathf.Sqrt(dx * dx + dz * dz) / Cell) * Mathx.Deg;
        float patch = Perlin.Noise(at.X * 0.07f + 300f, at.Y * 0.07f + 300f);
        float stone = Mathx.Smooth(0f, 1f, Mathx.Inverse(42f, 54f, steep + (patch - 0.5f) * 10f));
        // Grass everywhere. Only the surroundings of an arena and of a fire and the line people walk stay free.
        float worn = Mathf.Max(plan.Trodden(at), plan.Worn(at));
        worn = Mathf.Max(worn, 1f - Mathx.Inverse(2.2f, 5f, plan.ToCamp(at)));
        worn = Mathf.Max(worn, 1f - Mathx.Inverse(1.5f, 2.6f, plan.Wilds.ToPad(at)));
        // What lies under water below the cliffs, and the last step to it.
        if (At(x, z) < Coast.Sea + 1.5f && plan.Coast.Beach(at) < 0.5f && plan.Coast.Out(at) > -45f) stone = 1f;
        int i = (z * Cells + x) * 4;
        float paved = plan.Paved(at) * (1f - stone);
        worn = Mathf.Max(worn, paved * 0.6f);
        paint[i + 3] = (byte)(paved * 255f + 0.5f);
        paint[i] = (byte)((1f - stone) * (1f - worn) * 255f + 0.5f);
        paint[i + 1] = (byte)((1f - stone) * worn * 255f + 0.5f);
        paint[i + 2] = (byte)(stone * 255f + 0.5f);
    }

    // ---------- pieces ----------

    const int Row = Side + 1;
    const float Apron = 2.5f; // metres its edges hang down, so that no gap shows between a fine piece and a coarse one

    /// The triangles of every piece, from fine to coarse.
    static readonly int[][] faces = { Faces(1), Faces(2), Faces(4), Faces(8), Faces(16) };

    static int[] Faces(int step)
    {
        var all = new System.Collections.Generic.List<int>();
        for (int z = 0; z < Side; z += step)
            for (int x = 0; x < Side; x += step)
            {
                int a = z * Row + x, b = a + step, c = a + step * Row, d = c + step;
                all.AddRange(new[] { a, b, c, b, d, c });
            }
        // The aprons come after the grid: along z = 0, z = last, x = 0, x = last.
        for (int edge = 0; edge < 4; edge++)
            for (int i = 0; i < Side; i += step)
            {
                int a = Rim(edge, i), b = Rim(edge, i + step), c = Row * Row + edge * Row + i, d = c + step;
                bool turned = edge is 0 or 3;
                all.AddRange(turned ? new[] { a, c, b, b, c, d } : new[] { a, b, c, b, d, c });
            }
        return all.ToArray();
    }

    static int Rim(int edge, int i) => edge switch { 0 => i, 1 => Side * Row + i, 2 => i * Row, _ => i * Row + Side };

    Godot.Collections.Array Piece(int left, int low, out float[] coarse)
    {
        var points = new Vector3[Row * Row + 4 * Row];
        var normals = new Vector3[points.Length];
        for (int z = 0; z < Row; z++)
            for (int x = 0; x < Row; x++)
            {
                int i = left + x, k = low + z;
                points[z * Row + x] = new Vector3(x * Cell, At(i, k), z * Cell);
                normals[z * Row + x] = new Vector3(At(i - 1, k) - At(i + 1, k), 2f * Cell, At(i, k - 1) - At(i, k + 1)).Normalized();
            }
        for (int edge = 0; edge < 4; edge++)
            for (int i = 0; i < Row; i++)
            {
                int from = Rim(edge, i), to = Row * Row + edge * Row + i;
                points[to] = points[from] + Vector3.Down * Apron;
                normals[to] = normals[from];
            }
        // How far the coarser ones are off: the engine takes the coarsest of which nobody can see that.
        coarse = new float[faces.Length - 1];
        float most = 0f;
        for (int l = 1, step = 2; l < faces.Length; l++, step *= 2)
        {
            for (int z = 0; z < Row; z++)
                for (int x = 0; x < Row; x++)
                {
                    int x0 = Mathf.Min(x / step * step, Side - step), z0 = Mathf.Min(z / step * step, Side - step);
                    float u = (x - x0) / (float)step, v = (z - z0) / (float)step;
                    float near = Mathf.Lerp(points[z0 * Row + x0].Y, points[z0 * Row + x0 + step].Y, u), far = Mathf.Lerp(points[(z0 + step) * Row + x0].Y, points[(z0 + step) * Row + x0 + step].Y, u);
                    most = Mathf.Max(most, Mathf.Abs(Mathf.Lerp(near, far, v) - points[z * Row + x].Y));
                }
            coarse[l - 1] = most = Mathf.Max(most, 0.01f * l) * 1.001f; // each its own number
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = points;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        return arrays;
    }
}
