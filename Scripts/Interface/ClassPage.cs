using Godot;

namespace Unblessed;

/// The class choice as a page of the menus, as Fidy has drawn it: the seven from ClassChoice above, and below them the perks, the weapon and the
/// stats of the one looked at. Left and right go from one to the next, A takes the one looked at, up and down change its weapon. With the mouse: point, click, wheel.
public sealed partial class ClassPage : Control
{
    const string Scene = "res://Scenes/ClassChoice.tscn";
    /// How high the part below them is.
    public const float Low = 420f;
    const float Edge = 150f, Heads = 62f; // from the sides; how high the headings are
    const float Box = 92f, BoxStep = 116f, Cell = 70f; // the perks he has, and the empty places for more

    ClassChoice stands;
    TextureRect picture;
    SubViewport film;
    WeaponPicture weapon;
    HeldStep steps;
    float turned; // -1 to 1: the arrow that has just been used

    public ClassPage() { } // in a menu, which looks after the way back
    /// Laid over the scene itself, when that is all there is.
    public ClassPage(ClassChoice alone) => stands = alone;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        FocusMode = FocusModeEnum.All;
        AddChild(weapon = new WeaponPicture());
        if (stands != null) { Trial.Mouse(Input.MouseModeEnum.Visible); GrabFocus(); return; }
        AddChild(picture = new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, MouseFilter = MouseFilterEnum.Ignore });
        ResourceLoader.LoadThreadedRequest(Scene); // the first time takes a moment
    }

    bool Alone => picture == null;
    float Top => Size.Y - Low;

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
        if (film != null)
        {
            picture.Size = new Vector2(Size.X, Top);
            picture.Film(film);
        }
        (weapon.Position, weapon.Size) = (new Vector2(Size.X * 0.5f - 230f, Top + Heads + 8f), new Vector2(460f, Low - Heads - 74f));
        if (stands == null || Loading.Runs) return;
        weapon.Show(Classes.WeaponOf(stands.Seen.Class));
        turned = Mathf.MoveToward(turned, 0f, Clock.Real * 4f);
        float Held(Key one) => Input.IsPhysicalKeyPressed(one) ? 1f : 0f;
        Vector2I step = steps.Tick(Pads.Cross(true) + new Vector2(Held(Key.Right) - Held(Key.Left), Held(Key.Down) - Held(Key.Up)), Clock.Real);
        if (step.X != 0) { stands.Step(step.X); Sfx.PlayFlat(Sound.Move, 0.5f); }
        if (step.Y != 0) Turn(step.Y);
        if (Alone && (Input.IsActionJustPressed("ui_cancel") || Input.IsActionJustPressed("menu"))) Loading.Title();
    }

    void Turn(int by)
    {
        Classes.Change(stands.Seen.Class, by);
        turned = by;
        Sfx.PlayFlat(Sound.Move, 0.5f);
    }

    public override void _GuiInput(InputEvent now)
    {
        if (stands == null) return;
        if (now is InputEventMouse mouse)
        {
            bool below = mouse.Position.Y > Top;
            Vector2 on = film == null ? mouse.Position : mouse.Position * film.Size / picture.Size;
            if (now is InputEventMouseMotion moved && moved.Relative != Vector2.Zero && !below && stands.Point(on)) Sfx.PlayFlat(Sound.Move, 0.5f);
            if (now is not InputEventMouseButton { Pressed: true } button) return;
            if (button.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown) Turn(button.ButtonIndex == MouseButton.WheelUp ? -1 : 1);
            else if (button.ButtonIndex == MouseButton.Left && !below) { stands.Point(on); Take(); }
            else if (button.ButtonIndex == MouseButton.Left && Mathf.Abs(mouse.Position.X - Size.X * 0.5f) < 300f) Turn(mouse.Position.X < Size.X * 0.5f ? -1 : 1);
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
        DrawRect(new Rect2(0f, Top, Size.X, Low), Palette.Shadow);
        float middle = Size.X * 0.5f, right = Size.X - Edge - 330f;
        void Head(string words, float x, float wide, HorizontalAlignment across) => this.Words(words.Told(), new Rect2(x, Top + 12f, wide, Heads - 12f), 38, Palette.Ember, across);
        Head("Perks", Edge, 330f, HorizontalAlignment.Left);
        Head("Weapon", middle - 200f, 400f, HorizontalAlignment.Center);
        Head("Stats", right, 330f, HorizontalAlignment.Left);

        for (int i = 0; i < 3; i++) DrawRect(new Rect2(Edge + i * BoxStep, Top + Heads + 14f, Box, Box), Palette.Bone, false, 3f);
        float wide = 2f * BoxStep + Box, from = Top + Heads + Box + 32f;
        for (int i = 0; i < 4; i++)
        {
            DrawDashedLine(new Vector2(Edge, from + i * Cell), new Vector2(Edge + wide, from + i * Cell), Palette.Iron, 2f, 14f);
            DrawDashedLine(new Vector2(Edge + i * wide / 3f, from), new Vector2(Edge + i * wide / 3f, from + 3f * Cell), Palette.Iron, 2f, 14f);
        }

        if (stands == null) return;
        ClassFigure seen = stands.Seen;
        this.Words(Classes.WeaponOf(seen.Class).Title.Told(), new Rect2(middle - 220f, Size.Y - 58f, 440f, 44f), 32, Palette.Bone, HorizontalAlignment.Center);
        Arrow(-1); Arrow(1);
        float line = Top + Heads + 22f;
        foreach ((string what, int much) in new[] { ("DEX", seen.Dexterity), ("STR", seen.Strength), ("MAG", seen.Magic) })
        {
            this.Words(what.Told(), new Rect2(right, line, 200f, 60f), 40, Palette.Cloth);
            this.Words(much.ToString(), new Rect2(right + 200f, line, 90f, 60f), 46, Palette.Bone, HorizontalAlignment.Right);
            line += 84f;
        }

        void Arrow(int way)
        {
            float used = Mathf.Max(0f, turned * way), x = middle + 262f, y = Size.Y - 36f + way * (9f + 4f * used);
            DrawColoredPolygon(new[] { new Vector2(x - 11f, y), new Vector2(x + 11f, y), new Vector2(x, y + way * 11f) }, Mathx.Lerp(Palette.Iron, Palette.Ember, used));
        }
    }
}
