using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// Spiders and centipedes. A few come out of the ground around the player, wander about, flee from whoever comes near,
/// and are crushed by whoever is quicker. Every machine has its own: they matter to nobody but the eye.
/// All of them together are one mesh, drawn many times.
public sealed partial class Vermin : MultiMeshInstance3D
{
    const int Most = 7, Parts = 1200;
    const float Near = 5f, Far = 12f, Gone = 20f; // metres from the player: where they come out, and where they are forgotten
    const float Startled = 2.4f, LiesFor = 25f;

    /// One animal.
    sealed class Bug
    {
        public const int Rings = 11; // of a centipede

        public readonly bool Spider;
        public readonly float Size;
        public readonly Vector3[] Trail = new Vector3[Rings]; // its body, from the head to the tail
        public Vector3 At;
        public float Heading, Speed, Walked, Out, Fright; // Out: how far it is out of the ground, 0 to 1
        public bool Crushed;
        public float Dead;
        float mood, turn, goal;

        public Bug(bool spider, float size, Vector3 at, float heading)
        {
            Spider = spider;
            Size = size;
            At = at;
            Heading = goal = heading;
            for (int i = 0; i < Rings; i++) Trail[i] = at;
        }

        /// away: from what frightens it, or zero.
        public void Step(float dt, Vector3 away)
        {
            Out = Mathf.MoveToward(Out, 1f, dt * 2f);
            if (away != Vector3.Zero)
            {
                // Not straight away, but each its own way.
                if (Fright <= 0f) goal = Mathx.YawOf(away) + Chance.Range(-55f, 55f);
                Fright = Chance.Range(0.9f, 1.6f);
            }
            Fright -= dt;
            if (Fright <= 0f && (mood -= dt) <= 0f)
            {
                mood = Chance.Range(0.6f, 2.4f);
                goal = Heading + Chance.Range(-80f, 80f);
                turn = Chance.Value < (Spider ? 0.45f : 0.12f) ? 0f : 1f; // spiders sit still a lot
            }
            float wanted = Fright > 0f ? (Spider ? 2.9f : 2.1f) : turn * (Spider ? 0.55f : 0.4f);
            Speed = Mathf.MoveToward(Speed, wanted, dt * 14f);
            float most = dt * (Fright > 0f ? 620f : 130f) * Mathx.Clamp01(Speed * 3f);
            Heading += Mathf.Clamp(Mathx.DeltaAngle(Heading, goal), -most, most);
            float weave = Spider ? 0f : Mathf.Sin(Walked / Size * 9f) * 26f, step = Speed * dt;
            Walked += step;
            At += Mathx.Way(Heading + weave) * step;
            // Every ring keeps its distance to the one before.
            Trail[0] = At;
            float gap = Size / Rings;
            for (int i = 1; i < Rings; i++)
            {
                Vector3 back = Trail[i] - Trail[i - 1];
                float far = back.Length();
                if (far > gap) Trail[i] = Trail[i - 1] + back * (gap / far);
            }
        }
    }

    readonly List<Bug> bugs = new();
    readonly float[] told = new float[Parts * 12];
    float wait = 3f;
    int parts;

    public override void _Ready()
    {
        TopLevel = true;
        CastShadow = ShadowCastingSetting.Off;
        // A ball of width 1 with few corners. Stretched, it is a belly, a ring or a leg.
        var shell = new StandardMaterial3D { AlbedoColor = new Color(0.075f, 0.042f, 0.03f), Roughness = 0.38f };
        var bead = new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 7, Rings = 4, Material = shell };
        Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = bead, InstanceCount = Parts, VisibleInstanceCount = 0 };
        CustomAabb = new Aabb(Vector3.One * -500f, Vector3.One * 1000f);
    }

    public override void _Process(double delta)
    {
        Player me = Player.Local;
        float dt = Clock.Delta;
        if (me == null) bugs.Clear();
        else if (dt <= 0f) return;
        else Live(me.GlobalPosition, dt);
        Draw();
    }

    void Live(Vector3 middle, float dt)
    {
        if ((wait -= dt) <= 0f)
        {
            wait = Chance.Range(2f, 7f);
            ComeOut(middle);
        }
        for (int i = bugs.Count - 1; i >= 0; i--)
        {
            Bug bug = bugs[i];
            if (bug.Crushed) bug.Dead += dt;
            if (bug.At.DistanceSquaredTo(middle) > Gone * Gone || bug.Dead > LiesFor) { bugs.RemoveAt(i); continue; }
            if (bug.Crushed) continue;
            Vector3 before = bug.At, away = Threat(bug);
            if (bug.Crushed) continue;
            bug.Step(dt, away);
            if (bug.At == before) continue;
            // Up and down small stones, but not up a wall.
            if (Floor.Under(bug.At, 0.25f, 0.35f, out float ground)) { bug.At.Y = ground; bug.Trail[0].Y = ground; }
            else { bug.At = before; bug.Heading += 150f; bug.Fright = 0f; }
        }
    }

    void ComeOut(Vector3 middle)
    {
        int living = 0;
        foreach (Bug bug in bugs) if (!bug.Crushed) living++;
        Vector3 at = middle + Mathx.Way(Chance.Range(0f, 360f)) * Chance.Range(Near, Far);
        bool spider = Chance.Value < 0.55f;
        for (int i = Chance.Range(1, 4); i > 0 && living < Most; i--, living++)
        {
            Vector3 here = at + Chance.InSphere().Flat() * 0.7f;
            if (!Floor.Under(here, 2.5f, 4f, out here.Y)) continue;
            bugs.Add(new Bug(spider, spider ? Chance.Range(0.09f, 0.15f) : Chance.Range(0.3f, 0.48f), here, Chance.Range(0f, 360f)));
        }
    }

    /// Crushes it, or says which way is away from what comes.
    static Vector3 Threat(Bug bug)
    {
        foreach (Player p in Player.All)
            if (Meets(bug, p.GlobalPosition, 0.24f, out Vector3 away)) return away;
        foreach (Foe foe in Foe.All)
            if (foe.IsAlive && Meets(bug, foe.GlobalPosition, foe.Radius * 0.7f, out Vector3 away)) return away;
        return Vector3.Zero;
    }

    static bool Meets(Bug bug, Vector3 who, float sole, out Vector3 away)
    {
        away = bug.At - who;
        float above = -away.Y;
        away.Y = 0f;
        float far = away.Length();
        if (bug.Crushed || above > 1.2f || far > Startled + sole) return false;
        if (above < 0.2f && far < sole + bug.Size * 0.3f)
        {
            bug.Crushed = true;
            Blood.Smear(bug.At, bug.Size * (bug.Spider ? 2.6f : 1.1f));
            Sfx.Play(Sound.Gore, bug.At, 0.16f, 1.9f);
            return false;
        }
        away = far > 0.01f ? away / far : Mathx.Ahead;
        return true;
    }

    // ---------- the eye ----------

    void Draw()
    {
        parts = 0;
        foreach (Bug bug in bugs)
            if (bug.Spider) Spider(bug); else Centipede(bug);
        if (parts > 0) RenderingServer.MultimeshSetBuffer(Multimesh.GetRid(), told);
        if (Multimesh.VisibleInstanceCount != parts) Multimesh.VisibleInstanceCount = parts;
    }

    void Part(Vector3 at, Quaternion turn, Vector3 size)
    {
        if (parts >= Parts) return;
        var b = new Basis(turn);
        Vector3 x = b.X * size.X, y = b.Y * size.Y, z = b.Z * size.Z;
        int p = parts++ * 12;
        for (int row = 0; row < 3; row++)
        {
            told[p + row * 4] = x[row]; told[p + row * 4 + 1] = y[row]; told[p + row * 4 + 2] = z[row]; told[p + row * 4 + 3] = at[row];
        }
    }

    void Bone(Vector3 from, Vector3 to, float thick)
    {
        Vector3 way = to - from;
        if (way.LengthSquared() > 1e-10f) Part((from + to) * 0.5f, Mathx.Look(way, Vector3.Up), new Vector3(thick, thick, way.Length()));
    }

    void Spider(Bug bug)
    {
        float size = bug.Size * bug.Out, flat = bug.Crushed ? 0.18f : 1f;
        if (size <= 0f) return;
        Quaternion turn = Mathx.Yaw(bug.Heading);
        Vector3 body = bug.At + Vector3.Up * (size * 0.3f * flat), ahead = Mathx.Way(bug.Heading);
        Part(body - ahead * (size * 0.34f), turn, new Vector3(0.52f, 0.46f * flat, 0.68f) * size);
        Part(body + ahead * (size * 0.12f), turn, new Vector3(0.34f, 0.26f * flat, 0.38f) * size);
        for (int i = 0; i < 8; i++)
        {
            float side = i < 4 ? -1f : 1f;
            int pair = i % 4;
            // Every second leg swings while the others stand.
            float beat = bug.Walked / size * 3.2f + (pair + (i < 4 ? 0 : 1)) % 2 * Mathf.Pi;
            float reach = 38f + pair * 34f + (bug.Crushed ? pair * 7f - 12f : Mathf.Sin(beat) * 13f);
            float lift = bug.Crushed ? 0f : Mathf.Max(0f, Mathf.Cos(beat)) * Mathx.Clamp01(bug.Speed) * 0.18f;
            Vector3 way = Mathx.Way(bug.Heading + side * reach);
            Vector3 hip = body + way * (size * 0.13f), foot = bug.At + way * (size * (bug.Crushed ? 0.85f : 1.05f)) + Vector3.Up * (size * lift + 0.004f);
            Vector3 knee = hip.Lerp(foot, 0.45f) + Vector3.Up * (size * 0.42f * flat);
            Bone(hip, knee, size * 0.075f);
            Bone(knee, foot, size * 0.055f);
        }
    }

    void Centipede(Bug bug)
    {
        float gap = bug.Size / Bug.Rings, flat = bug.Crushed ? 0.3f : 1f;
        for (int i = 0; i < Bug.Rings; i++)
        {
            Vector3 at = bug.Trail[i] + Vector3.Up * (gap * 0.45f * flat);
            Vector3 way = i == 0 ? bug.Trail[0] - bug.Trail[1] : bug.Trail[i - 1] - bug.Trail[i];
            if (way.LengthSquared() < 1e-8f) continue; // this ring is still in the ground
            Quaternion turn = Mathx.Look(way, Vector3.Up);
            float wide = gap * Mathx.Lerp(1.15f, 0.6f, i / (Bug.Rings - 1f)) * bug.Out;
            Part(at, turn, new Vector3(wide * (bug.Crushed ? 1.35f : 1f), wide * 0.6f * flat, gap * 1.35f));
            float swing = bug.Crushed ? i * 47f % 40f - 20f : Mathf.Sin(bug.Walked / gap * 1.6f - i * 0.9f) * 24f;
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 foot = turn * Mathx.Way(side * (90f + swing)) * (gap * 1.25f * bug.Out);
                Bone(at, new Vector3(at.X + foot.X, bug.Trail[i].Y + 0.003f, at.Z + foot.Z), gap * 0.16f);
                if (i == 0) Bone(at, at + turn * new Vector3(side * gap * 0.9f, gap * 0.2f, gap * 1.9f), gap * 0.09f);
            }
        }
    }
}
