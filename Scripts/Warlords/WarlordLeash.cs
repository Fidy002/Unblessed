using System;
using Godot;

namespace Unblessed;

/// Those that lead a beast on a chain: two warlords, each with a life, blows and a bar of its own. Neither gets further from the other than
/// the chain is long. The one who holds it tears the beast back to him, or swings it around him. If the beast dies he fights on alone;
/// if he dies, it runs free.
public sealed partial class Warlord
{
    const string Reel = "Reel", Sling = "Sling", Hauled = "Hauled", Slung = "Slung"; // what he does with the chain, and what becomes of the beast

    int ledSeed; // of the one it came with on a chain. 0: it leads nobody
    Warlord led;
    float chainIn = 6f, drag, dragPace, radius, radiusPace;
    Vector3 hauledFrom, hauledPace;

    /// Whom it holds on its chain, as long as that lives.
    Warlord Led
    {
        get
        {
            if (ledSeed == 0) return null;
            if (led == null || !IsInstanceValid(led)) led = all.Find(w => w != this && w.Genome.Seed == ledSeed && With(w) && !all.Exists(r => r != this && r.led == w && r.IsAlive));
            return led is { IsAlive: true } ? led : null;
        }
    }
    /// Who holds it on his. Null: nobody, or nobody any more.
    Warlord Keeper => all.Find(w => w.ledSeed != 0 && w.IsAlive && w.Led == this);
    float Leash => Genome.Breed.Type.Leash * Rig.Size;

    bool Does(string blow) => row.Length > 0 && row[0].Move is var move && move >= 0 && move < School.Names.Length && School.Names[move] == blow;
    bool Wielding => ledSeed != 0 && mind == Mind.Attack && (Does(Reel) || Does(Sling));

    /// Every machine: the chain hangs between the two.
    void Tie() { if (ledSeed != 0 && Rig is CreatureRig body) body.Led = Led?.Rig as CreatureRig; }

    /// Host. At its end the chain holds, and whoever was just running is torn off his feet.
    void Strain()
    {
        if (flying || mind == Mind.Hurled || Keeper is not { } man) return;
        Vector3 off = (GlobalPosition - man.GlobalPosition).Flat();
        float over = off.Length() - man.Leash;
        if (over <= 0f) return;
        Vector3 back = -off.Normalized();
        float away = -pace.Dot(back);
        if (away > 0f) pace += back * away;
        MoveAndCollide(back * (over * 0.85f));
        if (!man.flying && !man.saddled) man.MoveAndCollide(back * (over * -0.15f));
        if (away > 7f && mind == Mind.Attack && current.Lunge > 3f && mindTime < current.Windup + current.Active) Crash();
    }

    /// Host. Between two blows, when it is worth it: whoever stands between the two is run over from behind, whoever stands beside him swept away.
    bool Wields(float dt)
    {
        if (ledSeed == 0 || (chainIn -= dt) > 0f || prey == null || Yields || Rooted) return false;
        if (Led is not { flying: false, mind: Mind.Approach or Mind.Circle } beast) return false;
        Vector3 to = (prey.GlobalPosition - GlobalPosition).Flat(), there = (beast.GlobalPosition - GlobalPosition).Flat();
        float far = to.Length(), hangs = there.Length();
        bool between = hangs > 0.45f * Leash && far < hangs + 1f && Mathx.Angle(to, there) < 32f;
        if (!between && far > 0.8f * Leash) return false;
        chainIn = Chance.Range(9f, 14f) * (Enraged ? 0.65f : 1f);
        bool chilled = Chilled;
        Begin(between ? Reel : Sling, Mind.Attack, chilled);
        beast.Begin(between ? Hauled : Slung, Mind.Hurled, chilled, Enraged);
        return true;
    }

    void Begin(string blow, Mind next, bool chilled, bool? enraged = null)
    {
        bool mad = enraged ?? Enraged;
        int move = Array.IndexOf(School.Names, blow);
        row = new[] { new Beat(move, Timing.Straight) };
        beat = 0;
        current = BlowOf(move, mad, Timing.Straight, false, chilled);
        Enter(next);
        hauledFrom = GlobalPosition;
        hauledPace = Vector3.Zero;
        (dragPace, radiusPace) = (0f, 0f);
        Rpc(MethodName.AttackRpc, move, (int)Timing.Straight, false, mad, chilled, 0f);
    }

    /// Host. He faces the beast before he pulls. From then on it is his own movement that carries it round.
    Vector3 Wield(float turn, float dt)
    {
        if (mindTime < current.Windup * 0.75f && Led is { } beast) Turn((beast.GlobalPosition - GlobalPosition).Flat().Normalized(), turn * 2f, dt);
        if (mindTime < current.Duration) return Vector3.Zero;
        prey = ChoosePrey();
        circleFor = Chance.Range(1f, 2.2f);
        StepAside();
        return Vector3.Zero;
    }

    /// Host. The beast at the end of the chain. True: it is carried, and does not stand on its own feet.
    bool Dragged(float dt)
    {
        if (mindTime >= current.Duration) { Enter(Mind.Approach); return false; }
        if (Keeper is not { Wielding: true } man || mindTime >= current.Windup + current.Active)
        {
            if (flying) { flying = false; fall = 0f; pace = Mathx.Clamp(hauledPace.Flat() * 0.45f, 9f); pacePush = Vector3.Zero; } // it slides on for a bit
            return false;
        }
        Vector3 hub = man.GlobalPosition, off = (GlobalPosition - hub).Flat();
        if (mindTime < current.Windup * 0.7f)
        {
            Turn(-off.Normalized(), 220f, dt); // it braces itself against the chain
            (drag, radius) = (Mathx.YawOf(off), off.Length());
            hauledFrom = GlobalPosition;
            return false;
        }
        flying = true;
        pace = pacePush = shove = Vector3.Zero;
        float least = man.Radius + Radius + 0.8f;
        if (Does(Slung))
        {
            Vector3 fist = (((CreatureRig)man.Rig).Fist - hub).Flat();
            drag = Mathx.DampAngle(drag, Mathx.YawOf(fist), ref dragPace, 0.09f, dt);
            radius = Mathx.Damp(radius, Mathf.Max(least, 0.62f * man.Leash), ref radiusPace, 0.3f, dt);
        }
        else
        {
            float t = Mathx.Inverse(current.Windup * 0.7f, current.Windup + current.Active, mindTime);
            radius = Mathx.Lerp((hauledFrom - hub).Flat().Length(), least, t * t * (2f - t));
        }
        // Not through a wall: along it, closer to him.
        float far = Mathf.Max(radius, Mathf.Min(least, radius));
        Vector3 way = Mathx.Way(drag), chest = hub + Vector3.Up * 1.6f;
        if (Floor.Ray(chest, chest + way * (far + Radius), out Vector3 wall)) far = Mathf.Max(1.5f, (wall - chest).Flat().Length() - Radius);
        Vector3 to = hub + way * far;
        to.Y = Floor.Under(to with { Y = GlobalPosition.Y }, 2f, 6f, out float ground) ? Mathf.Lerp(GlobalPosition.Y, ground, Mathx.Fade(14f, dt)) : GlobalPosition.Y;
        hauledPace = Mathx.Lerp(hauledPace, (to - GlobalPosition) / dt, Mathx.Fade(20f, dt));
        GlobalPosition = to;
        Yaw = Mathx.LerpAngle(Yaw, drag + 180f, Mathx.Fade(12f, dt)); // it is the neck it is pulled by
        return true;
    }
}
