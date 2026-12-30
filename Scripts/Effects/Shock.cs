using System;
using Godot;

namespace Unblessed;

/// What a warlord's light is made of. Both brighter than white.
public readonly record struct Shine(Color Core, Color Rim);

/// A wave that runs out over the ground from where a mighty blow has landed: it tears the ground open and throws up dust and stones.
/// It hurts where its front is, and only there: whoever jumps over it is safe. Every machine shows it, and judges it for its own player.
public sealed partial class Shock : Node3D
{
    const float Speed = 15f, High = 0.55f; // metres per second; how high it stands

    ElementLook its;
    Action<Shock> passes;
    float reach, front, before, run, seed, stones, dust; // run: how far it would be if it did not end
    // How high the ground lies around it: a metre ago, in less than a metre, and right under the front.
    float[] near = new float[Omens.Around], far = new float[Omens.Around];
    readonly float[] rim = new float[Omens.Around];
    float swept; // how far the snow has felt it
    int measured;

    /// passes: called for every picture while it runs.
    public static void Send(Vector3 at, float reach, Element element, Action<Shock> passes) => Send(at, reach, ElementLook.Of(element), passes);
    public static void Send(Vector3 at, float reach, in Shine shine, Action<Shock> passes) => Send(at, reach, (ElementLook)shine, passes);

    public static void Send(Vector3 at, float reach, in ElementLook its, Action<Shock> passes)
    {
        if (Floor.Under(at, 1.5f, 3f, out float ground)) at.Y = ground;
        var shock = Stage.Add(new Shock { reach = reach, its = its, passes = passes, seed = Mathx.Repeat(at.X * 0.37f + at.Z * 0.73f, 1f) });
        shock.GlobalPosition = at;
        Array.Fill(shock.near, at.Y);
        Omens.Feel(at, 1f, shock.far, 2);
        Dust.Burst(at, 1.2f);
    }

    /// Whether its front has just run through someone standing there, so wide around his middle.
    public bool Touches(Vector3 feet, float width)
    {
        float away = (feet - GlobalPosition).Flat().Length();
        if (away - width > front || away + width < before) return false;
        // It follows the ground, uphill and downhill: what counts is how high he is above it.
        if (!Floor.Under(feet, 0.6f, 6f, out float ground)) return feet.Y - GlobalPosition.Y is >= -1f and <= High * 0.8f;
        return feet.Y - ground <= High * 0.8f && Mathf.Abs(ground - GlobalPosition.Y) < 1f + 0.6f * away;
    }

    public override void _Process(double delta)
    {
        float dt = Clock.Delta;
        before = front;
        front = Mathf.Min(reach, front + Speed * dt);
        while (measured + 1 < front)
        {
            measured++;
            (near, far) = (far, near);
            Omens.Feel(GlobalPosition, measured + 1f, far, measured < 3 ? 2 : 1);
        }
        run += Speed * dt;
        for (int i = 0; i < rim.Length; i++) rim[i] = Mathx.Lerp(near[i], far[i], front - measured);
        if (run > reach + Speed * Omens.Lasts(Omens.Kind.Wave)) { QueueFree(); return; }
        // Whatever element it is, it is the bare ground that breaks here.
        Omens.Show(new Omens.Mark(Omens.Kind.Wave, GlobalPosition, reach, run, its with { Ground = (int)Element.None }, seed).Running(Speed), rim);
        if (front > swept + 0.3f || front >= reach && front > swept) { Snow.Wave(GlobalPosition, swept, front); swept = front; }
        if (before >= reach) return;
        passes?.Invoke(this);
        // The longer the front, the more it tears out of the ground.
        for (stones += front * 13f * dt; stones >= 1f; stones--) Hazards.Tear(Somewhere(out Vector3 way), way, its, false);
        for (dust += (4f + front * 11f) * dt; dust >= 1f; dust--) Hazards.Tear(Somewhere(out Vector3 way), way, its, true);
    }

    /// A place about where its front is. way: outwards.
    Vector3 Somewhere(out Vector3 way)
    {
        float turn = Chance.Value, angle = turn * Mathf.Tau;
        way = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
        return (GlobalPosition + way * Mathf.Min(reach, front * Chance.Range(0.9f, 1.03f))) with { Y = rim[(int)(turn * Omens.Around) % Omens.Around] };
    }
}
