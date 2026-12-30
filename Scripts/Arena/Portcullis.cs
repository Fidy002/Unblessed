using Godot;

namespace Unblessed;

/// The grille in the gate of an arena, with a lever on either side of the wall. One pull at either of them raises it for the rest of the hunt,
/// so nobody is ever shut in or out. Director decides that; this moves and sounds, on every machine alike. How it goes up is the movement Rise
/// in its scene. More than 4 metres, and it would stick out of the wall.
public sealed partial class Portcullis : Node3D
{
    const float Notch = 0.32f; // metres from one tooth of the winch to the next
    const float Reach = 1.6f, Heard = 45f; // metres

    /// The number of its arena, by which the host knows it.
    public int Number { get; set; }
    /// It has been raised, or is on its way up.
    public bool Open { get; private set; }

    Node3D grille;
    Lever[] levers;
    AnimationPlayer moves;
    float Up => grille.Position.Y;

    /// The lever he can pull from here, or null.
    public static Lever Near(Vector3 at) => Beside(at) is { Open: false } gate ? gate.Closest(at, Reach) : null;
    /// The one he is pulling right now, even if it has come down already.
    public static Lever Pulled(Vector3 at) => Beside(at)?.Closest(at, 2f * Reach);

    static Portcullis Beside(Vector3 at) => Arena.Nearest(at)?.Gate;

    Lever Closest(Vector3 at, float within)
    {
        Lever best = null;
        foreach (Lever lever in levers)
        {
            float far = lever.Stand.DistanceTo(at);
            if (far < within) (best, within) = (lever, far);
        }
        return best;
    }

    public override void _Ready()
    {
        grille = GetNode<Node3D>("Grille");
        moves = GetNode<AnimationPlayer>("Animations");
        levers = new[] { GetNode<Lever>("LeverInside"), GetNode<Lever>("LeverOutside") };
        SetProcess(false);
    }

    /// seen: false for one that was raised before this machine came along.
    public void Raise(bool seen = true)
    {
        if (Open) return;
        Open = true;
        if (World.Instance != null) World.Instance.Fresh = false;
        if (!seen)
        {
            foreach (Lever lever in levers) lever.Lie();
            moves.AssignedAnimation = "Rise";
            moves.Seek(moves.CurrentAnimationLength, true);
            return;
        }
        // They hang on the same chain.
        levers[0].Fall(TearLoose);
        levers[1].Fall();
    }

    /// The middle of its foot.
    Vector3 Foot => ToGlobal(new Vector3(0f, Up + 0.4f, -1.64f));

    void TearLoose()
    {
        moves.Play("Rise");
        SetProcess(true);
        Sfx.Play(Sound.Stomp, Foot, 0.8f, 0.7f);
        Sfx.Play(Sound.Scrap, Foot, 0.5f, 0.6f);
        for (int i = -3; i <= 3; i++) Dust.Burst(ToGlobal(new Vector3(i, 0.5f, -1.64f)), 0.35f);
        Shake(0.25f);
    }

    public override void _Process(double delta)
    {
        float before = Up;
        moves.Advance(Clock.Delta);
        if (Mathf.FloorToInt(Up / Notch) != Mathf.FloorToInt(before / Notch))
        {
            Vector3 winch = ToGlobal(new Vector3(0f, 9f, -1.64f));
            Sfx.Play(Sound.ChainMove, winch, 1f, 0.5f);
            Sfx.Play(Sound.Block, winch, 0.3f, 0.45f);
            Dust.Puff(ToGlobal(new Vector3(Chance.Range(-3f, 3f), 9f, -1.64f)), Vector3.Down * 0.6f, 0.5f);
        }
        if (moves.IsPlaying()) return;
        SetProcess(false);
        Sfx.Play(Sound.Stomp, Foot, 0.6f, 0.8f);
        Sfx.Play(Sound.ChainLand, Foot, 0.8f, 0.5f);
        Shake(0.15f);
    }

    void Shake(float force)
    {
        if (PlayerCamera.Instance is not PlayerCamera view) return;
        float near = 1f - view.GlobalPosition.DistanceTo(GlobalPosition) / Heard;
        if (near > 0f) view.Kick(force * near);
    }
}
