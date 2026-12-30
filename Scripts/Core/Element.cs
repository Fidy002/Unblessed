using Godot;

namespace Unblessed;

/// What a blow carries besides steel. So far only its light has moved over from the old engine.
public enum Element : byte { Fire, Thorn, Light, Frost, Blood, None }

public static class Elements
{
    static Shine Glow(float r, float g, float b, float core, float r2, float g2, float b2, float rim) => new(new Color(r, g, b) * core, new Color(r2, g2, b2) * rim);

    public static Shine Of(Element element) => element switch
    {
        Element.Fire => Glow(1f, 0.62f, 0.24f, 2.6f, 1f, 0.2f, 0.03f, 1.9f),
        Element.Thorn => Glow(0.85f, 0.95f, 0.45f, 1.7f, 0.35f, 0.62f, 0.1f, 1.6f),
        Element.Light => Glow(1f, 0.96f, 0.82f, 3f, 1f, 0.84f, 0.48f, 1.9f),
        Element.Frost => Glow(0.75f, 0.93f, 1f, 2.4f, 0.16f, 0.45f, 1f, 1.9f),
        Element.Blood => Glow(1f, 0.3f, 0.22f, 2f, 0.8f, 0.02f, 0.05f, 1.9f),
        _ => Glow(1f, 0.95f, 0.9f, 1.7f, 0.8f, 0.72f, 0.62f, 1.5f)
    };
}
