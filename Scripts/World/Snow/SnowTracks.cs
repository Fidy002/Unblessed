using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Godot;

namespace Unblessed;

/// What has been pressed into the snow, dug out of it and heaped up around the player. The graphics card moves the snow (Art/Shaders/snow_tracks.glsl):
/// every stamp takes snow away and lays it down again beside it. All of them are also written down for a while, so that a trail is still there
/// when somebody comes back, and the same on every machine.
public sealed class SnowTracks
{
    public const float Size = Across; // metres its window is wide
    const int Across = 128, Spots = 2048; // tiles of one metre along each side; spots along each side
    const int Shift = 8; // tiles the window moves at a time
    const int Batch = 64, Batches = 24, MostTiles = 60000; // stamps that are made together; how often in one picture; tiles in one picture
    const int Written = 60000; // stamps that are remembered
    const float Fills = 260f; // seconds until about two thirds of a track are gone again
    const float Round = 4f; // seconds until it has snowed on every row once
    const float Slides = 1.3f; // seconds it keeps sliding after it has been touched
    const float Beat = 1f / 60f;
    const int Nowhere = int.MinValue / 2;

    public enum Kind { Body, Crater, Wave }

    [StructLayout(LayoutKind.Sequential)]
    public struct Stamp
    {
        public Vector3 From; public float Radius;
        public Vector3 To; public float Of;
        public Vector2 Push; public float Rim, Keeps;
        public float Strength, Depth, Dice, Inner;

        /// Metres around its line within which it changes anything.
        public readonly float Reach => Radius + Rim;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Tile { public Vector2I At; public uint Low, High; }
    struct Note { public Stamp Stamp; public float When; }

    enum Job { Carve, Heap, Slide, Keep, Clear, Snow }

    readonly RenderingDevice card;
    readonly Rid shader, pipeline, tracks, spare, sampler, stampBuffer, tileBuffer, movedBuffer;
    readonly Texture2Drd picture;
    Rid set;

    readonly List<Note> notes = new();
    int oldest;
    readonly List<Stamp> fresh = new();
    readonly Queue<(Stamp stamp, int shift, float when)> again = new();
    // For every tile of the window: how long it still slides, whether anything is there, and with which shift it came in.
    readonly float[] sliding = new float[Across * Across];
    readonly bool[] touched = new bool[Across * Across];
    readonly int[] cameIn = new int[Across * Across], slot = new int[Across * Across], slotOf = new int[Across * Across];
    readonly List<int> awake = new();
    readonly List<Stamp> stamps = new();
    readonly List<Tile> tiles = new();
    readonly List<(Job job, int tile, int count, int stamp)> orders = new();
    Vector2I corner = new(Nowhere, 0);
    int shifts = 1, batchNumber, row;
    float owed, rows;

    public Texture2D Picture => picture;
    /// The middle of the window.
    public Vector2 Middle => (Vector2)corner + Vector2.One * (Across * 0.5f);

    /// Null where there is no graphics card to do it.
    public static SnowTracks Create() => RenderingServer.GetRenderingDevice() is RenderingDevice card ? new SnowTracks(card) : null;

    SnowTracks(RenderingDevice card)
    {
        this.card = card;
        shader = card.ShaderCreateFromSpirV(GD.Load<RDShaderFile>("res://Art/Shaders/snow_tracks.glsl").GetSpirV());
        pipeline = card.ComputePipelineCreate(shader);
        tracks = Canvas();
        spare = Canvas();
        sampler = card.SamplerCreate(new RDSamplerState());
        stampBuffer = card.StorageBufferCreate((uint)(Batch * Batches * Marshal.SizeOf<Stamp>()));
        tileBuffer = card.StorageBufferCreate((uint)(MostTiles * Marshal.SizeOf<Tile>()));
        movedBuffer = card.StorageBufferCreate(Batch * Batches * 8);
        picture = new Texture2Drd { TextureRdRid = tracks };
    }

    Rid Canvas()
    {
        var format = new RDTextureFormat
        {
            Width = Spots, Height = Spots, Format = RenderingDevice.DataFormat.R16G16Sfloat,
            UsageBits = RenderingDevice.TextureUsageBits.StorageBit | RenderingDevice.TextureUsageBits.SamplingBit | RenderingDevice.TextureUsageBits.CanCopyToBit
        };
        Rid made = card.TextureCreate(format, new RDTextureView());
        card.TextureClear(made, new Color(0f, 0f, 0f, 0f), 0, 1, 0, 1);
        return made;
    }

    public void Free()
    {
        picture.TextureRdRid = default;
        if (set.IsValid && card.UniformSetIsValid(set)) card.FreeRid(set);
        foreach (Rid one in new[] { pipeline, shader, tracks, spare, sampler, stampBuffer, tileBuffer, movedBuffer }) card.FreeRid(one);
    }

    /// Another land: nobody has walked there yet.
    public void Begin(Texture2D land)
    {
        if (set.IsValid && card.UniformSetIsValid(set)) card.FreeRid(set);
        static RDUniform Bind(int number, RenderingDevice.UniformType type, params Rid[] what)
        {
            var one = new RDUniform { Binding = number, UniformType = type };
            foreach (Rid rid in what) one.AddId(rid);
            return one;
        }
        set = card.UniformSetCreate(new Godot.Collections.Array<RDUniform>
        {
            Bind(0, RenderingDevice.UniformType.Image, tracks), Bind(1, RenderingDevice.UniformType.Image, spare),
            Bind(2, RenderingDevice.UniformType.SamplerWithTexture, sampler, RenderingServer.TextureGetRdTexture(land.GetRid())),
            Bind(3, RenderingDevice.UniformType.StorageBuffer, stampBuffer), Bind(4, RenderingDevice.UniformType.StorageBuffer, tileBuffer),
            Bind(5, RenderingDevice.UniformType.StorageBuffer, movedBuffer)
        }, shader, 0);
        notes.Clear();
        oldest = 0;
        fresh.Clear();
        again.Clear();
        awake.Clear();
        Array.Clear(sliding);
        Array.Clear(touched);
        corner = new Vector2I(Nowhere, 0); // so everything comes in anew
    }

    public void Add(in Stamp stamp) => fresh.Add(stamp);

    static int Index(int x, int z) => (z & (Across - 1)) * Across + (x & (Across - 1));
    Vector2I Place(int index) => new(corner.X + ((index % Across - corner.X) & (Across - 1)), corner.Y + ((index / Across - corner.Y) & (Across - 1)));

    /// Once a picture. middle: what the window lies around. active: there is snow near enough to be seen.
    public void Step(float dt, Vector2 middle, bool active)
    {
        if (!set.IsValid) return;
        stamps.Clear();
        tiles.Clear();
        orders.Clear();
        if (active) Follow(middle);
        foreach (Stamp stamp in fresh) Write(stamp);
        if (active)
        {
            Press();
            Slide(dt);
            Snow(dt);
        }
        fresh.Clear();
        if (orders.Count > 0) Send();
    }

    void Write(in Stamp stamp)
    {
        var note = new Note { Stamp = stamp, When = Clock.Now };
        if (notes.Count < Written) { notes.Add(note); return; }
        notes[oldest] = note;
        oldest = (oldest + 1) % Written;
    }

    // ---------- the window ----------

    void Follow(Vector2 middle)
    {
        Vector2I to = new Vector2I(Mathf.FloorToInt(middle.X / Shift), Mathf.FloorToInt(middle.Y / Shift)) * Shift - Vector2I.One * (Across / 2);
        if (to == corner) return;
        bool begins = corner.X == Nowhere;
        var before = new Rect2I(corner, Vector2I.One * Across);
        corner = to;
        shifts++;
        for (int z = 0; z < Across; z++)
            for (int x = 0; x < Across; x++)
            {
                Vector2I at = to + new Vector2I(x, z);
                if (!begins && before.HasPoint(at)) continue;
                int i = Index(at.X, at.Y);
                cameIn[i] = shifts;
                if (!touched[i] && !begins) continue; // what lay there before was untouched as well
                touched[i] = false;
                tiles.Add(new Tile { At = at });
            }
        if (tiles.Count > 0) orders.Add((Job.Clear, 0, tiles.Count, 0));
        // What was pressed in there while nobody was near, in the same order.
        var window = new Rect2(to, Vector2.One * Across);
        var known = new Rect2(before.Position, before.Size);
        for (int n = 0; n < notes.Count; n++)
        {
            Note note = notes[(oldest + n) % notes.Count];
            float left = Mathf.Exp((note.When - Clock.Now) / Fills);
            if (left < 0.12f) continue;
            Rect2 box = Box(note.Stamp);
            if (!window.Intersects(box) || !begins && known.Encloses(box)) continue;
            note.Stamp.Strength *= left;
            again.Enqueue((note.Stamp, shifts, note.When));
        }
    }

    static Rect2 Box(in Stamp s) => new Rect2(s.From.X, s.From.Z, 0f, 0f).Expand(new Vector2(s.To.X, s.To.Z)).Grow(s.Reach);

    // ---------- the snow ----------

    void Press()
    {
        int next = 0;
        bool More() => (next < fresh.Count || again.Count > 0) && tiles.Count < MostTiles / 2;
        while (stamps.Count <= Batch * (Batches - 1) && More())
        {
            int firstStamp = stamps.Count, firstTile = tiles.Count, count = 0;
            float last = 0f;
            bool wide = false;
            batchNumber++;
            while (count < Batch && More())
            {
                bool now = next < fresh.Count;
                (Stamp stamp, int shift, float when) = now ? (fresh[next], 0, 0f) : again.Peek();
                // All of a batch dig before any of them heaps up. So what moved a lot at another moment has to wait for the next one, as it did then.
                bool much = stamp.Of != (float)Kind.Body;
                if (count > 0 && when != last && (much || wide)) break;
                if (now) next++; else again.Dequeue();
                if (!Lay(stamp, shift, count)) continue;
                stamps.Add(stamp);
                count++;
                last = when;
                wide = much;
            }
            if (count == 0) break;
            orders.Add((Job.Carve, firstTile, tiles.Count - firstTile, firstStamp));
            orders.Add((Job.Heap, firstTile, tiles.Count - firstTile, firstStamp));
        }
    }

    /// Tells the tiles it touches. shift: only those that came in with it; 0: all.
    bool Lay(in Stamp s, int shift, int bit)
    {
        Rect2 box = Box(s);
        int x0 = Mathf.Max(Mathf.FloorToInt(box.Position.X), corner.X), x1 = Mathf.Min(Mathf.FloorToInt(box.End.X), corner.X + Across - 1);
        int z0 = Mathf.Max(Mathf.FloorToInt(box.Position.Y), corner.Y), z1 = Mathf.Min(Mathf.FloorToInt(box.End.Y), corner.Y + Across - 1);
        Vector2 from = new(s.From.X, s.From.Z), way = new Vector2(s.To.X, s.To.Z) - from;
        bool any = false;
        for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                int i = Index(x, z);
                if (shift != 0 && cameIn[i] != shift) continue;
                Vector2 to = new Vector2(x + 0.5f, z + 0.5f) - from;
                float away = (to - way * Mathx.Clamp01(to.Dot(way) / Mathf.Max(way.LengthSquared(), 1e-6f))).Length();
                if (away > s.Reach + 0.71f || away < s.Inner - 0.71f) continue;
                if (slotOf[i] != batchNumber)
                {
                    slotOf[i] = batchNumber;
                    slot[i] = tiles.Count;
                    tiles.Add(new Tile { At = new Vector2I(x, z) });
                }
                Tile tile = tiles[slot[i]];
                if (bit < 32) tile.Low |= 1u << bit; else tile.High |= 1u << (bit - 32);
                tiles[slot[i]] = tile;
                if (sliding[i] <= 0f) awake.Add(i);
                sliding[i] = Slides;
                touched[i] = true;
                any = true;
            }
        return any;
    }

    void Slide(float dt)
    {
        int first = tiles.Count;
        for (int k = awake.Count - 1; k >= 0; k--)
        {
            int i = awake[k];
            if ((sliding[i] -= dt) <= 0f) { awake[k] = awake[^1]; awake.RemoveAt(awake.Count - 1); continue; }
            if (tiles.Count < MostTiles - Across * 4) tiles.Add(new Tile { At = Place(i) });
        }
        // As fast on every machine, however many pictures it draws.
        for (owed = Mathf.Min(owed + dt, 2.5f * Beat); owed >= Beat; owed -= Beat)
        {
            orders.Add((Job.Slide, first, tiles.Count - first, 0));
            orders.Add((Job.Keep, first, tiles.Count - first, 0));
        }
    }

    void Snow(float dt)
    {
        int first = tiles.Count;
        for (rows = Mathf.Min(rows + dt * Across / Round, 4f); rows >= 1f; rows--)
        {
            row = (row + 1) % Across;
            for (int x = 0; x < Across; x++) if (touched[row * Across + x]) tiles.Add(new Tile { At = Place(row * Across + x) });
        }
        orders.Add((Job.Snow, first, tiles.Count - first, 0));
    }

    // ---------- the graphics card ----------

    void Send()
    {
        Fill(stampBuffer, MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(stamps)));
        Fill(tileBuffer, MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(tiles)));
        if (tiles.Count == 0) return;
        if (stamps.Count > 0) card.BufferClear(movedBuffer, 0, (uint)(stamps.Count * 8));

        long list = card.ComputeListBegin();
        card.ComputeListBindComputePipeline(list, pipeline);
        card.ComputeListBindUniformSet(list, set, 0);
        Span<byte> said = stackalloc byte[32];
        Span<int> numbers = MemoryMarshal.Cast<byte, int>(said);
        Span<float> metres = MemoryMarshal.Cast<byte, float>(said);
        foreach ((Job job, int tile, int count, int stamp) in orders)
        {
            if (count == 0) continue;
            (numbers[0], numbers[1], numbers[2], numbers[3]) = ((int)job, tile, stamp, Ground.Cells);
            (metres[4], metres[5], metres[6], metres[7]) = (Ground.Cell, -Ground.Half, Mathf.Exp(-Round / Fills), 0.0004f);
            card.ComputeListSetPushConstant(list, said, 32);
            card.ComputeListDispatch(list, (uint)count, 1, 1);
            card.ComputeListAddBarrier(list);
        }
        card.ComputeListEnd();
    }

    void Fill(Rid buffer, ReadOnlySpan<byte> data)
    {
        if (data.Length > 0) card.BufferUpdate(buffer, 0, (uint)data.Length, data);
    }
}
