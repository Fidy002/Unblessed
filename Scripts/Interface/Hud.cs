using Godot;

namespace Unblessed;

/// What he has to know in the middle of a fight, and nothing else: his life and breath, his flasks, the life of the giant,
/// and the mark on whatever he looks at.
public sealed partial class Hud : Control
{
    [Export] public Font Letters;

    static readonly Color back = new(0.02f, 0.02f, 0.025f, 0.62f), line = new(0.78f, 0.7f, 0.54f, 0.55f);
    static readonly Color life = new(0.62f, 0.08f, 0.07f), lost = new(0.85f, 0.62f, 0.32f), air = new(0.42f, 0.55f, 0.34f), stun = new(0.86f, 0.74f, 0.42f), magic = new(0.2f, 0.36f, 0.72f), ember = new(0.9f, 0.5f, 0.2f);

    float health = 1f, trail = 1f, foe = 1f, foeTrail = 1f, shown, marked, wait, foeWait;
    Vector2 mark;
    bool counts; // pictures per second, with F3
    string called = "";

    public override void _UnhandledKeyInput(InputEvent now)
    {
        if (now is InputEventKey { Pressed: true, Echo: false, Keycode: Key.F3 }) counts = !counts;
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        Player me = Player.Local;
        if (me != null) Fall(me.Health / me.Class.Health, ref health, ref trail, ref wait, dt);
        Warlord w = Warlord.Current;
        shown = Mathf.MoveToward(shown, w is { IsAlive: true } ? 1f : 0f, dt * (w is { IsAlive: true } ? 0.8f : 0.4f));
        if (w != null) { called = w.Genome.FullName; Fall(w.Health / w.MaxHealth, ref foe, ref foeTrail, ref foeWait, dt); }
        Foe target = me?.Target;
        Camera3D eye = GetViewport().GetCamera3D();
        bool seen = target != null && IsInstanceValid(target) && target.IsAlive && !eye.IsPositionBehind(target.Aim(me.Aimed));
        marked = Mathf.MoveToward(marked, seen ? 1f : 0f, dt * 7f);
        if (seen) mark = eye.UnprojectPosition(target.Aim(me.Aimed));
        AimStep(me, dt);
        QueueRedraw();
    }

    /// The bar falls at once, and what was lost follows after a moment.
    static void Fall(float now, ref float bar, ref float behind, ref float wait, float dt)
    {
        if (now < bar - 1e-4f) wait = 0.55f;
        bar = Mathx.Lerp(bar, now, Mathx.Fade(22f, dt));
        if ((wait -= dt) <= 0f) behind = Mathx.Lerp(behind, bar, Mathx.Fade(5f, dt));
        behind = Mathf.Max(behind, bar);
    }

    public override void _Draw()
    {
        if (counts) DrawString(Letters, new Vector2(Size.X - 150f, 48f), Engine.GetFramesPerSecond().ToString("0"), HorizontalAlignment.Right, 110f, 30, new Color(1f, 1f, 1f, 0.8f));
        Player me = Player.Local;
        if (me == null) return;
        Bar(new Rect2(64f, 56f, 440f, 15f), health, trail, life, 1f);
        Bar(new Rect2(64f, 80f, 340f, 9f), me.Breath.Left / me.Breath.Max, 0f, me.Breath.Spent ? air.Darkened(0.5f) : air, 1f);
        Bar(new Rect2(64f, 98f, 340f, 9f), me.Mana / me.Class.Mana, 0f, magic, 1f);
        // Ready, it breathes.
        Color ready = me.UltimateCharge >= 1f ? ember.Lightened(0.25f + 0.25f * Mathf.Sin(Clock.Now * 5f)) : ember.Darkened(0.25f);
        Bar(new Rect2(64f, 116f, 240f, 5f), me.UltimateCharge, 0f, ready, 1f);
        float x = Flasks(74f, me.Flasks, me.Class.Flasks, life.Lightened(0.12f));
        Flasks(x + 14f, me.ManaFlasks, me.Class.ManaFlasks, magic.Lightened(0.15f));
        Signs(me);
        DrawAim(me);

        if (shown > 0.01f && Warlord.Current is Warlord w)
        {
            float wide = Mathf.Min(Size.X * 0.5f, 1000f), left = (Size.X - wide) * 0.5f, low = Size.Y - 92f;
            DrawString(Letters, new Vector2(left, low - 14f), called, HorizontalAlignment.Left, wide, 32, new Color(0.9f, 0.86f, 0.78f, shown));
            Bar(new Rect2(left, low, wide, 13f), foe, foeTrail, life, shown);
            if (w.Dazed > 0.01f) Bar(new Rect2(left, low + 19f, wide, 4f), w.Dazed, 0f, stun, shown);
        }
        if (marked > 0.01f)
        {
            float size = Mathf.Lerp(16f, 6.5f, marked);
            DrawColoredPolygon(new[] { mark + Vector2.Up * size, mark + Vector2.Right * size, mark + Vector2.Down * size, mark + Vector2.Left * size }, new Color(1f, 0.93f, 0.8f, 0.85f * marked));
        }
    }

    float Flasks(float x, int full, int all, Color color)
    {
        for (int i = 0; i < all; i++, x += 26f)
        {
            var at = new Vector2(x, 142f);
            DrawCircle(at, 8.5f, back, true, -1f, true);
            if (i < full) DrawCircle(at, 6f, color, true, -1f, true);
            DrawCircle(at, 8.5f, line, false, 1.2f, true);
        }
        return x;
    }

    /// A stone for what his blade carries, then one for each element that gathers in him: the ring closes as it fills,
    /// and once it has hold of him the stone burns down with the time that is left.
    void Signs(Player me)
    {
        float x = 78f;
        if (me.Blade < Element.None)
        {
            Stone(new Vector2(x, 176f), Auras.Lamp(me.Blade), 1f);
            x += 40f;
        }
        for (Element e = 0; e < Element.None; e++)
        {
            float left = me.Ails.Left(e) / Elements.Lasts(e), share = me.Ails.Share(e);
            if (left <= 0f && share < 0.02f) continue;
            var at = new Vector2(x, 176f);
            Color color = Auras.Lamp(e);
            DrawCircle(at, 12f, back, true, -1f, true);
            if (left > 0f) DrawCircle(at, 8.5f, color, true, -1f, true);
            DrawArc(at, 12f, -Mathf.Pi / 2f, -Mathf.Pi / 2f + Mathf.Tau * Mathx.Clamp01(left > 0f ? left : share), 32, color, 2.5f, true);
            x += 34f;
        }
    }

    void Stone(Vector2 at, Color color, float alpha)
    {
        const float size = 13f;
        Vector2[] Shape(float s) => new[] { at + Vector2.Up * s, at + Vector2.Right * s, at + Vector2.Down * s, at + Vector2.Left * s };
        DrawColoredPolygon(Shape(size), back);
        DrawColoredPolygon(Shape(size * 0.72f), color with { A = alpha });
    }

    void Bar(Rect2 place, float share, float behind, Color color, float alpha)
    {
        Color Seen(Color c) => c with { A = c.A * alpha };
        DrawRect(place.Grow(2f), Seen(back));
        if (behind > share) DrawRect(new Rect2(place.Position, place.Size with { X = place.Size.X * Mathx.Clamp01(behind) }), Seen(lost));
        DrawRect(new Rect2(place.Position, place.Size with { X = place.Size.X * Mathx.Clamp01(share) }), Seen(color));
        DrawRect(place.Grow(2f), Seen(line), false, 1.2f);
    }
}
