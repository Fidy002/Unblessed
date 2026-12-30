using Godot;

namespace Unblessed;

/// The land outside the walls, as far as one can see.
public sealed partial class Land : MeshInstance3D
{
    public override void _Ready()
    {
        const int around = 144, out_ = 40;
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        for (int r = 0; r <= out_; r++)
            for (int a = 0; a <= around; a++)
            {
                float away = 60f + 260f * Mathf.Pow(r / (float)out_, 1.7f);
                Vector3 at = Mathx.Way(a * 360f / around) * away;
                tool.SetUV(new Vector2(at.X, at.Z) / 4.3f);
                tool.AddVertex(at with { Y = Meadow.Height(at.X, at.Z) });
            }
        for (int r = 0; r < out_; r++)
            for (int a = 0; a < around; a++)
            {
                int i = r * (around + 1) + a, k = i + around + 1;
                foreach (int corner in new[] { i, k, i + 1, i + 1, k, k + 1 }) tool.AddIndex(corner);
            }
        tool.GenerateNormals();
        tool.GenerateTangents();
        Mesh = tool.Commit();
    }
}
