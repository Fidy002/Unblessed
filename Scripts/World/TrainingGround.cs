using Godot;

namespace Unblessed;

/// A place to try out blows, weapons and elements in peace: an arena without its guardian, or the test area, and in it a sandbag that takes everything.
/// Whoever stands still for a moment is whole again and has all he needs. The title makes one, for guests the Director does. Goes when the game ends.
public sealed partial class TrainingGround : Node
{
    const float Before = 3.4f, Breathes = 1.5f; // metres from the sandbag, seconds

    /// They are on it right now.
    public static bool Open { get; private set; }

    float here, calm, fallen;
    bool placed;

    public override void _EnterTree() => Open = Director.Practice = true;
    public override void _ExitTree() => Open = Director.Practice = false;

    public override void _Process(double delta)
    {
        if (Player.Local is not Player me || !Session.Instance.Runs) return;
        float dt = Clock.Delta;
        if (!placed && (here += dt) > 0.1f)
        {
            placed = true;
            Enter(me);
        }
        calm = me.Action == PlayerAction.Free ? calm + dt : 0f;
        if (calm > Breathes)
        {
            calm = 0f;
            me.Renew();
        }
        fallen = me.IsDown ? fallen + dt : 0f;
        if (fallen > 2f) me.Raise();
    }

    /// The sandbag hangs on the way into the first arena and looks at whoever comes in. The host hangs it up.
    void Enter(Player me)
    {
        if (TestArea.Instance is { } small) { Director.Instance.Hang(small.Sandbag.at, small.Sandbag.yaw); return; } // he stands where he should
        Arena arena = World.Instance.Arenas[0];
        Vector3 ahead = (arena.GlobalBasis * Mathx.Ahead).Flat().Normalized();
        Vector3 at = OnGround(arena.GlobalPosition - ahead * (12f * Arena.Larger));
        float yaw = Mathx.YawOf(-ahead), aside = me.Number switch { 1 => 40f, 2 => -40f, 3 => 80f, _ => 0f };
        if (Multiplayer.IsServer()) Director.Instance.Hang(at, yaw);
        me.Place(OnGround(at + Mathx.Way(yaw + aside) * Before) + Vector3.Up * 0.1f, yaw + aside + 180f);
    }

    static Vector3 OnGround(Vector3 at)
    {
        if (Floor.Under(at, 3f, 10f, out float ground)) at.Y = ground;
        return at;
    }
}
