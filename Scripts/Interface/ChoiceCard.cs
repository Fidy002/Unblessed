using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// The card beside what a warlord has left behind: everything that is in it, one below the other, of which he may take one.
/// Up and down choose, the event button takes it when it is held, see Spoils.Choose.
public sealed partial class ChoiceCard : Control
{
    const float Wide = 800f, Edge = 16f, RowHigh = 158f, Gap = 10f, Picture = 134f, KeyHigh = 58f, Beside = 130f; // Beside: from the middle of the loot to the card
    const float MapWide = 320f;
    static readonly Vector2 clear = new(40f, 150f); // the bars in the left upper corner stay in sight

    readonly List<PieceFilm> films = new();
    Loot shown;
    IReadOnlyList<Item> items = System.Array.Empty<Item>();
    string[] gives = System.Array.Empty<string>();
    float[] lit = System.Array.Empty<float>(); // how far each row is chosen
    Vector2 foot, footPace; // of the loot, on the screen
    float open, held;
    bool leftward;

    public override void _Ready() => Visible = false;

    /// near: what he stands before, or null. held: how far he has held the button, 0 to 1.
    public void Follow(Loot near, float held, float dt)
    {
        if (near != shown)
        {
            if (near != null) Fill(near);
            shown = near;
        }
        this.held = shown != null ? held : 0f;
        open = Mathf.MoveToward(open, shown != null ? 1f : 0f, dt / (shown != null ? 0.24f : 0.1f));
        Visible = open > 0f;
        if (!Visible) return;
        if (shown != null)
        {
            if (LootCard.Spot(this, shown) is { } at) foot = new Vector2(Mathx.Damp(foot.X, at.X, ref footPace.X, 0.07f, dt), Mathx.Damp(foot.Y, at.Y, ref footPace.Y, 0.07f, dt));
            for (int i = 0; i < lit.Length; i++) lit[i] = Mathf.MoveToward(lit[i], i == shown.Pick ? 1f : 0f, dt * 8f);
        }
        Place();
        QueueRedraw();
    }

    static float Top(int row) => Edge + row * (RowHigh + Gap);

    void Fill(Loot loot)
    {
        items = loot.Items;
        gives = items.Select(Gives).ToArray();
        lit = new float[items.Count];
        foot = LootCard.Spot(this, loot) ?? GetParentAreaSize() * 0.5f;
        footPace = Vector2.Zero;
        open = 0f;
        Size = new Vector2(Wide, Top(items.Count) - Gap + KeyHigh + Edge);
        leftward = foot.X + Beside + Wide > GetParentAreaSize().X - 40f && foot.X - Beside - Wide > clear.X;
        for (int i = 0; i < Mathf.Max(items.Count, films.Count); i++)
        {
            if (i == films.Count)
            {
                var film = new PieceFilm { Position = new Vector2(Edge + 18f, Top(i) + (RowHigh - Picture) * 0.5f), Size = Vector2.One * Picture };
                AddChild(film);
                films.Add(film);
            }
            films[i].Visible = i < items.Count;
            if (i < items.Count) films[i].Show(items[i]);
        }
    }

    /// Two on a line.
    static string Gives(Item item)
    {
        IReadOnlyList<string> all = item.Lines;
        var lines = new List<string>();
        for (int i = 0; i < all.Count; i += 2) lines.Add(i + 1 < all.Count ? all[i] + "     " + all[i + 1] : all[i]);
        return string.Join('\n', lines);
    }

    /// Beside the loot, on the side where there is room, and never off the screen.
    void Place()
    {
        Vector2 screen = GetParentAreaSize();
        float left = leftward ? foot.X - Beside - Size.X : foot.X + Beside, top = foot.Y - Size.Y * 0.62f;
        // Below the map there is room up to the edge.
        top = Mathf.Clamp(top, clear.Y, Mathf.Max(clear.Y, screen.Y - Size.Y - 40f));
        float most = screen.X - Size.X - (top < 300f ? MapWide : 40f);
        Position = new Vector2(Mathf.Clamp(left, clear.X, Mathf.Max(clear.X, most)), top);
        PivotOffset = new Vector2(leftward ? Size.X : 0f, Mathf.Clamp(foot.Y - top, 0f, Size.Y));
        Scale = LootCard.Pop(open);
    }

    public override void _Draw()
    {
        if (items.Count == 0) return;
        Color frame = Palette.Of(items[0].Rarity);
        DrawRect(new Rect2(Vector2.Zero, Size), frame);
        DrawRect(new Rect2(Vector2.One * 4f, Size - Vector2.One * 8f), Palette.Shadow);
        for (int i = 0; i < items.Count; i++) Row(i);

        float middle = Size.Y - Edge - KeyHigh * 0.5f + 4f, x = Edge + 26f;
        Arrow(new Vector2(x, middle - 10f), -1f);
        Arrow(new Vector2(x, middle + 10f), 1f);
        this.Words($"[{Glyphs.Event}]  " + "Hold to take".Told(), new Rect2(x + 34f, middle - 25f, Size.X - x - 34f - Edge, 50f), 32, Palette.Bone);
    }

    void Row(int i)
    {
        Item item = items[i];
        float ease = Mathx.Smooth(0f, 1f, lit[i]);
        Color color = Palette.Of(item.Rarity);
        var row = new Rect2(Edge, Top(i), Size.X - 2f * Edge, RowHigh);
        // Chosen: a white frame and a brighter ground, which fills with colour while he holds the button.
        if (ease > 0f) DrawRect(row.Grow(3f), Colors.White.Dim(ease));
        DrawRect(row, Mathx.Lerp(Palette.Shadow, color, 0.07f + 0.13f * ease));
        if (shown != null && i == shown.Pick && held > 0f) DrawRect(new Rect2(row.Position, row.Size.X * held, RowHigh), Mathx.Lerp(Palette.Shadow, color, 0.5f));
        DrawRect(new Rect2(row.Position, 10f, RowHigh), color);

        float left = Edge + 18f + Picture + 22f, wide = Size.X - left - Edge - 16f, bright = 0.72f + 0.28f * ease;
        const float place = 130f;
        this.Words(item.Title.Told(), new Rect2(left, row.Position.Y + 8f, wide - place - 12f, 56f), 42, Mathx.Lerp(color, Colors.White, 0.25f));
        this.Words(LootCard.Place(item), new Rect2(left + wide - place, row.Position.Y + 8f, place, 56f), 25, Palette.Bone.Dim(0.75f), HorizontalAlignment.Right);
        this.Words(gives[i], new Rect2(left, row.Position.Y + 62f, wide, RowHigh - 68f), 32, Colors.White.Dim(bright), HorizontalAlignment.Left, VerticalAlignment.Top);
    }

    /// way: -1 up, 1 down.
    void Arrow(Vector2 at, float way) => DrawColoredPolygon(new[] { at + new Vector2(-9f, -5f * way), at + new Vector2(9f, -5f * way), at + new Vector2(0f, 6f * way) }, Palette.Bone);
}
