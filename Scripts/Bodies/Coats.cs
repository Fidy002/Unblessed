using System;
using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// What can cover a skin. Each is the material of the same name in Art/Coats. Only ever add at the end.
public enum CoatKind : byte { None, Fur, Stone, Dirt, Bark, Feathers, Moss, Wax, Bone, Iron, Char, Pelt, Gold, Hide, Scales }

/// One wearer's own version of a coat. In a pack all share the kind, and everybody rolls the rest.
public struct CoatLook
{
    public CoatKind Kind;
    public Vector3 Seed; // where on it what lies
    public float Share;  // how much of it, 0 to above 1
    public float Shade;  // times its brightness
}

/// Puts coats on bodies, warlords and strays alike. A mesh that is to wear one needs its shape at rest in its second to fourth
/// texture channel (RestA, RestB, RestC, see Tools/convert_strays.py) and a skin made of Art/Shaders/skin.gdshader.
/// All who wear the same coat over the same skin share its materials; what is their own travels with their mesh.
public static class Coats
{
    const float ShortHair = 0.055f;
    const int UsualLayers = 16, MostLayers = 32, FewLayers = 10; // few: on a stray, of whom there are many
    const float StrayHair = 0.6f; // times the length
    /// How often a coat suits the element of its wearer. Otherwise it is any of them.
    const float Suits = 0.6f;
    static readonly Color Wax = new(0.8f, 0.68f, 0.52f); // the only one that is not painted in its own colour

    static readonly StringName Tint = "tint", CoatTint = "coat_tint", Seed = "coat_seed";
    static readonly string[] OfSkin = { "colour_map", "normal_map", "orm_map", "glow_map", "rough", "metal", "glow_strength" };
    static readonly Dictionary<(Material skin, CoatKind kind, float top, bool stray), Material> worn = new();

    /// The coats that belong to an element. Named twice: twice as likely.
    static CoatKind[] Of(Element e) => e switch
    {
        Element.Fire => new[] { CoatKind.Char, CoatKind.Char, CoatKind.Wax },
        Element.Thorn => new[] { CoatKind.Moss, CoatKind.Moss, CoatKind.Bark, CoatKind.Dirt },
        Element.Light => new[] { CoatKind.Feathers, CoatKind.Feathers, CoatKind.Gold, CoatKind.Wax },
        Element.Frost => new[] { CoatKind.Pelt, CoatKind.Stone, CoatKind.Fur },
        Element.Blood => new[] { CoatKind.Bone, CoatKind.Bone, CoatKind.Iron, CoatKind.Hide },
        _ => Array.Empty<CoatKind>()
    };

    /// A coat for something of this element: mostly one that suits it. The same on every machine for the same rng.
    public static CoatKind Pick(Element e, ref Rng rng)
    {
        bool suits = rng.Chance(Suits);
        CoatKind any = (CoatKind)rng.Range(1, (int)CoatKind.Scales + 1);
        CoatKind[] own = Of(e);
        int which = rng.Range(0, Mathf.Max(own.Length, 1));
        return suits && own.Length > 0 ? own[which] : any;
    }

    /// One wearer's own version of it.
    public static CoatLook Roll(CoatKind kind, ref Rng rng)
    {
        var look = new CoatLook { Kind = kind, Seed = new Vector3(rng.Range(0f, 40f), rng.Range(0f, 40f), rng.Range(0f, 40f)), Shade = rng.Range(0.82f, 1.15f) };
        float share = rng.Value;
        if (kind == CoatKind.None) return look;
        Vector2 spread = Find(kind).GetMeta("spread").AsVector2();
        look.Share = Mathx.Lerp(spread.X, spread.Y, share);
        return look;
    }

    public static ShaderMaterial Find(CoatKind kind) => GD.Load<ShaderMaterial>("res://Art/Coats/" + kind + ".tres");

    /// The colour of a skin, and of whatever covers it.
    public static void Dye(GeometryInstance3D part, Color tint) => part.SetInstanceShaderParameter(Tint, Linear(tint));

    static Vector3 Linear(Color c) { c = c.SrgbToLinear(); return new Vector3(c.R, c.G, c.B); }

    /// Lays a coat over a piece of skin; what the skin looked like shows wherever the coat leaves it bare.
    /// top: how high above its origin the skin ends.
    public static void Wear(MeshInstance3D part, ShaderMaterial skin, in CoatLook look, float top, bool stray = false)
    {
        if (look.Kind == CoatKind.None) { part.MaterialOverride = skin; return; }
        if (!worn.TryGetValue((skin, look.Kind, top, stray), out Material whole)) worn[(skin, look.Kind, top, stray)] = whole = Make(skin, look.Kind, top, stray);
        part.MaterialOverride = whole;
        part.SetInstanceShaderParameter(Seed, new Vector4(look.Seed.X, look.Seed.Y, look.Seed.Z, look.Share));
        part.SetInstanceShaderParameter(CoatTint, Linear((look.Kind == CoatKind.Wax ? Wax : Colors.White) * look.Shade));
    }

    static Material Make(ShaderMaterial skin, CoatKind kind, float top, bool stray)
    {
        ShaderMaterial coat = Find(kind);
        float hair = coat.GetShaderParameter("hair").AsSingle() * (stray ? StrayHair : 1f);
        ShaderMaterial Layer(float shell)
        {
            var both = (ShaderMaterial)coat.Duplicate();
            foreach (string name in OfSkin) if (skin.GetShaderParameter(name) is { VariantType: not Variant.Type.Nil } value) both.SetShaderParameter(name, value);
            both.SetShaderParameter("top", top);
            both.SetShaderParameter("hair", hair);
            both.SetShaderParameter("shell", shell);
            return both;
        }
        ShaderMaterial first = Layer(0f), last = first;
        if (hair <= 0f) return first;
        // The engine draws the skin once more for every material that follows: one layer of hair each.
        // They must not lie further apart on long hair, or it falls into slices.
        int count = stray ? FewLayers : Mathf.Clamp(Mathf.RoundToInt(UsualLayers * hair / ShortHair), UsualLayers / 2, MostLayers);
        for (int i = 1; i <= count; i++) last.NextPass = last = Layer(i / (count + 1f));
        return first;
    }
}
