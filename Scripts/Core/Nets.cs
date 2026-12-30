using System;
using Godot;

namespace Unblessed;

/// The one way to hand a net made here to the engine.
public static class Nets
{
    /// Whoever made these lists mostly needs them no more once they are handed over. Then they may be thrown away while the engine
    /// still reads them, and the game is gone without a word. So they are held here until it is done.
    public static void Fill(this ArrayMesh mesh, Godot.Collections.Array arrays, Godot.Collections.Dictionary levels = null, Mesh.ArrayFormat flags = 0)
    {
        var shapes = new Godot.Collections.Array<Godot.Collections.Array>();
        levels ??= new Godot.Collections.Dictionary();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, shapes, levels, flags);
        GC.KeepAlive(arrays);
        GC.KeepAlive(shapes);
        GC.KeepAlive(levels);
        GC.KeepAlive(mesh);
    }
}
