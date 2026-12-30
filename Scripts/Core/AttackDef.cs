using Godot;

namespace Unblessed;

/// Back: from the other side. Cast: up with everything, held there, and down into the ground.
public enum Swing : byte { Side, Overhead, Thrust, Spin, Back, Cast }

/// One attack as a timeline: windup (readable), active (can hit), recovery (punishable).
/// What it hits is not written here: the blade itself decides, see BladeTrace. Only a Shock reaches further than the weapon.
public readonly struct AttackDef
{
    public readonly Swing Swing;
    public readonly float Windup, Active, Recovery;
    public readonly float Damage, Lunge;
    public readonly bool Heavy;
    /// Metres a wave runs out over the ground when the blow lands. 0: no wave.
    public readonly float Shock;
    /// By which share the blade cuts further than its steel. The trail shows it.
    public readonly float Longer;

    /// Seconds of the windup it stays drawn back before it lets go. Until then nobody can tell it from any other blow.
    public readonly float Hold;

    public AttackDef(Swing swing, float windup, float active, float recovery,
        float damage, float lunge = 0f, bool heavy = false, float shock = 0f, float longer = 0f, float hold = 0f)
    {
        Swing = swing; Windup = windup; Active = active; Recovery = recovery;
        Damage = damage; Lunge = lunge; Heavy = heavy; Shock = shock; Longer = longer; Hold = hold;
    }

    public float Duration => Windup + Active + Recovery;

    /// The moment within the swing at which a blow from above meets the ground.
    public float Lands => Windup + Active * 0.7f;

    /// The same blow with another step in it.
    public AttackDef Stepping(float metres) => new(Swing, Windup, Active, Recovery, Damage, metres, Heavy, Shock, Longer, Hold);

    /// The same blow from a body that is stiff with cold. by: times the time it takes.
    public AttackDef Slowed(float by) => new(Swing, Windup * by, Active, Recovery * by, Damage, Lunge, Heavy, Shock, Longer, Hold * by);

    /// Whether the blade was live at any point since the last frame. Testing only the current moment
    /// would let a slow machine step right over a short window and never land a hit.
    public bool WasLive(float before, float now) => now >= Windup && before < Windup + Active;

    /// Speed of a lunge that has run for this long out of so many seconds: it gathers and runs out, and covers its metres exactly.
    public float LungeSpeed(float at, float seconds)
    {
        if (seconds <= 0f) return 0f;
        float share = at / seconds;
        return share <= 0f || share >= 1f ? 0f : Lunge / seconds * 6f * share * (1f - share);
    }
}
