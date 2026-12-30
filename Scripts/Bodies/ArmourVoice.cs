using System;
using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// His boots on the ground, and what he wears: heard with every step, when he jumps, lands, rolls, climbs and strikes. It only looks at
/// what his body does. The boots lie in Sounds/StoneStep, SoftStep and SnowStep, StoneLand, SoftLand and SnowLand, the armour in <Stuff>Step, <Stuff>Move and
/// <Stuff>Land. Tools/build_steps.py makes them, all equally loud; how loud they are in the game is said here.
public sealed class ArmourVoice
{
    enum Cue { Step, Move, Land }

    const int Stuffs = 4;
    const float Volume = 0.45f, Others = 0.85f; // everything together; the other players, compared to oneself
    // Steps stay far in the background, landings may be heard a little. The boots lead, and the armour only goes along.
    const float Boots = 0.13f, Worn = 0.12f, LandBoots = 0.28f, LandWorn = 0.2f;
    const float Walk = 0.3f, Run = 0.5f, Sprint = 0.7f, Jumps = 0.6f, Rolls = 0.8f, Climbs = 0.45f, Blow = 0.4f, HeavyBlow = 0.6f;
    const float LandSoft = 0.75f, LandHard = 1.4f, OwnJump = 1.3f, HardFall = 6f; // the last two in metres
    const float Enough = 5f; // from this much on, a material is heard in full
    const float Faintest = 0.35f; // what makes less of the whole than this is not heard with a step
    const float Softer = 0.2f; // how much softer one time may be than another
    const float Pull = 0.65f, Soonest = 0.16f; // metres he climbs with one hand; seconds between two steps

    static readonly float[] tones = { 0.7f, 0.7f, 0.75f, 0.8f }; // cloth, leather, chain, plate

    /// How much of what is heard comes from there. What he holds has sounds of its own.
    static float Weight(Slot slot) => slot switch
    {
        Slot.Figure => 5f, // all he has on
        Slot.Chest => 3f,
        Slot.Hips or Slot.Legs => 2f,
        Slot.Arms or Slot.Shoulders => 1.5f,
        Slot.Cape => 1f,
        Slot.Hood or Slot.Neck => 0.5f,
        Slot.Head => 0.3f,
        _ => 0f
    };

    static readonly Sound[] sounds =
    {
        Sound.ClothStep, Sound.ClothMove, Sound.ClothLand, Sound.LeatherStep, Sound.LeatherMove, Sound.LeatherLand,
        Sound.ChainStep, Sound.ChainMove, Sound.ChainLand, Sound.PlateStep, Sound.PlateMove, Sound.PlateLand
    };

    readonly Joint left, right;
    readonly float share;
    float[] amounts = new float[Stuffs];
    PlayerAction action;
    Vector3 before, velocity;
    float climbed, sinceStep, widest, top, last;
    int side;
    bool swinging, airborne, falling;

    /// own: it is the player of this machine.
    public ArmourVoice(Joint leftFoot, Joint rightFoot, Vector3 at, bool own) => (left, right, before, share) = (leftFoot, rightFoot, at, own ? 1f : Others);

    /// More of a material is louder, but a full suit is no louder than one good breastplate and what goes with it.
    public void Dress(IEnumerable<Wardrobe.Part> worn)
    {
        var mix = new float[Stuffs];
        foreach (Wardrobe.Part part in worn)
            for (int i = 0; i < Stuffs; i++)
                if ((part.Sounds & (Stuff)(1 << i)) != 0) mix[i] += Weight(part.Slot);
        float all = 0f;
        for (int i = 0; i < Stuffs; i++) all += mix[i] = Mathf.Min(1f, mix[i] / Enough);
        for (int i = 0; i < Stuffs; i++) mix[i] = Mathf.Sqrt(mix[i] / Mathf.Max(1f, all));
        amounts = mix;
    }

    /// He begins something.
    public void Begin(PlayerAction now, bool heavy)
    {
        action = now;
        if (PlayerMoves.IsAirborne(now) && !airborne) { top = last = before.Y; falling = false; airborne = true; }
        if (now is PlayerAction.Cling or PlayerAction.Climb or PlayerAction.Down) airborne = false;
        if (PlayerMoves.IsAttack(now) || now == PlayerAction.Finisher) Say(Cue.Move, heavy ? HeavyBlow : Blow);
        else if (now == PlayerAction.Jump) Say(Cue.Move, Jumps);
        else if (now == PlayerAction.WallKick)
        {
            falling = false; // he rises again
            Sfx.Play(Sound.StoneStep, before + Vector3.Up * 0.7f, LandBoots * share * Sprint * Chance.Range(1f - Softer, 1f));
            Say(Cue.Move, Jumps);
        }
        else if (now == PlayerAction.Dodge) Say(Cue.Move, Rolls);
        else if (now is PlayerAction.Cling or PlayerAction.Climb) { climbed = 0f; Say(Cue.Move, Climbs); }
    }

    /// Once a picture, after his body has found its pose.
    public void Step(float dt, Vector3 at)
    {
        if (dt <= 0f) return;
        Vector3 moved = at - before;
        before = at;
        sinceStep += dt;
        if (moved.LengthSquared() > 9f) { airborne = false; velocity = Vector3.Zero; return; } // placed, not walked

        if (action == PlayerAction.Cling)
        {
            climbed += moved.Length();
            if (climbed > Pull) { climbed -= Pull; Say(Cue.Move, Climbs); }
            return;
        }
        // Hanging in the air for a moment, as when a blow lands, looks like the end of a fall: the ground says whether it was.
        if (Drops(at.Y, dt) && Floor.Under(at, 0.5f, 0.4f, out _))
        {
            float fallen = Mathf.Max(0f, top - at.Y);
            airborne = false;
            Tread(Cue.Land, at, fallen < OwnJump ? LandSoft * Mathx.Lerp(0.4f, 1f, fallen / OwnJump) : Mathx.Lerp(LandSoft, LandHard, Mathx.Inverse(OwnJump, HardFall, fallen)));
            sinceStep = 0f;
        }

        velocity = Mathx.Lerp(velocity, moved.Flat() / dt, Mathx.Fade(14f, dt));
        float speed = velocity.Length();
        bool walks = speed > 0.7f && !airborne && action is PlayerAction.Free or PlayerAction.Flask or PlayerAction.Item;
        float spread = speed > 0.1f ? Mathx.Dot(left.Position - right.Position, velocity / speed) : 0f;
        if (!Falls(spread) || !walks || sinceStep < Soonest) return;
        sinceStep = 0f;
        Vector3 foot = (spread > 0f ? left : right).Position;
        Tread(Cue.Step, new Vector3(foot.X, at.Y, foot.Z), speed < 5f ? Mathx.Lerp(Walk, Run, Mathx.Inverse(1.5f, 5f, speed)) : Mathx.Lerp(Run, Sprint, Mathx.Inverse(5f, 9f, speed)));
    }

    bool Drops(float height, float dt)
    {
        float rate = (height - last) / dt;
        last = height;
        if (!airborne) return false;
        top = Mathf.Max(top, height);
        falling |= rate < -1.5f;
        return action is not (PlayerAction.Jump or PlayerAction.Fall or PlayerAction.WallKick or PlayerAction.JumpAttack or PlayerAction.Item) || falling && rate > -0.5f;
    }

    /// Hears the steps in how far one foot is ahead of the other: when a leg has swung all the way out, it comes down.
    /// So it fits every pace and every clip without knowing them.
    bool Falls(float spread)
    {
        float apart = Mathf.Abs(spread);
        int now = spread > 0f ? 1 : -1;
        if (now != side && apart > 0.03f) { side = now; widest = 0f; swinging = true; }
        widest = Mathf.Max(widest, apart);
        if (!swinging || widest < 0.12f || apart > widest * 0.97f) return false; // less is only shuffling
        swinging = false;
        return true;
    }

    /// A boot comes down there, or both.
    void Tread(Cue cue, Vector3 there, float loud)
    {
        bool snow = Snow.At(there), soft = snow || Floor.Soft(there), step = cue == Cue.Step;
        Sfx.Play(step ? snow ? Sound.SnowStep : soft ? Sound.SoftStep : Sound.StoneStep : snow ? Sound.SnowLand : soft ? Sound.SoftLand : Sound.StoneLand, there, (step ? Boots : LandBoots) * share * loud * Chance.Range(1f - Softer, 1f));
        Say(cue, loud * (step ? Worn : LandWorn));
    }

    void Say(Cue cue, float loud)
    {
        for (int i = 0; i < Stuffs; i++)
        {
            if (cue == Cue.Step && amounts[i] < Faintest) continue;
            float volume = Volume * share * loud * amounts[i] * tones[i] * Chance.Range(1f - Softer, 1f);
            if (volume >= 0.003f) Sfx.Play(sounds[i * 3 + (int)cue], before + Vector3.Up, volume);
        }
    }
}
