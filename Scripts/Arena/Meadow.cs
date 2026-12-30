using System;
using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// Grows grass: in patches between the stones of the arena, and as a closed meadow around it. Every blade gives way to whoever walks through.
public sealed partial class Meadow : Node3D
{
    /// How a kind of tuft is made. Lengths in metres, angles in degrees.
    readonly record struct Recipe(string Name, int Blades, int Joints, float Spread, float Low, float High, float Half, float Lean, float Curl, bool Outward = false, bool Ripe = false);
    /// Per square metre, share of the land, size of its patches, smallest and largest.
    readonly record struct Sown(bool Far, float Dense, float Share, float Patch, float Small, float Large);

    static readonly Recipe[] recipes =
    {
        new("Turf", 38, 2, 0.56f, 0.13f, 0.32f, 0.0135f, 24f, 55f),
        new("Blades", 26, 3, 0.55f, 0.3f, 0.62f, 0.0155f, 14f, 68f),
        new("Tussock", 42, 4, 0.14f, 0.45f, 0.86f, 0.0125f, 30f, 82f, true),
        new("Stalks", 6, 6, 0.3f, 0.62f, 1.02f, 0.0042f, 7f, 34f, false, true),
        new("Distant", 13, 2, 0.85f, 0.34f, 0.66f, 0.036f, 14f, 58f)
    };
    static readonly Sown[] sown =
    {
        new(false, 4f, 1f, 9f, 0.85f, 1.3f), new(false, 3.7f, 1f, 13f, 0.75f, 1.2f), new(false, 0.5f, 0.55f, 17f, 0.65f, 1.15f),
        new(false, 0.5f, 0.5f, 11f, 0.8f, 1.15f), new(true, 1.05f, 1f, 20f, 0.85f, 1.25f)
    };

    [Export] public Material Near, Far;
    /// Metres from the middle: where the first patches are, where the stones end, how far the meadow goes.
    [Export] public float From = 17f, Stones = 63f, Reach = 150f;
    /// 0 to 1: how much of the stone is overgrown.
    [Export(PropertyHint.Range, "0,1")] public float Overgrown = 0.42f;

    const float Piece = 10f; // metres

    readonly Trample trample = new();
    readonly byte[] told = new byte[Trample.Cells * Trample.Cells * 4];
    readonly FastNoiseLite noise = new() { NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth, Frequency = 1f, FractalOctaves = 2, Seed = 4 };
    Image picture;
    ImageTexture table;

    public override void _Ready()
    {
        picture = Image.CreateFromData(Trample.Cells, Trample.Cells, false, Image.Format.Rgh, told);
        table = ImageTexture.CreateFromImage(picture);
        foreach (ShaderMaterial m in new[] { (ShaderMaterial)Near, (ShaderMaterial)Far }) m.SetShaderParameter("trample", table);
        int pieces = Mathf.CeilToInt(Reach / Piece);
        for (int kind = 0; kind < recipes.Length; kind++)
        {
            ArrayMesh tuft = Model(recipes[kind], kind);
            tuft.SurfaceSetMaterial(0, sown[kind].Far ? Far : Near);
            for (int x = -pieces; x < pieces; x++)
                for (int z = -pieces; z < pieces; z++) Sow(kind, tuft, new Vector3((x + 0.5f) * Piece, 0f, (z + 0.5f) * Piece));
        }
    }

    /// 0 bare, 1 closed.
    float Grows(float x, float z)
    {
        float away = Mathf.Sqrt(x * x + z * z);
        if (away > Reach) return 0f;
        if (away > Stones + 2.5f) return 1f;
        if (away < From || away > Stones - 3f) return 0f;
        // Whoever fights there wants to see his feet: only patches, more of them towards the walls.
        float patch = 0.5f + 0.5f * noise.GetNoise2D(x / 11f, z / 11f) + 0.14f * noise.GetNoise2D(x / 2.6f + 50f, z / 2.6f);
        float need = 1f - Overgrown * Mathx.Lerp(0.72f, 1.12f, Mathx.Inverse(From, Stones - 6f, away));
        return Mathx.Smooth(0f, 1f, (patch - need) / 0.14f) * Mathx.Smooth(0f, 1f, (away - From) / 4f);
    }

    /// The land outside, see Scenes/Arenas: it rolls gently away from the walls.
    public static float Height(float x, float z)
    {
        float away = Mathf.Sqrt(x * x + z * z), rise = Mathx.Smooth(0f, 1f, (away - 66f) / 70f);
        return rise * (3.2f * Mathf.Sin(x * 0.031f + 1.3f) * Mathf.Cos(z * 0.027f) + 1.6f * Mathf.Sin(z * 0.061f + x * 0.02f)) - 0.05f;
    }

    void Sow(int kind, ArrayMesh tuft, Vector3 middle)
    {
        Sown s = sown[kind];
        float away = middle.Length();
        if (away - Piece > Reach || away + Piece < From) return;
        var rng = new Rng(unchecked((int)(middle.X * 7f) * 7919 + (int)(middle.Z * 7f) * 104729 + kind * 131));
        List<Transform3D> within = new(), without = new();
        for (int i = Mathf.RoundToInt(s.Dense * Piece * Piece); i > 0; i--)
        {
            float x = middle.X + rng.Range(-0.5f, 0.5f) * Piece, z = middle.Z + rng.Range(-0.5f, 0.5f) * Piece, dice = rng.Value, size = rng.Range(s.Small, s.Large), turn = rng.Range(0f, Mathf.Tau);
            float much = Grows(x, z);
            if (dice >= much) continue;
            if (s.Share < 1f && 0.5f + 0.5f * noise.GetNoise2D(x / s.Patch + kind * 31f, z / s.Patch) > s.Share) continue;
            bool outside = x * x + z * z > Stones * Stones;
            (outside ? without : within).Add(new Transform3D(new Basis(Vector3.Up, turn).Scaled(Vector3.One * (size * (outside ? 1f : 0.55f + 0.35f * much))), new Vector3(x - middle.X, outside ? Height(x, z) : 0f, z - middle.Z)));
        }
        // Apart, so that the walls can hide what grows behind them.
        Plant(s, tuft, middle, within);
        Plant(s, tuft, middle, without);
    }

    void Plant(Sown s, ArrayMesh tuft, Vector3 middle, List<Transform3D> places)
    {
        if (places.Count == 0) return;
        var all = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = tuft, InstanceCount = places.Count };
        for (int i = 0; i < places.Count; i++) all.SetInstanceTransform(i, places[i]);
        AddChild(new MultiMeshInstance3D
        {
            Multimesh = all, Position = middle, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, GIMode = GeometryInstance3D.GIModeEnum.Disabled,
            VisibilityRangeEnd = (s.Far ? 160f : 50f) + Piece, VisibilityRangeBegin = s.Far ? 8f : 0f
        });
    }

    /// Only the middle line of every blade; the shader gives it its width. Each knows its foot, so it bends as a whole.
    static ArrayMesh Model(Recipe r, int seed)
    {
        var rng = new Rng(4711 + seed * 97);
        var points = new List<Vector3>();
        var normals = new List<Vector3>();
        var shape = new List<Vector2>();
        var blades = new List<float>();
        var across = new List<float>();
        var faces = new List<int>();
        float tallest = 0f, widest = 0f;
        for (int b = 0; b < r.Blades; b++)
        {
            float around = rng.Range(0f, Mathf.Tau), out_ = Mathf.Sqrt(rng.Value);
            var foot = new Vector3(Mathf.Cos(around) * out_ * r.Spread, 0f, Mathf.Sin(around) * out_ * r.Spread);
            // A few long ones, many of middle length.
            float length = Mathx.Lerp(r.Low, r.High, (rng.Value + rng.Value) * 0.5f), half = r.Half * rng.Range(0.75f, 1.25f);
            float heading = r.Outward ? around + rng.Range(-0.6f, 0.6f) : rng.Range(0f, Mathf.Tau);
            float lean = r.Lean * (r.Outward ? 0.25f + out_ : rng.Range(0.1f, 1.2f)), curl = r.Curl * rng.Range(0.35f, 1.25f), own = rng.Value;
            var way = new Vector3(Mathf.Cos(heading), 0f, Mathf.Sin(heading));
            Vector3 side = Mathx.Yaw(rng.Range(-38f, 38f)) * Mathx.Cross(Vector3.Up, way), at = foot + Vector3.Down * 0.03f; // rooted a little below the ground
            int first = points.Count;
            for (int j = 0; j <= r.Joints; j++)
            {
                float up = j / (float)r.Joints, angle = Mathf.Min(lean + curl * up, 112f) * Mathx.Rad;
                Vector3 along = way * Mathf.Sin(angle) + Vector3.Up * Mathf.Cos(angle);
                if (j > 0) at += along * (length / r.Joints);
                if (j > 0) at.Y = Mathf.Max(at.Y, 0.015f); // a long one lies down on the ground, not into it
                Vector3 normal = Mathx.Cross(side, along).Normalized();
                bool head = r.Ripe && up > 0.62f, tip = j == r.Joints;
                float wide = half * (head ? 3.4f * Mathf.Sin(Mathf.Pi * Mathx.Inverse(0.55f, 1.04f, up)) : Mathf.Min(1f, 0.65f + up) * (1f - up * up * 0.75f));
                for (int s = tip ? 0 : -1; s <= (tip ? 0 : 1); s += 2)
                {
                    points.Add(at);
                    normals.Add(normal);
                    shape.Add(new Vector2(wide * s, up));
                    blades.AddRange(new[] { foot.X, foot.Z, own, head ? 0.8f : r.Ripe ? 0.3f : 0f });
                    across.AddRange(new[] { side.X, side.Y, side.Z });
                }
                tallest = Mathf.Max(tallest, at.Y);
                widest = Mathf.Max(widest, new Vector2(at.X, at.Z).Length());
            }
            for (int j = 0; j < r.Joints; j++)
            {
                int k = first + j * 2;
                faces.AddRange(j == r.Joints - 1 ? new[] { k, k + 2, k + 1 } : new[] { k, k + 2, k + 1, k + 1, k + 2, k + 3 });
            }
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = points.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = normals.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = shape.ToArray();
        arrays[(int)Mesh.ArrayType.Custom0] = blades.ToArray();
        arrays[(int)Mesh.ArrayType.Custom1] = across.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = faces.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, null, null, (Mesh.ArrayFormat)(
            (long)Mesh.ArrayCustomFormat.RgbaFloat << (int)Mesh.ArrayFormat.FormatCustom0Shift | (long)Mesh.ArrayCustomFormat.RgbFloat << (int)Mesh.ArrayFormat.FormatCustom1Shift));
        // Room for the wind, so nothing is left out at the edge of the picture.
        float room = widest + r.High * 0.6f;
        mesh.CustomAabb = new Aabb(new Vector3(-room, -0.2f, -room), new Vector3(room * 2f, tallest + 0.4f, room * 2f));
        return mesh;
    }

    // ---------- whoever walks through ----------

    static readonly List<(Vector3 at, float radius, Vector3 speed)> feet = new();

    /// Something stands here in this picture. speed: metres per second.
    public static void Press(Vector3 at, float radius, Vector3 speed) => feet.Add((at, radius, speed));

    public override void _Process(double delta)
    {
        Camera3D eye = GetViewport().GetCamera3D();
        if (eye == null) return;
        Vector3 here = ToLocal(eye.GlobalPosition);
        trample.Follow(new Vector2(here.X, here.Z));
        foreach ((Vector3 at, float radius, Vector3 speed) in feet)
            if (at.Y < 0.6f) trample.Press(new Vector2(at.X, at.Z), radius, Mathx.Clamp(new Vector2(speed.X, speed.Z) / 5f, 1f), 1f);
        feet.Clear();
        trample.Step(Mathf.Max(Clock.Delta, 1e-4f));
        if (trample.Changed.Count > 0)
        {
            Span<Half> cells = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, Half>(told.AsSpan());
            foreach (int i in trample.Changed)
            {
                Vector2 lean = trample[i];
                cells[i * 2] = (Half)lean.X;
                cells[i * 2 + 1] = (Half)lean.Y;
            }
            picture.SetData(Trample.Cells, Trample.Cells, false, Image.Format.Rgh, told);
            table.Update(picture);
        }
        Vector2 middle = trample.Middle;
        var window = new Vector4(middle.X, middle.Y, 1f / Trample.Size, 0f);
        ((ShaderMaterial)Near).SetShaderParameter("trample_window", window);
        ((ShaderMaterial)Far).SetShaderParameter("trample_window", window);
    }
}
