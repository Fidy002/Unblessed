using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// The surface of the snow: nets around the camera that lie inside each other, every one twice as wide and half as fine as the one before.
/// They only hold places on a grid; the shader (Art/Shaders/snow.gdshader) lifts them to where the snow is.
public sealed partial class SnowSheet : Node3D
{
    const int Levels = 6, Half = 128; // squares from the middle of a net to its edge
    const float Finest = 0.0625f; // metres; the outermost net reaches 256 metres
    const float Step = Finest * (1 << (Levels - 1)); // it moves in steps of the coarsest square, so every point keeps its place in the world

    readonly ShaderMaterial look = GD.Load<ShaderMaterial>("res://Art/Land/Snow.tres");
    readonly List<(MeshInstance3D part, Aabb box)> parts = new();
    Vector2 middle = Vector2.Inf;

    public SnowSheet() : this(null) { }
    /// tracks: null, and it stays untouched.
    public SnowSheet(Texture2D tracks)
    {
        Name = "Sheet";
        look.SetShaderParameter("land", new Vector2(-Ground.Half, Ground.Cell));
        if (tracks != null) look.SetShaderParameter("tracks", tracks);
        for (int level = 0; level < Levels; level++)
            for (int quarter = 0; quarter < 4; quarter++)
            {
                float cell = Finest * (1 << level), wide = Half * cell;
                var part = new MeshInstance3D
                {
                    Mesh = Net(level, quarter % 2 - 1, quarter / 2 - 1, cell), MaterialOverride = look,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, GIMode = GeometryInstance3D.GIModeEnum.Disabled
                };
                AddChild(part);
                parts.Add((part, new Aabb(new Vector3((quarter % 2 - 1) * wide, -200f, (quarter / 2 - 1) * wide), new Vector3(wide, 400f, wide))));
            }
    }

    /// A quarter of a net, that begins so many halves from its middle. What the finer one covers is left out.
    static ArrayMesh Net(int level, int left, int low, float cell)
    {
        const int row = Half + 1;
        var points = new Vector3[row * row];
        var sizes = new Vector2[points.Length];
        for (int z = 0; z < row; z++)
            for (int x = 0; x < row; x++)
            {
                points[z * row + x] = new Vector3((x + left * Half) * cell, 0f, (z + low * Half) * cell);
                sizes[z * row + x] = new Vector2(cell, 0f);
            }
        var faces = new List<int>(Half * Half * 6);
        for (int z = 0; z < Half; z++)
            for (int x = 0; x < Half; x++)
            {
                bool inner = (left < 0 ? x >= Half / 2 : x < Half / 2) && (low < 0 ? z >= Half / 2 : z < Half / 2);
                if (inner && level > 0) continue;
                int a = z * row + x, b = a + 1, c = a + row, d = c + 1;
                faces.AddRange(new[] { a, b, c, b, d, c });
            }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = points;
        arrays[(int)Mesh.ArrayType.TexUV] = sizes;
        arrays[(int)Mesh.ArrayType.Index] = faces.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        System.GC.KeepAlive(arrays); // these are large: without it they may be thrown away while the engine still reads them
        return mesh;
    }

    /// eye: what it lies around. window: the middle of what is known about tracks.
    public void Follow(Vector2 eye, Vector2 window)
    {
        look.SetShaderParameter("focus", eye);
        look.SetShaderParameter("track_middle", window);
        Vector2 now = (eye / Step).Round() * Step;
        if (now == middle) return;
        middle = now;
        // The nets themselves stay where they are and only the shader moves them: so nothing seems to move that does not.
        look.SetShaderParameter("middle", middle);
        foreach ((MeshInstance3D part, Aabb box) in parts) part.CustomAabb = new Aabb(box.Position + new Vector3(middle.X, 0f, middle.Y), box.Size);
    }
}
