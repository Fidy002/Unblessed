using System;
using System.Threading.Tasks;
using Godot;

namespace Unblessed;

/// The land as a drawing seen from above. Made once for every land, away from the main thread: a small one at once,
/// and after it a sharp one for the large map.
public static class LandPicture
{
    const int Small = 768, Large = 2048; // pixels

    static Task<Image> drawing;
    static WorldPlan shown; // the land it is about
    static bool sharp;      // that is what is being drawn

    /// Null until it is there.
    public static Texture2D Rough { get; private set; }
    /// The best there is so far.
    public static Texture2D Fine { get; private set; }

    /// With every picture.
    public static void Tick()
    {
        if (drawing is { IsCompleted: true })
        {
            if (drawing.IsFaulted) GD.PushError(drawing.Exception.ToString());
            else if (shown == World.Instance?.Plan)
            {
                Fine = ImageTexture.CreateFromImage(drawing.Result);
                if (!sharp) Rough = Fine;
            }
            drawing = null;
            if (!sharp && shown == World.Instance?.Plan) Begin(true);
        }
        if (drawing == null && World.Instance?.Plan is WorldPlan plan && plan != shown)
        {
            shown = plan;
            Begin(false);
        }
    }

    static void Begin(bool fine)
    {
        sharp = fine;
        WorldPlan plan = shown;
        drawing = Task.Run(() => Draw(plan, fine ? Large : Small));
    }

    /// Every biome in its own colour, slopes by the light that falls on them, paths and arenas pale, or dark where the land itself is pale. North is down in it, as z is.
    static Image Draw(WorldPlan plan, int side)
    {
        float step = WorldPlan.Size / side;
        var heights = new float[(side + 1) * (side + 1)];
        for (int z = 0; z <= side; z++)
            for (int x = 0; x <= side; x++) heights[z * (side + 1) + x] = plan.Height(x * step - WorldPlan.Size * 0.5f, z * step - WorldPlan.Size * 0.5f);
        var dots = new byte[side * side * 3];
        Span<float> shares = stackalloc float[Biomes.Count];
        for (int z = 0; z < side; z++)
            for (int x = 0; x < side; x++)
            {
                int here = z * (side + 1) + x, dot = (z * side + x) * 3;
                float east = (heights[here] - heights[here + 1]) / step, north = (heights[here + side + 1] - heights[here]) / step; // east is at -x
                Vector2 at = new((x + 0.5f) * step - WorldPlan.Size * 0.5f, (z + 0.5f) * step - WorldPlan.Size * 0.5f);
                float arena = plan.ToArena(at), worn = 1f - Mathf.Min(plan.OffPath(at), Mathx.Inverse(WorldPlan.Flat, WorldPlan.Flat + 3f, arena)), light = Mathf.Clamp(1f + (east - north) * 0.7f, 0.55f, 1.5f);
                plan.Shares(at, 5f, shares);
                Color land = Colors.Black;
                for (int i = 0; i < shares.Length; i++) land += Biomes.Of((Biome)i).Map * shares[i];
                bool pale = land.Luminance > 0.6f;
                Color color = Mathx.Lerp(land, pale ? Palette.Stone : Palette.Floor, worn * (pale ? 0.6f : 0.8f)) * (0.8f * light);
                color = Mathx.Lerp(color, Palette.Shadow * 0.5f, Mathx.Inverse(0.7f, 1.5f, Mathf.Sqrt(east * east + north * north)));
                // How far its warlord goes.
                color = Mathx.Lerp(color, pale ? Palette.Shadow : Palette.Bone, 0.45f * Mathx.Inverse(1.4f, 0.4f, Mathf.Abs(arena - Arena.Radius)));
                // Around it lies the sea, paler where it is shallow.
                if (plan.Coast.Out(at) > -45f) color = Mathx.Lerp(color, Mathx.Lerp(new Color(0.2f, 0.33f, 0.35f), new Color(0.06f, 0.12f, 0.15f), Mathx.Inverse(Coast.Sea, Coast.Sea - 3f, heights[here])), Mathx.Inverse(Coast.Sea + 0.5f, Coast.Sea - 0.3f, heights[here]));
                (dots[dot], dots[dot + 1], dots[dot + 2]) = ((byte)color.R8, (byte)color.G8, (byte)color.B8);
            }
        Image image = Image.CreateFromData(side, side, false, Image.Format.Rgb8, dots);
        image.GenerateMipmaps();
        return image;
    }
}
