using System;
using System.Threading.Tasks;
using Godot;

namespace Unblessed;

/// The land around the player, seen from above and turned with the camera, with north on its edge. Shows the bell, and him and his allies
/// as arrows that point where they face. Its picture is drawn once for every land, away from the main thread.
public sealed partial class Minimap : Control
{
    const float Range = 80f;    // metres from the middle to the edge
    const float Rim = 0.87f;    // of the radius: a bell farther away waits there
    const int Pixels = 768, Sides = 64;

    /// From top to bottom: half the width, and the height. 1 is half the size of the whole.
    static readonly Vector2[] arrow = Whole(new(0f, 1f), new(0.62f, -0.7f), new(0f, -0.4f));
    static readonly Vector2[] bellShape = Whole(new(0f, 1f), new(0.16f, 0.95f), new(0.16f, 0.72f), new(0.42f, 0.56f), new(0.52f, 0.1f), new(0.6f, -0.3f), new(0.85f, -0.62f),
        new(0.85f, -0.74f), new(0.2f, -0.74f), new(0.14f, -0.95f), new(0f, -1f));

    ImageTexture picture;
    Task<Image> drawing;
    WorldPlan shown; // the land it is about

    float Half => Size.X * 0.5f;

    public override void _Ready()
    {
        TextureFilter = TextureFilterEnum.LinearWithMipmaps;
    }

    /// After the camera has moved.
    public void Follow()
    {
        if (drawing == null && World.Instance.Plan is WorldPlan plan && plan != shown)
        {
            shown = plan;
            drawing = Task.Run(() => Picture(plan));
        }
        if (drawing is { IsCompleted: true })
        {
            if (drawing.IsFaulted) GD.PushError(drawing.Exception.ToString());
            else picture = ImageTexture.CreateFromImage(drawing.Result);
            drawing = null;
        }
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
            Shape(bellShape, at, 12.5f * Mathx.Lerp(1f, 0.8f, Mathx.Inverse(Rim, Rim + 0.3f, at.Length())), 0f, Director.Instance.WatchOf(arena.Number) switch
            {
                Watch.Rung => Palette.Iron.Dim(Mathx.Inverse(0.98f, Rim, at.Length())),
                Watch.Freed => Palette.Ember,
                _ => Palette.Ban
            });
        }
        foreach (Player p in Player.All)
            if (p != me) Shape(arrow, Place(p.GlobalPosition - middle, turn, Range), 9.5f, p.Yaw - turn, p.IsDown ? Palette.Blood : Palette.Cloth);
        Shape(arrow, Vector2.Zero, 11f, me.Yaw - turn, me.IsDown ? Palette.Blood : Palette.Bone);

        // On the edge itself, clear of the bells that wait inside of it.
        Vector2 north = (Vector2.One + Place(Mathx.Ahead, turn, 1f)) * Half;
        DrawCircle(north, 16f, Palette.Shadow, true, -1f, true);
        this.Words("N", new Rect2(north - Vector2.One * 20f, 40f, 40f), 26, Palette.Bone, HorizontalAlignment.Center);
    }

    /// Where on the map something lies that is this far away in the world: up is ahead, 1 is the edge.
    static Vector2 Place(Vector3 away, float turn, float range)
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

    /// With a dark border. at: 1 is the edge of the map.
    void Shape(Vector2[] outline, Vector2 at, float half, float turn, Color color)
    {
        DrawSetTransform((Vector2.One + Mathx.Clamp(at, Rim)) * Half, turn * Mathx.Rad);
        Vector2[] points = Array.ConvertAll(outline, p => p * half);
        DrawPolyline([.. points, points[0]], Palette.Shadow.Dark(0.4f, 0.9f * color.A), 4f, true);
        DrawColoredPolygon(points, color);
        DrawSetTransform(Vector2.Zero);
    }

    // ---------- the picture ----------

    /// Ash and ink: slopes by the light that falls on them, paths and arenas pale. North is down in it, as z is.
    static Image Picture(WorldPlan plan)
    {
        const float step = WorldPlan.Size / Pixels;
        var heights = new float[(Pixels + 1) * (Pixels + 1)];
        for (int z = 0; z <= Pixels; z++)
            for (int x = 0; x <= Pixels; x++) heights[z * (Pixels + 1) + x] = plan.Height(x * step - WorldPlan.Size * 0.5f, z * step - WorldPlan.Size * 0.5f);
        var dots = new byte[Pixels * Pixels * 3];
        for (int z = 0; z < Pixels; z++)
            for (int x = 0; x < Pixels; x++)
            {
                int here = z * (Pixels + 1) + x, dot = (z * Pixels + x) * 3;
                float east = (heights[here] - heights[here + 1]) / step, north = (heights[here + Pixels + 1] - heights[here]) / step; // east is at -x
                Vector2 at = new((x + 0.5f) * step - WorldPlan.Size * 0.5f, (z + 0.5f) * step - WorldPlan.Size * 0.5f);
                float arena = plan.ToArena(at), worn = 1f - Mathf.Min(plan.OffPath(at), Mathx.Inverse(WorldPlan.Flat, WorldPlan.Flat + 3f, arena)), light = Mathf.Clamp(1f + (east - north) * 0.7f, 0.55f, 1.5f);
                Color color = Mathx.Lerp(Palette.Stone, Palette.Floor, worn) * (0.8f * light);
                color = Mathx.Lerp(color, Palette.Shadow * 0.5f, Mathx.Inverse(0.7f, 1.5f, Mathf.Sqrt(east * east + north * north)));
                // How far its warlord goes.
                color = Mathx.Lerp(color, Palette.Bone, 0.45f * Mathx.Inverse(1.4f, 0.4f, Mathf.Abs(arena - Arena.Radius)));
                // Nobody gets over the mountains.
                color = Mathx.Lerp(color, Palette.Shadow * 0.5f, Mathx.Inverse(WorldPlan.Edge, WorldPlan.Edge + 25f, at.Length()));
                (dots[dot], dots[dot + 1], dots[dot + 2]) = ((byte)color.R8, (byte)color.G8, (byte)color.B8);
            }
        Image image = Image.CreateFromData(Pixels, Pixels, false, Image.Format.Rgb8, dots);
        image.GenerateMipmaps();
        return image;
    }
}
