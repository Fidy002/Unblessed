using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace Unblessed;

/// What gives each biome its outline: firs, sheaves, birches and standing stones, people of salt, burnt trunks.
/// There are thousands of them. So all of a kind that stand in the same square are drawn as one, and share a body.
/// Whatever carries a light stands for itself.
public sealed partial class Grove : Node3D
{
    const float Square = 48f, Gone = 260f; // metres; what has no simple model is lost in the haze at the second
    const float Close = 42f, Far = 76f;    // metres from a plant: between them its boughs change one by one into those of the simple model

    /// One thing, taken apart: its meshes from near and from afar, and what one bumps into.
    sealed class Kind
    {
        public readonly List<(Mesh mesh, Transform3D place)> Near = new(), Far = new();
        public readonly Shape3D Shape;
        public readonly Transform3D ShapeAt;
        public readonly float Radius;
        public readonly Material Look;

        public Kind(string scene, Material look = null)
        {
            Look = look;
            Node made = GD.Load<PackedScene>($"res://Scenes/{scene}.tscn").Instantiate();
            Radius = (float)made.GetMeta("radius", 0f);
            foreach (Node child in made.GetChildren())
                if (child is CollisionShape3D shape) { Shape = shape.Shape; ShapeAt = shape.Transform; }
                else if (child is Node3D model) Take(model, model.Transform, child.Name == "Far" ? Far : Near);
            made.Free();
        }

        static void Take(Node3D node, Transform3D at, List<(Mesh, Transform3D)> into)
        {
            if (node is MeshInstance3D part) into.Add((part.Mesh, at));
            foreach (Node child in node.GetChildren()) if (child is Node3D next) Take(next, at * next.Transform, into);
        }
    }

    readonly Dictionary<(Kind kind, int x, int z), List<Transform3D>> all = new();
    readonly List<(Vector2 at, float radius)> taken = new();
    WorldPlan plan;
    Rng rng;
    float shift;

    /// Whether nothing large of these stands where something so wide shall lie.
    public bool Free(Vector2 at, float radius)
    {
        foreach ((Vector2 other, float wide) in taken) if (other.DistanceSquaredTo(at) < (wide + radius) * (wide + radius)) return false;
        return true;
    }

    // ---------- planting ----------

    /// Step by step, see Loading.
    public IEnumerable<Task> Plant(WorldPlan plan)
    {
        this.plan = plan;
        rng = new Rng(plan.Seed ^ 0x1b873593);
        shift = rng.Range(100f, 900f);
        yield return null;

        // The large ones first, the others leave them room.
        Kind[] stones = { new("Biomes/MenhirA"), new("Biomes/MenhirB"), new("Biomes/MenhirC") };
        foreach (Vector2 at in Spots(Biome.Heath, 105f, 0.85f, 9f)) Circle(stones, at);
        yield return null;
        foreach (Vector2 at in Spots(Biome.Ash, 62f, 0.8f, 5f)) Alone("CoalKiln", at, rng.Range(0f, 360f), 4.5f);
        yield return null;
        foreach (Vector2 at in Spots(Biome.Forest, 9f, 1f, 1f, 2.7f, 4.2f))
            if (Free(at, 38f)) Alone("Shrine", at, ToPath(at), 1.2f);
        yield return null;

        Kind[] firs = { new("Biomes/FirA"), new("Biomes/FirB"), new("Biomes/FirC") };
        foreach (Vector2 at in Spots(Biome.Forest, 6.2f, 1f, 1.2f, 4.5f))
            if (rng.Chance(Mathx.Lerp(0.12f, 0.9f, Clump(at, 34f)))) Stand(firs[rng.Value < 0.45f ? 0 : rng.Value < 0.8f ? 1 : 2], at, rng.Range(0.7f, 1.3f), 2f);
        yield return null;

        Kind stook = new("Biomes/Stook"), scarecrow = new("Biomes/Scarecrow");
        foreach (Vector2 at in Spots(Biome.Rye, 58f, 0.85f, 1.5f, 4f)) { Stand(scarecrow, at, rng.Range(0.95f, 1.15f), 5f); taken.Add((at, 2f)); }
        yield return null;
        foreach (Vector2 at in Spots(Biome.Rye, 8f, 1f, 1.5f, 4f))
            if (rng.Chance(Clump(at, 42f) * 0.6f)) Stand(stook, at, rng.Range(0.9f, 1.2f), 4f);
        yield return null;

        Kind[] birches = { new("Biomes/BirchA"), new("Biomes/BirchB") };
        foreach (Vector2 at in Spots(Biome.Heath, 7.5f, 1f, 1f, 4f))
            if (rng.Chance(Clump(at, 28f) * 0.5f)) Stand(rng.Pick(birches), at, rng.Range(0.75f, 1.25f), 4f);
        yield return null;
        foreach (Vector2 at in Spots(Biome.Heath, 30f, 0.4f, 1.5f, 4f)) Stand(rng.Pick(stones), at, rng.Range(0.7f, 1.2f), 7f);
        yield return null;

        // All of them look to the hill in the middle.
        Kind[] penitents = { new("Biomes/PenitentA"), new("Biomes/PenitentB"), new("Biomes/PenitentC") };
        foreach (Vector2 at in Spots(Biome.Salt, 11f, 1f, 1.2f, 4f))
            if (rng.Chance(Clump(at, 36f) * 0.55f)) Stand(rng.Pick(penitents), at, rng.Range(0.92f, 1.15f), 4f, Mathx.YawOf(new Vector3(-at.X, 0f, -at.Y)) + rng.Range(-14f, 14f));
        yield return null;

        Material charred = Biomes.Stone("Bark", Biome.Ash);
        Kind[] stakes = { new("Land/TreeA", charred), new("Land/TreeB", charred), new("Land/TreeC", charred) };
        foreach (Vector2 at in Spots(Biome.Ash, 8.5f, 1f, 1f, 4f))
            if (rng.Chance(Clump(at, 30f) * 0.6f)) Stand(rng.Pick(stakes), at, rng.Range(0.8f, 1.7f), 9f);
        yield return null;

        Kind[] white = { new("Biomes/FirSnowA"), new("Biomes/FirSnowB") };
        foreach (Vector2 at in Spots(Biome.Snow, 7f, 1f, 1.2f, 4.5f))
            if (rng.Chance(Clump(at, 38f) * 0.75f)) Stand(rng.Pick(white), at, rng.Range(0.65f, 1.3f), 2.5f);

        yield return null;
        Shore();
        foreach (Task step in Build()) yield return step;
    }

    /// Two wrecks at the edge of the water, and in the dunes the graves of those who came with them.
    void Shore()
    {
        int home = System.Array.IndexOf(plan.Biomes, Biome.Shore);
        Vector2 middle = plan.Arenas[home].Flat.Normalized();
        foreach (float side in new[] { -1f, 1f })
        {
            Vector2 way = middle.Rotated(side * rng.Range(7f, 13f) * Mathx.Rad), at = way * (plan.Coast.Radius(way) - rng.Range(15f, 22f));
            if (plan.Coast.Beach(at) > 0.95f) Alone("Wreck", at, Mathx.YawOf(new Vector3(way.X, 0f, way.Y)) + rng.Range(35f, 125f), 8f);
        }
        Kind grave = new("Biomes/Grave");
        foreach (Vector2 at in Spots(Biome.Shore, 48f, 0.75f, 6.5f))
        {
            float turn = Mathx.YawOf(new Vector3(at.X, 0f, at.Y)) + rng.Range(-12f, 12f); // they look out to sea
            for (int row = -1; row <= 1; row++)
                for (int k = -2; k <= 2; k++)
                {
                    if (rng.Chance(0.25f)) continue;
                    Vector3 off = Mathx.Way(turn) * (row * 3.4f + rng.Range(-0.4f, 0.4f)) + Mathx.Way(turn + 90f) * (k * 2f + rng.Range(-0.3f, 0.3f));
                    Stand(grave, at + new Vector2(off.X, off.Z), rng.Range(0.85f, 1.15f), 7f, turn + rng.Range(-9f, 9f));
                }
            taken.Add((at, 6f));
        }
    }

    /// 0 to 1: they stand together, and leave clearings.
    float Clump(Vector2 at, float metres) => Mathx.Smooth(0f, 1f, Mathx.Inverse(0.34f, 0.62f, Perlin.Noise((at.X + shift) / metres, (at.Y - shift) / metres)));

    /// About one in every square of so many metres, as wide as radius. off, until: how far from the middle of the nearest path.
    List<Vector2> Spots(Biome biome, float metres, float chance, float radius, float off = 6f, float until = float.MaxValue)
    {
        var spots = new List<Vector2>();
        const float reach = WorldPlan.Edge + 6f;
        for (float x = -reach; x < reach; x += metres)
            for (float z = -reach; z < reach; z += metres)
            {
                Vector2 at = new Vector2(x, z) + new Vector2(rng.Value, rng.Value) * metres;
                if (!rng.Chance(chance) || !plan.Coast.Dry(at, radius + 3f) || plan.Drawn(at) != biome) continue;
                if (plan.ToArena(at) < Arena.Radius + 13f + radius || plan.ToCamp(at) < 12f + radius || Fort.Holds(plan.Keep, at, radius)) continue;
                float path = plan.ToPath(at);
                if (path < off + radius * 0.5f || path > until || !plan.Wilds.Free(at, radius) || !Free(at, radius)) continue;
                spots.Add(at);
            }
        return spots;
    }

    /// Which way to look to see the path.
    float ToPath(Vector2 at)
    {
        const float step = 0.6f;
        var away = new Vector3(plan.ToPath(at + new Vector2(step, 0f)) - plan.ToPath(at - new Vector2(step, 0f)), 0f, plan.ToPath(at + new Vector2(0f, step)) - plan.ToPath(at - new Vector2(0f, step)));
        return away.LengthSquared() < 1e-6f ? 0f : Mathx.YawOf(-away);
    }

    void Circle(Kind[] stones, Vector2 middle)
    {
        int count = rng.Range(7, 11);
        float wide = rng.Range(5.5f, 7.5f), first = rng.Range(0f, 360f);
        for (int i = 0; i < count; i++)
        {
            if (rng.Chance(0.12f)) continue; // fallen long ago
            float turn = first + i * 360f / count;
            Vector3 way = Mathx.Way(turn) * wide;
            Stand(rng.Pick(stones), middle + new Vector2(way.X, way.Z), rng.Range(0.85f, 1.15f), 5f, turn);
        }
        taken.Add((middle, wide + 1.5f));
    }

    void Alone(string what, Vector2 at, float turn, float radius)
    {
        var thing = GD.Load<PackedScene>($"res://Scenes/Biomes/{what}.tscn").Instantiate<Node3D>();
        thing.Transform = new Transform3D(new Basis(Mathx.Yaw(turn)), new Vector3(at.X, plan.Height(at.X, at.Y), at.Y));
        AddChild(thing);
        taken.Add((at, radius));
    }

    void Stand(Kind kind, Vector2 at, float scale, float lean, float? turn = null)
    {
        Quaternion way = Mathx.Yaw(turn ?? rng.Range(0f, 360f)) * Mathx.Around(Mathx.Right, rng.Range(-lean, lean)) * Mathx.Around(Mathx.Ahead, rng.Range(-lean, lean));
        var where = new Transform3D(new Basis(way).Scaled(Vector3.One * scale), new Vector3(at.X, plan.Height(at.X, at.Y) - 0.05f, at.Y));
        var key = (kind, Mathf.FloorToInt(at.X / Square), Mathf.FloorToInt(at.Y / Square));
        if (!all.TryGetValue(key, out List<Transform3D> some)) all[key] = some = new List<Transform3D>();
        some.Add(where);
        if (kind.Radius > 0f) Pillars.Add(where.Origin, kind.Radius * scale);
    }

    // ---------- building ----------

    IEnumerable<Task> Build()
    {
        var leaves = GD.Load<ShaderMaterial>("res://Art/Biomes/Leaves.tres");
        Material near = Part(1f), far = Part(-1f);
        Material Part(float which)
        {
            var part = (ShaderMaterial)leaves.Duplicate();
            part.SetShaderParameter("change", new Vector3(Close, Far, which));
            return part;
        }

        var bodies = new Dictionary<(int, int), StaticBody3D>();
        foreach (((Kind kind, int x, int z), List<Transform3D> some) in all)
        {
            yield return null;
            if (!bodies.TryGetValue((x, z), out StaticBody3D body)) AddChild(bodies[(x, z)] = body = new StaticBody3D());
            uint owner;
            foreach (Transform3D where in some)
            {
                owner = body.CreateShapeOwner(body);
                body.ShapeOwnerSetTransform(owner, where * kind.ShapeAt);
                body.ShapeOwnerAddShape(owner, kind.Shape);
            }

            // The shader changes every plant by its own distance. A square only has to be there as long as one in it needs that model.
            var room = new Aabb(some[0].Origin, Vector3.Zero);
            foreach (Transform3D where in some)
                foreach ((Mesh mesh, Transform3D place) in kind.Near) room = room.Merge(where * place * mesh.GetAabb());
            float half = room.Size.Length() * 0.5f;
            bool simple = kind.Far.Count > 0;
            foreach ((Mesh mesh, Transform3D place) in kind.Near) Draw(simple ? near : kind.Look, mesh, place, some, room, 0f, simple ? Far + half : Gone);
            foreach ((Mesh mesh, Transform3D place) in kind.Far) Draw(far, mesh, place, some, room, Mathf.Max(0f, Close - half), 0f);
        }
        all.Clear();
    }

    void Draw(Material look, Mesh mesh, Transform3D place, List<Transform3D> some, Aabb room, float from, float until)
    {
        var many = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh, InstanceCount = some.Count };
        for (int i = 0; i < some.Count; i++) many.SetInstanceTransform(i, some[i] * place);
        var drawn = new MultiMeshInstance3D { Multimesh = many, MaterialOverride = look, CustomAabb = room, VisibilityRangeBegin = from, VisibilityRangeEnd = until };
        if (until == Gone) World.Fade(drawn);
        AddChild(drawn);
    }
}
