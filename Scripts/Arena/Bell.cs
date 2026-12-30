using Godot;

namespace Unblessed;

/// The great bell in the middle of an arena. It sounds in full once: that blow calls the warlord of this arena and breaks it.
/// From then on it is scrap, and only rattles. Director decides that and keeps the list of blows;
/// this swings, sounds, glows and gets battered, on every machine alike.
public sealed partial class Bell : StaticBody3D
{
    /// How far from its middle a blade meets bronze, while the bell has the size it was cast in.
    const float Wide = 1.75f;
    const float Pace = 1.2f, Damping = 0.05f; // of the swing: radians per second, and how soon it comes to rest
    const float Push = 0.33f, Widest = 0.35f; // radians per second a heavy blow gives it, and the most it can have. So much bronze moves far, but never fast

    const float Lip = -6.6f;    // metres below the hinge, as it was cast: nothing can be dented lower than that
    const float Endures = 11f;  // heavy blows until it cannot get any worse

    Node3D swing;
    MeshInstance3D body;
    BaseMaterial3D bronze;
    Arena arena;
    Vector2 lean, speed; // how far it hangs out of the plumb, along x and z
    bool calling; // its own warlord is on the way
    Dents dents;
    float tremble, heat, dark = 1f, echo, taken;

    /// It has given all the sound it had.
    public bool Broken => taken > 0f;
    /// 0 as it was cast, more than half as soon as it is broken, 1 a rattling piece of tin.
    float Worn => Broken ? Mathx.Lerp(0.55f, 1f, taken / Endures) : 0f;
    /// The number of its arena, by which the host knows it.
    public int Number => arena.Number;

    /// voice: only those that can still call somebody.
    public static Bell Nearest(Vector3 to, bool voice = false)
    {
        Bell best = null;
        if (World.Instance == null) return null;
        foreach (Arena a in World.Instance.Arenas)
            if (!(voice && a.Bell.Broken) && (best == null || a.Bell.GlobalPosition.DistanceSquaredTo(to) < best.GlobalPosition.DistanceSquaredTo(to))) best = a.Bell;
        return best;
    }

    /// What a blade can ring.
    public Capsule Bronze => new(swing.ToGlobal(Vector3.Down * 7.75f * Arena.Larger), swing.ToGlobal(Vector3.Down * 4.35f * Arena.Larger), (Wide - 0.05f) * Arena.Larger);

    public void Settle(Arena mine) => arena = mine;

    public override void _Ready()
    {
        swing = GetNode<Node3D>("Swing");
        // Every bell glows and breaks for itself.
        foreach (Node node in swing.FindChildren("*", "MeshInstance3D", true, false))
        {
            var part = (MeshInstance3D)node;
            for (int i = 0; i < part.Mesh.GetSurfaceCount(); i++)
            {
                if (part.GetActiveMaterial(i) is not BaseMaterial3D { ResourceName: "BellBronze" } look) continue;
                bronze = (BaseMaterial3D)look.Duplicate();
                part.SetSurfaceOverrideMaterial(i, bronze);
                body = part;
            }
        }
    }

    // ---------- damage ----------

    /// A place in the world, as the bell itself sees it, however it swings, in the size it was cast in.
    public Vector3 Local(Vector3 world)
    {
        Vector3 at = swing.ToLocal(world) / Arena.Larger;
        return at with { Y = Mathf.Max(at.Y, Lip) };
    }

    // Degrees around the bell and metres up from where it was struck.
    static readonly Vector2[] crush = { new(-34f, 1.1f), new(31f, 0.5f), new(-12f, 2.2f), new(158f, 0.3f) };

    /// dent: where, as the bell sees it, and how hard. The first blow crushes the whole side it meets.
    public void Batter(Vector4 dent)
    {
        var at = new Vector3(dent.X, dent.Y, dent.Z);
        if (dents == null)
        {
            dents = new Dents(body, -3f, -1f);
            for (int i = 0; i < body.Mesh.GetSurfaceCount(); i++) body.SetSurfaceOverrideMaterial(i, null); // they have moved into its own mesh
            foreach (Vector2 off in crush)
            {
                Vector3 beside = Mathx.Yaw(off.X) * at;
                dents.Beat(beside with { Y = Mathf.Clamp(beside.Y + off.Y, Lip, -3f) }, 1f, false);
            }
            World.Instance.Fresh = false;
        }
        taken += Mathf.Max(0.05f, dent.W);
        dents.Beat(at, dent.W);
    }

    // ---------- voice ----------

    /// from: where the blow came from. at: where it met the bronze, as the bell sees it. force: 1 for a heavy one. calls: something answers.
    public void Ring(Vector3 from, Vector3 at, float force, bool calls)
    {
        Vector3 struck = swing.ToGlobal(at * Arena.Larger);
        Vector3 away = (GlobalPosition - from).Flat().Normalized();
        speed = Mathx.Clamp(speed + new Vector2(away.X, away.Z) * (Push * force), Widest);
        tremble = Mathf.Max(tremble, force);
        heat = Mathf.Max(heat, calls ? 1f : 0.35f * force);
        if (calls)
        {
            calling = true;
            Sfx.Play(Sound.Bell, struck, 1f, 0.9f);
            Sfx.Play(Sound.Scrap, struck, 0.45f, 0.7f); // something in it gives way
        }
        else if (Broken) Sfx.Play(Sound.Scrap, struck, 0.55f + 0.45f * force, Mathx.Lerp(0.85f, 1.05f, Worn));
        else Sfx.Play(Sound.Bell, struck, 0.3f * force, 1.05f); // another warlord is about: it keeps its voice
        Sfx.Play(force > 0.9f ? Sound.HeavyHit : Sound.Hit, struck, 0.6f);
        Sparks.Burst(struck, -away + Vector3.Up * 0.2f, force);
        if (!calls) return;
        echo = 1.5f;
        Wave(1f);
    }

    /// Dust driven off the step all around.
    void Wave(float force)
    {
        for (int i = 0; i < 10; i++) Dust.Burst(GlobalPosition + Mathx.Way(i * 36f) * (6f * Arena.Larger) + Vector3.Up * 0.05f, force);
        PlayerCamera.Instance?.Kick(0.4f * force);
    }

    public override void _Process(double delta)
    {
        float dt = Mathf.Min((float)delta, 0.05f);
        Director director = Director.Instance;
        bool called = calling &= director is { Called: true };

        // It swings back, and all that comes is a rattle.
        if (echo > 0f && (echo -= dt) <= 0f)
        {
            Sfx.Play(Sound.Scrap, GlobalPosition + Vector3.Up * 4f, 0.6f, 0.8f);
            tremble = 0.7f;
            Wave(0.6f);
        }

        speed -= (lean * (Pace * Pace) + speed * (2f * Damping * Pace)) * dt;
        lean += speed * dt;
        tremble = Mathf.MoveToward(tremble, 0f, dt * 0.8f);
        Vector2 shown = lean + new Vector2(Mathf.Sin(Clock.Now * 61f), Mathf.Cos(Clock.Now * 53f)) * (0.0022f * (1f + 3f * Worn) * tremble * tremble); // scrap shakes where bronze only hums
        float angle = shown.Length();
        // The lip, far below the hinge, moves the way of the blow.
        swing.GlobalBasis = new Basis(angle > 1e-5f ? Mathx.Turn(angle * Mathx.Deg, Mathx.Cross(new Vector3(shown.X, 0f, shown.Y), Vector3.Up)) : Quaternion.Identity) * GlobalBasis;

        // The crack smoulders while the bell waits for a blow, and flares when it gets one.
        float waiting = Broken ? 0f : director is { BellWaits: true } ? 0.3f + 0.22f * Mathf.Sin(Clock.Now * 1.7f) : 0.06f;
        heat = Mathf.MoveToward(heat, called ? 0.8f : 0f, dt * 0.45f);
        if (bronze != null) bronze.EmissionEnergyMultiplier = 9f * Mathf.Max(waiting, heat);

        // Every flame cowers until it stands in the gate.
        float goal = called ? 0.16f : 1f;
        if (dark == goal || arena == null) return;
        dark = Mathf.MoveToward(dark, goal, dt * (called ? 1.6f : 0.9f));
        foreach (FireLight fire in arena.Fires) fire.Dim = dark;
    }
}
