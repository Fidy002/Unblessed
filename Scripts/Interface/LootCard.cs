using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// The card that pops up above a single piece on the ground as soon as he can take it: what it is, what it gives, and the button for it.
/// Framed in the colour of its rarity. The picture shows the piece as he will wear it.
public sealed partial class LootCard : Control
{
    const float Wide = 760f, Edge = 24f, Picture = 250f, Above = 230f; // Above: from the middle of the piece to the card
    const float TitleHigh = 60f, PlaceHigh = 34f, KeyHigh = 62f;
    const int LineSize = 36;
    static readonly Vector2 clear = new(40f, 150f); // the bars in the left upper corner stay in sight
    const float MapWide = 320f;

    PieceFilm film;
    Loot shown;
    Item item;
    IReadOnlyList<string> lines = System.Array.Empty<string>();
    Vector2 foot, footPace; // of the piece, on the screen
    float open;

    public override void _Ready()
    {
        Visible = false;
        AddChild(film = new PieceFilm { Position = Vector2.One * Edge, Size = Vector2.One * Picture });
    }

    /// near: what he could take right now, or null.
    public void Follow(Loot near, float dt)
    {
        if (near != shown)
        {
            // Another piece: a card of its own.
            if (near != null) Fill(near);
            shown = near;
        }
        open = Mathf.MoveToward(open, shown != null ? 1f : 0f, dt / (shown != null ? 0.24f : 0.1f));
        Visible = open > 0f;
        if (!Visible) return;
        if (shown != null && Spot(this, shown) is { } at) foot = new Vector2(Mathx.Damp(foot.X, at.X, ref footPace.X, 0.07f, dt), Mathx.Damp(foot.Y, at.Y, ref footPace.Y, 0.07f, dt));
        Place();
        QueueRedraw();
    }

    /// Where it is on the screen. Null: behind the camera.
    public static Vector2? Spot(Control on, Loot loot) => on.GetViewport().GetCamera3D() is { } camera && !camera.IsPositionBehind(loot.Heart) ? camera.UnprojectPosition(loot.Heart) : null;

    void Fill(Loot loot)
    {
        item = loot.Item;
        lines = item.Lines;
        foot = Spot(this, loot) ?? GetParentAreaSize() * new Vector2(0.5f, 0.7f);
        footPace = Vector2.Zero;
        open = 0f;
        film.Show(item);
        Size = new Vector2(Wide, Edge * 2f + Mathf.Max(Picture, TitleHigh + PlaceHigh + 24f + lines.Count * Paint.Regular.GetHeight(LineSize) + KeyHigh));
    }

    /// Above the piece, but never off the screen.
    void Place()
    {
        Vector2 screen = GetParentAreaSize(), most = screen - Size - new Vector2(MapWide, 40f);
        Position = new Vector2(Mathf.Clamp(foot.X - Size.X * 0.5f, clear.X, Mathf.Max(clear.X, most.X)), Mathf.Clamp(foot.Y - Above - Size.Y, clear.Y, Mathf.Max(clear.Y, most.Y)));
        // It grows out of the piece, a little too far, and settles.
        PivotOffset = new Vector2(Mathf.Clamp(foot.X - Position.X, 0f, Size.X), Size.Y);
        Scale = Pop(open);
    }

    /// open: 0 to 1.
    public static Vector2 Pop(float open)
    {
        float rest = open - 1f;
        return Vector2.One * Mathf.Max(0.01f, 1f + 2.7f * rest * rest * rest + 1.7f * rest * rest);
    }

    /// Where it is worn.
    public static string Place(Item item) => (item.Slot == Slot.Cape ? "Cloak" : item.Slot.ToString()).Told();

    public override void _Draw()
    {
        if (item == null) return;
        Color color = Palette.Of(item.Rarity), light = Mathx.Lerp(color, Colors.White, 0.25f);
        // Which piece it belongs to.
        var low = new Vector2(PivotOffset.X, Size.Y);
        Vector2 to = foot - Position;
        if (to.Y > low.Y + 60f) DrawLine(low, low + (to - low) * 0.7f, color.Dim(0.8f), 3f, true);

        DrawRect(new Rect2(Vector2.Zero, Size), color);
        DrawRect(new Rect2(Vector2.One * 4f, Size - Vector2.One * 8f), Palette.Shadow);
        DrawRect(new Rect2(Vector2.One * Edge, Vector2.One * Picture), Mathx.Lerp(Palette.Shadow, color, 0.22f));

        float left = Edge * 2f + Picture, wide = Size.X - left - Edge, high = Edge - 6f;
        this.Words(item.Title.Told(), new Rect2(left, high, wide, TitleHigh), 50, light);
        high += TitleHigh;
        this.Words(Place(item), new Rect2(left, high, wide, PlaceHigh), 27, Palette.Bone.Dim(0.75f));
        high += PlaceHigh + 10f;
        DrawRect(new Rect2(left, high, wide, 2f), color.Dim(0.7f));
        high += 10f;
        this.Words(string.Join('\n', lines), new Rect2(left, high, wide, 0f), LineSize, Colors.White, HorizontalAlignment.Left, VerticalAlignment.Top);
        this.Words($"[{Glyphs.Event}]  " + "Take".Told(), new Rect2(left, Size.Y - Edge - KeyHigh + 14f, wide, KeyHigh - 8f), 34, Palette.Bone);
    }
}
