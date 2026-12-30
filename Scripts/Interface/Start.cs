using Godot;

namespace Unblessed;

/// The first there is of the game: nothing but the loading screen, which fetches all the rest.
public sealed partial class Start : Node
{
    public override void _Ready()
    {
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--classes") >= 0) Loading.Classes();
        else Loading.Title();
    }
}
