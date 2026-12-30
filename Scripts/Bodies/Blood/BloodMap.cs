using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// A coarse net through the space a mesh fills at rest, and which of its cells have a piece of surface in them. Blood is reckoned
/// cell by cell. All pieces of a body share one net, so blood runs on from one to the next.
public sealed class BloodMap
{
    const int Most = 4; // bones that move a place

    /// What one surface of a mesh adds: its places at rest as a picture for the shader, and its cells.
    sealed class Patch
    {
        public ImageTexture Rest;
        public readonly Dictionary<int, Spot> Spots = new();
    }

    struct Spot
    {
        public Vector3 At, Way;
        public int Count;
        public (int bone, float share)[] Moved;
    }

    // Everything he can wear fits in there, as he was made: arms out, feet on the ground.
    static readonly Aabb man = new(new Vector3(-1f, -0.04f, -0.38f), new Vector3(2f, 2.08f, 0.72f));
    const float ManCell = 0.04f;

    static readonly Dictionary<(Mesh, int), Patch> patches = new();
    static readonly Dictionary<Mesh, BloodMap> stiff = new();

    public readonly Vector3 From, Room;
    public readonly Vector3I Cells;
    /// Metres that one unit of the mesh is long.
    public float Metres { get; private init; } = 1f;
    public Vector3[] At { get; private set; }
    public Vector3[] Way { get; private set; }
    public int Count => At.Length;
    /// Which cell of the net each place is.
    public int[] Own { get; private set; }
    /// Empty cells next to them take over what is there, or it would fade out towards the surface.
    public (int cell, int of)[] Beside { get; private set; }
    /// Four for every place. No bones: it is stiff.
    public int[] Bones { get; private set; }
    public float[] Shares { get; private set; }

    readonly float cell;

    BloodMap(Aabb box, float cell)
    {
        this.cell = cell;
        From = box.Position;
        Cells = new Vector3I(Mathf.CeilToInt(box.Size.X / cell), Mathf.CeilToInt(box.Size.Y / cell), Mathf.CeilToInt(box.Size.Z / cell));
        Room = (Vector3)Cells * cell;
    }

    /// Something that does not bend: a blade, a shield.
    public static BloodMap Of(MeshInstance3D part)
    {
        if (stiff.TryGetValue(part.Mesh, out BloodMap known)) return known;
        Aabb box = part.Mesh.GetAabb();
        float cell = Mathf.Max(box.GetLongestAxisSize() / 32f, 1e-4f);
        var map = new BloodMap(box.Grow(cell), cell) { Metres = part.GlobalTransform.Basis.Scale.X };
        map.Fill(Enumerable.Range(0, part.Mesh.GetSurfaceCount()).Select(s => map.Measure(part.Mesh, s, null)));
        return stiff[part.Mesh] = map;
    }

    /// All that he wears.
    public static BloodMap Of(Figure body, IEnumerable<MeshInstance3D> parts)
    {
        var map = new BloodMap(man, ManCell);
        var all = new List<Patch>();
        foreach (MeshInstance3D part in parts)
            for (int s = 0; s < part.Mesh.GetSurfaceCount(); s++) all.Add(map.Worn(body, part, s));
        map.Fill(all);
        return map;
    }

    /// Where the points of that surface are at rest: see drenched.gdshader.
    public static ImageTexture Rest(Mesh mesh, int surface) => patches[(mesh, surface)].Rest;

    Patch Worn(Figure body, MeshInstance3D part, int surface)
    {
        if (patches.TryGetValue((part.Mesh, surface), out Patch known)) return known;
        Skin skin = part.Skin;
        var bones = new int[skin.GetBindCount()];
        for (int i = 0; i < bones.Length; i++)
        {
            string name = skin.GetBindName(i);
            bones[i] = string.IsNullOrEmpty(name) ? skin.GetBindBone(i) : body.Skeleton.FindBone(name);
        }
        return patches[(part.Mesh, surface)] = Measure(part.Mesh, surface, bones);
    }

    Patch Measure(Mesh mesh, int surface, int[] bones)
    {
        var patch = new Patch();
        Godot.Collections.Array arrays = mesh.SurfaceGetArrays(surface);
        Vector3[] places = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array(), ways = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
        int[] whose = null;
        float[] weights = null;
        int each = 0;
        if (bones != null)
        {
            whose = arrays[(int)Mesh.ArrayType.Bones].AsInt32Array();
            weights = arrays[(int)Mesh.ArrayType.Weights].AsFloat32Array();
            each = weights.Length / places.Length;
            const int wide = 256; // as in the shader
            int high = (places.Length + wide - 1) / wide;
            var told = new float[wide * high * 4];
            for (int v = 0; v < places.Length; v++) (told[v * 4], told[v * 4 + 1], told[v * 4 + 2]) = (places[v].X, places[v].Y, places[v].Z);
            var bytes = new byte[told.Length * 4];
            Buffer.BlockCopy(told, 0, bytes, 0, bytes.Length);
            patch.Rest = ImageTexture.CreateFromImage(Image.CreateFromData(wide, high, false, Image.Format.Rgbaf, bytes));
        }
        for (int v = 0; v < places.Length; v++)
        {
            var c = (Vector3I)((places[v] - From) / cell).Floor();
            if (c.X < 0 || c.Y < 0 || c.Z < 0 || c.X >= Cells.X || c.Y >= Cells.Y || c.Z >= Cells.Z) continue;
            int i = Index(c);
            if (!patch.Spots.TryGetValue(i, out Spot spot) && bones != null)
            {
                spot.Moved = new (int, float)[Most];
                for (int k = 0; k < Most; k++) spot.Moved[k] = (bones[whose[v * each + k]], weights[v * each + k]);
            }
            spot.At += places[v];
            spot.Way += ways[v];
            spot.Count++;
            patch.Spots[i] = spot;
        }
        return patch;
    }

    int Index(Vector3I c) => (c.Z * Cells.Y + c.Y) * Cells.X + c.X;

    void Fill(IEnumerable<Patch> from)
    {
        var all = new Dictionary<int, Spot>();
        foreach (Patch patch in from)
            foreach ((int i, Spot spot) in patch.Spots)
            {
                if (!all.TryGetValue(i, out Spot both)) { all[i] = spot; continue; }
                both.At += spot.At;
                both.Way += spot.Way;
                both.Count += spot.Count;
                all[i] = both;
            }
        Own = all.Keys.ToArray();
        At = Array.ConvertAll(Own, i => all[i].At / all[i].Count);
        Way = Array.ConvertAll(Own, i => all[i].Way.Normalized());
        if (Own.Length > 0 && all[Own[0]].Moved != null)
        {
            Bones = new int[Own.Length * Most];
            Shares = new float[Own.Length * Most];
            for (int i = 0; i < Own.Length; i++)
                for (int k = 0; k < Most; k++) (Bones[i * Most + k], Shares[i * Most + k]) = all[Own[i]].Moved[k];
        }

        var beside = new Dictionary<int, (int of, int far)>();
        for (int n = 0; n < Own.Length; n++)
        {
            int i = Own[n];
            var c = new Vector3I(i % Cells.X, i / Cells.X % Cells.Y, i / Cells.X / Cells.Y);
            for (int z = -1; z <= 1; z++)
                for (int y = -1; y <= 1; y++)
                    for (int x = -1; x <= 1; x++)
                    {
                        Vector3I d = c + new Vector3I(x, y, z);
                        if (d.X < 0 || d.Y < 0 || d.Z < 0 || d.X >= Cells.X || d.Y >= Cells.Y || d.Z >= Cells.Z) continue;
                        int k = Index(d), far = x * x + y * y + z * z;
                        if (far == 0 || all.ContainsKey(k) || beside.TryGetValue(k, out var known) && known.far <= far) continue;
                        beside[k] = (n, far);
                    }
        }
        Beside = beside.Select(b => (b.Key, b.Value.of)).ToArray();
    }

    /// Where this place is now, if every bone moves it from rest as said.
    public Vector3 Place(int i, Transform3D[] moved) => Place(At[i], i, moved);

    /// The same for something that goes along with place i.
    public Vector3 Place(Vector3 rest, int i, Transform3D[] moved)
    {
        Vector3 sum = Vector3.Zero;
        for (int k = i * Most; k < i * Most + Most; k++) if (Shares[k] > 0f) sum += moved[Bones[k]] * rest * Shares[k];
        return sum;
    }

    public Vector3 Turned(int i, Transform3D[] moved) => Turned(Way[i], i, moved).Normalized();

    public Vector3 Turned(Vector3 way, int i, Transform3D[] moved)
    {
        Vector3 sum = Vector3.Zero;
        for (int k = i * Most; k < i * Most + Most; k++) if (Shares[k] > 0f) sum += moved[Bones[k]].Basis * way * Shares[k];
        return sum;
    }

    /// What he wears over place i there, or i itself. Whatever sticks to him must not be hidden below his clothes.
    public int Outer(int i)
    {
        Vector3 from = At[i], way = Way[i];
        int best = i;
        float most = 0.015f;
        for (int k = 0; k < At.Length; k++)
        {
            Vector3 off = At[k] - from;
            float up = off.Dot(way);
            if (up > most && up < 0.12f && (off - way * up).LengthSquared() < 0.035f * 0.035f && Way[k].Dot(way) > 0.3f) (most, best) = (up, k);
        }
        return best;
    }

    /// How much of its way place i goes along with these bones.
    public float With(int i, int[] bones)
    {
        float sum = 0f;
        for (int k = i * Most; k < i * Most + Most; k++) if (Array.IndexOf(bones, Bones[k]) >= 0) sum += Shares[k];
        return sum;
    }
}
