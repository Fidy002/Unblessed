using System;
using Godot;

namespace Unblessed;

/// An iron arm on a post, beside a portcullis. Whoever stands before it pulls it down, and there it stays. Its Portcullis says when;
/// here is only what is seen and heard of it.
public sealed partial class Lever : StaticBody3D
{
    const float Up = -60f, Down = 15f; // degrees
    const float Stiff = 85f, Damped = 15f; // of the pull: it gathers, falls, and settles without a stop in between
    const float Before = 0.95f, Beside = 0.17f; // metres from which his left hand reaches it all the way

    Node3D arm, grip;
    float angle = Up, pace;
    Action struck;

    /// Where he stands to pull it.
    public Vector3 Stand => GlobalPosition + GlobalBasis.Z.Flat().Normalized() * Before + Mathx.Cross(Vector3.Up, Way) * Beside;
    /// And the way he looks then.
    public Vector3 Way => -GlobalBasis.Z.Flat().Normalized();
    /// Where his hand is, as the arm lies now.
    public Vector3 Grip => grip.GlobalPosition;

    public override void _Ready()
    {
        arm = GetNode<Node3D>("Arm");
        grip = GetNode<Node3D>("Arm/Grip");
        SetProcess(false);
    }

    /// done: called as soon as it has come down.
    public void Fall(Action done = null)
    {
        struck = done;
        SetProcess(true);
        Sfx.Play(Sound.ChainMove, arm.GlobalPosition, 0.7f, 0.6f);
    }

    /// It was pulled before this machine came along.
    public void Lie()
    {
        angle = Down;
        arm.RotationDegrees = Vector3.Right * angle;
    }

    public override void _Process(double delta)
    {
        for (float left = Mathf.Min(Clock.Delta, 0.1f); left > 0f; left -= 1f / 120f)
        {
            float dt = Mathf.Min(left, 1f / 120f);
            pace += ((Down - angle) * Stiff - pace * Damped) * dt;
            pace = Mathf.Min(pace, 170f); // it is heavy, and he has to work for it
            angle += pace * dt;
        }
        if (struck != null && angle > Down - 4f)
        {
            Sfx.Play(Sound.Block, arm.GlobalPosition, 0.6f, 0.55f);
            struck();
            struck = null;
        }
        if (Mathf.Abs(Down - angle) < 0.05f && Mathf.Abs(pace) < 0.5f) { angle = Down; SetProcess(false); }
        arm.RotationDegrees = Vector3.Right * angle;
    }
}
