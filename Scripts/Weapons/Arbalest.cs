using Godot;

namespace Unblessed;

/// How somebody shoots and loads a crossbow. To shoot, the stock goes to his right shoulder and the left hand under it. To load, it points
/// at the ground before him, the left hand hauls the string back to the catch, bends down for a bolt and lays it in.
public sealed class Arbalest : Stance
{
    const float Twist = 28f; // degrees his chest turns side on
    const float Hauled = 0.52f, Fetched = 0.74f; // shares of the loading: the string is on the catch, he has the bolt

    bool loading, loaded = true;
    float work, load = 1.4f, bent, bentPace;

    public Arbalest(Figure body) : base(body) { }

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
        weight = Mathx.Damp(weight, on ? 1f : 0f, ref weightPace, on ? 0.065f : 0.13f, dt);
        bent = Mathx.Damp(bent, loading && work < 0.97f ? 1f : 0f, ref bentPace, 0.1f, dt);
        Vector3 up = Vector3.Up, side;

        if (weight > 0.002f)
        {
            aim = Face(dt, aim, Twist, weight, out side);
            float kick = loosed ? Mathf.Exp(-10f * since) * Mathf.Sin(Mathf.Min(since * 26f, Mathf.Pi)) : 0f; // the stock hits his shoulder
            Vector3 grip = right.Upper.Position + aim * (0.3f * right.Length / 0.55f - 0.09f * kick) - side * 0.07f + up * 0.03f;
            TwoBone.Bend(right.Upper, right.Lower, right.Hand, grip, side * 0.8f - up * 0.6f, weight);
            Turn(right.Hand, bow.Grip, Mathx.Turn(-9f * kick, side) * Mathx.Look(aim, up), weight);
            // The other hand under it.
            TwoBone.Bend(left.Upper, left.Lower, left.Hand, bow.Fore - aim * 0.06f - up * 0.03f, -side * 0.6f - up * 0.9f, weight);
            left.Hand.Rotation = Blend(left.Hand.Rotation, Mathx.Look(up, aim) * left.Palm, weight);
        }

        float pulled = loaded ? 1f : 0f;
        Vector3 catching = bow.Latch;
        if (bent > 0.002f)
        {
            Vector3 ahead = aim.Flat().Normalized();
            side = Mathx.Cross(up, ahead);
            // The harder he hauls, the further he leans back into it.
            float haul = Mathx.Smooth(0f, 1f, Mathx.Inverse(0.14f, Hauled, work)), strain = Mathf.Sin(haul * Mathf.Pi);
            chest.Rotation = Mathx.Turn(bent * (24f - 16f * strain), side) * chest.Rotation;
            head.Rotation = Mathx.Turn(bent * 16f, side) * head.Rotation;
            Vector3 nose = (ahead * 0.55f - up * 0.85f - side * 0.15f).Normalized(), over = Mathx.Cross(nose, side);
            Vector3 grip = right.Upper.Position + (ahead * 0.5f - up * 0.52f - side * 0.18f) * right.Length;
            TwoBone.Bend(right.Upper, right.Lower, right.Hand, grip, side * 0.8f - ahead * 0.5f, bent);
            Turn(right.Hand, bow.Grip, Mathx.Look(nose, over), bent);

            Vector3 rest = bow.StringRest, top = bow.Latch, hand;
            Vector3 pouch = chest.Position - up * 0.42f - side * 0.2f + ahead * 0.1f;
            if (work < Hauled) hand = Mathx.Lerp(rest, top, haul);
            else if (work < Fetched) hand = Mathx.Lerp(top, pouch, Mathx.Smooth(0f, 1f, Mathx.Inverse(Hauled, Fetched, work)));
            else hand = Mathx.Lerp(pouch, top + nose * 0.12f, Mathx.Smooth(0f, 1f, Mathx.Inverse(Fetched, 0.93f, work)));
            TwoBone.Bend(left.Upper, left.Lower, left.Hand, hand + over * 0.04f - nose * 0.05f, -side * 0.8f - ahead * 0.3f, bent);
            left.Hand.Rotation = Blend(left.Hand.Rotation, Mathx.Look(-over, nose) * left.Palm, bent * 0.8f);
            if (loading) pulled = haul;
            catching = Mathx.Lerp(bow.StringRest, bow.Latch, pulled);
        }

        bow.Bend(pulled > 0.01f ? catching : null, pulled, loosed ? 0.03f * Mathf.Exp(-12f * since) * Mathf.Cos(since * 110f) : 0f);
        bow.ShowArrow(loaded || loading && work > Fetched);
        bow.Lay(loading && work > Fetched && work < 0.93f ? left.Hand.Position : bow.Latch, bow.Grip.Forward);
        From = bow.Latch + bow.Grip.Forward * 0.2f;
    }
}
