using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// The elements on one body: what its blade carries, and what has hold of it. Purely for the eye, on every machine.
/// Whoever wears it calls Step once the pose of the picture is final.
public sealed partial class Aura : Node3D
{
    const float Seen = 70f; // metres from the camera
    const float BladeBreaths = 46f, BodyBreaths = 85f; // each second
    const int Roots = 4, Splinters = 27;

    /// What it carries on its blade.
    public Element Carries { get; set; } = Element.None;
    /// What has hold of it: see Ailments.Mask.
    public int Ailing { get; set; }

    readonly float[] grown = new float[Elements.Count], pace = new float[Elements.Count], owed = new float[Elements.Count];
    readonly OmniLight3D lamp = new() { OmniRange = 3.5f, OmniAttenuation = 1.5f, Visible = false };
    MultiMeshInstance3D roots, splinters;
    int before;
    float bladeOwed;
    Element carried = Element.None;

    public override void _Ready()
    {
        TopLevel = true;
        AddChild(lamp);
    }

    /// size: of the one who wears it, 1 for a man.
    public void Step(float dt, HurtBody flesh, in Edge blade, float size, bool shows)
    {
        Camera3D eye = GetViewport().GetCamera3D();
        if (!shows || eye == null || eye.GlobalPosition.DistanceTo(blade.Heel) > Seen)
        {
            lamp.Visible = false;
            if (roots != null) roots.Visible = false;
            if (splinters != null) splinters.Visible = false;
            System.Array.Clear(grown);
            before = Ailing;
            return;
        }
        Steel(dt, blade, size);
        Body(dt, flesh, size);
    }

    void Steel(float dt, in Edge blade, float size)
    {
        bool lit = Carries < Element.None, fresh = carried != Carries;
        carried = Carries;
        lamp.Visible = lit;
        if (!lit) return;
        float broad = Mathf.Min(1f + (size - 1f) * 0.5f, 3f);
        lamp.LightColor = Auras.Lamp(Carries);
        lamp.OmniRange = 3.5f * broad;
        lamp.LightEnergy = (1.6f + 0.35f * Mathf.Sin(Clock.Now * 9f) * Mathf.Sin(Clock.Now * 5.3f)) * broad;
        lamp.GlobalPosition = (blade.Heel + blade.Tip) * 0.5f;
        if (fresh) for (int i = 0; i < 30; i++) Puff(blade, 1.3f * broad);
        float metres = blade.Heel.DistanceTo(blade.Tip);
        for (bladeOwed += BladeBreaths * Mathf.Min(metres, 3f) * dt; bladeOwed >= 1f; bladeOwed--) Puff(blade, 0.75f * broad);
    }

    void Puff(in Edge edge, float size)
    {
        Vector3 away = Mathx.OnPlane(Chance.OnSphere(), (edge.Tip - edge.Heel).Normalized()).Normalized();
        Auras.Breathe(Carries, edge.Heel.Lerp(edge.Tip, Chance.Value) + away * (0.03f * size), away, size);
    }

    void Body(float dt, HurtBody flesh, float size)
    {
        IReadOnlyList<Capsule> parts = null;
        for (Element e = 0; e < Element.None; e++)
        {
            int i = (int)e;
            bool has = Ailments.In(Ailing, e), had = Ailments.In(before, e);
            grown[i] = Mathx.Damp(grown[i], has ? 1f : 0f, ref pace[i], has ? 0.12f : 0.16f, dt);
            if (!has && !had && grown[i] < 0.02f) { if (e == Element.Frost && splinters != null) splinters.Visible = false; if (e == Element.Thorn && roots != null) roots.Visible = false; continue; }
            parts ??= flesh.Parts;
            if (has && !had) TakesHold(e, Middle(parts), size);
            else if (had && !has) LetsGo(e, Middle(parts));
            if (has)
                for (owed[i] += BodyBreaths * (e == Element.Frost ? 0.7f : 1f) * dt; owed[i] >= 1f; owed[i]--)
                {
                    Capsule part = parts[Chance.Range(0, parts.Count)];
                    Vector3 away = Chance.OnSphere();
                    Auras.Breathe(e, part.A.Lerp(part.B, Chance.Value) + away * part.Radius, away, Mathf.Clamp(part.Radius / 0.13f, 0.7f, 4f));
                }
            if (e == Element.Frost) Rime(parts, grown[i]);
            if (e == Element.Thorn) Bind(flesh.Of(Spot.Feet), grown[i]);
        }
        before = Ailing;
    }

    MultiMeshInstance3D Pool(Mesh mesh, int most)
    {
        var pool = new MultiMeshInstance3D { Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh, InstanceCount = most }, CustomAabb = new Aabb(Vector3.One * -500f, Vector3.One * 1000f) };
        AddChild(pool);
        return pool;
    }

    /// Roots wound around its shins, from their lower ends up.
    void Bind(IReadOnlyList<Capsule> legs, float share)
    {
        roots ??= Pool(Auras.Coil, Roots);
        roots.Visible = true;
        for (int k = 0; k < Roots; k++)
        {
            Capsule leg = legs[k / 2 % legs.Count];
            (Vector3 low, Vector3 high) = leg.A.Y < leg.B.Y ? (leg.A, leg.B) : (leg.B, leg.A);
            Vector3 along = high - low;
            float wide = leg.Radius * 1.12f;
            Quaternion lie = Mathx.FromTo(Vector3.Up, along) * Mathx.Yaw(k / 2 * 70f + k % 2 * 180f);
            var size = new Vector3(wide, along.Length() * 1.15f * Mathf.Max(share, 0.01f) * (k % 2 == 0 ? 1f : 0.8f), wide);
            roots.Multimesh.SetInstanceTransform(k, new Transform3D(new Basis(lie.Normalized()) * Basis.FromScale(size), low - along * 0.12f));
        }
    }

    /// Splinters of ice stand out of it, the same ones in the same places for as long as it lasts.
    void Rime(IReadOnlyList<Capsule> parts, float share)
    {
        splinters ??= Pool(Auras.Shard, Splinters);
        splinters.Visible = true;
        for (int i = 0; i < Splinters; i++)
        {
            int p = i / 3 % parts.Count, k = i % 3;
            Capsule limb = parts[p];
            Vector3 along = (limb.B - limb.A).Normalized();
            Vector3 way = Mathx.Turn(p * 77f + k * 137f, along) * Mathx.Cross(along, Mathf.Abs(along.Y) > 0.9f ? Mathx.Right : Vector3.Up).Normalized();
            float size = limb.Radius * Mathf.Max(share, 0.01f) * (0.6f + 0.2f * ((p + k) % 3));
            splinters.Multimesh.SetInstanceTransform(i, new Transform3D(new Basis(Mathx.FromTo(Vector3.Up, way + along * 0.5f).Normalized()) * Basis.FromScale(new Vector3(size * 0.36f, size * 1.15f, size * 0.36f)),
                limb.A.Lerp(limb.B, 0.15f + 0.35f * k) + way * (limb.Radius * 0.6f)));
        }
    }

    static Vector3 Middle(IReadOnlyList<Capsule> parts)
    {
        Vector3 sum = Vector3.Zero;
        foreach (Capsule part in parts) sum += part.Middle;
        return sum / parts.Count;
    }

    static void TakesHold(Element e, Vector3 at, float size)
    {
        Auras.Burst(e, at, Vector3.Up * 0.4f, 1.8f * Mathf.Sqrt(size));
        switch (e)
        {
            case Element.Fire: Sfx.Play(Sound.Kindle, at, 0.8f); break;
            case Element.Thorn: Sfx.Play(Sound.Splinter, at, 0.55f, 0.75f); break;
            case Element.Light: Sfx.Play(Sound.Magic, at, 0.6f, 1.35f); break;
            case Element.Frost: Sfx.Play(Sound.Crumble, at, 0.5f, 1.7f); break;
            default:
                Sfx.Play(Sound.Gore, at, 0.8f);
                Blood.Burst(at, Vector3.Up * 1.2f, 1.3f);
                break;
        }
    }

    /// A brand goes off with the blow it was waiting for, roots tear.
    static void LetsGo(Element e, Vector3 at)
    {
        if (e is not (Element.Light or Element.Thorn)) return;
        Auras.Burst(e, at, Vector3.Up * 0.3f, e == Element.Light ? 1.4f : 0.7f);
        if (e == Element.Thorn) Sfx.Play(Sound.Splinter, at, 0.35f, 1.2f);
    }
}
