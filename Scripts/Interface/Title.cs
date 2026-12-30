using System;
using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// The title screen and the menu in the middle of a game: pages of plain words over the ruin, made for a controller.
/// Started with "-- --alone", "-- --host" or "-- --join=address" the game goes straight on; with "--hunt" the bell has already rung.
/// "-- --test" and "-- --classes" do not even come here, see Start.
public sealed partial class Title : Control
{
    enum Page { Title, Together, Look, Pause, Controls }

    const string Remembered = "user://join.txt";
    const float Left = 150f, Drop = 140f; // the word in wax is taller than the plain headings
    const float Tight = 47f, Tighter = 42f; // from line to line on the title page, and with one more for the admin mode
    static bool started;

    /// He is in the menu, or still holds the button that closed it: that press is not meant for the game.
    public static bool Open { get; private set; }
    /// How much of the menu there is to see.
    public static float Shown { get; private set; } = 1f;
    /// Why he is back here. Empty: he wanted to.
    public static string Why { get; set; } = "";

    readonly Dictionary<Page, Control> pages = new();
    LineEdit address;
    WaxTitle wax;
    Control words; // over everything else
    Page page;
    bool wanted;
    MenuEntry change, leave; // on the page in the middle of a game
    MenuEntry test; // on the title page, only in admin mode
    string hint = "", status = "";
    HeldStep steps;

    public override void _Ready()
    {
        AddChild(wax = new WaxTitle { Position = new Vector2(Left - 40f, 12f), Size = new Vector2(880f, 440f) });
        foreach (Page one in Enum.GetValues<Page>())
        {
            var sheet = new Control { MouseFilter = MouseFilterEnum.Ignore };
            AddChild(pages[one] = sheet);
            sheet.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        }
        AddChild(words = new Control { MouseFilter = MouseFilterEnum.Ignore });
        words.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        words.Draw += Headings;

        Entry(Page.Title, 0, "Hunt alone", "Seven warlords, and no one to raise you.", Alone);
        Entry(Page.Title, 1, "Hunt together", "With friends, over the network.", () => Turn(Page.Together));
        if (Classes.On) Entry(Page.Title, 2, "Class choice", "", () => Turn(Page.Look));
        else Entry(Page.Title, 2, "Appearance", "Who you are, and what the others see of you.", () => Turn(Page.Look), () => Stash.Mine.AnyNew);
        Entry(Page.Title, 3, "Boss lab", "Call whichever warlord you like, as often as you like.", Lab);
        Entry(Page.Title, 4, "Training ground", "", Train);
        test = Entry(Page.Title, 5, "Test area", "A small place to try things out. It is there within seconds.", Loading.Test);
        Entry(Page.Title, 6, "Controls", "Every button, for whatever you hold.", () => Turn(Page.Controls));
        pages[Page.Title].AddChild(new MenuEntry { Words = "Language", Value = () => Tongue.Name, Does = Tongue.Next, Chosen = () => hint = "" });
        Entry(Page.Title, 8, "Quit", "The gods will not notice.", () => GetTree().Quit());

        Entry(Page.Together, 0, "Host a hunt", "Others join with your IP address. Port 7777 (UDP).", () => Host(false));
        Entry(Page.Together, 1, "Join a hunt", "Enter the host's address below first.", Join);
        pages[Page.Together].AddChild(address = Field());
        Entry(Page.Together, 3, "Host the training ground", "", () => Host(true));
        Entry(Page.Together, 4, "Back", "", Back);

        Entry(Page.Pause, 0, "Continue", "", () => Show(false));
        Entry(Page.Pause, 1, "Controls", "Every button, for whatever you hold.", () => Turn(Page.Controls));
        change = Entry(Page.Pause, 2, Classes.On ? "Class choice" : "Appearance", "", () => Turn(Page.Look));
        leave = Entry(Page.Pause, 2, "Leave the hunt", "", () => Session.Instance.Leave());

        Entry(Page.Controls, 0, "Back", "", Back);
        // Its place is under Appearance, as long as there is that.
        if (Classes.On) pages[Page.Controls].AddChild(new MenuEntry { Words = "Admin mode", Value = () => (Stash.Mine.Admin ? "yes" : "no").Told(), Does = () => Stash.Mine.SetAdmin(!Stash.Mine.Admin), Position = new Vector2(Left, RowTop(Page.Controls, 1)), Size = new Vector2(560f, 66f) });
        pages[Page.Controls].Draw += Table;

        status = Why;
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
            if (order == "--alone") Alone();
            else if (order == "--lab") Lab();
            else if (order == "--training") Train();
            else if (order == "--host-training") Host(true);
            else if (order == "--host") Host(false);
            else if (order.StartsWith("--join")) { if (order.Contains('=')) address.Text = order[(order.IndexOf('=') + 1)..]; Join(); }
            else if (order == "--hunt") Loading.Behind(() => Director.Instance.HuntAtOnce());
        }
    }

    // Every way into the game goes behind the loading screen.

    static void Alone() => Loading.Behind(Session.Instance.Alone);

    void Lab() => Loading.Behind(() =>
    {
        AddSibling(new BossLab());
        Session.Instance.Alone();
    });

    static void Train() => Loading.Behind(() =>
    {
        Director.Instance.AddSibling(new TrainingGround());
        Session.Instance.Alone();
    });

    static void Host(bool training)
    {
        if (Session.Instance.Open()) Loading.Behind(() =>
        {
            if (training) Director.Instance.AddSibling(new TrainingGround());
            Session.Instance.Host();
        });
    }

    void Join()
    {
        using (FileAccess file = FileAccess.Open(Remembered, FileAccess.ModeFlags.Write)) file?.StoreString(address.Text.Trim());
        status = "...";
        Session.Instance.Join(address.Text);
    }

    void Changed(string why)
    {
        status = why;
        if (Session.Instance.Runs) Show(false);
    }

    // ---------- pages ----------

    void Show(bool open)
    {
        wanted = open;
        MouseFilter = open ? MouseFilterEnum.Stop : MouseFilterEnum.Ignore;
        Trial.Mouse(open ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured);
        if (open) { Open = true; Turn(Home); }
        else GetViewport().GuiReleaseFocus();
    }

    static Page Home => Session.Instance.Runs ? Page.Pause : Page.Title;

    void Back() => Turn(Home);

    void Turn(Page next)
    {
        // The editor is built anew every time and costs nothing while nobody looks at it.
        foreach (Node old in pages[Page.Look].GetChildren()) old.QueueFree();
        if (page == Page.Look) Player.Local?.Redress(); // in the middle of practice
        page = next;
        change.Visible = Director.Practice;
        Arrange();
        leave.Position = new Vector2(Left, RowTop(Page.Pause, Director.Practice ? 3 : 2));
        foreach ((Page one, Control sheet) in pages) sheet.Visible = one == next;
        wax.Visible = next == Page.Title;
        hint = "";
        if (next == Page.Look)
        {
            Control editor = Classes.On ? new ClassPage() : new Appearance(Back);
            pages[Page.Look].AddChild(editor);
        }
        MenuItem.Hush();
        GetViewport().GuiReleaseFocus(); // the first entry of the page is picked next
    }

    /// The lines of the title page, one below the other. In admin mode there is one more.
    void Arrange()
    {
        test.Visible = Stash.Mine.Admin;
        float high = test.Visible ? Tighter : Tight, top = RowTop(Page.Title, 0);
        foreach (Node child in pages[Page.Title].GetChildren())
        {
            if (child is not MenuEntry { Visible: true } line) continue;
            (line.Position, line.Size) = (new Vector2(Left, top), new Vector2(560f, high - 6f));
            top += high;
        }
    }

    static Control First(Node under)
    {
        foreach (Node child in under.GetChildren())
        {
            if (child.IsQueuedForDeletion()) continue;
            if (child is Control { FocusMode: FocusModeEnum.All } found) return found;
            if (First(child) is { } deeper) return deeper;
        }
        return null;
    }

    public override void _Process(double delta)
    {
        if (!wanted && Open && !Input.IsActionPressed("ui_accept") && !Input.IsActionPressed("ui_cancel") && !Input.IsMouseButtonPressed(MouseButton.Left)) Open = false;
        Shown = Mathf.MoveToward(Shown, wanted ? 1f : 0f, Clock.Real * 5f);
        Modulate = new Color(1f, 1f, 1f, Shown);
        Visible = Shown > 0f;
        if (Loading.Runs) return;
        bool menu = Input.IsActionJustPressed("menu"), back = Input.IsActionJustPressed("ui_cancel");
        if (!wanted)
        {
            if (menu && Session.Instance.Runs && !Open) Show(true);
            return;
        }
        if ((menu || back) && !address.IsEditing())
        {
            if (page != Home) { Sfx.PlayFlat(Sound.Confirm); Back(); }
            else if (page == Page.Pause) { Show(false); return; }
        }
        Move();
        words.QueueRedraw();
    }

    /// A controller needs something chosen, or the menu cannot be reached. The engine itself takes only the first step of a held stick.
    void Move()
    {
        Control now = GetViewport().GuiGetFocusOwner();
        if (now == null || !now.IsVisibleInTree()) { First(pages[page])?.GrabFocus(); return; }
        Vector2I step = steps.Tick(Pads.Cross(true), Clock.Real);
        if (step == Vector2I.Zero || !steps.Again || now == address && address.IsEditing()) return;
        now.FindValidFocusNeighbor(step.Y < 0 ? Side.Top : step.Y > 0 ? Side.Bottom : step.X < 0 ? Side.Left : Side.Right)?.GrabFocus();
    }

    // ---------- pieces ----------

    static float Pitch(Page on) => on == Page.Title ? Tight : 72f; // the word in wax leaves less room
    static float RowTop(Page on, int row) => 400f + (on == Page.Title ? Drop : 0f) + row * Pitch(on);

    MenuEntry Entry(Page on, int row, string label, string description, Action does, Func<bool> fresh = null)
    {
        var entry = new MenuEntry { Words = label, Position = new Vector2(Left, RowTop(on, row)), Size = new Vector2(560f, Pitch(on) - 6f), Does = does, New = fresh, Chosen = () => hint = description };
        pages[on].AddChild(entry);
        return entry;
    }

    LineEdit Field()
    {
        var field = new LineEdit { Text = FileAccess.FileExists(Remembered) ? FileAccess.GetFileAsString(Remembered) : "127.0.0.1", Position = new Vector2(Left, 550f), Size = new Vector2(420f, 54f) };
        field.AddThemeFontOverride("font", Paint.Regular);
        field.AddThemeFontSizeOverride("font_size", 30);
        field.AddThemeColorOverride("font_color", Palette.Bone);
        field.AddThemeColorOverride("caret_color", Palette.Ember);
        field.AddThemeStyleboxOverride("normal", new StyleBoxFlat { BgColor = Palette.Shadow.Dim(0.9f), ContentMarginLeft = 16f, ContentMarginRight = 14f });
        field.AddThemeStyleboxOverride("focus", new StyleBoxFlat { BgColor = Palette.Ember.Dim(0.16f) });
        field.Draw += () => field.Rule(new Vector2(0f, 52f), 420f);
        field.TextSubmitted += _ => Join();
        field.GuiInput += now => { if (now is InputEventJoypadButton && now.IsActionPressed("ui_accept")) { field.AcceptEvent(); Join(); } };
        return field;
    }

    public override void _Draw() => DrawTextureRect(Paint.Fading, new Rect2(0f, 0f, 1300f, Size.Y), false, Palette.Shadow.Dark(0.45f, 0.93f));

    void Headings()
    {
        if (page == Page.Look && Classes.On) return; // the seven speak for themselves
        string title = page switch { Page.Pause => "RESPITE", Page.Together => "HUNT TOGETHER", Page.Controls => "CONTROLS", Page.Look => "APPEARANCE", _ => "" };
        string line = page switch
        {
            Page.Pause => Session.Instance.IsAlone ? "The dawn holds its breath." : "The hunt does not wait for you.",
            Page.Together => "No one kneels alone.",
            Page.Controls => "Laid out for a controller.",
            Page.Look => "The gods never looked at you. Somebody will.",
            _ => "The gods chose others."
        };
        float drop = page == Page.Title ? Drop : 0f;
        words.Words(title.Told(), new Rect2(Left - 5f, 85f, 1300f, 130f), 104, Palette.Bone);
        words.Words(line.Told(), new Rect2(Left, 256f + drop, 1000f, 44f), 32, Palette.Ember, font: Paint.Italic);
        words.Rule(new Vector2(Left, 338f + drop), 620f);
        words.Words(hint.Told(), new Rect2(Left, words.Size.Y - 150f, 1000f, 40f), 26, Palette.Bone, HorizontalAlignment.Left, VerticalAlignment.Bottom);
        words.Words(status.Told(), new Rect2(Left, words.Size.Y - 104f, 1400f, 40f), 26, Palette.Ember, HorizontalAlignment.Left, VerticalAlignment.Bottom);
    }

    static readonly string[][] buttons =
    {
        new[] { "Light attack", "RB", "R1", "Left mouse" },
        new[] { "Strong attack, hold to charge", "RT", "R2", "F" },
        new[] { "Guard", "LB", "L1", "Right mouse" },
        new[] { "Aim", "Hold LT", "Hold L2", "Hold Left Alt" },
        new[] { "Weapon skill", "X", "\u25A1", "C" },
        new[] { "Defiance", "Y + X", "\u25B3 + \u25A1", "E + C" },
        new[] { "Ultimate art", "Y + RT", "\u25B3 + R2", "E + F" },
        new[] { "Two-hand", "Y + RB", "\u25B3 + R1", "E + Left mouse" },
        new[] { "Element of the blade", "Y + LB", "\u25B3 + L1", "E + Right mouse" },
        new[] { "Roll, hold to sprint", "B", "\u25CB", "Left Shift" },
        new[] { "Sprint", "Left stick", "L3", "Left Ctrl" },
        new[] { "Jump, again on a wall", "A", "\u2715", "Space" },
        new[] { "Climb a wall", "Hold A + left stick", "Hold \u2715 + left stick", "Hold Space + WASD" },
        new[] { "Health / mana flask", "D-pad up / down", "D-pad up / down", "R / V" },
        new[] { "Interact", "Y", "\u25B3", "E" },
        new[] { "Map", "View", "Share", "M" },
        new[] { "Zoom / move the map", "RT, LT / right stick", "R2, L2 / right stick", "Wheel / mouse" },
        new[] { "Lock-on off / on", "Press right stick", "R3", "Q" },
        new[] { "Next enemy", "R stick left / right", "R stick left / right", "Mouse wheel" },
        new[] { "Aim at head / feet", "R stick up / down", "R stick up / down", "T / G" },
        new[] { "Ember Oil / Grave Salt", "D-pad left / right", "D-pad left / right", "1 / 2" }
    };
    static readonly string[] heads = { "", "Xbox", "PlayStation", "Keyboard" };
    static readonly float[] columns = { 34f, 440f, 650f, 860f };

    void Table()
    {
        const float wide = 1090f, line = 37f;
        Control on = pages[Page.Controls];
        var corner = new Vector2(on.Size.X - 70f - wide, 180f);
        on.DrawRect(new Rect2(corner, wide, 90f + buttons.Length * line), Palette.Shadow.Dark(0.5f, 0.88f));
        for (int c = 0; c < columns.Length; c++)
        {
            on.Words(heads[c].Told(), new Rect2(corner + new Vector2(columns[c], 14f), 220f, 36f), 24, Palette.Ember);
            for (int r = 0; r < buttons.Length; r++)
                on.Words(buttons[r][c].Told(), new Rect2(corner + new Vector2(columns[c], 58f + r * line), c == 0 ? 400f : 225f, line), 25, c == 0 ? Palette.Cloth : Palette.Bone);
        }
        on.Rule(corner + new Vector2(34f, 54f), wide - 68f);
    }
}
