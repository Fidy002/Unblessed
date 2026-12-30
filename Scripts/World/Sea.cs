using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// The water around the island: its waves, the spray where they hit the cliffs, and the sound of it.
public sealed partial class Sea : MeshInstance3D
{
    const int Around = 128;         // corners of each ring of the mesh
    const float Reach = 980f, Step = 2f; // metres: how far it goes, and how far it jumps when the eye moves
    const float Seen = 150f, Every = 0.35f; // metres from the eye spray is worth it, seconds between two

    [Export] public ShaderMaterial Look;
    [Export] public PackedScene Spray;
    [Export] public AudioStream Surf;

    readonly GpuParticles3D[] sprays = new GpuParticles3D[7];
    AudioStreamPlayer3D surf;
    int next;
    float wait;

    public override void _Ready()
    {
        Mesh = Rings();
        MaterialOverride = Look;
        CastShadow = ShadowCastingSetting.Off;
        CustomAabb = new Aabb(new Vector3(-Reach, -8f, -Reach), new Vector3(2f * Reach, 16f, 2f * Reach));
        TopLevel = true;
        for (int i = 0; i < sprays.Length; i++) AddChild(sprays[i] = Spray.Instantiate<GpuParticles3D>());
        foreach (GpuParticles3D spray in sprays) spray.TopLevel = true;
        if (Surf is AudioStreamWav wave)
        {
            wave.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
            wave.LoopEnd = Mathf.RoundToInt((float)wave.GetLength() * wave.MixRate);
        }
        AddChild(surf = new AudioStreamPlayer3D { Stream = Surf, Bus = "Sounds", UnitSize = 16f, MaxDistance = 170f, MaxDb = 0f, VolumeLinear = 0.8f, PanningStrength = 0.6f, TopLevel = true });
        surf.Play();
    }

    /// Finer near the middle, where the eye is: every cell about as long as it is wide.
    static ArrayMesh Rings()
    {
        var points = new List<Vector3> { Vector3.Zero };
        var faces = new List<int>();
        const float grows = 1f + Mathf.Tau / Around;
        for (float r = 0.6f; ; r *= grows)
        {
            r = Mathf.Min(r, Reach);
            for (int i = 0; i < Around; i++) points.Add(new Vector3(Mathf.Cos(i * Mathf.Tau / Around) * r, 0f, Mathf.Sin(i * Mathf.Tau / Around) * r));
            int first = points.Count - Around, before = first - Around;
            for (int i = 0; i < Around; i++)
            {
                int k = (i + 1) % Around;
                if (before < 1) { faces.AddRange(new[] { 0, first + i, first + k }); continue; }
                faces.AddRange(new[] { before + i, first + i, before + k, before + k, first + i, first + k });
            }
            if (r >= Reach) break;
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = points.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = faces.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    public override void _Process(double delta)
    {
        if (GetViewport().GetCamera3D() is not Camera3D eye || World.Instance?.Plan is not WorldPlan plan) return;
        Vector3 from = eye.GlobalPosition;
        GlobalPosition = new Vector3(Mathf.Round(from.X / Step) * Step, Coast.Sea, Mathf.Round(from.Z / Step) * Step);
        if (Daylight.Instance != null) Look.SetShaderParameter("haze", Daylight.Instance.Now.Haze);

        // It is heard from where it is nearest.
        var at = new Vector2(from.X, from.Z);
        if (at.LengthSquared() < 1f) return;
        Vector2 edge = Edge(plan, at.Normalized());
        surf.GlobalPosition = new Vector3(edge.X, Coast.Sea + 1f, edge.Y);

        if ((wait -= (float)delta) > 0f) return;
        wait = Every * Chance.Range(0.6f, 1.5f);
        float turn = Mathf.Atan2(at.Y, at.X) + Chance.Range(-1f, 1f) * Mathf.Min(Seen / WorldPlan.Edge, 1f);
        edge = Edge(plan, new Vector2(Mathf.Cos(turn), Mathf.Sin(turn)));
        if ((edge - at).Length() > Seen || plan.Coast.Beach(edge) > 0.1f) return;
        GpuParticles3D spray = sprays[next = (next + 1) % sprays.Length];
        spray.GlobalPosition = new Vector3(edge.X, Coast.Sea + 0.3f, edge.Y);
        spray.Restart();
    }

    /// The foot of the cliffs that way.
    static Vector2 Edge(WorldPlan plan, Vector2 way) => way * (plan.Coast.Radius(way) + 2.2f);
}
