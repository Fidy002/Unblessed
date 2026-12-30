using Godot;

namespace Unblessed;

/// The training ground, and what lies behind the title: a small place to try things out in, instead of the island: no World, no arenas, nothing that has to be raised first. All of it stands in
/// Scenes/TestArea.tscn and can be moved about there: Start is where he begins, Sandbag where that hangs, Open the middle of the free ground,
/// where the boss comes. The blue arrow of each says which way it looks. It is an arena large enough for the largest and for those that fly, and behind its
/// gate a yard with the sandbag and things to climb. All of it is put together from the pieces in Scenes/Blocks, on a grid of 4 metres, see Tools/build_blocks.py.
/// What can be done here is up to TrainingGround and BossLab, which are both in the scene. Started with "-- --training", or by itself from the editor.
/// Guests play on the same one; foes are called by the host.
public sealed partial class TestArea : Node3D
{
    public static TestArea Instance { get; private set; }

    public override void _EnterTree() => Instance = this;
    public override void _ExitTree() { if (Instance == this) Instance = null; }

    /// It is shown in plain blocks.
    public bool Drafted { get; private set; }

    public override void _Ready()
    {
        Drafted = Draft.On;
        if (!Drafted) Clad(GetNode("Land"), "");
        Pillars.Forget(); // those of the last land
        foreach (Node piece in GetTree().GetNodesInGroup(Pillars.Group)) if (piece is Node3D stands) Pillars.Add(stands);
        if (!Loading.Runs) Loading.Training(Session.Instance.Alone);
    }

    /// There are only blocks here, so they get the stone of the ruins laid over them. piece: which one this belongs to.
    static void Clad(Node node, string piece)
    {
        if (node.SceneFilePath.StartsWith("res://Scenes/Blocks/")) piece = node.Name;
        if (node is MeshInstance3D mesh)
            mesh.MaterialOverride = GD.Load<Material>("res://Art/Ruins/Materials/" + (piece == "" || piece.StartsWith("Floor") || piece.StartsWith("Sill") ? "PavingAround" : piece.StartsWith("Boulder") ? "RockAround" : "MasonryAround") + ".tres");
        foreach (Node child in node.GetChildren()) Clad(child, piece);
    }

    (Vector3 at, float yaw) Place(string marker)
    {
        var node = GetNode<Node3D>(marker);
        return (node.GlobalPosition, Mathx.YawOf((node.GlobalBasis * Mathx.Ahead).Flat()));
    }

    /// Side by side, the first in the middle.
    public (Vector3 at, float yaw) StartOf(int number)
    {
        (Vector3 at, float yaw) = Place("Start");
        return (at + Mathx.Way(yaw + 90f) * (number switch { 1 => 2f, 2 => -2f, 3 => 4f, _ => 0f }), yaw);
    }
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
