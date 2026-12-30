using Godot;

namespace Unblessed;

/// A bell sunk into the ground with its mouth up. It still has its voice, and whoever steps on it is thrown by it.
/// The embers that rise from it fly exactly the way he will. Every machine sees for itself who steps on it;
/// only the one that moves the player also throws him.
public sealed partial class JumpPad : Node3D
{
    const float Stiff = 260f, Damped = 13f; // of the spring it stands on
    const float Again = 0.45f; // seconds
    const float Seen = 150f; // metres

    /// Metres per second.
    public Vector3 Throw { get; set; }

    Node3D cup;
    MeshInstance3D glow;
    BaseMaterial3D light;
    FireLight flame;
    GpuParticles3D embers;
    float sunk, speed, heat, wait, bright;

    public override void _Ready()
    {
        cup = GetNode<Node3D>("Cup");
        glow = GetNode<MeshInstance3D>("Cup/Glow");
        flame = GetNode<FireLight>("Light");
        embers = GetNode<GpuParticles3D>("Embers");
        light = (BaseMaterial3D)glow.GetActiveMaterial(0).Duplicate(); // every one of them glows for itself
        glow.SetSurfaceOverrideMaterial(0, light);
        bright = light.EmissionEnergyMultiplier;
        CallDeferred(MethodName.Aim); // by then it knows how far it throws
    }

    /// The embers take the same arc, for as long as it would take him to be almost down again.
    void Aim()
    {
        float seconds = Mathf.Max(0.5f, 1.7f * Throw.Y / Player.Gravity);
        var way = (ParticleProcessMaterial)embers.ProcessMaterial.Duplicate();
        way.Direction = GlobalBasis.Inverse() * Throw.Normalized();
        way.InitialVelocityMin = way.InitialVelocityMax = Throw.Length();
        way.Gravity = Vector3.Down * Player.Gravity;
        embers.ProcessMaterial = way;
        embers.Lifetime = seconds;
        embers.VisibilityAabb = new Aabb(new Vector3(-30f, -5f, -5f), new Vector3(60f, 60f, 70f));
    }

    public override void _Process(double delta)
    {
        float dt = Mathf.Min(Clock.Delta, 0.04f);
        wait -= dt;
        Vector3 here = GlobalPosition;
        foreach (Player player in Player.All)
        {
            Vector3 away = player.GlobalPosition - here;
            if (away.Y is < -0.6f or > 0.7f || away.X * away.X + away.Z * away.Z > Wilderness.PadRadius * Wilderness.PadRadius) continue;
            if (player == Player.Local ? player.Launch(Throw) : wait <= 0f && !player.IsDown) Ring();
        }
        bool near = PlayerCamera.Instance != null && PlayerCamera.Instance.GlobalPosition.DistanceSquaredTo(here) < Seen * Seen;
        embers.Emitting = near;
        if (!near) return;

        speed -= (sunk * Stiff + speed * Damped) * dt;
        sunk += speed * dt;
        cup.Position = Vector3.Up * sunk;
        heat = Mathf.MoveToward(heat, 0f, dt * 1.3f);
        light.EmissionEnergyMultiplier = bright * (0.75f + 0.2f * Mathf.Sin(Clock.Now * 1.9f + here.X) + 3f * heat * heat);
        flame.Dim = 1f + 3f * heat * heat;
    }

    void Ring()
    {
        if (wait > 0f) return;
        wait = Again;
        speed = -3.2f;
        heat = 1f;
        Vector3 at = GlobalPosition;
        Sfx.Play(Sound.Bell, at, 0.5f, 1.45f);
        Sfx.Play(Sound.HeavySwing, at, 0.6f, 0.75f);
        Dust.Burst(at, 1.4f);
        Sparks.Burst(at + Vector3.Up * 0.3f, Throw.Normalized(), 0.9f);
        if (Player.Local is Player me && me.GlobalPosition.DistanceSquaredTo(at) < 9f) PlayerCamera.Instance?.Kick(0.35f);
    }
}
