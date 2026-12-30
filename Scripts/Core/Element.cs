using Godot;

namespace Unblessed;

/// What a god leaves in flesh and steel.
public enum Element : byte { Fire, Thorn, Light, Frost, Blood, None }

/// The rules of the elements, and every number behind them. Tune them here.
/// A blow fills the measure of its element in whoever it meets. Full, it takes hold: see Ailments.
public static class Elements
{
    public const int Count = 5;

    /// Times the damage: against its prey, against its own kind.
    public const float Strong = 1.4f, Feeble = 0.75f;
    /// Times what it fills: against its prey, against its own kind.
    const float SoaksStrong = 1.8f, SoaksFeeble = 0.35f;
    /// How much of its damage a blow fills in: a warlord's weapon, what it throws or calls, and what gets past a shield.
    public const float ByWeapon = 1f, ByArt = 1.5f, ThroughShield = 0.35f;
    /// How much a body takes before something takes hold: a player, a warlord of a man's build, a stray.
    public const float PlayerHolds = 100f, WarlordHolds = 110f, StrayHolds = 30f;
    /// Times what a blow fills in while there is oil on the blade.
    public const float ByOil = 1.5f;

    // Fire: a share of a warlord's whole life each second, a player's health each second. It never takes the last bit.
    public const float BurnShare = 0.012f, BurnPlayer = 2.4f, RollQuenches = 2f; // seconds a roll takes off it
    // Blood: all at once.
    public const float BleedShare = 0.07f, BleedPlayer = 16f;
    /// Strays have so little life that shares of it would not be felt.
    public const float StrayShare = 5f;
    // Light: times the next blow.
    public const float Branded = 1.5f;
    // Frost: times how fast a body walks; times how long a warlord's blow takes; times how fast breath comes back.
    public const float Slow = 0.62f, SlowBlow = 1.3f, SlowBreath = 0.5f;
    // Thorn: how much of a roll is left if roots have to be torn first.
    public const float TornRoll = 0.6f;

    /// Seconds it has hold of a body. Roots hold only briefly, a brand waits for its blow, blood only drips on.
    public static float Lasts(Element e) => e switch
    {
        Element.Fire => 5f,
        Element.Thorn => 2.4f,
        Element.Light => 9f,
        Element.Frost => 5.5f,
        _ => 1.4f
    };

    /// Fire eats thorns, thorns drink blood, blood defiles light, light melts frost, frost quenches fire.
    public static Element Prey(Element e) => e switch
    {
        Element.Fire => Element.Thorn,
        Element.Thorn => Element.Blood,
        Element.Blood => Element.Light,
        Element.Light => Element.Frost,
        Element.Frost => Element.Fire,
        _ => Element.None
    };

    /// Times its damage. nature: what the struck one is made of, or carries on his blade.
    public static float Hurts(Element blow, Element nature) => Against(blow, nature, Strong, Feeble);
    /// Times what it fills.
    public static float Soaks(Element blow, Element nature) => Against(blow, nature, SoaksStrong, SoaksFeeble);

    static float Against(Element blow, Element nature, float strong, float feeble) =>
        blow >= Element.None || nature >= Element.None ? 1f : blow == nature ? feeble : Prey(blow) == nature ? strong : 1f;

    static Shine Glow(float r, float g, float b, float core, float r2, float g2, float b2, float rim) => new(new Color(r, g, b) * core, new Color(r2, g2, b2) * rim);

    /// The colours of its light.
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
