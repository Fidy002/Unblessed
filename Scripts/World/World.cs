using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace Unblessed;

/// Raises the land of a WorldPlan: its ground, the arenas and camps on it, and everything that lies and grows between them.
/// A new one for every run. Every machine builds it for itself, from the seed the host sends.
public sealed partial class World : Node3D
{
    [Export] public PackedScene[] Styles; // one of each ArenaStyle
    [Export] public PackedScene[] Rocks, Trees, Walls, Columns, Clutter; // clutter breaks
    [Export] public Material Wet; // rock that stands in the sea
    [Export] public PackedScene Fire, Pedestal, Statue, Pad, Candle;

    public static World Instance { get; private set; }

    /// A new land lies there.
    public event Action Raised;

    public WorldPlan Plan { get; private set; }
    public Arena[] Arenas { get; private set; } = Array.Empty<Arena>();
    /// Around the last arena, one for each of the others, by its number.
    public Votive[] Candles { get; private set; } = Array.Empty<Votive>();
    public Ground Ground { get; private set; }
    /// Nothing in it has been broken yet.
    public bool Fresh { get; set; }
    /// What the title shows: an arena with its bell in the middle, for that is what the camera circles.
    public Vector3 TitleView
    {
        get
        {
            foreach (Arena a in Arenas) if (a.Bell.GlobalPosition.DistanceSquaredTo(a.GlobalPosition) < 1f) return a.GlobalPosition;
            return Arenas.Length > 0 ? Arenas[0].GlobalPosition : Vector3.Zero;
        }
    }

    Node3D root;
    Snow snow;
    Grove grove;
    Breakable[] things = Array.Empty<Breakable>();
    Rng rng;

    public override void _EnterTree() => Instance = this;
    public override void _ExitTree() { if (Instance == this) Instance = null; }

    public override void _Ready()
    {
        Ground = GetNode<Ground>("Ground");
        AddChild(snow = new Snow { Name = "Snow" });
        if (!Loading.Runs) Loading.Now(Rise(Chance.Range(1, int.MaxValue)));
    }

    /// Whatever can be broken, by the number the host knows it by.
    public Breakable Thing(int number) => number >= 0 && number < things.Length && IsInstanceValid(things[number]) ? things[number] : null;

    /// To look at the fort: with "-- --alone --fort" one begins before its gate.
    static readonly bool atFort = Array.IndexOf(OS.GetCmdlineUserArgs(), "--fort") >= 0;

    /// Where the player with that number begins here or on the training ground, and which way he looks.
    public static (Vector3 at, float yaw) Beginning(int number) => TestArea.Instance is { } small ? small.StartOf(number) : Instance.StartOf(number);

    /// The same on the island.
    public (Vector3 at, float yaw) StartOf(int number)
    {
        if (atFort)
        {
            Vector2 before = Fort.Out(Plan.Keep, Fort.Gate + new Vector2(number * 2f, 14f));
            return (new Vector3(before.X, Ground.Height(before.X, before.Y) + 0.15f, before.Y), Plan.Keep.Turn + 180f);
        }
        Vector3 at = Plan.Start.At + Mathx.Way(Plan.Start.Turn + number * 90f) * -4f;
        at.Y = Ground.Height(at.X, at.Z) + 0.15f;
        // The hill in the middle is in sight.
        return (at, Mathx.YawOf((Plan.Arenas[WorldPlan.Last].At - at).Flat()));
    }

    /// Step by step, see Loading. The game has to stand still meanwhile. The arenas of the last land stay until the new ones are there, for guests hear of foes in between.
    public IEnumerable<Task> Rise(int seed)
    {
        if (Plan != null && Plan.Seed == seed && Fresh) yield break;
        Node3D last = root;
        if (last != null) { last.Visible = false; last.ProcessMode = ProcessModeEnum.Disabled; }
        // Their mirrors go at once. Even unseen each keeps its place in the engine's atlas, which has 8 of them, and one mirror too many crashes the engine (4.8).
        foreach (Arena old in Arenas) old.GetNodeOrNull("Mirror")?.Free();
        Task<WorldPlan> drawn = Task.Run(() => new WorldPlan(seed)); // only numbers
        yield return drawn;
        Plan = drawn.Result;
        rng = new Rng(seed ^ 0x5bd1e995);
        Loading.Tell(0.1f);
        foreach (Task step in Ground.Raise(Plan)) yield return step;
        Loading.Tell(0.4f);
        foreach (Task step in snow.Fall(Plan, Ground)) yield return step;
        Loading.Tell(0.5f);
        AddChild(root = new Node3D { Name = "Land" });
        foreach (Task step in Cliffs()) yield return step;
        Fence();
        var raised = new Arena[Plan.Arenas.Length];
        for (int i = 0; i < raised.Length; i++)
        {
            yield return null;
            Loading.Tell(0.55f + 0.2f * i / raised.Length);
            WorldPlan.Place place = Plan.Arenas[i];
            raised[i] = (Arena)Put(Styles[(int)Plan.Styles[i]], new Transform3D(new Basis(Mathx.Yaw(place.Turn)), place.At));
            raised[i].Settle(i);
            // What the last visitors left at the ways in.
            foreach (float side in new[] { 90f, 180f, 270f })
                for (int k = rng.Range(2, 5); k > 0; k--)
                    Drop(place.At + Mathx.Way(place.Turn + side + rng.Range(5f, 9f) * (rng.Value < 0.5f ? -1f : 1f)) * rng.Range(Arena.Radius + 3f, Arena.Radius + 8f));
        }
        Arenas = raised;
        Votives();
        Camp(Plan.Start, false);
        foreach (WorldPlan.Place camp in Plan.Camps) { Camp(camp, true); yield return null; }
        Put(GD.Load<PackedScene>(Fort.Scene), new Transform3D(new Basis(Mathx.Yaw(Plan.Keep.Turn)), Plan.Keep.At));
        Pillars.Forget();
        root.AddChild(grove = new Grove { Name = "Grove" });
        foreach (Task step in grove.Plant(Plan)) yield return step;
        Loading.Tell(0.9f);
        foreach (Task step in Wilds()) yield return step;

        var found = new List<Breakable>();
        foreach (Node thing in root.GetChildren())
        {
            Gather(thing, found);
            Vanish(thing);
            yield return null;
        }
        things = found.ToArray();
        for (int i = 0; i < things.Length; i++) things[i].Number = i;
        Crackle();
        last?.QueueFree();
        Fresh = true;
        Raised?.Invoke();
    }

    /// Every large fire is heard.
    void Crackle()
    {
        var sound = GD.Load<AudioStream>("res://Music/Fire.ogg");
        if (sound is AudioStreamOggVorbis ogg) ogg.Loop = true;
        foreach (Node light in root.FindChildren("*", "OmniLight3D", true, false))
        {
            if (((OmniLight3D)light).OmniRange <= 18f || light.GetParent() is Votive) continue;
            var fire = new AudioStreamPlayer3D { Stream = sound, Bus = "Sounds", VolumeLinear = 0.6f, UnitSize = 2.5f, MaxDistance = 22f, MaxDb = 0f, AttenuationFilterCutoffHz = 20500f };
            light.AddChild(fire);
            fire.Play(Chance.Range(0f, (float)sound.GetLength()));
        }
    }

    /// Whatever would be only a few dots high in the distance is left out there. Most of what lies about in an arena is that small.
    static void Vanish(Node node)
    {
        const float times = 230f, least = 60f, sight = 900f; // so many times its own size away, but not nearer than this; metres
        if (node is Grove) return; // knows itself how far it is seen
        if (node is MeshInstance3D { VisibilityRangeEnd: 0f, Mesh: not null } thing)
        {
            float end = Mathf.Max(least, (thing.GlobalTransform * thing.GetAabb()).GetLongestAxisSize() * times);
            if (end < sight) thing.VisibilityRangeEnd = end;
        }
        if (node is MeshInstance3D or MultiMeshInstance3D) Fade((GeometryInstance3D)node);
        foreach (Node child in node.GetChildren()) Vanish(child);
    }

    /// What ends at some distance does not go out there at once, but pales on the last metres.
    public static void Fade(GeometryInstance3D thing)
    {
        if (thing.VisibilityRangeEnd <= 0f || thing.VisibilityRangeFadeMode != GeometryInstance3D.VisibilityRangeFadeModeEnum.Disabled) return;
        thing.VisibilityRangeEndMargin = thing.VisibilityRangeEnd * 0.06f;
        thing.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self;
    }

    static void Gather(Node node, List<Breakable> found)
    {
        if (node is Breakable thing) found.Add(thing);
        if (node is Node3D place && node.IsInGroup(Pillars.Group)) Pillars.Add(place);
        foreach (Node child in node.GetChildren()) Gather(child, found);
    }

    // ---------- ground ----------

    /// The faces of the rock, and the bells at their feet that throw one up.
    IEnumerable<Task> Cliffs()
    {
        foreach (Cliff rockface in Plan.Wilds.Cliffs) { yield return null; Wall(rockface, rockface == Plan.Wilds.Keep ? GD.Load<Material>("res://Art/Fort/Materials/Cliff.tres") : Plan.Coast.Out(rockface.Middle) > 0f ? Wet : Biomes.Stone("Cliff", Plan.BiomeAt(rockface.Middle))); }
        Wall(new Cliff(Plan), Wet);
        foreach (Ledge ledge in Plan.Wilds.Ledges) { yield return null; Stand(CliffWall.Build(ledge, Plan, out Vector3[] faces), faces, Biomes.Stone("Cliff", Plan.BiomeAt(ledge.Rim[ledge.Rim.Length / 2]))); }
        void Wall(Cliff rockface, Material look) => Stand(CliffWall.Build(rockface, Plan, out Vector3[] faces), faces, look);
        void Stand(ArrayMesh wall, Vector3[] faces, Material look)
        {
            wall.SurfaceSetMaterial(0, look);
            var shape = new ConcavePolygonShape3D { Data = faces };
            var cliff = new StaticBody3D { CollisionLayer = Floor.Layer, CollisionMask = 0 };
            cliff.AddChild(new MeshInstance3D { Mesh = wall });
            cliff.AddChild(new CollisionShape3D { Shape = shape });
            root.AddChild(cliff);
        }
        foreach (Wilderness.Pad pad in Plan.Wilds.Pads) ((JumpPad)Put(Pad, new Transform3D(new Basis(Mathx.Yaw(Mathx.YawOf(pad.Throw.Flat()))), pad.At))).Throw = pad.Throw;
    }

    /// Nobody falls off the island, and nobody wades out to where he would have to swim. Seen it is not, and neither eye nor arrow meets it.
    void Fence()
    {
        Vector2[] rim = Plan.Coast.Rim(5f, 0.3f, 6.5f);
        var faces = new Vector3[rim.Length * 6];
        for (int i = 0; i < rim.Length; i++)
        {
            Vector2 a = rim[i], b = rim[(i + 1) % rim.Length];
            Vector3 low = new(a.X, -40f, a.Y), next = new(b.X, -40f, b.Y), up = Vector3.Up * 160f;
            (faces[i * 6], faces[i * 6 + 1], faces[i * 6 + 2]) = (low, next, low + up);
            (faces[i * 6 + 3], faces[i * 6 + 4], faces[i * 6 + 5]) = (next, next + up, low + up);
        }
        var fence = new StaticBody3D { Name = "Fence", CollisionLayer = Floor.Fence, CollisionMask = 0 };
        fence.AddChild(new CollisionShape3D { Shape = new ConcavePolygonShape3D { Data = faces, BackfaceCollision = true } });
        root.AddChild(fence);
    }

    // ---------- what stands on it ----------

    Node3D Put(PackedScene what, Transform3D where)
    {
        var node = what.Instantiate<Node3D>();
        node.Transform = where;
        root.AddChild(node);
        return node;
    }

    Node3D Put(PackedScene what, Vector3 at, float turn, float scale = 1f, float sunk = 0f, float lean = 0f)
    {
        at.Y = Plan.Height(at.X, at.Z) - sunk;
        Quaternion way = Mathx.Yaw(turn) * Mathx.Around(Mathx.Right, rng.Range(-lean, lean)) * Mathx.Around(Mathx.Ahead, rng.Range(-lean, lean));
        return Put(what, new Transform3D(new Basis(way).Scaled(Vector3.One * scale), at));
    }

    /// Small things are not drawn from farther away than anybody would notice them.
    static Node3D Until(Node3D thing, float metres)
    {
        foreach (Node part in thing.FindChildren("*", "GeometryInstance3D", true, false)) ((GeometryInstance3D)part).VisibilityRangeEnd = metres;
        return thing;
    }

    static void Clad(Node3D thing, Material look)
    {
        foreach (Node part in thing.FindChildren("*", "MeshInstance3D", true, false)) ((MeshInstance3D)part).MaterialOverride = look;
    }

    void Drop(Vector3 at) => Until(Put(Clutter[rng.Range(0, Clutter.Length)], at, rng.Range(0f, 360f), rng.Range(0.88f, 1.12f), 0.03f), 95f);

    /// Each beside the way that leads down to its arena.
    void Votives()
    {
        Candles = new Votive[WorldPlan.Last];
        Vector3 middle = Plan.Arenas[WorldPlan.Last].At;
        for (int i = 0; i < Candles.Length; i++)
        {
            float turn = Mathx.YawOf((Plan.Arenas[i].At - middle).Flat()) + 9f;
            Candles[i] = (Votive)Put(Candle, middle + Mathx.Way(turn) * (WorldPlan.LastLevel - 6f), turn);
        }
    }

    /// A fire, a piece of old wall against the wind, and what people carry with them.
    void Camp(WorldPlan.Place place, bool ruin)
    {
        Put(Fire, place.At, 0f);
        Vector3 Beside(float angle, float away) => place.At + Mathx.Way(angle) * away;
        if (ruin)
        {
            float back = place.Turn;
            Put(Walls[rng.Range(0, Walls.Length)], Beside(back, 7.5f), back + 180f, 1f, 0.5f);
            Put(Columns[rng.Range(0, Columns.Length)], Beside(back + rng.Range(70f, 120f), rng.Range(6f, 8f)), rng.Range(0f, 360f), 1f, 0.15f, 3f);
        }
        for (int i = rng.Range(4, 8); i > 0; i--) Drop(Beside(place.Turn + rng.Range(-75f, 75f), rng.Range(3.4f, 5.6f)));
    }

    /// How often what stands in each biome: rocks, dead trees, columns, walls, statues, and the rest is clutter.
    static readonly float[][] growth =
    {
        new[] { 0.45f, 0.12f, 0.06f, 0.17f, 0.04f }, new[] { 0.62f, 0.2f, 0.03f, 0.08f, 0.04f }, new[] { 0.6f, 0.06f, 0.12f, 0.12f, 0.06f },
        new[] { 0.62f, 0.16f, 0.08f, 0.05f, 0.05f }, new[] { 0.5f, 0.32f, 0.05f, 0.08f, 0.01f },
        new[] { 0.6f, 0.2f, 0.04f, 0.1f, 0.05f }, new[] { 0.62f, 0.24f, 0.02f, 0.02f, 0.01f }
    };

    IEnumerable<Task> Wilds()
    {
        for (int i = 0; i < 2200; i++)
        {
            yield return null;
            var at = new Vector2(rng.Range(-1f, 1f), rng.Range(-1f, 1f)) * (WorldPlan.Edge + 8f);
            if (!Plan.Coast.Dry(at, 4f) || Plan.ToArena(at) < Arena.Radius + 15f || Plan.ToCamp(at) < 13f || Fort.Holds(Plan.Keep, at, 2f) || !grove.Free(at, 1.5f)) continue;
            float free = Plan.OffPath(at);
            var here = new Vector3(at.X, 0f, at.Y);
            float kind = rng.Value, turn = rng.Range(0f, 360f);
            Biome biome = Plan.Drawn(at);
            float[] share = growth[(int)biome];
            int what = 0;
            while (what < share.Length && kind >= share[what]) kind -= share[what++];
            if (what == 0)
            {
                float scale = Mathx.Lerp(0.5f, 2.6f, Mathf.Pow(rng.Value, 2.2f));
                if (scale > 0.9f && free < 0.9f || !Plan.Wilds.Free(at, scale)) continue; // nothing big in the way
                PackedScene boulder = Rocks[rng.Range(0, Rocks.Length)];
                Node3D rock = Until(Put(biome == Biome.Snow ? Blocks.InSnow(boulder) : boulder, here, turn, scale, 0.25f * scale, 12f), 40f + 130f * scale);
                if (!Blocks.On || biome == Biome.Snow) Clad(rock, Biomes.Stone("Rock", biome));
            }
            else if (free < 0.7f || !Plan.Wilds.Free(at, what == 3 ? 2.5f : 1f)) continue;
            else if (what == 1) Clad(Until(Put(Trees[rng.Range(0, Trees.Length)], here, turn, rng.Range(0.8f, 1.35f), 0f, 5f), 240f), Biomes.Stone("Bark", biome));
            else if (what == 2) Put(Columns[rng.Range(0, Columns.Length)], here, turn, 1f, 0.3f, 7f);
            else if (what == 3) Put(Walls[rng.Range(0, Walls.Length)], here, turn, 1f, 0.8f, 3f);
            else if (what == 4)
            {
                Node3D foot = Put(Pedestal, here, turn, 1f, 0.15f);
                Put(Statue, foot.Transform.Translated(Vector3.Up * 1.25f));
            }
            else for (int k = 0; k < 3; k++) Drop(here + Mathx.Way(turn + k * 120f) * 0.85f);
        }
    }
}
