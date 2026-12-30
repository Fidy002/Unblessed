using System;
using Godot;

namespace Unblessed;

/// A tile of the character editor. White frame: chosen; ember: he wears it.
public sealed partial class LookTile : MenuItem
{
    public const float Side = 106f;

    public Item Item { get; init; }
    public Func<bool> Worn { get; init; }
    public Func<Texture2D> Picture { get; init; }

    static readonly ShaderMaterial filmed = new() { Shader = GD.Load<Shader>("res://Art/Shaders/picture.gdshader") };
    TextureRect shown;
    Control mark;
    bool on;
    float warm;

    public void Refresh() => on = Worn();

    public override void _Ready()
    {
        Size = Vector2.One * Side;
        PivotOffset = Size * 0.5f;
        AddChild(shown = new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, Material = filmed, MouseFilter = MouseFilterEnum.Ignore, TextureFilter = TextureFilterEnum.LinearWithMipmaps, Position = Vector2.One * 5f, Size = Vector2.One * (Side - 10f) });
        AddChild(mark = new Control { MouseFilter = MouseFilterEnum.Ignore, Visible = Item.New });
        mark.Draw += () => mark.Spark(new Vector2(Side - 14f, 14f));
        Refresh();
        warm = on ? 1f : 0f;
    }

    public override void _Process(double delta)
    {
        base._Process(delta);
        warm = Mathf.MoveToward(warm, on ? 1f : 0f, Clock.Real * 5f);
        shown.Texture ??= Picture();
        mark.Visible = Item.New;
        Scale = Vector2.One * (1f + 0.06f * Mathx.Smooth(0f, 1f, Lit));
    }

    public override void _Draw()
    {
        float ease = Mathx.Smooth(0f, 1f, Lit), glow = Mathx.Smooth(0f, 1f, warm);
        DrawRect(new Rect2(Vector2.Zero, Size), Mathx.Lerp(Mathx.Lerp(Palette.Iron.Dark(0.7f), Palette.Ember, glow), Colors.White, ease));
        DrawRect(new Rect2(Vector2.One * 3f, Size - Vector2.One * 6f), Mathx.Lerp(Mathx.Lerp(Palette.Shadow, Palette.Ember, 0.35f * glow), Palette.Iron, 0.25f * ease));
    }
}
