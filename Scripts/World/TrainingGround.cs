using Godot;

namespace Unblessed;

/// A place to try out blows, weapons and elements in peace: the test area, and in it a sandbag that takes everything.
/// Whoever stands still for a moment is whole again and has all he needs. It is part of Scenes/TestArea.tscn.
public sealed partial class TrainingGround : Node
{
    const float Breathes = 1.5f; // seconds

    float calm, fallen;
    bool hung;

    public override void _EnterTree() => Director.Practice = true;
    public override void _ExitTree() => Director.Practice = false;

    public override void _Process(double delta)
    {
        if (Player.Local is not Player me || !Session.Instance.Runs) return;
        float dt = Clock.Delta;
        if (!hung && Multiplayer.IsServer())
        {
            hung = true;
            (Vector3 at, float yaw) = TestArea.Instance.Sandbag;
            Director.Instance.Hang(at, yaw);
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
}
