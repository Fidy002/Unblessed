using System;
using Godot;

namespace Unblessed;

/// How he pulls a lever: his left hand takes hold of it and goes down with it.
public sealed partial class HeroRig
{
    const string Pulls = "Interact";
    const float Takes = 0.15f, LetsGo = 1.25f; // seconds

    Func<Vector3> lever;
    float hauls, haulsPace;

    /// where: the grip, wherever the lever has it now.
    public void Pull(float seconds, Func<Vector3> where)
    {
        lever = where;
        Begin(Pulls, 0.25f, 1.6f, seconds, 0.25f);
    }

    void Haul(float dt)
    {
        bool on = actionClip == Pulls && actionTime > Takes && actionTime < LetsGo;
        hauls = Mathx.Damp(hauls, on ? 1f : 0f, ref haulsPace, on ? 0.09f : 0.14f, dt);
        if (hauls < 0.002f || lever == null) return;
        Vector3 goal = lever(), right = Mathx.Yaw(facing) * Mathx.Right;
        // The lower it comes the more of his weight is on it.
        chest.Rotation = Mathx.Turn(hauls * Mathx.Lerp(-3f, 15f, Mathx.Inverse(1.6f, 0.95f, goal.Y - at.Y)), right) * chest.Rotation;
        Limb arm = limbs[0];
        TwoBone.Bend(arm.Upper, arm.Lower, arm.End, goal, Vector3.Down - right * 0.6f, hauls);
    }
}
