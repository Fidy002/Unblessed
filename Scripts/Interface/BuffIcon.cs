using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// One icon on its plate: a picture from Art/Interface/Icons, a number in the corner, and a ring that runs out with it.
/// All in one colour, bone on dark. What harms him is the other way round, dark on bone.
public sealed class BuffIcon
{
    const float Glyph = 0.9f, BaneGlyph = 0.76f; // of the plate

    static readonly Dictionary<string, Texture2D> pictures = new();
    public static Texture2D Picture(string name) => pictures.TryGetValue(name, out Texture2D known) ? known : pictures[name] = GD.Load<Texture2D>("res://Art/Interface/Icons/" + name + ".png");

    readonly Texture2D glyph;
    readonly float size;
    readonly int letters;
    readonly bool bane, plated;
    string number = "";
    float whole, age, ring, bright = 1f;

    public bool Visible { get; private set; }

    public BuffIcon(string picture, float size, bool bane = false, bool plated = true, int letters = 22) =>
        (glyph, this.size, this.bane, this.plated, this.letters) = (Picture(picture), size, bane, plated, letters);

    /// Comes in a little too large and settles.
    public void Show(bool visible)
    {
        if (visible != Visible) { Visible = visible; age = 0f; }
        if (visible) age += Clock.Delta; else whole = 0f;
    }

    /// The number in the corner. A one says nothing unless always is set.
    public void Count(int count, bool always = false) => number = count > 1 || always ? count.ToString() : "";

    /// Faint when there is nothing left of it, it is not ready, or has no hold of him yet.
    public void Light(bool lit) => bright = Mathx.Lerp(bright, lit ? 1f : 0.35f, Mathx.Fade(12f, Clock.Delta));

    public void Ring(float share) => ring = Mathx.Clamp01(share);

    /// Shown while something gathers, 0 to 1, that has no hold of him yet: faint, the ring filling.
    public void Gathers(float share)
    {
        whole = 0f;
        Show(share > 0.01f);
        Light(false);
        Ring(share);
    }

    /// Shown while there are seconds left, the ring full when it began. In the last three seconds it breathes.
    public void Last(float left)
    {
        if (left > 0f && whole <= 0f) age = 0f; // now it takes hold, also if it was there before, filling
        Show(left > 0f);
        if (left <= 0f) return;
        whole = Mathf.Max(whole, left);
        Ring(left / whole);
        bright = 1f - 0.6f * Mathx.Inverse(3f, 2f, left) * (0.5f - 0.5f * Mathf.Cos((3f - left) * 7f));
    }

    public void Draw(CanvasItem on, Vector2 middle, float alpha = 1f)
    {
        if (!Visible) return;
        float wide = size * (1f + 0.45f * Mathf.Exp(-9f * age));
        Rect2 Around(float share) => new(middle - Vector2.One * (wide * share * 0.5f), Vector2.One * (wide * share));
        // The bright one of the two is the one that fades.
        if (plated) on.DrawTextureRect(Picture(bane ? "PlateBane" : "Plate"), Around(1f), false, new Color(1f, 1f, 1f, alpha * (bane ? bright : 1f)));
        on.DrawTextureRect(glyph, Around(bane ? BaneGlyph : Glyph), false, (bane ? Palette.Shadow : Palette.Bone).Dim(alpha * (bane ? 1f : bright)));
        on.Slice(Picture("Ring"), Around(1f), ring, Palette.Bone.Dim(alpha));
        Vector2 corner = middle + Vector2.One * (wide * 0.5f + 5f);
        on.Words(number, new Rect2(corner - new Vector2(40f, 28f), 40f, 28f), letters, Palette.Bone.Dim(alpha), HorizontalAlignment.Right, VerticalAlignment.Bottom);
    }
}
