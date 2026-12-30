using System;
using System.Threading.Tasks;
using Godot;

namespace Unblessed;

/// Mist that lies where the ground is lower than all around. Only near the camera, and never on the floor of an arena or a camp.
/// One volume goes along with the eye; its shader reads from a map how much mist lies where, and on what height.
public sealed partial class Hollows : FogVolume
{
    const float Cell = 6f, Around = 22f;   // metres
    const int Cells = (int)(WorldPlan.Size / Cell) / 2 * 2 + 1;
    const float Shallow = 2.5f, Deep = 8f; // metres lower than the land around it

    WorldPlan mapped;
    Task<byte[]> looking;

    public override void _Ready() => Visible = false;

    /// For every cell how much mist gathers there, 0 to 1, and how high the ground is.
    static byte[] Find(WorldPlan plan)
    {
        var map = new float[Cells * Cells * 2];
        Parallel.For(0, Cells, row =>
        {
            for (int column = 0; column < Cells; column++)
            {
                float x = (column - Cells / 2) * Cell, z = (row - Cells / 2) * Cell, here = plan.Height(x, z), much = 0f;
                var at = new Vector2(x, z);
                if (at.Length() <= WorldPlan.Edge && plan.ToArena(at) >= Arena.Radius + 8f && plan.ToCamp(at) >= 14f)
                {
                    float land = 0f;
                    for (int i = 0; i < 8; i++)
                    {
                        float angle = i * Mathf.Pi / 4f;
                        land += plan.Height(x + Mathf.Cos(angle) * Around, z + Mathf.Sin(angle) * Around) / 8f;
                    }
                    much = Mathx.Inverse(Shallow, Deep, land - here);
                }
                int cell = (row * Cells + column) * 2;
                map[cell] = much > 0f ? Mathx.Lerp(0.35f, 1f, much) : 0f;
                map[cell + 1] = here;
            }
        });
        var bytes = new byte[map.Length * sizeof(float)];
        Buffer.BlockCopy(map, 0, bytes, 0, bytes.Length);
        return bytes;
    }

    public override void _Process(double delta)
    {
        WorldPlan plan = World.Instance?.Plan;
        if (plan != null && plan != mapped)
        {
            mapped = plan;
            Visible = false;
            looking = Task.Run(() => Find(plan));
        }
        if (looking != null && looking.IsCompleted)
        {
            if (looking.IsFaulted) GD.PushError(looking.Exception.ToString());
            else
            {
                var look = (ShaderMaterial)Material;
                look.SetShaderParameter("hollows", ImageTexture.CreateFromImage(Image.CreateFromData(Cells, Cells, false, Image.Format.Rgf, looking.Result)));
                look.SetShaderParameter("wide", Cells * Cell);
                Visible = true;
            }
            looking = null;
        }
        if (Visible && GetViewport().GetCamera3D() is Camera3D eye) GlobalPosition = eye.GlobalPosition;
    }
}
