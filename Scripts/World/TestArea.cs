using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace Unblessed;

/// A small place to try things out in, instead of the island: no World, no arenas, nothing that has to be raised first. All of it stands in
/// Scenes/TestArea.tscn and can be moved about there: Start is where he begins, Sandbag where that hangs, Open the middle of the free ground,
/// where the boss comes. The blue arrow of each says which way it looks. It is an arena large enough for the largest and for those that fly, and behind its
/// gate a yard with the sandbag and things to climb. All of it is put together from the pieces in Scenes/Blocks, on a grid of 4 metres, see Tools/build_blocks.py.
/// What can be done here is up to TrainingGround and BossLab, which are both in the scene. Started with "-- --test", or by itself from the editor.
public sealed partial class TestArea : Node3D
{
    public static TestArea Instance { get; private set; }

    public override void _EnterTree() => Instance = this;
    public override void _ExitTree() { if (Instance == this) Instance = null; }

    public override void _Ready()
    {
        Pillars.Forget(); // those of the last land
        foreach (Node piece in GetTree().GetNodesInGroup(Pillars.Group)) if (piece is Node3D stands) Pillars.Add(stands);
        if (!Loading.Runs) Loading.Behind(Begin);
    }

    /// He comes in. Foes are only read once they are called, see BossLab.
    public static IEnumerable<Task> Begin()
    {
        Hazards.Prepare();
        yield return null;
        Loading.Still(false);
        Session.Instance.Alone();
    }

    (Vector3 at, float yaw) Place(string marker)
    {
        var node = GetNode<Node3D>(marker);
        return (node.GlobalPosition, Mathx.YawOf((node.GlobalBasis * Mathx.Ahead).Flat()));
    }

    public (Vector3 at, float yaw) Start => Place("Start");
    public (Vector3 at, float yaw) Sandbag => Place("Sandbag");
    public Vector3 Middle => Place("Open").at;

    /// As it was in the beginning: no foes, no blood, and he stands at the start.
    public static void Reset()
    {
        Director.Instance.Clear();
        Stage.Clear();
        Player.Local?.StartOver();
    }
}
