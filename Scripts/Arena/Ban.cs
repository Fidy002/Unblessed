using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// A spell nobody gets through: slanting banderoles around a bell, or around the whole seat of the last warlord. As long as it holds
/// it has a body, and blades and arrows glance off. It has a physics layer of its own, so nobody can climb it and the view passes through.
/// Its scene says how large it is. Whoever owns it says whether it holds.
public sealed partial class Ban : Node3D
{
    public const uint Layer = 8;
    const float Seen = 130f;  // metres: from farther away nobody hears it fall

    static readonly List<Ban> all = new();
    static readonly Capsule[] one = new Capsule[1];

    /// Of its body, in metres. Tall counts from its foot, and is only asked of those a blade can reach.
    [Export] public float Wide = 5.4f, Tall = 12f;

    /// 0 to 1: how bright its light still is. Moved by the animation Fade.
    [Export(PropertyHint.Range, "0,1")] public float Glow = 1f;

    readonly List<Banderole> bands = new();
    readonly List<ShaderMaterial> looks = new();
    CollisionShape3D body;
    OmniLight3D light;
    AnimationPlayer turning, fading;
    float bright, blowAge = 99f;

    public bool Holds { get; private set; }

    public override void _EnterTree() => all.Add(this);
    public override void _ExitTree() => all.Remove(this);

    public override void _Ready()
    {
        body = GetNode<CollisionShape3D>("Body/Shape");
        light = GetNodeOrNull<OmniLight3D>("Light");
        turning = GetNode<AnimationPlayer>("Turning");
        fading = GetNode<AnimationPlayer>("Fading");
        // Each ban is struck for itself.
        var skin = GetNode<MeshInstance3D>("Skin");
        skin.MaterialOverride = Own(skin.MaterialOverride);
        ShaderMaterial cloth = null;
        foreach (Node node in GetNode("Bands").GetChildren())
        {
            if (node is not Banderole band) continue;
            bands.Add(band);
            if (cloth == null)
            {
                cloth = Own(band.Loop.MaterialOverride);
                cloth.NextPass = Own(cloth.NextPass);
            }
            band.Loop.MaterialOverride = cloth;
        }
        if (light != null) bright = light.LightEnergy;
        body.Disabled = true;
        Visible = turning.Active = false;
    }

    ShaderMaterial Own(Material shared)
    {
        var own = (ShaderMaterial)shared.Duplicate();
        looks.Add(own);
        return own;
    }

    /// quietly: it has not just been broken, it simply is not there.
    public void Set(bool holds, bool quietly)
    {
        if (holds == Holds) return;
        Holds = holds;
        body.SetDeferred(CollisionShape3D.PropertyName.Disabled, !holds);
        fading.Play("Fade");
        fading.Seek(0, true);
        if (holds || quietly) fading.Pause();
        foreach (Banderole band in bands) band.Set(holds, quietly);
        if (holds || quietly || PlayerCamera.Instance is not PlayerCamera view || view.GlobalPosition.DistanceTo(GlobalPosition) > Seen + Wide) return;
        Vector3 at = GlobalPosition + Vector3.Up * Mathf.Min(6f, Tall * 0.5f);
        Sfx.Play(Sound.Magic, at, 1f, 0.6f);
        Sfx.Play(Sound.Blast, at, 0.5f, 0.7f);
        view.Kick(0.3f);
    }

    /// Of a ban that hangs on several bells: whether the banderole of this one still holds.
    public void Hang(int bell, bool holds) => bands[bell].Set(holds, false);

    /// The one this blade has met, or null.
    public static Ban Struck(BladeTrace blade, float thickness, out Vector3 at)
    {
        at = default;
        foreach (Ban ban in all)
        {
            if (!ban.Holds) continue;
            Vector3 foot = ban.GlobalPosition;
            // Never far inside: a large one only counts near its skin, which is all that can be reached from outside.
            one[0] = new Capsule(foot, foot + Vector3.Up * Mathf.Max(0f, ban.Tall - ban.Wide), ban.Wide);
            if (blade.Touches(one, thickness, out at)) return ban;
        }
        return null;
    }

    /// It flares where it is struck. Only for the eye of whoever struck it.
    public void Glance(Vector3 at, float force)
    {
        blowAge = 0f;
        foreach (ShaderMaterial look in looks) look.SetShaderParameter("blow", new Vector4(at.X, at.Y, at.Z, force));
        Sfx.Play(Sound.Magic, at, 0.4f + 0.3f * force, 1.25f);
        Sfx.Play(Sound.Block, at, 0.4f * force, 1.3f);
        Sparks.Burst(at, (at - GlobalPosition).Flat(), 0.5f * force);
    }

    public override void _Process(double delta)
    {
        bool seen = Holds || fading.IsPlaying();
        foreach (Banderole band in bands)
        {
            band.Step((float)delta);
            seen |= band.Visible;
        }
        Visible = turning.Active = seen;
        if (!seen) return;
        blowAge += (float)delta;
        foreach (ShaderMaterial look in looks) look.SetShaderParameter("blow_age", blowAge);
        if (light != null) light.LightEnergy = bright * Glow * (1f + 3f * Mathf.Exp(-blowAge * 7f) + 0.12f * Mathf.Sin(Clock.Now * 1.3f));
    }
}
