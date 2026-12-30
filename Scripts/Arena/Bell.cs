using Godot;

namespace Unblessed;

/// The great bell in the middle of an arena. A blow against it calls the warlord. Until that one is slain it keeps still,
/// and afterwards it waits for the next blow. Director decides that; this swings, sounds and glows, on every machine alike.
public sealed partial class Bell : StaticBody3D
{
    /// How far from its middle a blade meets bronze, while the bell has the size it was cast in.
    const float Wide = 1.75f;
    const float Pace = 1.2f, Damping = 0.05f; // of the swing: radians per second, and how soon it comes to rest
    const float Push = 0.33f, Widest = 0.35f; // radians per second a heavy blow gives it, and the most it can have. So much bronze moves far, but never fast

    Node3D swing;
    BaseMaterial3D bronze;
    Arena arena;
    Vector2 lean, speed; // how far it hangs out of the plumb, along x and z
    float tremble, heat, dark = 1f, echo;

    /// What a blade can ring.
    public Capsule Bronze => new(swing.ToGlobal(Vector3.Down * 7.75f * Arena.Larger), swing.ToGlobal(Vector3.Down * 4.35f * Arena.Larger), (Wide - 0.05f) * Arena.Larger);

    public void Settle(Arena mine) => arena = mine;

    public override void _Ready()
    {
        swing = GetNode<Node3D>("Swing");
        bronze = GD.Load<BaseMaterial3D>("res://Art/Ruins/Materials/BellBronze.tres");
    }

    /// from: where the blow came from. struck: where it met the bronze. force: 1 for a heavy one. calls: something answers.
    public void Ring(Vector3 from, Vector3 struck, float force, bool calls)
    {
        Vector3 away = (GlobalPosition - from).Flat().Normalized();
        speed = Mathx.Clamp(speed + new Vector2(away.X, away.Z) * (Push * force), Widest);
        tremble = Mathf.Max(tremble, force);
        heat = Mathf.Max(heat, calls ? 1f : 0.35f * force);
        if (calls)
        {
            Sfx.Play(Sound.Bell, struck, 1f, 0.9f);
            Sfx.Play(Sound.Scrap, struck, 0.45f, 0.7f); // something in it gives way
        }
        else Sfx.Play(Sound.Bell, struck, 0.3f * force, 1.05f);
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
        bool called = director is { Called: true };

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
        Vector2 shown = lean + new Vector2(Mathf.Sin(Clock.Now * 61f), Mathf.Cos(Clock.Now * 53f)) * (0.0022f * tremble * tremble);
        float angle = shown.Length();
        // The lip, far below the hinge, moves the way of the blow.
        swing.Quaternion = angle > 1e-5f ? Mathx.Turn(angle * Mathx.Deg, Mathx.Cross(new Vector3(shown.X, 0f, shown.Y), Vector3.Up)) : Quaternion.Identity;

        // The crack smoulders while the bell waits for a blow, and flares when it gets one.
        float waiting = director is { BellWaits: true } ? 0.3f + 0.22f * Mathf.Sin(Clock.Now * 1.7f) : 0.06f;
        heat = Mathf.MoveToward(heat, called ? 0.8f : 0f, dt * 0.45f);
        bronze.EmissionEnergyMultiplier = 9f * Mathf.Max(waiting, heat);

        // Every flame cowers until it stands in the gate.
        float goal = called ? 0.16f : 1f;
        if (dark == goal || arena == null) return;
        dark = Mathf.MoveToward(dark, goal, dt * (called ? 1.6f : 0.9f));
        foreach (FireLight fire in arena.Fires) fire.Dim = dark;
    }
}
