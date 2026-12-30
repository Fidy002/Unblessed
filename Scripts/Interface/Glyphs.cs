using Godot;

namespace Unblessed;

/// What the player holds in his hands. Whatever was touched last decides which buttons are shown.
public static class Glyphs
{
    public enum Device { Xbox, PlayStation, Keyboard }

    public static Device Now { get; private set; }

    public static string Event => Now switch { Device.PlayStation => "\u25B3", Device.Keyboard => "E", _ => "Y" };

    public static void Heard(InputEvent now)
    {
        if (now is InputEventJoypadButton || now is InputEventJoypadMotion tilted && Mathf.Abs(tilted.AxisValue) > 0.3f)
        {
            string name = Input.GetJoyName(now.Device);
            bool sony = false;
            foreach (string word in new[] { "PS3", "PS4", "PS5", "Sony", "PlayStation", "DualShock", "DualSense" }) sony |= name.Contains(word, System.StringComparison.OrdinalIgnoreCase);
            Now = sony ? Device.PlayStation : Device.Xbox;
        }
        else if (now is InputEventKey or InputEventMouseButton || now is InputEventMouseMotion moved && moved.Relative.LengthSquared() > 9f) Now = Device.Keyboard;
    }
}

/// A held cross or stick counts again and again: at once, after a while, and then quickly.
public struct HeldStep
{
    const float First = 0.4f, Next = 0.12f; // seconds

    Vector2I held;
    float wait;

    /// Whether this step is one of the later ones.
    public bool Again { get; private set; }

    /// stick: y is down.
    public Vector2I Tick(Vector2 stick, float dt)
    {
        Vector2I now = stick.Length() < 0.5f ? Vector2I.Zero : Mathf.Abs(stick.X) > Mathf.Abs(stick.Y) + 0.01f ? new Vector2I(Mathf.Sign(stick.X), 0) : new Vector2I(0, Mathf.Sign(stick.Y));
        Again = now == held;
        if (!Again) { held = now; wait = First; return now; }
        wait -= dt;
        if (now == Vector2I.Zero || wait > 0f) return Vector2I.Zero;
        wait = Next;
        return now;
    }
}

/// All controllers together, as they are right now.
public static class Pads
{
    public static bool Down(JoyButton button)
    {
        foreach (int pad in Input.GetConnectedJoypads()) if (Input.IsJoyButtonPressed(pad, button)) return true;
        return false;
    }

    /// The cross, and the left stick if wanted. y is down.
    public static Vector2 Cross(bool stick)
    {
        var way = new Vector2((Down(JoyButton.DpadRight) ? 1f : 0f) - (Down(JoyButton.DpadLeft) ? 1f : 0f), (Down(JoyButton.DpadDown) ? 1f : 0f) - (Down(JoyButton.DpadUp) ? 1f : 0f));
        if (stick) foreach (int pad in Input.GetConnectedJoypads()) way += new Vector2(Input.GetJoyAxis(pad, JoyAxis.LeftX), Input.GetJoyAxis(pad, JoyAxis.LeftY));
        return way;
    }
}
