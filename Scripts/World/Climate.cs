using System;
using Godot;

namespace Unblessed;

/// Light and air of the biome the player is in. Every machine has its own.
public sealed partial class Climate : Node3D
{
    const float Every = 0.4f; // seconds
    const float Sure = 0.62f; // this much of the ground has to belong to a biome before it takes over, so that nothing flickers on a border

    /// One for each biome.
    [Export] public Mood[] Moods;
    /// What drifts in its air, likewise. May be missing.
    [Export] public PackedScene[] Drifts;

    readonly GpuParticles3D[] drifts = new GpuParticles3D[Biomes.Count];
    float wait;
    int here = -1;

    public override void _Ready()
    {
        for (int i = 0; i < drifts.Length; i++)
            if (Drifts[i] != null) AddChild(drifts[i] = Drifts[i].Instantiate<GpuParticles3D>());
    }

    public override void _ExitTree()
    {
        if (IsInstanceValid(Daylight.Instance)) Daylight.Instance.Here = null;
    }

    public override void _Process(double delta)
    {
        if (GetViewport().GetCamera3D() is Camera3D eye) GlobalPosition = eye.GlobalPosition;
        wait -= (float)delta;
        if (wait > 0f || World.Instance?.Plan is not WorldPlan plan || Daylight.Instance == null) return;
        wait = Every;
        int now = -1;
        if (Player.Local is Player me)
        {
            Span<float> shares = stackalloc float[Biomes.Count];
            plan.Shares(new Vector2(me.GlobalPosition.X, me.GlobalPosition.Z), 30f, shares);
            now = here;
            for (int i = 0; i < shares.Length; i++) if (shares[i] >= Sure) now = i;
        }
        if (now == here) return;
        here = now;
        Daylight.Instance.Here = now < 0 ? null : Moods[now];
        for (int i = 0; i < drifts.Length; i++) if (drifts[i] != null) drifts[i].Emitting = i == now;
    }
}
