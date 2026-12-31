using Godot;

namespace Unblessed;

/// How somebody shoots a bow: an arrow from over his shoulder onto the string, back to his cheek, and away. Bow/Nock and Bow/Draw take as long
/// as the weapon says, Bow/Hold goes on until he lets go. String and arrow follow his right hand, wherever the clips take it.
public sealed class Archery : Stance
{
    const string Nocks = "Bow/Nock", Draws = "Bow/Draw", Holds = "Bow/Hold", Looses = "Bow/Loose";
    public static readonly string[] Own = { Nocks, Draws, Holds, Looses };

    // Shares of Bow/Nock: he has hold of an arrow, his hand sets out from the quiver, it is on the string.
    const float Taken = 0.4f, Leaves = 0.42f, Strung = 0.92f;
    const float Palm = 0.09f; // metres from the wrist to where the fingers hold the string

    public Archery(Figure body, Mixer mixer) : base(body, mixer) { }

    public override void Apply(float dt, HeldWeapon bow, Vector3 aim)
    {
        time += dt;
        since += dt;
        weight = Mathx.Damp(weight, on ? 1f : 0f, ref weightPace, on ? 0.075f : 0.13f, dt);
        if (weight < 0.002f)
        {
            bow.ShowArrow(false);
            bow.Bend(null, 0f, 0f);
            From = bow.Grip.Position;
            return;
        }

        bool strung = on && !loosed;
        if (PlayOwn(dt)) { }
        else if (strung && time < nock) Play(dt, Nocks, time / nock * mixer.Length(Nocks), 0.08f);
        else if (strung && time < nock + draw) Play(dt, Draws, (time - nock) / draw * mixer.Length(Draws), 0.08f);
        else if (strung) Play(dt, Holds, Mathx.Repeat(time - nock - draw, mixer.Length(Holds)), 0.15f);
        else if (loosed) Play(dt, Looses, Mathf.Min(since, mixer.Length(Looses)), 0.04f);
        aim = Lay(dt, aim);

        float share = time / nock, fetch = Mathx.Smooth(0f, 1f, Mathx.Inverse(Leaves, 1f, share));
        float pull = strung ? Mathx.Smooth(0f, 1f, (time - nock) / draw) : 0f;
        Vector3 up = Vector3.Up, grip = bow.Grip.Position, thread = right.Hand.Position + aim * Palm;
        bow.Bend(strung && share > Strung ? thread : null, pull * weight, loosed ? 0.05f * Mathf.Exp(-11f * since) * Mathf.Cos(since * 95f) : 0f);
        bow.ShowArrow(strung && share > Taken);
        // Out of the quiver it stands upright, on the string it lies on the fist.
        bow.Lay(thread, Mathx.Arc((up + aim * 0.4f).Normalized(), (grip + up * 0.02f - thread).Normalized(), fetch));
        From = grip + aim * 0.15f + up * 0.02f;
    }
}
