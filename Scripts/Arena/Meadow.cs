using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace Unblessed;

/// The grass of the land. It grows wherever the ground is painted as heath, so paths, camps, rock and arenas stay free by themselves,
/// and in patches between the stones of an overgrown arena. Every blade gives way to whoever walks through.
/// Only the pieces around the camera are there; new ones are sown on other threads.
public sealed partial class Meadow : Node3D
{
    /// How a kind of tuft is made. Lengths in metres, angles in degrees.
    readonly record struct Recipe(string Name, int Blades, int Joints, float Spread, float Low, float High, float Half, float Lean, float Curl, bool Outward = false, bool Ripe = false, float Head = 3.4f, float From = 0.62f, bool Blooms = false);
    /// Ripe: it carries a head, so many times as wide as its stem, from that part of its length on. Blooms: in the colour of the biome's flowers.
    /// Per square metre where it grows best, how much of the heath it covers, size of its patches, smallest and largest.
    readonly record struct Sown(bool Far, float Dense, float Share, float Patch, float Small, float Large);

    static readonly Recipe[] recipes =
    {
        new("Turf", 38, 2, 0.56f, 0.13f, 0.32f, 0.0135f, 24f, 55f),
        new("Blades", 26, 3, 0.55f, 0.3f, 0.62f, 0.0155f, 14f, 68f),
        new("Tussock", 42, 4, 0.14f, 0.45f, 0.86f, 0.0125f, 30f, 82f, true),
        new("Stalks", 6, 6, 0.3f, 0.62f, 1.02f, 0.0042f, 7f, 34f, false, true),
        new("Distant", 13, 2, 0.85f, 0.34f, 0.66f, 0.036f, 14f, 58f),
        new("Ears", 15, 5, 0.52f, 0.78f, 1.12f, 0.0052f, 5f, 30f, false, true, 3f, 0.6f),
        new("Bloom", 6, 6, 0.34f, 0.3f, 0.52f, 0.0036f, 8f, 26f, false, true, 8.5f, 0.76f, true)
    };
    static readonly Sown[] sown =
    {
        new(false, 4f, 1f, 9f, 0.85f, 1.3f), new(false, 3.7f, 1f, 13f, 0.75f, 1.2f), new(false, 0.5f, 0.55f, 17f, 0.65f, 1.15f),
        new(false, 0.5f, 0.5f, 11f, 0.8f, 1.15f), new(true, 1.05f, 1f, 20f, 0.85f, 1.25f),
        new(false, 3.6f, 1f, 15f, 0.85f, 1.12f), new(false, 3f, 0.8f, 12f, 0.75f, 1.25f)
    };

    /// The farther away, the fewer joints a blade needs, and in the end every second one is enough: the shader has made it shrink before.
    /// From how many metres on, and how many joints each kind has; a minus leaves out the second ones.
    static readonly (float from, int[] joints)[] levels = { (0f, new[] { 2, 3, 4, 6, 2, 5, 6 }), (15f, new[] { 1, 2, 2, 3, 2, 3, 4 }), (30f, new[] { -1, -1, -2, -2, 2, -2, -3 }), (50f, new[] { -1, -1, -2, -2, 1, -2, -3 }), (95f, new[] { -1, -1, -2, -2, -1, -2, -3 }) };

    /// How much of each kind grows in a biome, 0 to 1.
    static readonly float[][] grows =
    {
        new[] { 0.6f, 0.35f, 0.15f, 0.8f, 1f, 1f, 0.13f }, new[] { 0.75f, 0.3f, 0.7f, 0f, 0.35f, 0f, 0.06f }, new[] { 1f, 0.4f, 1f, 0.5f, 1f, 0f, 1f },
        new[] { 0f, 0f, 0.1f, 0.06f, 0f, 0f, 0.07f }, new[] { 0.05f, 0.04f, 0.28f, 0.1f, 0.06f, 0f, 0f },
        new[] { 0f, 0f, 0.05f, 0.05f, 0f, 0f, 0.01f }, new[] { 0.06f, 0.1f, 0.75f, 0.25f, 0.2f, 0f, 0.05f }
    };

    [Export] public Material Near, Far;

    const float NearPiece = 10f, FarPiece = 24f, NearReach = 46f, FarReach = 172f; // metres
    const int MostAtOnce = 6; // pieces that are brought to the graphics card in one picture

    sealed class Piece
    {
        public MultiMeshInstance3D Shown; // null: nothing grows there, or it is not sown yet
        public int Level;
    }

    readonly Trample trample = new();
    readonly byte[] told = new byte[Trample.Cells * Trample.Cells * 4];
    readonly FastNoiseLite noise = new() { NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth, Frequency = 1f, FractalOctaves = 2, Seed = 4 };
    readonly Dictionary<Vector3I, Piece> pieces = new(); // by place, and by kind in Y
    readonly ConcurrentQueue<(int land, Vector3I key, float[] places, Aabb box)> sownNow = new();
    readonly List<Vector3I> gone = new();
    ArrayMesh[,] tufts; // by kind and level
    Image picture;
    ImageTexture table;
    volatile int land; // counts them, so that what was sown for the last one is thrown away
    int sowing; // pieces that other threads are at
    Vector2 looked = Vector2.Inf;

    static Meadow here;
    /// Grass is still missing around the camera.
    public static bool Sows => here != null && (here.looked == Vector2.Inf || here.sowing > 0 || !here.sownNow.IsEmpty);

    static float PieceOf(int kind) => sown[kind].Far ? FarPiece : NearPiece;
    static float ReachOf(int kind) => sown[kind].Far ? FarReach : NearReach;

    public override void _Ready()
    {
        picture = Image.CreateFromData(Trample.Cells, Trample.Cells, false, Image.Format.Rgh, told);
        table = ImageTexture.CreateFromImage(picture);
        foreach (ShaderMaterial m in new[] { (ShaderMaterial)Near, (ShaderMaterial)Far }) {
            m.SetShaderParameter("trample", table);
            foreach ((string name, Color[] tints) in new[] { ("root", Biomes.Root), ("lush", Biomes.Lush), ("dry", Biomes.Dry), ("dead", Biomes.Dead), ("afar", Biomes.Afar), ("bloom", Biomes.Bloom) }) m.SetShaderParameter(name, tints);
        }
        tufts = new ArrayMesh[recipes.Length, levels.Length];
        for (int kind = 0; kind < recipes.Length; kind++)
            for (int level = 0; level < levels.Length; level++)
            {
                int joints = levels[level].joints[kind];
                if (level > 0 && joints == levels[level - 1].joints[kind]) { tufts[kind, level] = tufts[kind, level - 1]; continue; }
                tufts[kind, level] = Model(recipes[kind], kind, Mathf.Abs(joints), joints < 0);
                tufts[kind, level].SurfaceSetMaterial(0, sown[kind].Far ? Far : Near);
            }
        Lattice();
        here = this;
        World.Instance.Raised += Mow;
    }

    public override void _ExitTree()
    {
        if (here == this) here = null;
        if (World.Instance != null) World.Instance.Raised -= Mow;
        // They ask the noise, which is the engine's: it must not be gone before they are done.
        land++;
        System.Threading.SpinWait.SpinUntil(() => System.Threading.Volatile.Read(ref sowing) == 0, 2000);
    }

    /// Another land: everything grows anew.
    void Mow()
    {
        land++;
        foreach (Piece piece in pieces.Values) piece.Shown?.QueueFree();
        pieces.Clear();
        looked = Vector2.Inf;
    }

    /// The dice of the wind: what the shader would otherwise have to reckon anew for every blade.
    void Lattice()
    {
        var dice = new byte[256 * 256];
        var rng = new Rng(77);
        for (int i = 0; i < dice.Length; i++) dice[i] = (byte)rng.Range(0, 256);
        ImageTexture lattice = ImageTexture.CreateFromImage(Image.CreateFromData(256, 256, false, Image.Format.R8, dice));
        foreach (ShaderMaterial m in new[] { (ShaderMaterial)Near, (ShaderMaterial)Far }) m.SetShaderParameter("lattice", lattice);
    }

    // ---------- sowing ----------

    /// Which pieces the camera can see from here. Those that are missing are sown, those far behind are given up.
    void Look(Vector2 eye)
    {
        if (eye.DistanceSquaredTo(looked) < 4f) return;
        looked = eye;
        for (int kind = 0; kind < sown.Length; kind++)
        {
            float wide = PieceOf(kind), reach = ReachOf(kind) + wide * 0.71f;
            int around = Mathf.CeilToInt(reach / wide), cx = Mathf.FloorToInt(eye.X / wide), cz = Mathf.FloorToInt(eye.Y / wide);
            for (int z = cz - around; z <= cz + around; z++)
                for (int x = cx - around; x <= cx + around; x++)
                {
                    if (Middle(x, z, wide).DistanceSquaredTo(eye) > reach * reach) continue;
                    var key = new Vector3I(x, kind, z);
                    if (!pieces.TryAdd(key, new Piece())) continue;
                    int now = land;
                    WorldPlan plan = World.Instance.Plan;
                    Ground ground = World.Instance.Ground;
                    (Vector2 at, float level, float overgrown)[] arenas = System.Array.ConvertAll(World.Instance.Arenas, a => (new Vector2(a.GlobalPosition.X, a.GlobalPosition.Z), a.GlobalPosition.Y, Blocks.On ? 0f : a.Overgrown));
                    System.Threading.Interlocked.Increment(ref sowing);
                    Task.Run(() =>
                    {
                        try { if (now == land) Sow(now, key, plan, ground, arenas); }
                        finally { System.Threading.Interlocked.Decrement(ref sowing); }
                    });
                }
        }
        gone.Clear();
        foreach ((Vector3I key, Piece piece) in pieces)
        {
            float wide = PieceOf(key.Y), reach = ReachOf(key.Y) + wide * 1.6f, away = Middle(key.X, key.Z, wide).DistanceTo(eye);
            if (away < reach)
            {
                int level = LevelAt(away - wide * 0.35f);
                if (level == piece.Level) continue;
                piece.Level = level;
                if (piece.Shown != null) piece.Shown.Multimesh.Mesh = tufts[key.Y, level];
                continue;
            }
            piece.Shown?.QueueFree();
            gone.Add(key);
        }
        foreach (Vector3I key in gone) pieces.Remove(key);
    }

    static int LevelAt(float away)
    {
        int level = 0;
        while (level + 1 < levels.Length && away >= levels[level + 1].from) level++;
        return level;
    }

    static Vector2 Middle(int x, int z, float wide) => new((x + 0.5f) * wide, (z + 0.5f) * wide);

    /// Between the stones, 0 to 1. Whoever fights there wants to see his feet: only patches, more of them towards the walls.
    float Between(Vector2 at, float away, float overgrown)
    {
        const float from = 17f, stones = Arena.Radius;
        if (away < from) return 0f;
        float patch = 0.5f + 0.5f * noise.GetNoise2D(at.X / 11f, at.Y / 11f) + 0.14f * noise.GetNoise2D(at.X / 2.6f + 50f, at.Y / 2.6f);
        float need = 1f - overgrown * Mathx.Lerp(0.72f, 1.12f, Mathx.Inverse(from, stones - 3f, away));
        return Mathx.Smooth(0f, 1f, (patch - need) / 0.14f) * Mathx.Smooth(0f, 1f, (away - from) / 4f);
    }

    /// On another thread.
    void Sow(int now, Vector3I key, WorldPlan plan, Ground ground, (Vector2 at, float level, float overgrown)[] arenas)
    {
        int kind = key.Y;
        Sown s = sown[kind];
        float wide = PieceOf(kind), shift = 500f + kind * 137f;
        Vector2 middle = Middle(key.X, key.Z, wide);
        var rng = new Rng(unchecked(plan.Seed ^ (key.X * 7919 + key.Z * 104729 + kind * 131)));
        // The share is spread over the part of the noise that is really used.
        float line = Mathx.Lerp(0.85f, 0.05f, s.Share);
        var places = new List<float>();
        Span<float> shares = stackalloc float[Biomes.Count];
        float low = float.MaxValue, high = float.MinValue;
        for (int i = Mathf.RoundToInt(s.Dense * wide * wide); i > 0; i--)
        {
            Vector2 at = middle + new Vector2(rng.Range(-0.5f, 0.5f), rng.Range(-0.5f, 0.5f)) * wide;
            float dice = rng.Value, size = rng.Range(s.Small, s.Large), turn = rng.Range(0f, Mathf.Tau), much = -1f, height = 0f;
            Vector2 rise = Vector2.Zero;
            foreach ((Vector2 arena, float level, float overgrown) in arenas)
            {
                float away = arena.DistanceTo(at);
                if (away > Arena.Radius + 1f) continue;
                // Where earth lies on the stones, towards the edge, it grows as on the land outside.
                bool buried = ground.Height(at.X, at.Y) < level + 0.01f;
                if (!buried) break;
                if (overgrown <= 0f || away > Arena.Radius) { much = 0f; break; }
                much = Between(at - arena, away, overgrown);
                size *= 0.55f + 0.35f * much;
                height = level;
            }
            if (much < 0f) { much = Mathx.Clamp01(ground.Heath(at.X, at.Y) * 1.8f); if (much < 0.1f) much = 0f; else height = ground.Height(at.X, at.Y, out rise); }
            if (much <= 0f) continue;
            ground.Shares(at.X, at.Y, shares);
            float likes = 0f;
            for (int b = 0; b < shares.Length; b++) likes += shares[b] * grows[b][kind];
            much *= likes;
            if (dice >= much) continue;
            if (s.Share < 1f) much *= Mathx.Smooth(0f, 1f, Mathx.Inverse(line - 0.12f, line + 0.12f, Perlin.Noise(at.X / s.Patch + shift, at.Y / s.Patch + shift)));
            if (dice >= much) continue;
            // Upright, but its feet follow the slope.
            float cos = Mathf.Cos(turn) * size, sin = Mathf.Sin(turn) * size;
            places.AddRange(new[]
            {
                cos, 0f, sin, at.X - middle.X,
                cos * rise.X - sin * rise.Y, size, sin * rise.X + cos * rise.Y, height,
                -sin, 0f, cos, at.Y - middle.Y
            });
            low = Mathf.Min(low, height);
            high = Mathf.Max(high, height);
        }
        sownNow.Enqueue((now, key, places.ToArray(), new Aabb(new Vector3(-wide * 0.5f - 1f, low - 1f, -wide * 0.5f - 1f), new Vector3(wide + 2f, high - low + 3f, wide + 2f))));
    }

    /// What the other threads have finished is shown, a little in every picture.
    void Plant()
    {
        for (int i = 0; i < MostAtOnce && sownNow.TryDequeue(out (int land, Vector3I key, float[] places, Aabb box) one);)
        {
            if (one.land != land || one.places.Length == 0 || !pieces.TryGetValue(one.key, out Piece piece) || piece.Shown != null) continue;
            i++;
            Sown s = sown[one.key.Y];
            Vector2 middle = Middle(one.key.X, one.key.Z, PieceOf(one.key.Y));
            var all = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = tufts[one.key.Y, piece.Level], CustomAabb = one.box, InstanceCount = one.places.Length / 12 };
            all.Buffer = one.places;
            AddChild(piece.Shown = new MultiMeshInstance3D
            {
                Multimesh = all, Position = new Vector3(middle.X, 0f, middle.Y), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, GIMode = GeometryInstance3D.GIModeEnum.Disabled
            });
        }
    }

    /// Only the middle line of every blade; the shader gives it its width. Each knows its foot, so it bends as a whole.
    /// With fewer joints than the recipe says every blade is the same one, only less round, and covers as much.
    static ArrayMesh Model(Recipe r, int seed, int joints, bool sparse)
    {
        // Half its width, from the foot to the tip.
        float Wide(float up) => r.Ripe && up > r.From ? r.Head * Mathf.Sin(Mathf.Pi * Mathx.Inverse(r.From - 0.07f, 1.04f, up)) : Mathf.Min(1f, 0.65f + up) * (1f - up * up * 0.75f);
        float Covers(int parts)
        {
            float all = 0f;
            for (int j = 0; j < parts; j++) all += (Wide(j / (float)parts) + (j == parts - 1 ? 0f : Wide((j + 1f) / parts))) / parts;
            return all;
        }
        float widen = Covers(r.Joints) / Covers(joints);
        var line = new (Vector3 at, Vector3 normal)[r.Joints + 1];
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
                float angle = Mathf.Min(lean + curl * j / r.Joints, 112f) * Mathx.Rad;
                Vector3 along = way * Mathf.Sin(angle) + Vector3.Up * Mathf.Cos(angle);
                if (j > 0) at += along * (length / r.Joints);
                if (j > 0) at.Y = Mathf.Max(at.Y, 0.015f); // a long one lies down on the ground, not into it
                line[j] = (at, Mathx.Cross(side, along).Normalized());
                tallest = Mathf.Max(tallest, at.Y);
                widest = Mathf.Max(widest, new Vector2(at.X, at.Z).Length());
            }
            bool second = b % 2 == 1;
            if (sparse && second) continue;
            for (int j = 0; j <= joints; j++)
            {
                float up = j / (float)joints, place = up * r.Joints;
                int k = Mathf.Min((int)place, r.Joints - 1);
                bool head = r.Ripe && up > r.From, tip = j == joints;
                float wide = half * widen * Wide(up);
                for (int s = tip ? 0 : -1; s <= (tip ? 0 : 1); s += 2)
                {
                    points.Add(line[k].at.Lerp(line[k + 1].at, place - k));
                    normals.Add(line[k].normal.Lerp(line[k + 1].normal, place - k).Normalized());
                    shape.Add(new Vector2(wide * s, up));
                    blades.AddRange(new[] { foot.X, foot.Z, own, head ? r.Blooms ? 2f : 0.8f : r.Ripe ? 0.3f : 0f });
                    across.AddRange(new[] { side.X, side.Y, side.Z, second ? 1f : 0f });
                }
            }
            for (int j = 0; j < joints; j++)
            {
                int k = first + j * 2;
                faces.AddRange(j == joints - 1 ? new[] { k, k + 2, k + 1 } : new[] { k, k + 2, k + 1, k + 1, k + 2, k + 3 });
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
        mesh.Fill(arrays, flags: (Mesh.ArrayFormat)(
            (long)Mesh.ArrayCustomFormat.RgbaFloat << (int)Mesh.ArrayFormat.FormatCustom0Shift | (long)Mesh.ArrayCustomFormat.RgbaFloat << (int)Mesh.ArrayFormat.FormatCustom1Shift));
        // Room for the wind, so nothing is left out at the edge of the picture.
        float room = widest + r.High * 0.6f;
        mesh.CustomAabb = new Aabb(new Vector3(-room, -0.2f, -room), new Vector3(room * 2f, tallest + 0.4f, room * 2f));
        return mesh;
    }

    // ---------- whoever walks through ----------

    static readonly List<(Vector3 at, float radius, Vector3 speed)> feet = new();

    /// Something stands here in this picture. speed: metres per second.
    public static void Press(Vector3 at, float radius, Vector3 speed) { if (here != null) feet.Add((at, radius, speed)); }

    public override void _Process(double delta)
    {
        Camera3D eye = GetViewport().GetCamera3D();
        World world = World.Instance;
        if (eye == null || world == null) return;
        Vector3 here = eye.GlobalPosition;
        Look(new Vector2(here.X, here.Z));
        Plant();
        here -= eye.GlobalBasis.Z.Flat().Normalized() * 9f; // most of what one sees of it lies ahead
        trample.Follow(new Vector2(here.X, here.Z));
        foreach ((Vector3 at, float radius, Vector3 speed) in feet)
        {
            // Whoever is in the air leaves the grass alone.
            float ground = world.Ground.Height(at.X, at.Z);
            foreach (Arena arena in world.Arenas) if (arena.Holds(at)) ground = arena.GlobalPosition.Y;
            float strength = 1f - Mathx.Inverse(0.2f, 0.8f, at.Y - ground);
            if (strength > 0f) trample.Press(new Vector2(at.X, at.Z), radius, Mathx.Clamp(new Vector2(speed.X, speed.Z) / 5f, 1f), strength);
        }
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
