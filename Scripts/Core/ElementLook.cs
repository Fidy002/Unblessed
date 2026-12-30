using Godot;

namespace Unblessed;

/// How an element looks when it comes out of the ground. A new element needs one entry here and one in Elements.Of.
public struct ElementLook
{
    public Color Core, Rim, Smoke;     // its heart, its edge, and what hangs in the air afterwards
    public Color Matter;               // what thorns and ice are made of
    public bool Pierces;               // spikes come out of the ground; otherwise it burns
    public int Ground;                 // what the ground turns into, see Tools/build_grounds.py
    public float Embers, Rise;         // how many sparks announce it, and how fast they rise; below 0 they sink

    public static ElementLook Of(Element element)
    {
        if (element >= Element.None) return Plain(new Color(0.8f, 0.72f, 0.62f) * 1.5f);
        Shine shine = Elements.Of(element);
        ElementLook its = element switch
        {
            Element.Fire => new ElementLook { Smoke = new Color(0.1f, 0.09f, 0.09f, 0.6f), Embers = 1f, Rise = 1.6f },
            Element.Thorn => new ElementLook { Smoke = new Color(0.33f, 0.28f, 0.21f, 0.6f), Matter = new Color(0.16f, 0.12f, 0.08f), Pierces = true, Embers = 0.5f, Rise = 0.5f },
            Element.Light => new ElementLook { Smoke = new Color(0.55f, 0.52f, 0.45f, 0.35f), Embers = 0.8f, Rise = 2.4f },
            Element.Frost => new ElementLook { Smoke = new Color(0.5f, 0.6f, 0.72f, 0.4f), Matter = new Color(0.45f, 0.65f, 0.85f), Pierces = true, Embers = 0.7f, Rise = -0.25f },
            _ => new ElementLook { Smoke = new Color(0.2f, 0.03f, 0.03f, 0.55f), Matter = new Color(0.72f, 0.62f, 0.5f), Pierces = true, Embers = 0.7f, Rise = 0.9f }
        };
        its.Core = shine.Core;
        its.Rim = shine.Rim;
        its.Ground = (int)element;
        return its;
    }

    /// Bare force in any colour: broken ground, and nothing else.
    public static ElementLook Plain(Color rim) => new()
    {
        Core = Mathx.Lerp(rim, Colors.White * Mathf.Max(rim.R, Mathf.Max(rim.G, rim.B)), 0.55f) * 1.4f, Rim = rim, Smoke = new Color(0.33f, 0.3f, 0.27f, 0.5f),
        Matter = new Color(0.3f, 0.28f, 0.26f), Ground = (int)Element.None, Embers = 0.6f, Rise = 1f
    };

    public static implicit operator ElementLook(Shine shine) => Plain(shine.Rim) with { Core = shine.Core };
}
