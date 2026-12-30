using System;
using Godot;

namespace Unblessed;

/// The first thing one sees, and what the menu button opens in the middle of a game.
/// Started with "-- --alone", "-- --host" or "-- --join=address" the game goes straight on; with "--hunt" the bell has already rung.
public sealed partial class Title : Control
{
    const string Remembered = "user://join.txt";
    static bool started;

    public static bool Open { get; private set; }
    /// Why he is back here. Empty: he wanted to.
    public static string Why { get; set; } = "";

    [Export] public Font Letters;

    VBoxContainer first, pause;
    LineEdit address;
    Label word, name;
    float shown = 1f;

    public override void _Ready()
    {
        Theme = Look();
        var side = new VBoxContainer { Position = new Vector2(150f, 250f), CustomMinimumSize = new Vector2(520f, 0f) };
        side.AddThemeConstantOverride("separation", 26);
        AddChild(side);
        side.AddChild(name = new Label { Text = "The Unblessed" });
        name.AddThemeFontSizeOverride("font_size", 104);
        side.AddChild(first = Column());
        Choice(first, "Alone", Session.Instance.Alone);
        Choice(first, "Host", () => Session.Instance.Host());
        Choice(first, "Join", Join);
        first.AddChild(address = new LineEdit { Text = FileAccess.FileExists(Remembered) ? FileAccess.GetFileAsString(Remembered) : "127.0.0.1", CustomMinimumSize = new Vector2(360f, 0f), SizeFlagsHorizontal = SizeFlags.ShrinkBegin });
        address.TextSubmitted += _ => Join();
        Choice(first, "Quit", () => GetTree().Quit());
        side.AddChild(pause = Column());
        Choice(pause, "Continue", () => Show(false));
        Choice(pause, "Leave", () => Session.Instance.Leave());
        side.AddChild(word = new Label { Text = Why });
        Why = "";
        Session.Instance.Changed += Changed;
        Show(true);
        if (started) return;
        started = true;
        CallDeferred(MethodName.Orders);
    }

    public override void _ExitTree() => Session.Instance.Changed -= Changed;

    void Orders()
    {
        foreach (string order in OS.GetCmdlineUserArgs())
        {
            if (order == "--alone") Session.Instance.Alone();
            else if (order == "--host") Session.Instance.Host();
            else if (order.StartsWith("--join")) { if (order.Contains('=')) address.Text = order[(order.IndexOf('=') + 1)..]; Join(); }
            else if (order == "--hunt") Director.Instance.StrikeBell(Vector3.Zero, Arena.Current.Bell.Bronze.A, true);
        }
    }

    void Join()
    {
        using (FileAccess file = FileAccess.Open(Remembered, FileAccess.ModeFlags.Write)) file?.StoreString(address.Text.Trim());
        word.Text = "...";
        Session.Instance.Join(address.Text);
    }

    void Changed(string why)
    {
        word.Text = why;
        if (Session.Instance.Runs) Show(false);
    }

    void Show(bool open)
    {
        Open = open;
        first.Visible = !Session.Instance.Runs;
        pause.Visible = Session.Instance.Runs;
        name.Visible = !Session.Instance.Runs;
        MouseFilter = open ? MouseFilterEnum.Stop : MouseFilterEnum.Ignore;
        Input.MouseMode = open ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured;
        if (open) ((Control)(Session.Instance.Runs ? pause : first).GetChild(0)).CallDeferred(Control.MethodName.GrabFocus);
        else GetViewport().GuiReleaseFocus();
    }

    public override void _Process(double delta)
    {
        shown = Mathf.MoveToward(shown, Open ? 1f : 0f, (float)delta * 5f);
        Modulate = new Color(1f, 1f, 1f, shown);
        Visible = shown > 0f;
        if (Session.Instance.Runs && Input.IsActionJustPressed("menu")) Show(!Open);
    }

    static VBoxContainer Column()
    {
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 10);
        return column;
    }

    static void Choice(Container into, string text, Action does)
    {
        var button = new Button { Text = text, Flat = true, Alignment = HorizontalAlignment.Left, SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
        button.Pressed += () => { Sfx.PlayFlat(Sound.Confirm, 0.6f); does(); };
        button.FocusEntered += () => Sfx.PlayFlat(Sound.Move, 0.35f);
        button.MouseEntered += () => button.GrabFocus();
        into.AddChild(button);
    }

    Theme Look()
    {
        var theme = new Theme { DefaultFont = Letters, DefaultFontSize = 44 };
        var still = new Color(0.72f, 0.67f, 0.58f);
        var lit = new Color(1f, 0.9f, 0.7f);
        theme.SetColor("font_color", "Button", still);
        foreach (string state in new[] { "font_focus_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color" }) theme.SetColor(state, "Button", lit);
        foreach (string state in new[] { "normal", "hover", "pressed", "focus" }) theme.SetStylebox(state, "Button", new StyleBoxEmpty());
        theme.SetColor("font_color", "Label", new Color(0.9f, 0.85f, 0.75f));
        theme.SetColor("font_shadow_color", "Label", new Color(0f, 0f, 0f, 0.5f));
        theme.SetFontSize("font_size", "LineEdit", 32);
        theme.SetColor("font_color", "LineEdit", still);
        var line = new StyleBoxFlat { BgColor = new Color(0f, 0f, 0f, 0.35f), BorderColor = still with { A = 0.5f }, BorderWidthBottom = 1, ContentMarginLeft = 10f, ContentMarginRight = 10f };
        theme.SetStylebox("normal", "LineEdit", line);
        theme.SetStylebox("focus", "LineEdit", new StyleBoxFlat { DrawCenter = false, BorderColor = lit, BorderWidthBottom = 2 });
        return theme;
    }
}
