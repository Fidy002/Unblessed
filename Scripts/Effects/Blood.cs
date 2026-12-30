using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// All the blood in the arena: drops that fly and leave a stain where they land, jets from open limbs, pools and scraps.
public sealed partial class Blood : Node3D
{
    const int MostStains = 90;
    const string Art = "res://Art/Gore/";
    static readonly Color Painted = new(0.31f, 0.081f, 0.079f); // the mean colour of the pictures of stains
    struct Stain { public Decal Decal; public float Full, Age, Grow, Snow; } // Snow: metres of it that lie on the ground there
    struct Spring { public Corpse Of; public Joint On; public Vector3 At, Way; public float Force, Left, Whole, Owed; }
    struct Puddle { public Corpse Of; public Joint Under; public float Size, Wait; }

    static Blood shared;
    readonly Stain[] all = new Stain[MostStains];
    readonly List<Spring> springs = new();
    readonly List<Puddle> puddles = new();
    Motes drops, mist;
    PackedScene stump;
    PackedScene[] scraps;
    int next, today; // stains left by drops in this picture

    static Blood Here => IsInstanceValid(shared) ? shared : shared = Stage.Add(new Blood());

    /// Before the first drop flows. All stains exist from the start, unseen: making one costs far more than moving it.
    public static void Prepare() => _ = Here;

    /// All of it is gone, but for what sticks to somebody.
    public static void Clear()
    {
        if (!IsInstanceValid(shared)) return;
        shared.springs.Clear();
        shared.puddles.Clear();
        shared.drops.Clear();
        shared.mist.Clear();
        foreach (ref Stain stain in shared.all.AsSpan()) { stain.Decal.Visible = false; stain.Age = stain.Grow + 1f; }
        foreach (Node scrap in shared.GetChildren()) if (scrap is Remnant) scrap.QueueFree();
    }

    public override void _Ready()
    {
        stump = GD.Load<PackedScene>(Art + "Stump.glb");
        scraps = new[] { GD.Load<PackedScene>(Art + "ScrapA.glb"), GD.Load<PackedScene>(Art + "ScrapB.glb") };
        AddChild(drops = new Motes(1500, false, Stage.Texture<Texture2D>("BloodDrop")) { Gravity = 9.81f, Streak = 0.022f, Lands = Land });
        AddChild(mist = new Motes(150, false, Stage.Texture<Texture2D>("Mist")) { Gravity = 2.45f, Grows = 4.7f, Tint = new Color(1f, 1f, 1f, 0.55f) });
        BloodLook look = BloodLook.Now;
        Paint(drops, (look.Thin.SrgbToLinear() * 2.3f).LinearToSrgb()).SetShaderParameter("soft", 0.01f);
        drops.Look.SetShaderParameter("clear", 1.5f);
        Paint(mist, (look.Thin.SrgbToLinear() * 2f).LinearToSrgb()); // light goes through what flies
        foreach (string flesh in new[] { "Gore", "Clot" }) look.On(GD.Load<ShaderMaterial>(Art + flesh + ".tres"));
        Color stain = look.Over(Painted, 0.1f);
        string[] kinds = { "Blood_A", "Blood_B", "Blood_C", "Blood_D" };
        for (int i = 0; i < all.Length; i++)
        {
            string kind = kinds[i % kinds.Length];
            var decal = new Decal
            {
                TextureAlbedo = Stage.Texture<Texture2D>(kind), TextureNormal = Stage.Texture<Texture2D>(kind + "_Normal"), Visible = false,
                Modulate = stain, DistanceFadeEnabled = true, DistanceFadeBegin = 36f, DistanceFadeLength = 9f, UpperFade = 0.04f, LowerFade = 0.04f, CullMask = 1
            };
            AddChild(decal);
            all[i] = new Stain { Decal = decal, Age = 1f };
        }
    }

    static ShaderMaterial Paint(Motes motes, Color color)
    {
        motes.Look.SetShaderParameter("tint", color);
        return motes.Look;
    }

    // ---------- what happens to bodies ----------

    /// push: where it is thrown. force: 0.3 for a scratch, 1 for a man's death, more for a giant's.
    public static void Burst(Vector3 at, Vector3 push, float force)
    {
        Blood b = Here;
        Drenched.Splash(at, force);
        for (int i = Mathf.RoundToInt(55f * force); i > 0; i--)
            b.Fly(at, push * Chance.Range(0.3f, 1.5f) + Chance.OnSphere() * (Chance.Range(0.6f, 3.4f) * Mathf.Sqrt(force)) + Vector3.Up * Chance.Range(0.3f, 2.2f), Mathx.Lerp(0.8f, 1.5f, force * 0.6f));
        for (int i = Mathf.RoundToInt(7f * force); i > 0; i--) // they begin at a third of their size
            b.mist.Throw(at + Chance.InSphere() * 0.12f, push * Chance.Range(0.1f, 0.5f) + Chance.InSphere() * 0.9f, 0.3f * Chance.Range(0.25f, 0.6f) * Mathx.Lerp(0.7f, 1.5f, force * 0.6f), Chance.Range(0.25f, 0.6f));
    }

    /// It keeps coming, in beats that grow weaker, as long as that body lies there.
    public static void Jet(Corpse of, Joint on, Vector3 at, Vector3 way, float force, float seconds) => Here.springs.Add(new Spring
    {
        Of = of, On = on, At = on.InverseTransformPoint(at), Way = on.InverseTransformDirection(way), Force = force, Left = seconds, Whole = seconds
    });

    /// Spreads under whatever this is, once it has come to rest.
    public static void Pool(Corpse of, Joint under, float size) => Here.puddles.Add(new Puddle { Of = of, Under = under, Size = size, Wait = 1.1f });

    /// The same for those without limbs of their own: right away, on the floor below there.
    public static void Pool(Vector3 at, float size)
    {
        if (Floor.Ray(at + Vector3.Up * 0.6f, at + Vector3.Down * 5.4f, out Vector3 floor, out Vector3 normal, out _)) Here.Leave(floor, normal, Chance.Range(1.7f, 2.2f) * size, 7f);
    }

    /// A small stain on the floor, as from something crushed.
    public static void Smear(Vector3 at, float size) => Here.Leave(at, Vector3.Up, size, 0.12f);

    /// Closes the hole where a limb was. Its torn side looks ahead.
    public static Node3D Stump() => Torn(Here.stump);

    static Node3D Torn(PackedScene scene)
    {
        var piece = new Node3D();
        Node3D model = scene.Instantiate<Node3D>();
        piece.AddChild(model);
        model.Quaternion = Mathx.FromTo(Vector3.Up, Mathx.Ahead);
        return piece;
    }

    public static void Scraps(Vector3 at, Vector3 push, float size, int count)
    {
        for (int i = 0; i < count; i++)
        {
            float scale = Chance.Range(0.022f, 0.05f) * size;
            var turned = new Basis(new Quaternion(Chance.OnSphere().Normalized(), Chance.Range(0f, Mathf.Tau)));
            Node3D look = Torn(Here.scraps[Chance.Range(0, Here.scraps.Length)]);
            look.TopLevel = true;
            var scrap = new Remnant(0.3f, new Transform3D(turned, at + Chance.InSphere() * (0.15f * size)))
            {
                LinearDamp = 0.1f, AngularDamp = 2.5f, Shows = look, Offset = new Transform3D(Basis.FromScale(Vector3.One * scale), Vector3.Zero),
                LinearVelocity = push * Chance.Range(0.3f, 1.1f) + Chance.OnSphere() * 2f + Vector3.Up * Chance.Range(1.5f, 4f), AngularVelocity = Chance.OnSphere() * 12f
            };
            scrap.AddChild(look);
            scrap.Add(new SphereShape3D { Radius = 0.8f * scale }, Transform3D.Identity);
            Here.AddChild(scrap);
            var ends = new Timer { WaitTime = Chance.Range(25f, 40f), OneShot = true, Autostart = true };
            ends.Timeout += scrap.QueueFree;
            scrap.AddChild(ends);
        }
    }

    // ---------- drops ----------

    void Fly(Vector3 at, Vector3 speed, float thick) => drops.Throw(at + speed * Chance.Range(0f, 0.02f), speed, Chance.Range(0.014f, 0.05f) * thick, 3f);

    void Land(Vector3 at, Vector3 normal)
    {
        if (today >= 3 || Chance.Value > 0.3f) return;
        today++;
        Leave(at, normal, Mathx.Lerp(0.14f, 0.62f, Mathf.Pow(Chance.Value, 2.2f)), 0.08f);
    }

    // ---------- stains ----------

    /// The oldest one makes room.
    void Leave(Vector3 at, Vector3 normal, float size, float grow)
    {
        ref Stain stain = ref all[next];
        next = (next + 1) % MostStains;
        stain.Snow = normal.Y > 0.6f ? Snow.Depth(at) : 0f;
        at += Vector3.Up * (stain.Snow * 0.5f);
        stain.Decal.GlobalTransform = new Transform3D(new Basis(Mathx.FromTo(Vector3.Up, normal)) * new Basis(Vector3.Up, Chance.Range(0f, Mathf.Tau)), at);
        stain.Decal.Visible = true;
        stain.Full = size;
        stain.Age = 0f;
        stain.Grow = grow;
        Spread(ref stain);
    }

    static void Spread(ref Stain stain)
    {
        float part = 1f - Mathf.Pow(1f - Mathx.Clamp01(stain.Age / stain.Grow), 3f), size = stain.Full * Mathx.Lerp(0.25f, 1f, part);
        stain.Decal.Size = new Vector3(size, 0.5f + stain.Snow, size); // the stones stand out of the floor and the wall, so it reaches deeper than the skin
        stain.Decal.AlbedoMix = Mathx.Clamp01(0.3f + part * 2f);
    }

    public override void _Process(double delta)
    {
        float dt = Clock.Delta;
        today = 0;
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i].Age > all[i].Grow) continue;
            all[i].Age += dt;
            Spread(ref all[i]);
        }
        for (int i = springs.Count - 1; i >= 0; i--)
        {
            Spring s = springs[i];
            s.Left -= dt;
            if (s.Left <= 0f || !Lies(s.Of)) { springs.RemoveAt(i); continue; }
            float weaker = s.Left / s.Whole, beat = Mathf.Pow(0.5f + 0.5f * Mathf.Sin((s.Whole - s.Left) * 9f + 1.2f), 2f);
            Vector3 at = s.On.TransformPoint(s.At), way = s.On.TransformDirection(s.Way);
            s.Owed += dt * (25f + 110f * beat) * weaker;
            for (; s.Owed >= 1f; s.Owed--)
                Fly(at, (way * (Mathx.Lerp(0.8f, 3.6f, beat * weaker) * Mathf.Sqrt(s.Force)) + Vector3.Up * 0.8f + Chance.InSphere() * 0.5f) * Chance.Range(0.75f, 1.1f), 0.8f);
            springs[i] = s;
        }
        for (int i = puddles.Count - 1; i >= 0; i--)
        {
            Puddle p = puddles[i];
            p.Wait -= dt;
            puddles[i] = p;
            if (p.Wait > 0f) continue;
            puddles.RemoveAt(i);
            if (!Lies(p.Of)) continue;
            Vector3 from = p.Under.Position + Vector3.Up * 0.6f;
            if (Floor.Ray(from, from + Vector3.Down * 6f, out Vector3 floor, out Vector3 normal, out _)) Leave(floor, normal, Chance.Range(1.7f, 2.2f) * p.Size, 7f);
        }
    }

    static bool Lies(Corpse of) => IsInstanceValid(of) && of.Lies;
}
