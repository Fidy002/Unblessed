using System;
using Godot;

namespace Unblessed;

/// What the whole interface draws with: the face its words are set in, words with a shadow, and light that fades to the right.
public static class Paint
{
    /// To try another face: put its files into res://Fonts and change these two names.
    public static readonly Font Regular = GD.Load<Font>("res://Fonts/IMFellEnglish-Regular.ttf"), Italic = GD.Load<Font>("res://Fonts/IMFellEnglish-Italic.ttf");

    static Texture2D fading;
    /// Solid on the left, gone on the right.
    public static Texture2D Fading
    {
        get
        {
            if (fading != null) return fading;
            Image image = Image.CreateEmpty(128, 1, false, Image.Format.Rgba8);
            for (int x = 0; x < 128; x++) image.SetPixel(x, 0, new Color(1f, 1f, 1f, 1f - Mathx.Smooth(0f, 1f, x / 127f)));
            return fading = ImageTexture.CreateFromImage(image);
        }
    }

    public static Color Dim(this Color color, float alpha) => color with { A = color.A * alpha };
    /// Darker, and as solid as before.
    public static Color Dark(this Color color, float share, float alpha = 1f) => new(color.R * share, color.G * share, color.B * share, alpha);

    /// box: where the words stand. Lines are split at \n, and all of them get smaller if one is too long for it.
    public static void Words(this CanvasItem on, string text, Rect2 box, int size, Color color, HorizontalAlignment across = HorizontalAlignment.Left, VerticalAlignment down = VerticalAlignment.Center, Font font = null)
    {
        if (string.IsNullOrEmpty(text) || color.A <= 0.002f) return;
        font ??= Regular;
        string[] lines = text.Split('\n');
        float widest = 0f;
        foreach (string words in lines) widest = Mathf.Max(widest, font.GetStringSize(words, HorizontalAlignment.Left, -1f, size).X);
        if (widest > box.Size.X) size = Mathf.Max(1, Mathf.FloorToInt(size * box.Size.X / widest));
        float line = font.GetHeight(size), high = line * lines.Length;
        float y = box.Position.Y + font.GetAscent(size) + (down == VerticalAlignment.Top ? 0f : down == VerticalAlignment.Bottom ? box.Size.Y - high : (box.Size.Y - high) * 0.5f);
        foreach (string words in lines)
        {
            on.DrawString(font, new Vector2(box.Position.X + 2f, y + 2f), words, across, box.Size.X, size, Palette.Shadow.Dim(color.A));
            on.DrawString(font, new Vector2(box.Position.X, y), words, across, box.Size.X, size, color);
            y += line;
        }
    }

    public static void Diamond(this CanvasItem on, Vector2 middle, float side, Color color)
    {
        float far = side * 0.7071f;
        on.DrawColoredPolygon(new[] { middle + Vector2.Up * far, middle + Vector2.Right * far, middle + Vector2.Down * far, middle + Vector2.Left * far }, color);
    }

    /// The mark on whatever holds something new.
    public static void Spark(this CanvasItem on, Vector2 middle)
    {
        on.Diamond(middle, 18f, Palette.Ember.Dim(0.3f));
        on.Diamond(middle, 9f, Palette.Ember);
    }

    /// A line that fades out to the right.
    public static void Rule(this CanvasItem on, Vector2 from, float width, float thick = 2f) => on.DrawTextureRect(Fading, new Rect2(from.X, from.Y - thick * 0.5f, width, thick), false, Palette.Ember);

    /// Shows what this small world films, as sharp as the screen can show it.
    public static void Film(this TextureRect on, SubViewport film)
    {
        Vector2 seen = on.Size * on.GetScreenTransform().Scale;
        var size = new Vector2I(Mathf.Clamp(Mathf.RoundToInt(seen.X), 64, 4096), Mathf.Clamp(Mathf.RoundToInt(seen.Y), 64, 4096));
        if (film.Size != size) film.Size = size;
        on.Texture ??= film.GetTexture();
    }

    /// Part of a round picture, clockwise from the top.
    public static void Slice(this CanvasItem on, Texture2D picture, Rect2 place, float share, Color color)
    {
        if (share <= 0f) return;
        if (share >= 1f) { on.DrawTextureRect(picture, place, false, color); return; }
        int steps = Mathf.CeilToInt(share * 48f);
        var points = new Vector2[steps + 2];
        var uv = new Vector2[steps + 2];
        var index = new int[steps * 3];
        uv[0] = Vector2.One * 0.5f;
        for (int i = 0; i <= steps; i++)
        {
            float turn = Mathf.Tau * share * i / steps;
            uv[i + 1] = uv[0] + new Vector2(Mathf.Sin(turn), -Mathf.Cos(turn)) * 0.5f;
            if (i < steps) (index[i * 3], index[i * 3 + 1], index[i * 3 + 2]) = (0, i + 1, i + 2);
        }
        for (int i = 0; i < points.Length; i++) points[i] = place.Position + uv[i] * place.Size;
        RenderingServer.CanvasItemAddTriangleArray(on.GetCanvasItem(), index, points, new[] { color }, uv, Array.Empty<int>(), Array.Empty<float>(), picture.GetRid());
    }
}
