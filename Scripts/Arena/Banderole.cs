using Godot;

namespace Unblessed;

/// One of the slanting bands with the verse on them that a ban is made of. Its size and its letters are in the scene of the ban, how it
/// turns in the animation Turn there, how it goes in Animations/Ban/Fall.tres. It is never to lean more than 30 degrees.
public sealed partial class Banderole : Node3D
{
    /// Seconds it still holds after the ban is broken, so that they do not all go at once.
    [Export] public float After;

    AnimationPlayer fall;
    bool holds;
    float wait;

    public MeshInstance3D Loop { get; private set; }

    public override void _Ready()
    {
        Loop = GetNode<MeshInstance3D>("Loop");
        fall = GetNode<AnimationPlayer>("Falling");
        Visible = false;
    }

    /// quietly: it has not just been broken, it simply is not there.
    public void Set(bool burns, bool quietly)
    {
        if (burns == holds) return;
        holds = burns;
        wait = 0f;
        fall.Play("Fall");
        fall.Seek(0, true);
        fall.Pause();
        if (holds) Visible = true;
        else if (quietly) Visible = false;
        else wait = Mathf.Max(After, 0.001f);
    }

    public void Step(float dt)
    {
        if (holds || !Visible) return;
        if (wait > 0f) { if ((wait -= dt) <= 0f) fall.Play("Fall"); }
        else if (!fall.IsPlaying()) Visible = false;
    }
}
