using Godot;

namespace Unblessed;

/// The first there is of the game: nothing but the loading screen, which fetches all the rest.
public sealed partial class Start : Node
{
    public override void _Ready() => Loading.Title();
}
