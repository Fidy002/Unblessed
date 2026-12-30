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

    /// The boss lab has the controls: the mouse is free, and of the controller only sticks, shoulders and triggers are his.
    public static bool Lent { get; set; }
    /// Only the cross belongs to the test area, as long as event is held.
    public static bool CrossLent { get; set; }
    static bool Taken(StringName action) => (Lent || CrossLent) && (action == "flask" || action == "mana_flask" || action == "item_left" || action == "item_right") || Spoils.Choosing && (action == "flask" || action == "mana_flask") || WorldMap.Open && (action == "strong" || action == "aim") || Lent && (action == "jump" || action == "dodge" || action == "skill"
        || Glyphs.Now == Glyphs.Device.Keyboard && (action == "light" || action == "guard"));

    /// False while something loads, a menu is open, a warlord makes its entrance or another window is in front.
    public bool Listens => focused && !Loading.Runs && !Title.Open && !Entrance.Runs;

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

    public bool Held(StringName action) => Listens && !Taken(action) && Input.IsActionPressed(action);
    public bool Pressed(StringName action) => Listens && !Taken(action) && Input.IsActionJustPressed(action);
    public bool Released(StringName action) => Listens && Input.IsActionJustReleased(action);

    /// Through a list, while there is one: -1 up, 1 down. Takes the buttons of the flasks for it, or the mouse wheel.
    public int Step()
    {
        int turned = Mathf.Sign(wheel);
        wheel = 0;
        if (!Listens) return 0;
        return Input.IsActionJustPressed("flask") ? -1 : Input.IsActionJustPressed("mana_flask") ? 1 : turned;
    }

    /// x: to the right, y: ahead.
    public Vector2 Move => Listens ? Input.GetVector("move_left", "move_right", "move_back", "move_forward") : Vector2.Zero;
    /// The large map takes the right stick for itself.
    Vector2 Stick => Listens && !WorldMap.Open ? Input.GetVector("look_left", "look_right", "look_down", "look_up") : Vector2.Zero;

    /// Degrees to turn in this picture.
    public Vector2 Look()
    {
        Vector2 stick = Stick, by = new Vector2(mouse.X, -mouse.Y) * MouseTurn;
        mouse = Vector2.Zero;
        // Gentle near the centre, fast at the rim.
        return (Listens && !WorldMap.Open ? by : Vector2.Zero) + new Vector2(stick.X * StickTurn, stick.Y * StickTilt) * (stick.Length() * Clock.Delta);
    }

    /// A short push of the right stick. x: 1 right, -1 left, to the next enemy; also the mouse wheel.
    /// y: 1 up, -1 down, to the head or the feet of this one; also two keys.
    public Vector2I Flick()
    {
        Vector2 stick = Stick;
        int turned = Lent || WorldMap.Open ? 0 : wheel;
        wheel = 0;
        bool far = stick.Length() > 0.75f, fresh = far && !flicked;
        flicked = far || flicked && stick.Length() > 0.35f;
        if (fresh) return Mathf.Abs(stick.X) >= Mathf.Abs(stick.Y) ? new Vector2I(Mathf.Sign(stick.X), 0) : new Vector2I(0, Mathf.Sign(stick.Y));
        if (Pressed("aim_up")) return new Vector2I(0, 1);
        if (Pressed("aim_down")) return new Vector2I(0, -1);
        return Listens ? new Vector2I(Mathf.Sign(turned), 0) : Vector2I.Zero;
    }
}
