using Godot;

namespace Unblessed;

/// The first there is of the game: nothing but the loading screen, which fetches all the rest.
public sealed partial class Start : Node
{
    public override void _Ready()
    {
        string[] asked = OS.GetCmdlineUserArgs();
        if (System.Array.IndexOf(asked, "--test") >= 0) Loading.Test();
        else if (System.Array.IndexOf(asked, "--classes") >= 0) Loading.Classes();
        else Loading.Title();
    }
}
