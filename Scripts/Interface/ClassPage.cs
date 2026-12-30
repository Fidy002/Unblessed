using System;
using Godot;

namespace Unblessed;

/// The class choice as a page of the menus, over everything: the seven from ClassChoice, and below them the weapon. Left and right go from one to the
/// next, A takes the one looked at, up and down change the weapon, which counts at once. With the mouse: point, click, wheel.
public sealed partial class ClassPage : TextureRect
{
    const string Scene = "res://Scenes/ClassChoice.tscn";
    const float Strip = 118f; // how high the line with the weapon is

    ClassChoice stands;
    SubViewport film;
    HeldStep steps;
    float turned; // -1 to 1: the arrow that has just been used

    public ClassPage() { } // in a menu, which looks after the way back
    /// Laid over the scene itself, when that is all there is.
    public ClassPage(ClassChoice alone) => stands = alone;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        ExpandMode = ExpandModeEnum.IgnoreSize;
        FocusMode = FocusModeEnum.All;
        if (stands != null) { Trial.Mouse(Input.MouseModeEnum.Visible); GrabFocus(); }
        else ResourceLoader.LoadThreadedRequest(Scene); // the first time takes a moment
    }

    bool Alone => film == null && stands != null;

    /// A small world of its own, filmed onto this page.
    void Bring()
    {
        if (ResourceLoader.LoadThreadedGetStatus(Scene) == ResourceLoader.ThreadLoadStatus.InProgress) return;
        AddChild(film = new SubViewport { OwnWorld3D = true, Msaa3D = Viewport.Msaa.Msaa4X, UseTaa = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always });
        film.AddChild(stands = ((PackedScene)ResourceLoader.LoadThreadedGet(Scene)).Instantiate<ClassChoice>());
    }

    public override void _Process(double delta)
    {
        QueueRedraw();
        if (stands == null) Bring();
        if (film != null) this.Film(film);
        if (stands == null || Loading.Runs) return;
        turned = Mathf.MoveToward(turned, 0f, Clock.Real * 4f);
        float Held(Key one) => Input.IsPhysicalKeyPressed(one) ? 1f : 0f;
        Vector2I step = steps.Tick(Pads.Cross(true) + new Vector2(Held(Key.Right) - Held(Key.Left), Held(Key.Down) - Held(Key.Up)), Clock.Real);
        if (step.X != 0) { stands.Step(step.X); Sfx.PlayFlat(Sound.Move, 0.5f); }
        if (step.Y != 0) Turn(step.Y);
        if (Alone && (Input.IsActionJustPressed("ui_cancel") || Input.IsActionJustPressed("menu"))) Loading.Title();
    }

    void Turn(int by)
    {
        Classes.Change(by);
        turned = by;
        Sfx.PlayFlat(Sound.Move, 0.5f);
    }

    public override void _GuiInput(InputEvent now)
    {
        if (stands == null) return;
        if (now is InputEventMouse mouse)
        {
            bool below = mouse.Position.Y > Size.Y - Strip;
            Vector2 on = film == null ? mouse.Position : mouse.Position * film.Size / Size;
            if (now is InputEventMouseMotion moved && moved.Relative != Vector2.Zero && !below && stands.Point(on)) Sfx.PlayFlat(Sound.Move, 0.5f);
            if (now is not InputEventMouseButton { Pressed: true } button) return;
            if (button.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown) Turn(button.ButtonIndex == MouseButton.WheelUp ? -1 : 1);
            else if (button.ButtonIndex == MouseButton.Left && below) Turn(mouse.Position.X < Size.X * 0.5f ? -1 : 1);
            else if (button.ButtonIndex == MouseButton.Left) { stands.Point(on); Take(); }
            AcceptEvent();
        }
        else if (now.IsActionPressed("ui_accept")) { Take(); AcceptEvent(); }
    }

    void Take()
    {
        stands.Take();
        Sfx.PlayFlat(Sound.Confirm);
    }

    public override void _Draw()
    {
        if (stands == null) DrawRect(new Rect2(Vector2.Zero, Size), Palette.Shadow);
        float top = Size.Y - Strip, middle = top + Strip * 0.5f, centre = Size.X * 0.5f;
        DrawRect(new Rect2(0f, top, Size.X, Strip), Palette.Shadow.Dim(0.82f));
        this.Words("Weapon".Told(), new Rect2(centre - 420f, top, 180f, Strip), 28, Palette.Cloth, HorizontalAlignment.Right);
        this.Words(Classes.Weapon.Title.Told(), new Rect2(centre - 200f, top, 400f, Strip), 40, Palette.Bone, HorizontalAlignment.Center);
        Arrow(-1); Arrow(1);

        void Arrow(int way)
        {
            float used = Mathf.Max(0f, turned * way), y = middle + way * (34f + 4f * used);
            DrawColoredPolygon(new[] { new Vector2(centre - 11f, y), new Vector2(centre + 11f, y), new Vector2(centre, y + way * 11f) }, Mathx.Lerp(Palette.Iron, Palette.Ember, used));
        }
    }
}
