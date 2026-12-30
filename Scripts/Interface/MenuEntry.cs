using System;
using Godot;

namespace Unblessed;

/// Something in a menu that can be chosen, by stick or by mouse, and then pressed. Runs on real time, so it also moves while the game stands still.
public abstract partial class MenuItem : Control
{
    /// He has gone to it, and he has pressed it.
    public Action Chosen { get; init; }
    public Action Does { get; init; }

    static ulong quiet;
    protected float Lit { get; private set; }

    /// A page has just opened: what the menu itself picks on it makes no sound.
    public static void Hush() => quiet = Time.GetTicksMsec() + 200;

    protected MenuItem()
    {
        FocusMode = FocusModeEnum.All;
        FocusEntered += () =>
        {
            Chosen?.Invoke();
            if (Time.GetTicksMsec() > quiet) Sfx.PlayFlat(Sound.Move, 0.5f);
        };
    }

    public override void _GuiInput(InputEvent now)
    {
        // Only a mouse that moves chooses. One that lies still while a list scrolls under it does not.
        if (now is InputEventMouseMotion moved) { if (!HasFocus() && moved.Relative != Vector2.Zero) GrabFocus(); }
        else if (now is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } || now.IsActionPressed("ui_accept"))
        {
            AcceptEvent();
            Sfx.PlayFlat(Sound.Confirm);
            Does?.Invoke();
        }
    }

    public override void _Process(double delta)
    {
        Lit = IsVisibleInTree() ? Mathf.MoveToward(Lit, HasFocus() ? 1f : 0f, Clock.Real * 7f) : 0f;
        QueueRedraw();
    }
}

/// One line of a menu.
public sealed partial class MenuEntry : MenuItem
{
    public string Words { get; init; } = "";
    /// What it is set to, already in his language.
    public Func<string> Value { get; init; }
    public int Letters { get; init; } = 40;
    public float Mark { get; init; } = 11f;
    /// There is something new behind it.
    public Func<bool> New { get; init; }

    public override void _Draw()
    {
        float ease = Mathx.Smooth(0f, 1f, Lit), middle = Size.Y * 0.5f;
        if (ease > 0f)
        {
            DrawTextureRect(Paint.Fading, new Rect2(-20f, 0f, Size.X + 20f, Size.Y), false, Palette.Ember.Dim(0.2f * ease));
            this.Diamond(new Vector2(-2f, middle), Mark, Palette.Ember.Dim(ease));
        }
        this.Words(Words.Told(), new Rect2(26f * ease, 0f, Size.X, Size.Y), Letters, Mathx.Lerp(Palette.Bone.Dim(0.62f), Colors.White, ease));
        if (Value != null) this.Words(Value(), new Rect2(300f, 0f, 240f, Size.Y), Letters, Palette.Bone);
        if (New != null && New()) this.Spark(new Vector2(290f, middle));
    }
}
