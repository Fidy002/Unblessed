using Godot;

namespace Unblessed;

/// Shows in the editor where the land around the fort will be level and where its cliff stands, so that pieces can be set against it.
/// In the game the land itself is there, and this is empty.
[Tool]
public sealed partial class FortGround : MeshInstance3D
{
    public override void _Ready()
    {
        if (!Engine.IsEditorHint()) return;
        var points = new System.Collections.Generic.List<Vector3>();
        void Face(Vector2 a, Vector2 b, Vector2 c, float high) { foreach (Vector2 p in new[] { a, b, c }) points.Add(new Vector3(p.X, high, p.Y)); }
        Vector2[] rim = Fort.Rim;
        int[] top = Geometry2D.TriangulatePolygon(rim);
        for (int i = 0; i < top.Length; i += 3) Face(rim[top[i]], rim[top[i + 1]], rim[top[i + 2]], Fort.Rise);
        for (int i = 0; i < rim.Length; i++)
        {
            Vector3 a = new(rim[i].X, 0f, rim[i].Y), b = new(rim[(i + 1) % rim.Length].X, 0f, rim[(i + 1) % rim.Length].Y), up = Vector3.Up * Fort.Rise;
            points.AddRange(new[] { a, b, a + up, b, b + up, a + up });
        }
        const int around = 48;
        for (int i = 0; i < around; i++) Face(Vector2.Zero, Vector2.FromAngle(i * Mathf.Tau / around) * Fort.Level, Vector2.FromAngle((i + 1) * Mathf.Tau / around) * Fort.Level, 0f);
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = points.ToArray();
        var mesh = new ArrayMesh();
        mesh.Fill(arrays);
        Mesh = mesh;
        MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.62f, 0.68f, 0.76f), CullMode = BaseMaterial3D.CullModeEnum.Disabled };
    }

    /// It is made anew every time, so it is not written into the scene.
    public override void _ValidateProperty(Godot.Collections.Dictionary property)
    {
        if (property["name"].AsStringName() == MeshInstance3D.PropertyName.Mesh || property["name"].AsStringName() == GeometryInstance3D.PropertyName.MaterialOverride)
            property["usage"] = (int)PropertyUsageFlags.None;
    }
}
