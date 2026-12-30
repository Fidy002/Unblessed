namespace Unblessed;

/// What a hit does besides its damage.
public readonly struct Force
{
    public readonly float Jolt; // times what it counts towards a stun
    public readonly float Bleed; // share of its damage that also draws blood out, whatever is on the blade
    public readonly bool Blunt; // takes no limbs off
    public Force(float jolt, float bleed, bool blunt) { Jolt = jolt; Bleed = bleed; Blunt = blunt; }
    public static Force Plain => new(1f, 0f, false);
    /// Of striking with whatever guards, see PlayerAction.Bash.
    public static Force Bash => new(3f, 0f, true);
}
