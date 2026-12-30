using Godot;

namespace Unblessed;

/// Controller first, laid out like Elden Ring Nightreign. Which button does what stands in the project settings, under Input Map.
/// Two games on one machine both hear the controller: only the one whose window is in front listens.
public sealed partial class PlayerInputs : Node
{
    const float StickTurn = 330f, StickTilt = 210f, MouseTurn = 0.17f; // camera speed: degrees per second, and per mouse step

    Vector2 mouse;
    int wheel;
    bool flicked, focused = true;

    /// He plays with a controller, not with mouse and keys.
    public bool Pad { get; private set; } = true;

    /// False while a menu is open, a warlord makes its entrance or another window is in front.
    public bool Listens => focused && !Title.Open && !Entrance.Runs;

    public override void _Ready() => focused = GetWindow().HasFocus();

    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusIn) focused = true;
        else if (what == NotificationApplicationFocusOut) focused = false;
    }

    public override void _Input(InputEvent now)
    {
        if (now is InputEventJoypadButton || now is InputEventJoypadMotion tilted && Mathf.Abs(tilted.AxisValue) > 0.3f) Pad = true;
        else if (now is InputEventKey or InputEventMouse) Pad = false;
    }

    public override void _UnhandledInput(InputEvent now)
    {
        if (now is InputEventMouseMotion moved && Input.MouseMode == Input.MouseModeEnum.Captured) mouse += moved.Relative;
        else if (now is InputEventMouseButton { Pressed: true } button) wheel += button.ButtonIndex == MouseButton.WheelUp ? -1 : button.ButtonIndex == MouseButton.WheelDown ? 1 : 0;
    }

    public bool Held(StringName action) => Listens && Input.IsActionPressed(action);
    public bool Pressed(StringName action) => Listens && Input.IsActionJustPressed(action);
    public bool Released(StringName action) => Listens && Input.IsActionJustReleased(action);

    /// x: to the right, y: ahead.
    public Vector2 Move => Listens ? Input.GetVector("move_left", "move_right", "move_back", "move_forward") : Vector2.Zero;
    Vector2 Stick => Listens ? Input.GetVector("look_left", "look_right", "look_down", "look_up") : Vector2.Zero;

    /// Degrees to turn in this picture.
    public Vector2 Look()
    {
        Vector2 stick = Stick, by = new Vector2(mouse.X, -mouse.Y) * MouseTurn;
        mouse = Vector2.Zero;
        // Gentle near the centre, fast at the rim.
        return (Listens ? by : Vector2.Zero) + new Vector2(stick.X * StickTurn, stick.Y * StickTilt) * (stick.Length() * Clock.Delta);
    }

    /// A short push of the right stick. x: 1 right, -1 left, to the next enemy; also the mouse wheel.
    /// y: 1 up, -1 down, to the head or the feet of this one.
    public Vector2I Flick()
    {
        Vector2 stick = Stick;
        int turned = wheel;
        wheel = 0;
        bool far = stick.Length() > 0.75f, fresh = far && !flicked;
        flicked = far || flicked && stick.Length() > 0.35f;
        if (fresh) return Mathf.Abs(stick.X) >= Mathf.Abs(stick.Y) ? new Vector2I(Mathf.Sign(stick.X), 0) : new Vector2I(0, Mathf.Sign(stick.Y));
        return Listens ? new Vector2I(0, -Mathf.Sign(turned)) : Vector2I.Zero;
    }
}
