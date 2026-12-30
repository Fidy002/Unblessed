using System;
using Godot;

namespace Unblessed;

/// A cloud of small things that fly: dust, grit, sparks, drops. Each is thrown on its own, all of them are drawn at once.
public sealed partial class Motes : MultiMeshInstance3D
{
    struct Mote { public Vector3 At, Speed; public float Size, Life, Age, Turn, Ground; }

    const int Numbers = 20;

    readonly Mote[] motes;
    readonly float[] told;
    int count;
    Vector3 asked = Vector3.Inf; // where the ground was last looked for
    float ground, askedAt;

    /// Metres per second, per second; share of the speed lost per second; how much larger at the end; seconds of its way it is stretched along.
    public float Gravity, Drag, Grows = 1f, Streak;
    public Color Tint = Colors.White;
    /// Called when one of them reaches the ground. Without it they fall through.
    public Action<Vector3> Lands;

    /// How they are drawn: picture, tint, strength, and what the light cools to.
    public ShaderMaterial Look { get; private set; }

    public Motes(int most, bool glows, Texture2D picture)
    {
        motes = new Mote[most];
        told = new float[most * Numbers];
        var look = new ShaderMaterial { Shader = GD.Load<Shader>(glows ? "res://Art/Shaders/motes_glow.gdshader" : "res://Art/Shaders/motes.gdshader") };
        look.SetShaderParameter("picture", picture);
        Look = look;
        Multimesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = true,
            Mesh = new QuadMesh { Size = Vector2.One, Material = look }, InstanceCount = most, VisibleInstanceCount = 0
        };
        CustomAabb = new Aabb(Vector3.One * -500f, Vector3.One * 1000f);
        CastShadow = ShadowCastingSetting.Off;
    }
    public Motes() : this(1, false, null) { }

    public void Throw(Vector3 at, Vector3 speed, float size, float life)
    {
        // What is thrown together falls on the same ground.
        if (Lands != null && (askedAt != Clock.Now || asked.DistanceSquaredTo(at) > 1f))
        {
            asked = at;
            askedAt = Clock.Now;
            if (!Floor.Under(at, 0.3f, 40f, out ground)) ground = float.MinValue;
        }
        int i = count < motes.Length ? count++ : Chance.Range(0, motes.Length);
        motes[i] = new Mote { At = at, Speed = speed, Size = size, Life = life, Turn = Chance.Range(0f, Mathf.Tau), Ground = ground };
    }

    public override void _Process(double delta)
    {
        float dt = Clock.Delta, slow = Mathf.Exp(-Drag * dt);
        for (int i = count - 1; i >= 0; i--)
        {
            ref Mote m = ref motes[i];
            m.Age += dt;
            m.Speed = m.Speed * slow + Vector3.Down * (Gravity * dt);
            m.At += m.Speed * dt;
            bool down = Lands != null && m.Speed.Y < 0f && m.At.Y < m.Ground + 0.02f;
            if (down) Lands(m.At);
            if (down || m.Age >= m.Life) m = motes[--count];
        }
        for (int i = 0; i < count; i++)
        {
            ref readonly Mote m = ref motes[i];
            float gone = m.Age / m.Life;
            Span<float> t = told.AsSpan(i * Numbers, Numbers);
            t[0] = 1f; t[1] = 0f; t[2] = 0f; t[3] = m.At.X;
            t[4] = 0f; t[5] = 1f; t[6] = 0f; t[7] = m.At.Y;
            t[8] = 0f; t[9] = 0f; t[10] = 1f; t[11] = m.At.Z;
            t[12] = m.Speed.X * Streak; t[13] = m.Speed.Y * Streak; t[14] = m.Speed.Z * Streak; t[15] = Tint.A * (1f - gone) * Mathf.Min(1f, gone * 12f + 0.2f);
            t[16] = m.Size * Mathf.Lerp(1f, Grows, 1f - (1f - gone) * (1f - gone)); t[17] = m.Turn; t[18] = 0f; t[19] = gone;
        }
        Multimesh.VisibleInstanceCount = count;
        if (count > 0) RenderingServer.MultimeshSetBuffer(Multimesh.GetRid(), told);
    }
}
