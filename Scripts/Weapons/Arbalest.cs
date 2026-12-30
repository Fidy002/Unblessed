using Godot;

namespace Unblessed;

/// How somebody shoots and loads a crossbow: Crossbow_Aim with the stock at his shoulder, Crossbow_Loose when it kicks, and Crossbow_Reload,
/// which takes as long as the weapon says. The string follows the marks below, so his left hand has to be there at those moments.
public sealed class Arbalest : Stance
{
    const string Aims = "Crossbow_Aim", Looses = "Crossbow_Loose", Loads = "Crossbow_Reload";
    public static readonly string[] Own = { Aims, Looses, Loads };

    // Shares of Crossbow_Reload: he begins to haul the string, it is on the catch, he has the bolt, it lies in there.
    const float Hauls = 0.14f, Hauled = 0.52f, Fetched = 0.74f, Laid = 0.93f;

    bool loading, loaded = true;
    float work, load = 1.4f;

    public Arbalest(Figure body, Mixer mixer) : base(body, mixer) { }

    public override bool Loaded { set => loaded = value; }
    public override void Reload(float seconds)
    {
        on = false;
        loaded = false;
        loading = true;
        work = 0f;
        load = Mathf.Max(seconds, 0.1f);
    }
    public override void Draw(float nockTime, float drawTime) { base.Draw(nockTime, drawTime); loading = false; loaded = true; }
    public override void Loose() { base.Loose(); loaded = false; }
    public override void Rest() { base.Rest(); if (loading && work > 0.95f) loaded = true; loading = false; }

    public override void Apply(float dt, HeldWeapon bow, Vector3 aim)
    {
        time += dt;
        since += dt;
        if (loading) work = Mathf.Min(1f, work + dt / load);
        bool busy = loading && work < 0.97f;
        weight = Mathx.Damp(weight, on || busy ? 1f : 0f, ref weightPace, on ? 0.065f : busy ? 0.1f : 0.13f, dt);
        if (weight > 0.002f)
        {
            if (loading) Play(dt, Loads, work * mixer.Length(Loads), 0.15f);
            else if (on && PlayOwn(dt)) { }
            else if (on && loosed) Play(dt, Looses, Mathf.Min(since, mixer.Length(Looses)), 0.03f);
            else if (on) Play(dt, Aims, Mathx.Repeat(time, mixer.Length(Aims)), 0.15f);
            Lay(dt, on ? aim : aim.Flat().Normalized());
        }

        float pulled = loading ? Mathx.Smooth(0f, 1f, Mathx.Inverse(Hauls, Hauled, work)) : loaded ? 1f : 0f;
        bow.Bend(pulled > 0.01f ? Mathx.Lerp(bow.StringRest, bow.Latch, pulled) : null, pulled, loosed ? 0.03f * Mathf.Exp(-12f * since) * Mathf.Cos(since * 110f) : 0f);
        bow.ShowArrow(loaded || loading && work > Fetched);
        bow.Lay(loading && work > Fetched && work < Laid ? left.Hand.Position : bow.Latch, bow.Grip.Forward);
        From = bow.Latch + bow.Grip.Forward * 0.2f;
    }
}
