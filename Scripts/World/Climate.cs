using System;
using Godot;

namespace Unblessed;

/// Light and air of the biome the player is in. Every machine has its own.
public sealed partial class Climate : Node3D
{
    const float Every = 0.4f; // seconds
    const float Wide = 110f;  // metres from the light of one biome to that of the next
    const float Lag = 1.2f;   // seconds by which the light follows whoever runs or rides a bell across a border
    const float Least = 0.012f; // smaller changes than this are not worth a new sky

    /// One for each biome.
    [Export] public Mood[] Moods;
    /// What drifts in its air, likewise. May be missing.
    [Export] public PackedScene[] Drifts;

    readonly GpuParticles3D[] drifts = new GpuParticles3D[Biomes.Count];
    readonly float[] want = new float[Biomes.Count], share = new float[Biomes.Count], shown = new float[Biomes.Count];
    readonly Mood mixed = new();
    float wait;
    bool inside; // a player is there, so his place counts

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
        if (World.Instance?.Plan is not WorldPlan plan || Daylight.Instance == null) return;
        wait -= (float)delta;
        if (wait <= 0f)
        {
            wait = Every;
            bool was = inside;
            inside = Player.Local != null;
            if (!inside)
            {
                if (!was) return;
                Daylight.Instance.Here = null;
                foreach (GpuParticles3D drift in drifts) if (drift != null) drift.Emitting = false;
                return;
            }
            Vector3 at = Player.Local.GlobalPosition;
            plan.Shares(new Vector2(at.X, at.Z), Wide, want);
            if (!was)
            {
                want.CopyTo(share, 0);
                Mix();
                Daylight.Instance.Here = mixed;
            }
        }
        if (!inside) return;
        float most = 0f, follows = 1f - Mathf.Exp(-(float)delta / Lag);
        for (int i = 0; i < share.Length; i++)
        {
            share[i] += (want[i] - share[i]) * follows;
            most = Mathf.Max(most, Mathf.Abs(share[i] - shown[i]));
        }
        if (most < Least) return;
        Mix();
        Daylight.Instance.Again();
    }

    /// The light of every biome that has a share here, and what drifts in the air of each, as much as its share.
    void Mix()
    {
        float all = 0f;
        for (int i = 0; i < share.Length; i++)
        {
            shown[i] = share[i];
            if (share[i] >= 0.004f)
            {
                all += share[i];
                mixed.Mix(all == share[i] ? Moods[i] : mixed, Moods[i], share[i] / all);
            }
            if (drifts[i] == null) continue;
            drifts[i].Emitting = share[i] > 0.12f;
            drifts[i].AmountRatio = Mathf.Clamp(share[i], 0.05f, 1f);
        }
    }
}
