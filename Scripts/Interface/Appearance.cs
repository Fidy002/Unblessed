using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// The character editor: under a heading for every place on the body a tile for each thing that is his. They come from the Stash,
/// so whatever is found shows up by itself. What is chosen is seen on him at once, confirm puts it on.
/// Every change is kept at once; the others see it as soon as a hunt begins.
/// Built when its page is opened and thrown away when it is left: nothing of it costs time during a hunt.
public sealed partial class Appearance : Control
{
    const float Pitch = 46f, HeadHigh = 54f, TilePitch = 118f; // of a line, of a heading, of a tile
    const int TilesInRow = 6;
    static readonly Rect2 window = new(130f, 368f, 780f, 630f); // in which they scroll

    readonly Action back;
    readonly List<List<MenuItem>> grid = new();
    readonly Dictionary<Control, (float Top, float Bottom)> spots = new();
    LookStage stage;
    Control list, gift;
    MenuEntry admin;
    Item tried; // chosen but not put on: only seen on him
    float tall, at, goal, pace;
    Control chosen;

    public Appearance() { } // the engine asks for one
    public Appearance(Action back) => this.back = back;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        AddChild(stage = new LookStage());
        stage.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        stage.AnchorLeft = 0.47f;
        var clip = new Control { ClipContents = true, Position = window.Position, Size = window.Size, MouseFilter = MouseFilterEnum.Ignore };
        AddChild(clip);
        clip.AddChild(list = new Control { MouseFilter = MouseFilterEnum.Ignore });
        list.Draw += Headings;
        AddChild(gift = new Control { MouseFilter = MouseFilterEnum.Ignore });
        gift.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        gift.Draw += Boons;
        Fill();
        Dress();
    }

    public override void _Draw() => DrawRect(new Rect2(Vector2.Zero, Size), Palette.Shadow.Dark(0.35f, 0.72f));

    // ---------- what there is to choose ----------

    readonly List<(string words, float top, float end)> headings = new();

    void Fill()
    {
        foreach (Node old in list.GetChildren()) { list.RemoveChild(old); old.QueueFree(); }
        grid.Clear();
        spots.Clear();
        headings.Clear();
        tall = 0f;
        chosen = null; // the list follows what is chosen to its new place

        foreach (Slot slot in Enum.GetValues<Slot>())
        {
            IReadOnlyList<Item> items = Stash.Mine.Of(slot);
            if (items.Count > 0) Section(slot == Slot.Cape ? "Cloak" : slot.ToString(), items);
        }
        Line("Leave it to chance", ByChance);
        Line("As you were", AsYouWere);
        admin = Line("Admin mode", () =>
        {
            Stash.Mine.SetAdmin(!Stash.Mine.Admin);
            Fill();
            Dress();
            MenuItem.Hush();
            admin.GrabFocus();
        }, () => (Stash.Mine.Admin ? "yes" : "no").Told());
        Line("Back", back);
        Connect();
        list.QueueRedraw();
    }

    /// A heading and its tiles, six in a row.
    void Section(string title, IReadOnlyList<Item> items)
    {
        float top = tall;
        tall += HeadHigh;
        for (int i = 0; i < items.Count; i++)
        {
            if (i % TilesInRow == 0) grid.Add(new List<MenuItem>());
            float high = tall + i / TilesInRow * TilePitch, edge = (TilePitch - LookTile.Side) * 0.5f;
            LookTile tile = Tile(items[i]);
            tile.Position = new Vector2(20f + i % TilesInRow * TilePitch + edge, high + edge);
            list.AddChild(tile);
            grid[^1].Add(tile);
            spots[tile] = (i < TilesInRow ? top : high, high + TilePitch);
        }
        tall += (items.Count + TilesInRow - 1) / TilesInRow * TilePitch + 12f;
        headings.Add((title, top, tall));
        tall += 14f;
    }

    void Headings()
    {
        foreach ((string words, float top, float end) in headings)
        {
            list.Words(words.Told(), new Rect2(20f, top, 400f, HeadHigh - 12f), 31, Palette.Bone, HorizontalAlignment.Left, VerticalAlignment.Bottom);
            list.Rule(new Vector2(20f, top + HeadHigh - 8f), 300f);
            list.DrawRect(new Rect2(20f, end - 1f, TilePitch * TilesInRow, 2f), Palette.Iron.Dim(0.5f));
        }
    }

    /// Admin mode is only about looks.
    static bool Same(Item a, Item b) => a == b || Stash.Mine.Admin && a.Title == b.Title;
    static bool IsWorn(Item item) => Stash.Mine.Worn(item.Slot) is { } now && Same(now, item);

    LookTile Tile(Item item) => new()
    {
        Item = item,
        Worn = () => IsWorn(item),
        Picture = () => stage.Portrait(item.Slot, item.Title),
        Chosen = () =>
        {
            tried = item;
            Stash.Mine.See(item);
            stage.Watch(item.Slot);
            Dress();
        },
        Does = () =>
        {
            // Where he may go without, putting on what he wears takes it off.
            bool off = IsWorn(item) && Wardrobe.MayBeBare(item.Slot);
            Put(item.Slot, off ? null : item);
            tried = off ? null : item;
            Dress();
        }
    };

    /// A plain line under the tiles.
    MenuEntry Line(string words, Action does, Func<string> value = null)
    {
        var line = new MenuEntry
        {
            Words = words, Value = value, Letters = 31, Mark = 9f, Does = does, Position = new Vector2(20f, tall), Size = new Vector2(TilePitch * TilesInRow, Pitch - 2f),
            Chosen = () =>
            {
                tried = null;
                stage.Watch(null);
                Dress();
            }
        };
        list.AddChild(line);
        grid.Add(new List<MenuItem> { line });
        spots[line] = (tall, tall + Pitch);
        tall += Pitch;
        return line;
    }

    /// Up and down go to the nearest one in the next row, whatever it belongs to; left and right run on into the next row.
    void Connect()
    {
        List<MenuItem> all = grid.SelectMany(r => r).ToList();
        for (int row = 0, k = 0; row < grid.Count; row++)
            for (int i = 0; i < grid[row].Count; i++, k++)
            {
                List<MenuItem> above = grid[(row + grid.Count - 1) % grid.Count], below = grid[(row + 1) % grid.Count];
                MenuItem it = grid[row][i];
                it.FocusNeighborTop = it.GetPathTo(above[Mathf.Min(i, above.Count - 1)]);
                it.FocusNeighborBottom = it.GetPathTo(below[Mathf.Min(i, below.Count - 1)]);
                it.FocusNeighborLeft = it.FocusPrevious = it.GetPathTo(all[(k + all.Count - 1) % all.Count]);
                it.FocusNeighborRight = it.FocusNext = it.GetPathTo(all[(k + 1) % all.Count]);
            }
    }

    // ---------- what he has on ----------

    /// Shows him in what he wears and what is being tried on.
    void Dress()
    {
        IEnumerable<Item> on = Stash.Mine.AllWorn;
        if (tried != null) on = on.Where(i => i.Slot != tried.Slot).Append(tried);
        stage.Wear(Wardrobe.Dress(on));
        foreach (LookTile tile in grid.SelectMany(r => r).OfType<LookTile>()) tile.Refresh();
        gift.QueueRedraw();
    }

    /// Beside him stands what the chosen piece gives; without one, everything he wears together.
    void Boons()
    {
        string[] lines = Stash.Mine.Admin ? Array.Empty<string>() : (tried == null ? Stash.Mine.Gained.Lines : tried.Lines).ToArray();
        float low = gift.Size.Y - 110f, right = gift.Size.X - 90f, line = Paint.Regular.GetHeight(28), high = line * lines.Length;
        gift.Words(string.Join('\n', lines), new Rect2(right - 700f, low - high, 700f, high), 28, Palette.Bone, HorizontalAlignment.Right, VerticalAlignment.Bottom);
        if (tried != null) gift.Words(tried.Title.Told(), new Rect2(right - 700f, low - high - 50f, 700f, 48f), 38, Palette.Bone, HorizontalAlignment.Right, VerticalAlignment.Bottom);
    }

    /// What he may put on there. Null: nothing. Where he starts with nothing, that comes first.
    static List<Item> OptionsOf(Slot slot)
    {
        var options = new List<Item>(Stash.Mine.Of(slot));
        if (Wardrobe.MayBeBare(slot)) options.Insert(options.Exists(o => o.IsBasic) ? options.Count : 0, null);
        return options;
    }

    static void Put(Slot slot, Item item)
    {
        if (item != null) Stash.Mine.Wear(item); else Stash.Mine.TakeOff(slot);
    }

    void ByChance()
    {
        foreach (Slot slot in Enum.GetValues<Slot>())
        {
            if (slot == Slot.Figure || Stash.Mine.Of(slot).Count == 0) continue;
            List<Item> options = OptionsOf(slot);
            Put(slot, options[Chance.Range(0, options.Count)]);
        }
        Dress();
    }

    void AsYouWere()
    {
        foreach (Slot slot in Enum.GetValues<Slot>())
        {
            Item basic = Stash.Mine.Of(slot).FirstOrDefault(i => i.IsBasic);
            if (basic != null || Wardrobe.MayBeBare(slot)) Put(slot, basic);
        }
        Dress();
    }

    // ---------- scrolling ----------

    public override void _Input(InputEvent now)
    {
        if (now is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel) goal += wheel.ButtonIndex == MouseButton.WheelUp ? -TilePitch : TilePitch;
    }

    /// The list follows whatever is chosen, gently.
    public override void _Process(double delta)
    {
        Control now = GetViewport().GuiGetFocusOwner();
        if (now != null && now != chosen && spots.TryGetValue(now, out var spot)) goal = Mathf.Clamp(goal, Mathf.Min(spot.Bottom - window.Size.Y, spot.Top), spot.Top);
        chosen = now;
        goal = Mathf.Clamp(goal, 0f, Mathf.Max(0f, tall - window.Size.Y));
        at = Mathx.Damp(at, goal, ref pace, 0.12f, Clock.Real);
        list.Position = new Vector2(0f, -at);
    }
}
