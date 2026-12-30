using Godot;

namespace Unblessed;

/// What drifts in the air wherever one looks: ash and embers. It goes along with the eye, what already flies stays where it is.
public sealed partial class Air : Node3D
{
    public override void _Process(double delta)
    {
        if (GetViewport().GetCamera3D() is Camera3D eye) GlobalPosition = eye.GlobalPosition;
    }
}
