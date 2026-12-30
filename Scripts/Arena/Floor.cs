using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// Where the ground that is seen really lies. In an arena bodies are carried by a plain flat slab, so that nobody stumbles over a joint;
/// the stones drawn on it are up to a hand lower and the mud a little higher. Feet ask here.
/// Elsewhere the ground is what it looks like.
public static class Floor
{
    public const uint Layer = 1; // everything that stands around in an arena, and its ground
    public const uint Fence = 16; // around the island: only whoever walks bumps into it
    const int Cells = 1200;
    const float Half = Arena.Radius, Lowest = -0.15f, Range = 0.3f; // metres: half its width, and what a byte of 0 and of 255 mean
    const float Muddy = 0.012f; // metres above the slab: from here on it is mud that lies on the stones

    static readonly Dictionary<string, byte[]> maps = new();
    static readonly PhysicsRayQueryParameters3D query = new() { CollisionMask = Layer };

    /// Down, or anywhere else. False: nothing in the way.
    public static bool Ray(Vector3 from, Vector3 to, out Vector3 at, out Vector3 normal, out GodotObject what)
    {
        at = to; normal = Vector3.Up; what = null;
        Node3D world = (Node3D)World.Instance ?? TestArea.Instance;
        if (world == null) return false;
        query.From = from;
        query.To = to;
        Godot.Collections.Dictionary hit = world.GetWorld3D().DirectSpaceState.IntersectRay(query);
        if (hit.Count == 0) return false;
        at = hit["position"].AsVector3();
        normal = hit["normal"].AsVector3();
        what = hit["collider"].AsGodotObject();
        return true;
    }
    public static bool Ray(Vector3 from, Vector3 to, out Vector3 at) => Ray(from, to, out at, out _, out _);

    /// The ground that is seen under this point. False if there is none close by.
    public static bool Under(Vector3 at, float above, float below, out float height)
    {
        height = at.Y;
        if (!Ray(at + Vector3.Up * above, at + Vector3.Down * below, out Vector3 hit, out _, out GodotObject what)) return false;
        height = hit.Y;
        if (what is Node3D slab && slab.GetParent() is Arena arena && arena.Slab == slab)
        {
            Vector3 there = arena.ToLocal(hit);
            height += Relief(arena.GroundMap, there.X, there.Z);
        }
        return true;
    }

    /// Whether a foot sinks in a little there: grass, earth and mud. False: stone, or whatever else somebody stands on.
    public static bool Soft(Vector3 at)
    {
        if (!Ray(at + Vector3.Up * 0.5f, at + Vector3.Down * 0.5f, out Vector3 hit, out _, out GodotObject what) || what is not Node3D body) return false;
        if (body.GetParent() is Ground land) return !land.Rocky(hit.X, hit.Z);
        if (body.GetParent() is not Arena arena || arena.Slab != body) return false;
        Vector3 there = arena.ToLocal(hit);
        return Relief(arena.GroundMap, there.X, there.Z) > Muddy;
    }

    /// How much higher than the slab the visible ground is at this place, seen from the middle of the arena.
    static float Relief(string file, float x, float z)
    {
        if (Blocks.On || string.IsNullOrEmpty(file)) return 0f; // plates of a floor of blocks lie level with the slab
        if (!maps.TryGetValue(file, out byte[] map)) maps[file] = map = FileAccess.GetFileAsBytes(file);
        if (map.Length < Cells * Cells) return 0f;
        float u = (-x + Half) / (2f * Half) * (Cells - 1), v = (z + Half) / (2f * Half) * (Cells - 1); // it was baked seen in a mirror
        if (u < 0f || v < 0f || u >= Cells - 1 || v >= Cells - 1) return 0f;
        int i = (int)u, k = (int)v, at = k * Cells + i;
        u -= i; v -= k;
        float low = Mathf.Lerp(map[at], map[at + 1], u), high = Mathf.Lerp(map[at + Cells], map[at + Cells + 1], u);
        return Lowest + Mathf.Lerp(low, high, v) / 255f * Range;
    }
}
