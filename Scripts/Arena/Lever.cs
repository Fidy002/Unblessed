using System;
using Godot;

namespace Unblessed;

/// An iron arm on a post, beside a portcullis. Whoever stands before it pulls it down, and there it stays. Its Portcullis says when;
/// here is only what is seen and heard of it. How it falls is the movement Fall in its scene.
public sealed partial class Lever : StaticBody3D
{
    const float Before = 0.95f, Beside = 0.17f; // metres from which his left hand reaches it all the way

    Node3D arm, grip;
    AnimationPlayer moves;
    double down; // seconds until it has come down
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
        moves = GetNode<AnimationPlayer>("Animations");
        Animation fall = moves.GetAnimation("Fall");
        down = fall.HasMarker("down") ? fall.GetMarkerTime("down") : fall.Length;
        SetProcess(false);
    }

    /// done: called as soon as it has come down.
    public void Fall(Action done = null)
    {
        struck = done;
        moves.Play("Fall");
        SetProcess(true);
        Sfx.Play(Sound.ChainMove, arm.GlobalPosition, 0.7f, 0.6f);
    }

    /// It was pulled before this machine came along.
    public void Lie()
    {
        moves.AssignedAnimation = "Fall";
        moves.Seek(moves.CurrentAnimationLength, true);
    }

    public override void _Process(double delta)
    {
        moves.Advance(Clock.Delta);
        bool falls = moves.IsPlaying();
        if (struck != null && (!falls || moves.CurrentAnimationPosition >= down))
        {
            Sfx.Play(Sound.Block, arm.GlobalPosition, 0.6f, 0.55f);
            struck();
            struck = null;
        }
        if (!falls) SetProcess(false);
    }
}
