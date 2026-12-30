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

    static Sea here;

    /// Where somebody has stirred it: x, z, seconds ago, strength. As many as the shader knows.
    readonly Vector4[] rings = new Vector4[24];
    int ring;
    bool stirred;
    /// Whoever is near it: where he was, how far he has waded since the last splash, and whether his feet were wet.
    readonly Dictionary<ulong, (Vector3 at, float walked, bool wet)> waders = new();

    readonly GpuParticles3D[] sprays = new GpuParticles3D[7];
    AudioStreamPlayer3D surf;
    int next;
    float wait;

    // ---------- questions ----------

    /// Metres of water above somebody's feet. 0 on land, in the air and in a pit, however deep that is.
    public static float Depth(Vector3 at) =>
        at.Y >= Coast.Sea || World.Instance?.Plan is not WorldPlan plan || plan.Coast.Out(new Vector2(at.X, at.Z)) < -45f ? 0f : Coast.Sea - at.Y;

    /// How fast somebody gets on in it who would go like this on land. The deeper, the slower; and where it reaches to his hips
    /// the sea pushes him back, so that nobody ever has to swim. size: how much larger than a man he is.
    public static Vector3 Wade(Vector3 speed, Vector3 at, float size = 1f)
    {
        float deep = Depth(at);
        if (deep <= 0f) return speed;
        Vector3 flat = speed.Flat() * Mathf.Lerp(1f, 0.5f, Mathx.Inverse(0.15f, 1f, deep / size)), out_ = at.Flat().Normalized();
        float leaves = Mathx.Dot(flat, out_);
        if (leaves > 0f) flat -= out_ * (leaves * Mathx.Inverse(Coast.Wading - 0.25f, Coast.Wading, deep));
        return flat + Vector3.Up * speed.Y;
    }

    /// Rings run over the water from here.
    public static void Stir(Vector3 at, float strength)
    {
        if (!IsInstanceValid(here)) return;
        here.rings[here.ring = (here.ring + 1) % here.rings.Length] = new Vector4(at.X, at.Z, 0f, strength);
        here.stirred = true;
    }

    // ---------- the water ----------

    public override void _EnterTree() => here = this;
    public override void _ExitTree() { if (here == this) here = null; }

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

        Rings((float)delta);
        foreach (Player player in Player.All) Follow(player, from, 1f, (float)delta);
        foreach (Foe foe in Foe.All) Follow(foe, from, Mathf.Clamp(foe.Radius / 0.4f, 1f, 5f), (float)delta);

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

    void Rings(float dt)
    {
        if (!stirred) return;
        stirred = false;
        for (int i = 0; i < rings.Length; i++)
        {
            if (rings[i].W <= 0f) continue;
            rings[i].Z += dt;
            if (rings[i].Z > 2.2f) rings[i].W = 0f;
            stirred = true;
        }
        Look.SetShaderParameter("rings", rings);
    }

    /// Whoever wades splashes with every step, and more if he jumps in.
    void Follow(Node3D who, Vector3 eye, float size, float dt)
    {
        ulong id = who.GetInstanceId();
        Vector3 at = who.GlobalPosition;
        float deep = at.DistanceSquaredTo(eye) < 60f * 60f ? Depth(at) : 0f;
        waders.TryGetValue(id, out var last);
        if (deep < 0.05f)
        {
            // Nothing is kept of those who are far away or have died, only of who may jump in next.
            if (at.Y < Coast.Sea + 4f && last.at != Vector3.Zero) waders[id] = (at, 0f, false);
            else if (at.Y < Coast.Sea + 4f) waders[id] = (at, 0f, true);
            else waders.Remove(id);
            return;
        }
        Vector3 moved = at - last.at;
        if (last.at == Vector3.Zero || moved.LengthSquared() > 25f) { waders[id] = (at, 0f, true); return; }
        float falls = -moved.Y / Mathf.Max(dt, 0.001f), walked = last.walked + moved.Flat().Length();
        if (!last.wet && falls > 3f) { Splash.Burst(at, moved.Flat() / Mathf.Max(dt, 0.001f), Mathf.Min(0.5f + falls * 0.05f * size, 2.5f)); walked = 0f; }
        else if (walked > 0.8f * size)
        {
            Splash.Burst(at, moved.Flat() / Mathf.Max(dt, 0.001f), Mathf.Min((0.16f + 0.3f * Mathf.Min(deep, 1f)) * size, 2f));
            walked = 0f;
        }
        waders[id] = (at, walked, true);
    }

    /// The foot of the cliffs that way.
    static Vector2 Edge(WorldPlan plan, Vector2 way) => way * (plan.Coast.Radius(way) + 2.2f);
}
