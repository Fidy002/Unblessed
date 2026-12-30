using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// Covers the skin of a warlord with a second material: moss, feathers, bone, rust and so on. Which one: Coats.Pick.
/// How much of it and where is different on every warlord.
public sealed class SkinCoat : Growth
{
    /// The boss lab wants to see this one. Null: whatever comes.
    public static CoatKind? Wanted { get; set; }

    public CoatKind Kind => look.Kind;

    readonly List<int> under = new(); // where drops may fall from
    CoatLook look;
    Motes drops; // only of a coat that runs
    float wait;
    bool dead;

    /// The coat of this warlord, None if it comes bare. Known from its genome alone, long before it stands there.
    public static CoatKind Of(WarlordGenome g)
    {
        var die = FiendRig.GrowthDie(g);
        return Draw(g.Kind, ref die).Exists(growth => growth is SkinCoat) ? Drawn(g) : CoatKind.None;
    }

    static CoatKind Drawn(WarlordGenome g)
    {
        var rng = new Rng(unchecked(g.Seed * 92821 + 41));
        return Coats.Pick(g.Element, ref rng);
    }

    /// What the lab has asked for, put into or taken out of what was drawn.
    public static List<Growth> Heed(List<Growth> drawn)
    {
        if (Wanted == null) return drawn;
        drawn.RemoveAll(g => g is SkinCoat);
        // First of all, since spare arms put on what the body already wears.
        if (Wanted != CoatKind.None) drawn.Insert(0, new SkinCoat());
        return drawn;
    }

    /// The Koloss has a clean skin made for it alone, with plates of bone: that takes the place of this coat.
    bool Fits => Rig.Genome.Kind == Unblessed.Kind.Koloss && look.Kind == CoatKind.Bone;

    protected override void Grow(ref Rng rng)
    {
        look = Coats.Roll(Wanted ?? Drawn(Rig.Genome), ref rng);
        Rig.Coat = this;
        if (Fits) return;
        foreach (MeshInstance3D part in Rig.Skin)
            Dress(part, Rig.Genome.Kind == Unblessed.Kind.Koloss ? GD.Load<ShaderMaterial>("res://Art/Koloss/Materials/Painted.tres") : (ShaderMaterial)part.Mesh.SurfaceGetMaterial(0), Rig.Stature);
        if (!Coats.Find(look.Kind).GetShaderParameter("drips").AsBool()) return;
        drops = new Motes(40, false, Stage.Texture<Texture2D>("BloodDrop")) { Gravity = 9.81f, Tint = new Color(0.86f, 0.74f, 0.55f), Streak = 0.02f };
        drops.Look.SetShaderParameter("tint", drops.Tint);
        Stage.Add(drops);
        for (int i = 0; i < Map.Skins.Length; i++)
            if (Map.Skins[i].Zone is Zone.Arms or Zone.Chest or Zone.Head or Zone.Back && Map.IsBare(i)) under.Add(i);
    }

    /// Whether this body shows the clean skin and not a coat.
    public static bool Clean(FiendRig rig) => rig.Genome.Kind == Unblessed.Kind.Koloss && (rig.Coat == null || rig.Coat.Fits);

    /// Lays the same coat over one more piece of skin. top: how high above its origin the skin ends.
    public void Dress(MeshInstance3D part, ShaderMaterial skin, float top) => Coats.Wear(part, skin, look, top);

    /// Only for the eye, so every machine may drip as it likes.
    public override void Follow(float dt)
    {
        if (dt <= 0f || dead || under.Count == 0 || (wait -= dt) > 0f) return;
        wait = Chance.Range(0.15f, 0.7f);
        Map.Place(Map.Skins[under[Chance.Range(0, under.Count)]].Spot, out Vector3 point, out Vector3 normal);
        drops.Throw(point + normal * (0.01f * Rig.Size), Rig.Velocity * 0.5f, Chance.Range(0.012f, 0.024f) * Rig.Size, Mathf.Sqrt(2f * Mathf.Max(point.Y - Rig.Ground, 0.05f) / 9.81f));
    }

    public override void Die() => dead = true;
    public override void Gone() { if (GodotObject.IsInstanceValid(drops)) drops.QueueFree(); }
}
