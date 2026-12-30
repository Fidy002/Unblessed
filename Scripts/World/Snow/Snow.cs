using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace Unblessed;

/// The snow that lies on the land: how deep it is everywhere, and everything that moves it. A biome turns it on by itself with the depth in
/// Biomes.Land.Snow; where that is 0 it costs nothing. Whoever touches the ground says so with Press, Cut, Blow or Wave, a body with a Wade,
/// and need not ask first whether there is any. Every machine reckons it for itself, from what it sees.
/// To try it on a land without such a biome: -- --snow, or -- --snow=Salt for one biome.
public sealed partial class Snow : Node3D
{
    const float Tried = 0.42f; // metres
    const float InArena = 0.62f; // there it is trodden and swept: whoever fights wants to see his feet
    const float Near = 250f; // metres from which on it is worth showing
    const int Patch = 32; // points of the land that are looked at together when asking whether it is near

    static Snow here;

    SnowTracks tracks; // null without a graphics card
    SnowSheet sheet;
    SnowSpray spray;
    float[] land; // for every point of the ground: its height, and the depth of the snow on it
    ImageTexture picture;
    bool[] white; // for every patch
    int patches;
    string tried;

    static float Deep(Biome biome) => here.tried is "" || here.tried == biome.ToString() ? Tried : Biomes.Of(biome).Snow;

    public override void _EnterTree()
    {
        here = this;
        ProcessPriority = 100; // after all who move it
        foreach (string order in OS.GetCmdlineUserArgs())
            if (order == "--snow") tried = ""; else if (order.StartsWith("--snow=")) tried = order["--snow=".Length..];
    }

    public override void _ExitTree()
    {
        tracks?.Free();
        tracks = null;
        if (here == this) here = null;
    }

    // ---------- the land ----------

    /// Lets it snow on a new land, or not. Step by step, see Loading.
    public IEnumerable<Task> Fall(WorldPlan plan, Ground ground)
    {
        bool any = false;
        foreach (Biome biome in plan.Biomes) any |= Deep(biome) > 0f;
        land = null;
        picture = null;
        if (sheet != null) sheet.Visible = false;
        if (!any)
        {
            RenderingServer.GlobalShaderParameterSet("snow_land", ImageTexture.CreateFromImage(Image.CreateEmpty(1, 1, false, Image.Format.Rgf)));
            yield break;
        }

        const int row = Ground.Cells + 1;
        Task<float[]> fallen = Task.Run(() => Lay(plan, ground));
        yield return fallen;
        float[] made = fallen.Result;
        land = made;
        picture = ImageTexture.CreateFromImage(Image.CreateFromData(row, row, false, Image.Format.Rgf, System.Runtime.InteropServices.MemoryMarshal.AsBytes(made.AsSpan()).ToArray()));
        RenderingServer.GlobalShaderParameterSet("snow_land", picture);

        patches = Mathf.CeilToInt(row / (float)Patch);
        white = new bool[patches * patches];
        for (int z = 0; z < row; z++)
            for (int x = 0; x < row; x++)
                if (made[(z * row + x) * 2 + 1] > 0.01f) white[z / Patch * patches + x / Patch] = true;

        yield return null;
        tracks ??= SnowTracks.Create();
        tracks?.Begin(picture);
        if (sheet == null) AddChild(sheet = new SnowSheet(tracks?.Picture));
        if (spray == null) AddChild(spray = new SnowSpray());
    }

    /// Only numbers, away from the main thread.
    static float[] Lay(WorldPlan plan, Ground ground)
    {
        const int row = Ground.Cells + 1;
        var made = new float[row * row * 2];
        Parallel.For(0, row, z =>
        {
            Span<float> shares = stackalloc float[Biomes.Count];
            for (int x = 0; x < row; x++)
            {
                var at = new Vector2(x * Ground.Cell - Ground.Half, z * Ground.Cell - Ground.Half);
                int i = (z * row + x) * 2;
                made[i] = ground.Height(at.X, at.Y);
                float inside = 0f;
                foreach (WorldPlan.Place arena in plan.Arenas)
                {
                    float away = arena.Flat.DistanceTo(at);
                    // There bodies stand on the paving, and the ground makes room below it.
                    if (away < Arena.Radius + 1f) made[i] = Mathf.Max(made[i], arena.At.Y);
                    inside = Mathf.Max(inside, 1f - Mathx.Inverse(Arena.Radius - 4f, Arena.Radius + 8f, away));
                }
                plan.Shares(at, 44f, shares);
                float deep = 0f;
                for (int b = 0; b < shares.Length; b++) deep += shares[b] * Deep((Biome)b);
                if (deep <= 0f) continue;
                made[i + 1] = deep * Lies(plan, ground, at, deep, inside);
            }
        });
        return made;
    }

    /// The share of its full depth that lies there.
    static float Lies(WorldPlan plan, Ground ground, Vector2 at, float deep, float inside)
    {
        // The wind has blown it about, and at the border it ends in tongues.
        float drift = Perlin.Noise(at.X / 13f + 170f, at.Y / 13f + 170f), fine = Perlin.Noise(at.X / 4.2f + 60f, at.Y / 4.2f + 60f);
        float share = (0.72f + 0.42f * drift + 0.16f * fine) * Mathx.Smooth(0f, 1f, Mathx.Inverse(0.06f, 0.24f, deep + (fine - 0.5f) * 0.12f));
        share *= 1f - ground.Rock(at.X, at.Y);
        share *= 1f - 0.4f * plan.Trodden(at) * (1f - inside);
        share *= Mathx.Inverse(1.3f, 4.8f, plan.ToCamp(at) + fine); // the fire has melted it
        share *= Mathx.Inverse(1.2f, 2.4f, plan.Wilds.ToPad(at));
        return share * Mathx.Lerp(1f, InArena, inside);
    }

    /// Height of the ground there, and how deep the untouched snow on it is.
    bool Read(float x, float z, out float bed, out float deep)
    {
        bed = deep = 0f;
        if (land == null) return false;
        const int row = Ground.Cells + 1;
        float u = (x + Ground.Half) / Ground.Cell, v = (z + Ground.Half) / Ground.Cell;
        if (u < 0f || v < 0f || u >= Ground.Cells || v >= Ground.Cells) return false;
        int i = (int)u, k = (int)v, a = (k * row + i) * 2, c = a + row * 2;
        u -= i; v -= k;
        deep = Mathf.Lerp(Mathf.Lerp(land[a + 1], land[a + 3], u), Mathf.Lerp(land[c + 1], land[c + 3], u), v);
        if (deep < 0.03f) return false;
        bed = Mathf.Lerp(Mathf.Lerp(land[a], land[a + 2], u), Mathf.Lerp(land[c], land[c + 2], u), v);
        return true;
    }

    // ---------- questions ----------

    /// Metres of untouched snow above the ground at this place. 0: none, or it is far above or below it.
    public static float Depth(Vector3 at) => here != null && here.Read(at.X, at.Z, out float bed, out float deep) && at.Y > bed - 1f && at.Y < bed + deep + 0.3f ? deep : 0f;

    /// Whoever stands there stands in snow.
    public static bool At(Vector3 at) => Depth(at) > 0.08f;

    // ---------- what moves it ----------

    static SnowTracks.Stamp Stamp(SnowTracks.Kind kind, Vector3 from, Vector3 to, float radius) => new()
    {
        From = from, To = to, Radius = radius, Of = (float)kind, Strength = 1f, Dice = Mathx.Repeat(from.X * 0.37f + from.Z * 0.73f, 1f)
    };

    static Vector2 Push(Vector3 speed, float full) => Mathx.Clamp(new Vector2(speed.X, speed.Z) / full, 1f);

    /// Something round has moved from there to there. It leaves a furrow as deep as its lower side was, and pushes what was in it aside.
    /// speed: metres per second.
    public static void Press(Vector3 from, Vector3 to, float radius, Vector3 speed)
    {
        if (here == null || !here.Read(to.X, to.Z, out float bed, out float deep)) return;
        float dips = bed + deep - Mathf.Min(from.Y, to.Y) + radius;
        if (dips < 0.02f || to.Y < bed - 1.5f) return;
        SnowTracks.Stamp stamp = Stamp(SnowTracks.Kind.Body, from, to, radius);
        stamp.Push = Push(speed, 4f);
        stamp.Rim = Mathf.Max(0.22f, radius * 0.8f);
        stamp.Keeps = 0.7f; // the rest is only pressed together
        here.tracks?.Add(stamp);
        here.spray.Kick(to with { Y = bed + deep }, speed, radius, Mathf.Min(dips, deep), from.DistanceTo(to));
    }

    const float Wind = 0.9f; // metres above the snow up to which a passing blade still blows it away

    /// A blade has swept through there, or close above it: then only its wind tears off the top.
    public static void Cut(BladeTrace blade, float thickness)
    {
        if (here?.land == null) return;
        float radius = Mathf.Max(0.1f, thickness), far = blade.Last.Tip.DistanceTo(blade.Now.Tip);
        int steps = Mathf.Clamp(Mathf.CeilToInt(far / (radius * 1.5f)), 1, 12);
        Vector3 before = blade.Last.Tip;
        for (int i = 1; i <= steps; i++)
        {
            Edge edge = Edge.Between(blade.Last, blade.Now, i / (float)steps);
            Vector3 low = edge.Tip.Y < edge.Heel.Y ? edge.Tip : edge.Heel, speed = (edge.Tip - before) * (steps / Mathf.Max(Clock.Delta, 1e-3f));
            before = edge.Tip;
            if (!here.Read(low.X, low.Z, out float bed, out float deep) || low.Y < bed - 1.5f) continue;
            float above = low.Y - radius - bed - deep;
            if (above > 0f)
            {
                float blows = (1f - above / Wind) * Mathf.Min(1f, speed.Length() / 14f);
                if (blows <= 0.05f || i % 2 == 1 && steps > 1) continue;
                const float wide = 0.4f;
                Vector3 there = low with { Y = bed + deep + wide - 0.12f * blows };
                SnowTracks.Stamp wind = Stamp(SnowTracks.Kind.Body, there, there, wide);
                wind.Push = Push(speed, 8f);
                wind.Rim = 0.5f;
                wind.Keeps = 0.5f;
                here.tracks?.Add(wind);
                if (Chance.Value < blows) here.spray.Fling(there with { Y = bed + deep }, speed * (0.5f * blows), 0.2f);
                continue;
            }
            SnowTracks.Stamp stamp = Stamp(SnowTracks.Kind.Body, edge.Heel, edge.Tip, radius);
            stamp.Push = Push(speed, 6f);
            stamp.Rim = 0.45f + radius;
            stamp.Keeps = 0.6f; // the rest flies away
            here.tracks?.Add(stamp);
            here.spray.Fling(low with { Y = bed + deep }, speed, radius);
        }
    }

    /// Something has struck there, and throws it up all around. force: 0.3 for something light, 1 for a giant's step, 2 and more for a mighty blow.
    /// False: no snow lies there.
    public static bool Blow(Vector3 at, float radius, float force)
    {
        if (Depth(at) is not (> 0.05f and float deep)) return false;
        SnowTracks.Stamp stamp = Stamp(SnowTracks.Kind.Crater, at, at, radius);
        stamp.Depth = Mathx.Clamp01(0.3f + 0.45f * force);
        stamp.Rim = Mathf.Max(0.3f, radius * 0.7f);
        stamp.Keeps = 0.75f;
        here.tracks?.Add(stamp);
        here.spray.Burst(at, radius, force, deep);
        return true;
    }

    /// A wave runs out over the ground and sweeps it along. Its front has come from there to there, in metres from the middle.
    public static void Wave(Vector3 middle, float before, float front)
    {
        if (here?.land == null || !here.IsNear(middle, front + 2f)) return;
        SnowTracks.Stamp stamp = Stamp(SnowTracks.Kind.Wave, middle, middle, front);
        stamp.Inner = before;
        stamp.Depth = 0.6f;
        stamp.Rim = 0.8f;
        stamp.Keeps = 0.85f;
        here.tracks?.Add(stamp);
        for (float owed = front * Mathf.Tau * (front - before) * 1.3f; owed > Chance.Value; owed--)
        {
            Vector3 way = Mathx.Way(Chance.Range(0f, 360f)), at = middle + way * front;
            if (here.Read(at.X, at.Z, out float bed, out float deep)) here.spray.Fling(at with { Y = bed + deep }, way * 9f, 0.35f);
        }
    }

    // ---------- every picture ----------

    bool IsNear(Vector3 at, float metres)
    {
        if (land == null) return false;
        float wide = Ground.Cell * Patch;
        int x0 = Mathf.Max(0, Mathf.FloorToInt((at.X - metres + Ground.Half) / wide)), x1 = Mathf.Min(patches - 1, Mathf.FloorToInt((at.X + metres + Ground.Half) / wide));
        int z0 = Mathf.Max(0, Mathf.FloorToInt((at.Z - metres + Ground.Half) / wide)), z1 = Mathf.Min(patches - 1, Mathf.FloorToInt((at.Z + metres + Ground.Half) / wide));
        for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
                if (white[z * patches + x]) return true;
        return false;
    }

    public override void _Process(double delta)
    {
        if (land == null || GetViewport().GetCamera3D() is not Camera3D eye) return;
        // Most of what one sees of it lies ahead.
        Vector3 middle = eye.GlobalPosition - eye.GlobalBasis.Z.Flat().Normalized() * 5f;
        sheet.Visible = IsNear(middle, Near);
        tracks?.Step(Clock.Delta, new Vector2(middle.X, middle.Z), IsNear(middle, SnowTracks.Size * 0.5f));
        if (sheet.Visible) sheet.Follow(new Vector2(middle.X, middle.Z), tracks?.Middle ?? Vector2.Zero);
    }
}
