using System;
using Godot;

namespace Unblessed;

/// The land around the player, seen from above and turned with the camera, with north on its edge. Shows the bell, and him and his allies
/// as arrows that point where they face.
public sealed partial class Minimap : Control
{
    const float Range = 80f;    // metres from the middle to the edge
    const float Rim = 0.87f;    // of the radius: a bell farther away waits there
    const int Sides = 64;

    /// From top to bottom: half the width, and the height. 1 is half the size of the whole.
    public static readonly Vector2[] Arrow = Whole(new(0f, 1f), new(0.62f, -0.7f), new(0f, -0.4f));
    public static readonly Vector2[] BellShape = Whole(new(0f, 1f), new(0.16f, 0.95f), new(0.16f, 0.72f), new(0.42f, 0.56f), new(0.52f, 0.1f), new(0.6f, -0.3f), new(0.85f, -0.62f),
        new(0.85f, -0.74f), new(0.2f, -0.74f), new(0.14f, -0.95f), new(0f, -1f));

    Texture2D picture;

    float Half => Size.X * 0.5f;

    public override void _Ready()
    {
        TextureFilter = TextureFilterEnum.LinearWithMipmaps;
    }

    /// After the camera has moved.
    public void Follow()
    {
        picture = LandPicture.Rough;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (Player.Local is not Player me || PlayerCamera.Instance is not PlayerCamera view) return;
        Vector3 middle = me.GlobalPosition;
        float turn = Mathx.YawOf(view.View * Mathx.Ahead);
        DrawCircle(Vector2.One * Half, Half + 4f, Palette.Shadow.Dim(0.85f), true, -1f, true);
        if (picture != null) Disc(middle, turn);

        foreach (Arena arena in World.Instance.Arenas)
        {
            Vector2 at = Place(arena.Bell.GlobalPosition - middle, turn, Range);
            // One that has rung is only shown where it hangs.
            Shape(BellShape, at, 12.5f * Mathx.Lerp(1f, 0.8f, Mathx.Inverse(Rim, Rim + 0.3f, at.Length())), 0f, Director.Instance.WatchOf(arena.Number) switch
            {
                Watch.Rung => Palette.Iron.Dim(Mathx.Inverse(0.98f, Rim, at.Length())),
                Watch.Freed => Palette.Ember,
                _ => Palette.Ban
            });
        }
        foreach (Player p in Player.All)
            if (p != me) Shape(Arrow, Place(p.GlobalPosition - middle, turn, Range), 9.5f, p.Yaw - turn, p.IsDown ? Palette.Blood : Palette.Cloth);
        Shape(Arrow, Vector2.Zero, 11f, me.Yaw - turn, me.IsDown ? Palette.Blood : Palette.Bone);

        // On the edge itself, clear of the bells that wait inside of it.
        Vector2 north = (Vector2.One + Place(Mathx.Ahead, turn, 1f)) * Half;
        DrawCircle(north, 16f, Palette.Shadow, true, -1f, true);
        this.Words("N", new Rect2(north - Vector2.One * 20f, 40f, 40f), 26, Palette.Bone, HorizontalAlignment.Center);
    }

    /// Where on the map something lies that is this far away in the world: up is ahead, 1 is the edge.
    public static Vector2 Place(Vector3 away, float turn, float range)
    {
        Vector3 seen = Mathx.Yaw(-turn) * away;
        return new Vector2(-seen.X, -seen.Z) / range;
    }

    /// The round piece of the land, darker towards its edge.
    void Disc(Vector3 middle, float turn)
    {
        const int rings = 3;
        var points = new Vector2[1 + Sides * rings];
        var colors = new Color[points.Length];
        var uv = new Vector2[points.Length];
        var index = new int[Sides * 15];
        Quaternion facing = Mathx.Yaw(turn);
        void Point(int i, Vector2 at, Color color)
        {
            Vector3 there = middle + facing * new Vector3(-at.X, 0f, -at.Y) * Range;
            points[i] = (Vector2.One + at) * Half;
            uv[i] = new Vector2(there.X, there.Z) / WorldPlan.Size + Vector2.One * 0.5f;
            colors[i] = color;
        }
        Point(0, Vector2.Zero, Colors.White);
        for (int i = 0, k = 0; i < Sides; i++)
        {
            Vector2 way = Vector2.Up.Rotated(i * Mathf.Tau / Sides);
            int a = 1 + i * rings, b = 1 + (i + 1) % Sides * rings;
            Point(a, way * 0.72f, Colors.White);
            Point(a + 1, way, new Color(0.35f, 0.35f, 0.35f));
            Point(a + 2, way * (1f + 1.2f / Half), new Color(1f, 1f, 1f, 0f)); // a soft edge
            foreach (int corner in new[] { 0, a, b, a, a + 1, b + 1, a, b + 1, b, a + 1, a + 2, b + 2, a + 1, b + 2, b + 1 }) index[k++] = corner;
        }
        RenderingServer.CanvasItemAddTriangleArray(GetCanvasItem(), index, points, colors, uv, Array.Empty<int>(), Array.Empty<float>(), picture.GetRid());
    }

    /// Down the right side and up the left.
    static Vector2[] Whole(params Vector2[] right)
    {
        var all = new Vector2[right.Length * 2 - 2];
        for (int i = 0; i < right.Length; i++) all[i] = new Vector2(right[i].X, -right[i].Y);
        for (int i = 1; i < right.Length - 1; i++) all[^i] = new Vector2(-right[i].X, -right[i].Y);
        return all;
    }

    /// at: 1 is the edge of the map.
    void Shape(Vector2[] outline, Vector2 at, float half, float turn, Color color) => Mark(this, outline, (Vector2.One + Mathx.Clamp(at, Rim)) * Half, half, turn, color);

    /// With a dark border.
    public static void Mark(CanvasItem on, Vector2[] outline, Vector2 at, float half, float turn, Color color)
    {
        on.DrawSetTransform(at, turn * Mathx.Rad);
        Vector2[] points = Array.ConvertAll(outline, p => p * half);
        on.DrawPolyline([.. points, points[0]], Palette.Shadow.Dark(0.4f, 0.9f * color.A), 4f, true);
        on.DrawColoredPolygon(points, color);
        on.DrawSetTransform(Vector2.Zero);
    }
}
