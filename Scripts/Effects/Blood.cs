using Godot;

namespace Unblessed;

/// All the blood in the arena: drops that fly and leave a stain where they land.
public sealed partial class Blood : Node3D
{
    const int MostStains = 90;
    struct Stain { public Decal Decal; public float Full, Age, Grow; }

    static Blood shared;
    readonly Stain[] all = new Stain[MostStains];
    Motes drops, mist;
    int next, today; // stains left by drops in this picture

    static Blood Here => IsInstanceValid(shared) ? shared : shared = Stage.Add(new Blood());

    /// Before the first drop flows. All stains exist from the start, unseen: making one costs far more than moving it.
    public static void Prepare() => _ = Here;

    public override void _Ready()
    {
        AddChild(drops = new Motes(420, false, Stage.Texture<Texture2D>("BloodDrop")) { Gravity = 9.8f, Streak = 0.022f, Lands = Land });
        AddChild(mist = new Motes(80, false, Stage.Texture<Texture2D>("Mist")) { Drag = 2.5f, Gravity = 1.2f, Grows = 1.8f, Tint = new Color(1f, 1f, 1f, 0.4f) });
        foreach (Motes m in new[] { drops, mist })
        {
            var look = (ShaderMaterial)((QuadMesh)m.Multimesh.Mesh).Material;
            look.SetShaderParameter("tint", new Color(0.3f, 0.016f, 0.012f));
            if (m == drops) look.SetShaderParameter("soft", 0.01f);
        }
        string[] kinds = { "Blood_A", "Blood_B", "Blood_C", "Blood_D" };
        for (int i = 0; i < all.Length; i++)
        {
            string kind = kinds[i % kinds.Length];
            var decal = new Decal
            {
                TextureAlbedo = Stage.Texture<Texture2D>(kind), TextureNormal = Stage.Texture<Texture2D>(kind + "_Normal"), Visible = false,
                DistanceFadeEnabled = true, DistanceFadeBegin = 36f, DistanceFadeLength = 9f, UpperFade = 0.2f, LowerFade = 0.2f, CullMask = 1
            };
            AddChild(decal);
            all[i] = new Stain { Decal = decal, Age = 1f };
        }
    }

    /// push: where it is thrown. force: 0.3 for a scratch, 1 for a man's death, more for a giant's.
    public static void Burst(Vector3 at, Vector3 push, float force)
    {
        Blood b = Here;
        for (int i = Mathf.RoundToInt(55f * force); i > 0; i--)
        {
            Vector3 speed = push * Chance.Range(0.3f, 1.5f) + Chance.OnSphere() * (Chance.Range(0.6f, 3.4f) * Mathf.Sqrt(force)) + Vector3.Up * Chance.Range(0.3f, 2.2f);
            b.drops.Throw(at + speed * Chance.Range(0f, 0.02f), speed, Chance.Range(0.014f, 0.05f) * Mathx.Lerp(0.8f, 1.5f, force * 0.6f), 3f);
        }
        for (int i = Mathf.RoundToInt(7f * force); i > 0; i--)
            b.mist.Throw(at + Chance.InSphere() * 0.12f, push * Chance.Range(0.1f, 0.5f) + Chance.InSphere() * 0.9f, Chance.Range(0.25f, 0.6f) * Mathx.Lerp(0.7f, 1.5f, force * 0.6f), Chance.Range(0.25f, 0.6f));
    }

    /// Spreads on the ground, slowly.
    public static void Pool(Vector3 at, float size) => Here.Leave(at, size, 7f);

    /// A small stain on the floor, as from something crushed.
    public static void Smear(Vector3 at, float size) => Here.Leave(at, size, 0.12f);

    void Land(Vector3 at)
    {
        if (today >= 3 || Chance.Value > 0.3f) return;
        today++;
        Leave(at, Mathx.Lerp(0.14f, 0.62f, Mathf.Pow(Chance.Value, 2.2f)), 0.08f);
    }

    /// The oldest one makes room.
    void Leave(Vector3 at, float size, float grow)
    {
        ref Stain stain = ref all[next];
        next = (next + 1) % MostStains;
        stain.Decal.GlobalTransform = new Transform3D(new Basis(Vector3.Up, Chance.Range(0f, Mathf.Tau)), at);
        stain.Decal.Visible = true;
        stain.Full = size;
        stain.Age = 0f;
        stain.Grow = grow;
        Spread(ref stain);
    }

    static void Spread(ref Stain stain)
    {
        float part = 1f - Mathf.Pow(1f - Mathx.Clamp01(stain.Age / stain.Grow), 3f), size = stain.Full * Mathx.Lerp(0.25f, 1f, part);
        stain.Decal.Size = new Vector3(size, 0.5f, size);
        stain.Decal.AlbedoMix = Mathx.Clamp01(0.3f + part * 2f);
    }

    public override void _Process(double delta)
    {
        today = 0;
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i].Age > all[i].Grow) continue;
            all[i].Age += Clock.Delta;
            Spread(ref all[i]);
        }
    }
}
