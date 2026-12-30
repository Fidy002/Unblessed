using Godot;

namespace Unblessed;

/// What he sees of his arrows. Four strokes around the middle of the picture while he aims with something that shoots: they close
/// as he draws, and glow over a foe. And how many he has left, with the next one growing around them.
public sealed partial class Hud
{
    const float Wide = 26f, Narrow = 9f, ArrowSize = 52f;
    static readonly Color bone = Color.FromHtml("e6dcc3"), glows = Color.FromHtml("ff7a2e");

    static readonly Texture2D plate = GD.Load<Texture2D>("res://Art/Interface/Plate.png"), ring = GD.Load<Texture2D>("res://Art/Interface/Ring.png"), glyph = GD.Load<Texture2D>("res://Art/Interface/Arrow.png");

    float spread = Wide, spreadPace, sightShown, arrowsSince = 9f;
    bool sightOn, hadArrows;

    void AimStep(Player me, float dt)
    {
        bool show = me is { Sighting: true } && !Title.Open;
        sightShown = Mathf.MoveToward(sightShown, show ? 1f : 0f, dt * 8f);
        if (show)
        {
            spread = Mathx.Damp(spread, Mathx.Lerp(Wide, Narrow, me.Drawn), ref spreadPace, 0.05f, dt);
            sightOn = me.SightOn;
        }
        bool has = me?.Type.Shot != null;
        arrowsSince = has && !hadArrows ? 0f : arrowsSince + dt;
        hadArrows = has;
    }

    void DrawAim(Player me)
    {
        if (sightShown > 0f)
        {
            Color color = (sightOn ? glows : bone) with { A = 0.9f * sightShown };
            Vector2 middle = Size * 0.5f;
            foreach (Vector2 way in new[] { Vector2.Right, Vector2.Left, Vector2.Up, Vector2.Down })
            {
                Vector2 size = way.X != 0f ? new Vector2(10f, 2.5f) : new Vector2(2.5f, 10f);
                DrawRect(new Rect2(middle + way * spread - size * 0.5f, size), color);
            }
            DrawRect(new Rect2(middle - Vector2.One * 1.75f, Vector2.One * 3.5f), color);
        }
        if (me.Type.Shot == null) return;
        var at = new Vector2(530f, 142f);
        float grown = 1f + 0.45f * Mathf.Exp(-9f * arrowsSince), size1 = ArrowSize * grown, alpha = me.Arrows > 0 ? 1f : 0.35f;
        Rect2 Square(float size) => new(at - Vector2.One * size * 0.5f, Vector2.One * size);
        DrawTextureRect(plate, Square(size1), false, new Color(1f, 1f, 1f, alpha));
        DrawTextureRect(glyph, Square(size1 * 0.9f), false, bone with { A = alpha });
        if (me.NextArrow > 0.01f) Pie(ring, at, size1, me.NextArrow, bone with { A = 0.9f });
        DrawString(Letters, at + new Vector2(-10f, ArrowSize * 0.5f + 4f), me.Arrows.ToString(), HorizontalAlignment.Right, ArrowSize * 0.5f + 14f, 24, new Color(0.9f, 0.86f, 0.78f, alpha));
    }

    /// As much of a picture as that share of the clock, from the top.
    void Pie(Texture2D picture, Vector2 at, float size, float share, Color color)
    {
        var points = new Vector2[34];
        var places = new Vector2[34];
        (points[0], places[0]) = (at, Vector2.One * 0.5f);
        for (int i = 1; i < points.Length; i++)
        {
            Vector2 way = Vector2.Up.Rotated(Mathf.Tau * share * (i - 1) / (points.Length - 2f));
            way *= 0.5f / Mathf.Max(Mathf.Abs(way.X), Mathf.Abs(way.Y));
            (points[i], places[i]) = (at + way * size, Vector2.One * 0.5f + way);
        }
        DrawColoredPolygon(points, color, places, picture);
    }
}
