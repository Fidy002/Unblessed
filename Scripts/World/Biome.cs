using Godot;

namespace Unblessed;

/// The regions of the land; one lies around every arena, and the ash always around the hill in the middle.
/// Rye: harvest that nobody brings in, red with poppies. Forest: black firs over moss, with shrines at the wayside. Heath: violet, under
/// birches and standing stones. Salt: a white, dry sea bed where penitents have turned to pillars. Ash: burnt land that still smoulders.
/// Snow: deep snow under a grey sky. Shore: dunes and a beach, the only way down to the water.
public enum Biome { Rye, Forest, Heath, Salt, Ash, Snow, Shore }

/// What makes them differ in numbers. How they look up close is in the materials named after them.
public static class Biomes
{
    public const int Count = 7;

    /// hills: how much of the usual ups and downs. lift: metres it lies higher than the rest. Wide: how much of the great heights and lowlands
    /// it takes part in. Sheer: how readily its slopes break off into cliffs, see WorldPlan.Lie.
    /// Then how many cliffs of each kind stand around one arena, and its colour on a map. Snow: metres of it that lie there, see Snow.
    public readonly record struct Land(float Hills, float Lift, int Terraces, int Pits, int Needles, int Outcrops, Color Map, float Wide, float Sheer, float Snow = 0f);

    static readonly Land[] lands =
    {
        new(0.8f, 1f, 0, 0, 0, 3, new Color(0.62f, 0.5f, 0.26f), 0.85f, 0.8f),
        new(1.1f, 5f, 1, 3, 0, 5, new Color(0.17f, 0.25f, 0.15f), 1f, 1f),
        new(0.9f, 10f, 3, 0, 0, 5, new Color(0.42f, 0.3f, 0.42f), 1f, 1f),
        new(0.25f, -7f, 0, 1, 10, 2, new Color(0.8f, 0.78f, 0.73f), 0.5f, 1f),
        new(1f, 3f, 0, 3, 9, 5, new Color(0.19f, 0.17f, 0.17f), 1f, 1f),
        new(1.25f, 7f, 2, 0, 0, 6, new Color(0.86f, 0.9f, 0.95f), 0f, 0f, 0.45f),
        new(0.55f, -9f, 0, 0, 2, 2, new Color(0.72f, 0.63f, 0.45f), 0.2f, 0.3f)
    };
    public static Land Of(Biome biome) => lands[(int)biome];

    /// Colours of whatever grows, by biome: at its root, fresh, dry, dead, all of it from afar, and its flowers.
    public static readonly Color[]
        Root = { new(0.27f, 0.23f, 0.11f), new(0.07f, 0.1f, 0.045f), new(0.16f, 0.14f, 0.1f), new(0.5f, 0.47f, 0.41f), new(0.06f, 0.055f, 0.055f), new(0.42f, 0.43f, 0.44f), new(0.4f, 0.35f, 0.23f) },
        Lush = { new(0.54f, 0.49f, 0.23f), new(0.15f, 0.26f, 0.11f), new(0.29f, 0.32f, 0.18f), new(0.62f, 0.6f, 0.49f), new(0.18f, 0.17f, 0.155f), new(0.5f, 0.5f, 0.46f), new(0.47f, 0.5f, 0.31f) },
        Dry = { new(0.74f, 0.61f, 0.32f), new(0.27f, 0.31f, 0.13f), new(0.42f, 0.32f, 0.3f), new(0.7f, 0.64f, 0.52f), new(0.27f, 0.24f, 0.21f), new(0.62f, 0.58f, 0.5f), new(0.67f, 0.6f, 0.39f) },
        Dead = { new(0.5f, 0.38f, 0.2f), new(0.3f, 0.23f, 0.13f), new(0.34f, 0.26f, 0.21f), new(0.58f, 0.49f, 0.4f), new(0.12f, 0.1f, 0.1f), new(0.4f, 0.35f, 0.3f), new(0.5f, 0.41f, 0.27f) },
        Afar = { new(0.57f, 0.48f, 0.25f), new(0.14f, 0.19f, 0.09f), new(0.37f, 0.27f, 0.35f), new(0.8f, 0.78f, 0.74f), new(0.14f, 0.13f, 0.135f), new(0.75f, 0.77f, 0.8f), new(0.58f, 0.52f, 0.36f) },
        Bloom = { new(0.66f, 0.06f, 0.04f), new(0.86f, 0.85f, 0.78f), new(0.56f, 0.25f, 0.53f), new(0.66f, 0.2f, 0.19f), new(0.3f, 0.26f, 0.24f), new(0.45f, 0.05f, 0.05f), new(0.52f, 0.55f, 0.68f) };

    /// Whatever is made of stone is of the stone of its land: res://Art/Biomes/<what><Biome>.tres
    public static Material Stone(string what, Biome biome) => GD.Load<Material>($"res://Art/Biomes/{what}{biome}.tres");
}
