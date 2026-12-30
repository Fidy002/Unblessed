using System;
using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// Judges the player of this machine, who has just been reached. from: where it came from. at: where it struck.
/// False: he has slipped through for now, and may still be caught.
public delegate bool Sting(Vector3 from, Vector3 at);

/// Whatever bursts out of the ground: first a sign that fills up, then the explosion, then what it leaves behind.
/// Every machine shows the same ones, and judges them for its own player. How each element looks: ElementLook.
public sealed partial class Hazards : Node3D
{
    const float Lasts = 0.13f; // seconds an explosion can hurt: longer than a picture, shorter than a roll
    const float Afterglow = 0.9f, SpikesStay = 0.75f;
    const float Slack = 0.15f; // metres: so far beyond its radius it hurts, and so far it is drawn
    const int Lamps = 6, Scorches = 28, MostSpikes = 512;

    sealed class Blast
    {
        public Func<Vector3> Where;
        public Vector3 At;
        public float Radius, Wait, Fuse, Age, Turn, Due;
        public Element Element;
        public Sting Sting;
        public ElementLook Its;
        public readonly float[] Rim = new float[Omens.Around]; // how high the ground lies around it
        public bool Laid, Gone, Settled;
        public int Seed;

        /// Whoever stands within it is hurt, and exactly so far it is drawn.
        public float Reach => Radius + Slack;
    }

    struct Scorched { public Decal Decal; public float Age; }

    static Hazards shared;
    static Hazards Here => IsInstanceValid(shared) ? shared : shared = Stage.Add(new Hazards());

    readonly List<Blast> blasts = new();
    readonly List<(float left, Action what)> later = new();
    readonly OmniLight3D[] lamps = new OmniLight3D[Lamps];
    readonly Scorched[] scorches = new Scorched[Scorches];
    readonly Dictionary<Element, MultiMesh> spikes = new();
    readonly Dictionary<Element, int> standing = new();
    readonly ImmediateMesh pillars = new();
    readonly float[] felt = new float[Omens.Around];
    Motes flash, fire, smoke, splinters, embers;
    Rubble rubble;
    MeshInstance3D columns;
    int nextLamp, nextScorch, burning;
    float lastBang = -1f, crowd, crowdAt;

    /// Laid out before the first fight, so that the first explosion does not stutter.
    public static void Prepare() => _ = Here;

    public override void _Ready()
    {
        ProcessPriority = 1050; // after everybody has moved
        flash = Cloud(40, true, "Spark");
        fire = Cloud(900, true, "Mist", drag: 4.5f, gravity: -1.2f, grows: 2.9f);
        fire.Look.SetShaderParameter("strength", 1.5f);
        fire.Look.SetShaderParameter("cools", new Vector3(0.7f, 0.25f, 0.12f));
        smoke = Cloud(500, false, "Mist", drag: 2.5f, gravity: -0.5f, grows: 3.4f);
        splinters = Cloud(900, true, "Spark", gravity: 11.8f);
        splinters.Streak = 0.035f;
        splinters.Look.SetShaderParameter("strength", 6f);
        splinters.Look.SetShaderParameter("cools", new Vector3(1f, 0.4f, 0.2f));
        embers = Cloud(1200, true, "Spark");
        embers.Look.SetShaderParameter("strength", 5f);
        embers.Look.SetShaderParameter("cools", Vector3.One);
        AddChild(rubble = new Rubble());
        AddChild(columns = new MeshInstance3D { Mesh = pillars, MaterialOverride = GD.Load<Material>("res://Art/Effects/Light.tres"), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, CustomAabb = new Aabb(Vector3.One * -500f, Vector3.One * 1000f) });
        ElementLook light = ElementLook.Of(Element.Light);
        columns.SetInstanceShaderParameter("shine", new Vector3(light.Core.R, light.Core.G, light.Core.B));

        for (int i = 0; i < Lamps; i++) AddChild(lamps[i] = new OmniLight3D { OmniAttenuation = 1.6f, Visible = false });
        var soot = Stage.Texture<Texture2D>("Scorch");
        for (int i = 0; i < Scorches; i++)
        {
            var decal = new Decal { TextureAlbedo = soot, Visible = false, UpperFade = 0.2f, LowerFade = 0.2f, DistanceFadeEnabled = true, DistanceFadeBegin = 40f, DistanceFadeLength = 10f };
            AddChild(decal);
            scorches[i] = new Scorched { Decal = decal, Age = 99f };
        }
        ArrayMesh spike = Spike();
        for (Element e = 0; e < Element.None; e++)
        {
            ElementLook its = ElementLook.Of(e);
            if (!its.Pierces) continue;
            bool ice = e == Element.Frost;
            var look = new StandardMaterial3D { AlbedoColor = its.Matter.LinearToSrgb(), Roughness = ice ? 0.15f : 0.75f, EmissionEnabled = true, Emission = its.Rim.LinearToSrgb(), EmissionEnergyMultiplier = ice ? 0.22f : 0.05f };
            var all = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = spike, InstanceCount = MostSpikes, VisibleInstanceCount = 0 };
            AddChild(new MultiMeshInstance3D { Multimesh = all, MaterialOverride = look, CustomAabb = new Aabb(Vector3.One * -500f, Vector3.One * 1000f) });
            spikes[e] = all;
            standing[e] = 0;
        }
    }

    Motes Cloud(int most, bool glows, string picture, float drag = 0f, float gravity = 0f, float grows = 1f)
    {
        var all = new Motes(most, glows, Stage.Texture<Texture2D>(picture)) { Drag = drag, Gravity = gravity, Grows = grows };
        AddChild(all);
        return all;
    }

    // ---------- what others ask of it ----------

    /// A sign on the ground after wait seconds, and fuse seconds later it bursts. sting may be null: only to be seen.
    public static void Burst(Vector3 at, float radius, float wait, float fuse, Element element, Sting sting) => Burst(() => at, radius, wait, fuse, element, sting);

    /// where: asked when the sign appears. From then on it stays there.
    public static void Burst(Func<Vector3> where, float radius, float wait, float fuse, Element element, Sting sting) =>
        Here.blasts.Add(new Blast { Where = where, Radius = radius, Wait = wait, Fuse = fuse, Element = element, Its = ElementLook.Of(element), Sting = sting });

    /// Where a blow is going to come down, for this picture only. reach: how far its wave will run. share: 0 to 1, full when it lands.
    public static void Warn(Vector3 at, float reach, Element element, float share)
    {
        if (Floor.Under(at, 2.5f, 12f, out float high)) at.Y = high;
        float[] felt = Here.felt;
        Omens.Feel(at, reach, felt, 4);
        Omens.Show(new Omens.Mark(Omens.Kind.Sign, at, reach, ElementLook.Of(element), 0.37f).When(share, 0f), felt);
    }

    /// Where something is going to fly, for this picture only. half and bow: see Omens.Mark.Along. gone: 0 to 1, it has flown.
    public static void Warn(Vector3 from, Vector3 way, float length, float half, float bow, Element element, float share, float gone)
    {
        if (Floor.Under(from, 2.5f, 12f, out float high)) from.Y = high;
        float[] felt = Here.felt;
        Omens.Feel(from, way, length, felt);
        ElementLook its = ElementLook.Of(element);
        Omens.Show(new Omens.Mark(Omens.Kind.Lane, from, length, its, 0.37f, 1f - gone).When(share, 0f).Along(way, half, bow).Fringe(its.Fringe * 0.6f), felt);
    }

    /// What a wave throws up where it runs: dust, or sparks. way: where it runs.
    public static void Tear(Vector3 at, Vector3 way, in ElementLook its, bool dust)
    {
        if (dust) Here.smoke.Throw(at + Vector3.Up * 0.2f, way * Chance.Range(1.5f, 4f) + Vector3.Up * Chance.Range(0.6f, 1.6f), Chance.Range(0.3f, 0.6f), Chance.Range(0.6f, 1.3f), its.Smoke);
        else Here.splinters.Throw(at + Vector3.Up * 0.1f, way * Chance.Range(1f, 5f) + Vector3.Up * Chance.Range(1.5f, 5f) + Chance.InSphere(), Chance.Range(0.02f, 0.05f), Chance.Range(0.3f, 0.8f), White(its.Core).Lerp(White(its.Rim), Chance.Value));
    }

    public static void Later(float seconds, Action what) => Here.later.Add((seconds, what));

    /// A stone about a metre across, without weight or hull.
    public static Node3D Boulder(Vector3 at)
    {
        Node3D stone = GD.Load<PackedScene>("res://Art/Ruins/Models/Rock3.glb").Instantiate<Node3D>(), root = Stage.Add(new Node3D());
        root.AddChild(stone);
        Aabb all = default;
        foreach (Node part in stone.FindChildren("*", "MeshInstance3D", true, false))
        {
            var mesh = (MeshInstance3D)part;
            Aabb box = mesh.Transform * mesh.GetAabb();
            all = all.Size == Vector3.Zero ? box : all.Merge(box);
        }
        foreach (Node hull in stone.FindChildren("*", "CollisionObject3D", true, false)) hull.QueueFree();
        float size = 1f / Mathf.Max(all.Size.X, Mathf.Max(all.Size.Y, all.Size.Z));
        stone.Scale = Vector3.One * size;
        stone.Position = all.GetCenter() * -size;
        root.GlobalPosition = at;
        root.Quaternion = new Quaternion(Chance.OnSphere(), Chance.Range(0f, Mathf.Tau));
        return root;
    }

    /// Nothing that has been called goes on: a warlord has been taken away, or the run is over.
    public static void Clear()
    {
        if (!IsInstanceValid(shared)) return;
        shared.blasts.Clear();
        shared.later.Clear();
    }

    /// A mote knows no brighter colour than white: how it glows is up to its cloud.
    static Color White(Color c)
    {
        float most = Mathf.Max(0.01f, Mathf.Max(c.R, Mathf.Max(c.G, c.B)));
        return new Color(c.R / most, c.G / most, c.B / most);
    }

    // ---------- every picture ----------

    public override void _Process(double delta)
    {
        float dt = Clock.Delta;
        for (int i = later.Count - 1; i >= 0; i--)
        {
            (float left, Action what) = later[i];
            if ((left -= dt) > 0f) { later[i] = (left, what); continue; }
            later.RemoveAt(i);
            what();
        }
        int signs = 0;
        for (int i = 0; i < blasts.Count; i++)
        {
            Blast b = blasts[i];
            b.Age += dt;
            if (b.Age < b.Wait) continue;
            if (!b.Laid)
            {
                b.Laid = true;
                b.At = b.Where();
                if (Floor.Under(b.At, 2.5f, 12f, out float high)) b.At.Y = high;
                Omens.Feel(b.At, b.Reach, b.Rim, 4);
                // From its place, so that every machine draws the same one.
                b.Seed = Mathf.RoundToInt(b.At.X) * 73 + Mathf.RoundToInt(b.At.Z) * 179;
                b.Turn = Mathx.Repeat(b.Seed * 47f, 360f);
            }
            float since = b.Age - b.Wait - b.Fuse;
            if (since < 0f) { signs++; Announce(b, 1f + since / b.Fuse, dt); continue; }
            if (!b.Gone) { b.Gone = true; Explode(b); }
            if (!b.Settled && since < Lasts) b.Settled = b.Sting == null || !Reaches(b, out Vector3 at) || b.Sting(b.At, at);
            else b.Settled = true;
        }
        burning = signs;
        blasts.RemoveAll(b => b.Gone && b.Age - b.Wait - b.Fuse > (b.Its.Pierces ? SpikesStay + 0.35f : Afterglow));

        foreach (OmniLight3D lamp in lamps)
        {
            if (!lamp.Visible) continue;
            lamp.LightEnergy *= Mathf.Exp(-9f * dt);
            if (lamp.LightEnergy < 0.15f) lamp.Visible = false;
        }
        for (int i = 0; i < Scorches; i++)
        {
            ref Scorched burnt = ref scorches[i];
            if (burnt.Age > 14f) continue;
            burnt.Age += dt;
            burnt.Decal.Modulate = new Color(1f, 1f, 1f, 0.85f * Mathx.Clamp01((14f - burnt.Age) / 5f));
            burnt.Decal.Visible = burnt.Age < 14f;
        }
        Draw();
    }

    /// The player of this machine stands in it. If he steps in while it still burns, it counts as well.
    static bool Reaches(Blast b, out Vector3 at)
    {
        at = default;
        Player me = Player.Local;
        if (me == null) return false;
        Vector3 to = me.GlobalPosition - b.At;
        if (to.Y is > 2.6f or < -2f) return false;
        at = me.GlobalPosition + Vector3.Up;
        return to.Flat().Length() < b.Reach;
    }

    /// Sparks rise out of the circle, more and more of them until it bursts. share: 0 to 1.
    void Announce(Blast b, float share, float dt)
    {
        // Many circles at once share what one would have alone.
        b.Due += dt * 26f * b.Reach * b.Reach * b.Its.Embers * (0.3f + 1.7f * share * share) / Mathf.Max(1f, Mathf.Sqrt(burning * 0.5f));
        for (; b.Due >= 1f; b.Due--)
        {
            Vector3 off = Mathx.Way(Chance.Range(0f, 360f)) * (Mathf.Sqrt(Chance.Value) * b.Reach * Mathf.Max(0.25f, share));
            off.Y = b.Its.Rise < 0f ? Chance.Range(0.5f, 1.1f) : 0.08f;
            Vector3 drift = Chance.InSphere() * 0.3f;
            embers.Throw(b.At + off, drift + Vector3.Up * (b.Its.Rise * Chance.Range(0.5f, 1.4f) * (0.6f + 0.8f * share)), Chance.Range(0.025f, 0.07f), Chance.Range(0.45f, 1f), White(b.Its.Core).Lerp(White(b.Its.Rim), Chance.Value));
        }
    }

    void Explode(Blast b)
    {
        Color core = White(b.Its.Core), rim = White(b.Its.Rim), dust = b.Its.Smoke;
        float r = b.Radius;
        bool burns = !b.Its.Pierces;
        Snow.Blow(b.At, r, 0.6f + 0.5f * r);
        if (Multiplayer.IsServer() && Director.Instance is Director director)
            while (Breakable.Underfoot(b.At, r) is Breakable thing) director.Smash(thing, b.At, true);

        // Twenty of them in one moment must not be twenty times as bright.
        crowd = Mathf.Max(0f, crowd - (Clock.Now - crowdAt) * 12f) + 1f;
        crowdAt = Clock.Now;
        float share = 1f / Mathf.Sqrt(crowd);
        flash.Throw(b.At + Vector3.Up * (0.5f * r), Vector3.Zero, r * 3.2f, 0.13f, core.Lerp(rim, 0.45f) with { A = 0.75f * share });
        for (int i = Mathf.RoundToInt((burns ? 7f + 5f * r : 5f) * Mathx.Lerp(0.5f, 1f, share)); i > 0; i--)
        {
            Vector3 way = Chance.OnSphere();
            way.Y = Mathf.Abs(way.Y) * 1.5f;
            // More up than out: beyond the circle it does not burn.
            fire.Throw(b.At + new Vector3(way.X * 0.35f, 0.15f + way.Y * 0.2f, way.Z * 0.35f) * r, new Vector3(way.X * 0.6f, way.Y * 1.25f, way.Z * 0.6f) * (r * Chance.Range(1.6f, 4.6f)),
                0.45f * r * Chance.Range(0.7f, 1.35f), Chance.Range(0.28f, 0.62f), core.Lerp(rim, Chance.Range(0.25f, 1f)));
        }
        for (int i = Mathf.RoundToInt(3f + 3f * r); i > 0; i--)
        {
            Vector3 way = Mathx.Way(Chance.Range(0f, 360f)) * Mathf.Sqrt(Chance.Value);
            smoke.Throw(b.At + way * (0.7f * r) + Vector3.Up * 0.25f, way * r + Vector3.Up * Chance.Range(0.8f, 2.4f), 0.5f * r * Chance.Range(0.8f, 1.5f), Chance.Range(0.8f, 1.7f), dust);
        }
        for (int i = Mathf.RoundToInt(8f + 6f * r); i > 0; i--)
        {
            Vector3 way = Chance.OnSphere();
            way.Y = Mathf.Abs(way.Y) + 0.5f;
            splinters.Throw(b.At + Vector3.Up * 0.2f, way * Chance.Range(3f, 9f), Chance.Range(0.02f, 0.06f), Chance.Range(0.35f, 0.95f), core.Lerp(rim, Chance.Value));
        }

        // Dust rolls outwards from the edge, and pieces of the ground fly.
        int cloud = Mathf.RoundToInt((6f + 5f * r) * Mathx.Lerp(0.4f, 1f, share));
        for (int i = 0; i < cloud; i++)
        {
            Vector3 way = Mathx.Way(b.Turn + (i + Chance.Range(-0.3f, 0.3f)) * 360f / cloud);
            smoke.Throw(b.At + way * (r * 0.75f) + Vector3.Up * 0.2f, way * (r * Chance.Range(1.8f, 3.4f)) + Vector3.Up * Chance.Range(0.2f, 0.7f), 0.5f * r * Chance.Range(0.4f, 0.75f), Chance.Range(0.6f, 1.2f), dust);
        }
        for (int i = Mathf.RoundToInt((3f + 4f * r) * share); i > 0; i--)
        {
            Vector3 way = Chance.InSphere().Flat();
            rubble.Throw(b.At + way * (r * 0.6f) + Vector3.Up * 0.05f, way * (2.2f * r) + Vector3.Up * Chance.Range(3f, 6.5f), Chance.Range(0.05f, 0.15f) * Mathf.Sqrt(r), Chance.Range(0.8f, 1.3f));
        }

        OmniLight3D lamp = lamps[nextLamp];
        nextLamp = (nextLamp + 1) % Lamps;
        lamp.GlobalPosition = b.At + Vector3.Up * 1.1f;
        lamp.LightColor = core.Lerp(rim, 0.5f);
        lamp.OmniRange = 5f + 3f * r;
        lamp.LightEnergy = 11f * r;
        lamp.Visible = true;

        ref Scorched burnt = ref scorches[nextScorch];
        nextScorch = (nextScorch + 1) % Scorches;
        burnt.Age = 0f;
        burnt.Decal.Size = new Vector3(b.Reach * 2f, 1.2f, b.Reach * 2f);
        burnt.Decal.GlobalPosition = b.At + Vector3.Up * 0.1f;
        burnt.Decal.Quaternion = Mathx.Yaw(b.Turn);

        // Ten of them at once are one bang, not ten.
        if (Clock.Now - lastBang <= 0.05f) return;
        lastBang = Clock.Now;
        float large = Mathx.Inverse(1f, 2.6f, r);
        Sfx.Play(Sound.Blast, b.At, Mathx.Lerp(0.5f, 0.85f, large), Mathx.Lerp(1.15f, 0.8f, large));
        Player me = Player.Local;
        float near = me != null ? Mathx.Clamp01(1f - me.GlobalPosition.DistanceTo(b.At) / 14f) : 0f;
        if (near > 0.1f) PlayerCamera.Instance?.Kick(0.3f * near * near * r);
    }

    // ---------- drawing ----------

    void Draw()
    {
        foreach (Element e in spikes.Keys) standing[e] = 0;
        pillars.ClearSurfaces();
        bool drawn = false;
        Vector3 eye = GetViewport().GetCamera3D()?.GlobalPosition ?? Vector3.Zero;
        foreach (Blast b in blasts)
        {
            if (!b.Laid) continue;
            float since = b.Age - b.Wait - b.Fuse;
            if (since < 0f) { Mark(b, Omens.Kind.Sign, 1f + since / b.Fuse, 0f); continue; }
            if (since < Afterglow) Mark(b, Omens.Kind.Scar, 1f, since / Afterglow);
            if (b.Its.Pierces) Stand(b, since);
            else if (b.Element == Element.Light && since < 0.45f) // from above
            {
                if (!drawn) { pillars.SurfaceBegin(Mesh.PrimitiveType.Triangles); drawn = true; }
                float left = 1f - since / 0.45f;
                Vector3 across = Mathx.Cross(Vector3.Up, b.At - eye).Normalized() * (b.Radius * 0.75f * Mathx.Lerp(0.35f, 1f, left));
                Pillar(b.At, across, 16f, left * left * 0.6f, 0.4f);
            }
        }
        if (drawn) pillars.SurfaceEnd();
        foreach (Element e in spikes.Keys) spikes[e].VisibleInstanceCount = standing[e];
    }

    void Mark(Blast b, Omens.Kind kind, float share, float gone)
    {
        // The flames at its edge grow with it, but nobody has to look over a wall.
        float high = b.Its.Fringe * Mathx.Lerp(0.6f, 1f, share) * Mathf.Clamp(b.Reach / 1.5f, 0.75f, 1.6f);
        Omens.Show(new Omens.Mark(kind, b.At, b.Reach, b.Its, b.Turn / 360f).When(share, gone).Fringe(high), b.Rim);
    }

    void Stand(Blast b, float since)
    {
        float r = b.Radius;
        var rng = new Rng(b.Seed);
        int count = Mathf.RoundToInt(4f + 2f * r);
        for (int i = 0; i < count && standing[b.Element] < MostSpikes; i++)
        {
            float away = i == 0 ? 0f : rng.Range(0.3f, 0.8f) * r, angle = i * 360f / Mathf.Max(1, count - 1) + rng.Range(-18f, 18f) + b.Turn, tall = (i == 0 ? 1.5f : rng.Range(0.75f, 1.2f)) * r;
            // Out at once, a little too far, and later back into the ground.
            float up = Mathx.Clamp01(since / 0.07f), sunk = Mathx.Smooth(0f, 1f, (since - SpikesStay) / 0.3f);
            float size = Mathf.Max(0.01f, up * (1f + 0.12f * Mathf.Exp(-since * 14f)) * tall), wide = 0.2f * r + 0.06f * tall;
            Quaternion turn = Mathx.Aim(away / r * 42f, angle);
            Vector3 at = b.At + Mathx.Way(angle) * away - turn * Vector3.Up * (sunk * tall * 1.1f + 0.08f);
            spikes[b.Element].SetInstanceTransform(standing[b.Element]++, new Transform3D(new Basis(turn) * Basis.FromScale(new Vector3(wide, size, wide)), at));
        }
    }

    /// A column of light, soft at both sides. crown: how much of it is left at the top.
    void Pillar(Vector3 foot, Vector3 across, float high, float light, float crown)
    {
        void Corner(int k, int i)
        {
            float up = k * 0.5f, much = i == 0 ? light * Mathx.Lerp(1f, crown, up) : 0f;
            pillars.SurfaceSetColor(new Color(much, much, much));
            pillars.SurfaceAddVertex(foot + across * i + Vector3.Up * (up * high));
        }
        for (int k = 0; k < 2; k++)
            for (int i = -1; i < 1; i++)
            {
                Corner(k, i); Corner(k + 1, i); Corner(k, i + 1);
                Corner(k, i + 1); Corner(k + 1, i); Corner(k + 1, i + 1);
            }
    }

    /// One metre high, as wide as it is told to be, bent and with hard edges.
    static ArrayMesh Spike()
    {
        const int sides = 5, rings = 4;
        var corner = new Vector3[rings, sides];
        var rng = new Rng(4);
        for (int k = 0; k < rings; k++)
            for (int i = 0; i < sides; i++)
            {
                float up = k / (float)rings, angle = (i + rng.Range(-0.2f, 0.2f)) * Mathf.Tau / sides, wide = Mathf.Lerp(1f, 0.16f, Mathf.Pow(up, 0.8f)) * rng.Range(0.8f, 1.15f);
                corner[k, i] = new Vector3(Mathf.Sin(angle) * wide, up - 0.1f, Mathf.Cos(angle) * wide + up * up * 0.8f);
            }
        var tip = new Vector3(0f, 1f, 1.1f);
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        tool.SetSmoothGroup(uint.MaxValue); // hard edges
        void Face(Vector3 a, Vector3 b, Vector3 c) { tool.AddVertex(a); tool.AddVertex(b); tool.AddVertex(c); }
        for (int i = 0; i < sides; i++)
        {
            int j = (i + 1) % sides;
            for (int k = 0; k + 1 < rings; k++) { Face(corner[k, i], corner[k + 1, i], corner[k, j]); Face(corner[k, j], corner[k + 1, i], corner[k + 1, j]); }
            Face(corner[rings - 1, i], tip, corner[rings - 1, j]);
        }
        tool.GenerateNormals();
        return tool.Commit();
    }
}

/// Pieces of the ground. They fall back into it.
public sealed partial class Rubble : MultiMeshInstance3D
{
    const int Most = 260;
    struct Piece { public Vector3 At, Speed, Axis; public Quaternion Turn; public float Size, Spin, Age, Life; }

    readonly Piece[] pieces = new Piece[Most];
    int count;

    public Rubble()
    {
        Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = Stone(), InstanceCount = Most, VisibleInstanceCount = 0 };
        MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.2f, 0.185f, 0.17f).LinearToSrgb(), Roughness = 0.88f };
        CustomAabb = new Aabb(Vector3.One * -500f, Vector3.One * 1000f);
    }

    public void Throw(Vector3 at, Vector3 speed, float size, float life)
    {
        int i = count < Most ? count++ : Chance.Range(0, Most);
        pieces[i] = new Piece { At = at, Speed = speed, Size = size, Life = life, Axis = Chance.OnSphere(), Turn = new Quaternion(Chance.OnSphere(), Chance.Range(0f, Mathf.Tau)), Spin = Chance.Range(3f, 13f) };
    }

    public override void _Process(double delta)
    {
        float dt = Clock.Delta;
        for (int i = count - 1; i >= 0; i--)
        {
            ref Piece p = ref pieces[i];
            p.Age += dt;
            if (p.Age >= p.Life) { p = pieces[--count]; continue; }
            p.Speed += Vector3.Down * (16.7f * dt);
            p.At += p.Speed * dt;
        }
        for (int i = 0; i < count; i++)
        {
            ref readonly Piece p = ref pieces[i];
            float size = p.Size * Mathx.Clamp01((1f - p.Age / p.Life) / 0.3f);
            Multimesh.SetInstanceTransform(i, new Transform3D(new Basis((new Quaternion(p.Axis, p.Spin * p.Age) * p.Turn).Normalized()) * Basis.FromScale(Vector3.One * Mathf.Max(size, 0.001f)), p.At));
        }
        Multimesh.VisibleInstanceCount = count;
    }

    /// A broken stone, one metre across.
    static ArrayMesh Stone()
    {
        var rng = new Rng(11);
        Vector3[] ways = { Vector3.Up, Vector3.Back, Vector3.Right, Vector3.Forward, Vector3.Left, Vector3.Down };
        var corner = Array.ConvertAll(ways, way => way * rng.Range(0.32f, 0.5f) + new Vector3(rng.Range(-0.12f, 0.12f), rng.Range(-0.12f, 0.12f), rng.Range(-0.12f, 0.12f)));
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        tool.SetSmoothGroup(uint.MaxValue);
        for (int i = 0; i < 4; i++)
        {
            int a = 1 + i, b = 1 + (i + 1) % 4;
            foreach (int c in new[] { 0, b, a, 5, a, b }) tool.AddVertex(corner[c]);
        }
        tool.GenerateNormals();
        return tool.Commit();
    }
}
