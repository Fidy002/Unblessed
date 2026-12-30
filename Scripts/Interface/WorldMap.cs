using System;
using Godot;

namespace Unblessed;

/// The whole land, laid over the game while he walks on. North is always up. The strong button comes closer, the aiming one goes back,
/// the right stick moves the view; a mouse does it with its wheel and its way. Meanwhile none of them fights or turns the camera, see PlayerInputs.
public sealed partial class WorldMap : Control
{
    const float Margin = 50f, Closest = 6f; // pixels above and below the land; times as large as at first
    const float Zooms = 1.5f, Moves = 1.2f; // e-folds, and halves of the picture, per second
    const int Sides = 96;

    /// It has the triggers and the right stick.
    public static bool Open { get; private set; }

    float zoom = 1f, zoomGoal = 1f, zoomPace, seen;
    Vector2 at, atGoal, atPace; // the place in its middle, x and z in metres
    Vector2 mouse;

    /// The mountains around the land are its edge.
    static float Reach => WorldPlan.Size * 0.5f - 1f;
    /// Pixels for a metre.
    float PerMetre => (Size.Y * 0.5f - Margin) / Reach * zoom;

    public override void _Ready()
    {
        TextureFilter = TextureFilterEnum.LinearWithMipmaps;
        Visible = false;
    }

    public override void _ExitTree() => Open = false;

    public override void _Input(InputEvent now)
    {
        if (!Open || Input.MouseMode != Input.MouseModeEnum.Captured) return;
        if (now is InputEventMouseMotion moved) mouse += moved.Relative;
        else if (now is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel) zoomGoal *= wheel.ButtonIndex == MouseButton.WheelUp ? 1.25f : 0.8f;
    }

    /// With every picture. may: nothing else covers the game.
    public void Follow(bool may)
    {
        float dt = Clock.Real;
        may &= World.Instance != null; // the test area has none
        // With the event button the same key belongs to the boss lab.
        if (may && !Loading.Runs && Input.IsActionJustPressed("map") && !(Director.Practice && Input.IsActionPressed("event"))) Turn(!Open);
        else if (!may) Turn(false);
        seen = may ? Mathf.MoveToward(seen, Open ? 1f : 0f, dt * 7f) : 0f;
        Visible = seen > 0f;
        if (!Visible) return;
        if (Open)
        {
            zoomGoal = Mathf.Clamp(zoomGoal * Mathf.Exp(Zooms * dt * (Input.GetActionStrength("strong") - Input.GetActionStrength("aim"))), 1f, Closest);
            Vector2 stick = Input.GetVector("look_left", "look_right", "look_up", "look_down");
            Vector2 by = stick * (stick.Length() * Moves * Size.Y * 0.5f * dt) + mouse; // pixels
            atGoal = (atGoal - by / PerMetre).LimitLength(WorldPlan.Edge); // right on it is -x, and down is -z
        }
        mouse = Vector2.Zero;
        zoom = Mathx.Damp(zoom, zoomGoal, ref zoomPace, 0.1f, dt);
        at = Mathx.Damp(at, atGoal, ref atPace, 0.07f, dt);
        Modulate = new Color(1f, 1f, 1f, Mathx.Smooth(0f, 1f, seen));
        QueueRedraw();
    }

    void Turn(bool open)
    {
        if (open == Open) return;
        Open = open;
        Sfx.PlayFlat(Sound.Move, 0.5f);
        if (!open) return;
        zoom = zoomGoal = 1f;
        at = atGoal = atPace = Vector2.Zero;
        zoomPace = 0f;
    }

    Vector2 Spot(Vector2 there) => Size * 0.5f + (at - there) * PerMetre;
    Vector2 Spot(Vector3 there) => Spot(new Vector2(there.X, there.Z));

    public override void _Draw()
    {
        if (World.Instance?.Plan == null) return;
        DrawRect(new Rect2(Vector2.Zero, Size), Palette.Shadow.Dark(0.4f, 0.62f));
        if (LandPicture.Fine is { } picture) Land(picture);
        foreach (Arena arena in World.Instance.Arenas)
            Minimap.Mark(this, Minimap.BellShape, Spot(arena.Bell.GlobalPosition), 15f, 0f, Palette.Of(Director.Instance.WatchOf(arena.Number)));
        foreach (Player p in Player.All)
            if (p != Player.Local) Minimap.Mark(this, Minimap.Arrow, Spot(p.GlobalPosition), 12f, p.Yaw, p.IsDown ? Palette.Blood : Palette.Cloth);
        if (Player.Local is Player me) Minimap.Mark(this, Minimap.Arrow, Spot(me.GlobalPosition), 14f, me.Yaw, me.IsDown ? Palette.Blood : Palette.Bone);
        this.Words("N", new Rect2(Spot(new Vector2(0f, Reach)) - new Vector2(20f, 44f), 40f, 40f), 30, Palette.Bone, HorizontalAlignment.Center);
    }

    /// The round piece between the mountains, fading out at its edge.
    void Land(Texture2D picture)
    {
        var points = new Vector2[1 + Sides * 2];
        var colors = new Color[points.Length];
        var uv = new Vector2[points.Length];
        var index = new int[Sides * 9];
        void Point(int i, Vector2 there, float solid)
        {
            points[i] = Spot(there);
            uv[i] = there / WorldPlan.Size + Vector2.One * 0.5f;
            colors[i] = new Color(1f, 1f, 1f, solid);
        }
        Point(0, Vector2.Zero, 0.94f);
        for (int i = 0, k = 0; i < Sides; i++)
        {
            Vector2 way = Vector2.Up.Rotated(i * Mathf.Tau / Sides);
            int a = 1 + i * 2, b = 1 + (i + 1) % Sides * 2;
            Point(a, way * (WorldPlan.Edge + 32f), 0.94f);
            Point(a + 1, way * Reach, 0f);
            foreach (int corner in new[] { 0, a, b, a, a + 1, b + 1, a, b + 1, b }) index[k++] = corner;
        }
        RenderingServer.CanvasItemAddTriangleArray(GetCanvasItem(), index, points, colors, uv, Array.Empty<int>(), Array.Empty<float>(), picture.GetRid());
    }
}
