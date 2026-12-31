using Godot;

namespace Unblessed;

/// How somebody shoots with a staff: Staff/Raise takes as long as the weapon says, and all that time a light grows at its head. Staff/Hold goes on
/// until he lets go, and with Staff/Cast he throws it.
public sealed class Casting : Stance
{
    const string Raises = "Staff/Raise", Holds = "Staff/Hold", Casts = "Staff/Cast";
    public static readonly string[] Own = { Raises, Holds, Casts };

    const float Over = 0.07f; // metres from the end of the wood to the light

    public Casting(Figure body, Mixer mixer) : base(body, mixer) { }

    public override void Apply(float dt, HeldWeapon staff, Vector3 aim)
    {
        time += dt;
        since += dt;
        weight = Mathx.Damp(weight, on ? 1f : 0f, ref weightPace, on ? 0.075f : 0.13f, dt);
        bool lit = on && !loosed;
        if (weight > 0.002f)
        {
            if (lit && time < nock + draw) Play(dt, Raises, time / (nock + draw) * mixer.Length(Raises), 0.08f);
            else if (lit) Play(dt, Holds, Mathx.Repeat(time - nock - draw, mixer.Length(Holds)), 0.15f);
            else if (loosed) Play(dt, Casts, Mathf.Min(since, mixer.Length(Casts)), 0.03f);
            aim = Lay(dt, aim);
        }
        Vector3 head = staff.Grip.Position + staff.Along * (staff.Type.Tip + Over);
        float grown = Mathx.Smooth(0f, 1f, (time - nock * 0.5f) / draw);
        staff.ShowArrow(lit && grown > 0.01f);
        // It burns upwards, and turns to where he aims as it grows.
        staff.Lay(head, Mathx.Arc(Vector3.Up, aim, grown), grown * (0.94f + 0.06f * Mathf.Sin(time * 23f)));
        From = head;
    }
}
