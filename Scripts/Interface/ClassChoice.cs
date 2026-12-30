using Godot;

namespace Unblessed;

/// Where a class will be chosen: all seven side by side, Scenes/ClassChoice.tscn. So far they can only be looked at. Each stands under Classes as
/// a scene of its own, see ClassFigure. Started with "-- --classes", by itself from the editor, or from the title in admin mode.
/// B or Esc goes back to the title.
public sealed partial class ClassChoice : Node3D
{
    public override void _Ready() => Trial.Mouse(Input.MouseModeEnum.Visible);

    public override void _Process(double delta)
    {
        if (!Loading.Runs && (Input.IsActionJustPressed("ui_cancel") || Input.IsActionJustPressed("menu"))) Loading.Title();
    }
}
