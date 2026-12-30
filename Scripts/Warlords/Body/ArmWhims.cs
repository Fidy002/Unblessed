using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// What a spare arm feels like doing: it gropes, snatches, kneads, claws, plucks or just hangs, one after the other in no
/// fixed order. Every arm has its own seed, its own favourites and its own pace, so no two move alike.
public sealed class ArmWhims
{
    /// What an arm can do. The first ones are in degrees; Splay and the fingers run from 0, stretched out, to 1.
    public enum Move { Raise, Sweep, Roll, Elbow, Turn, Bend, Splay, Thumb, Index, Middle, Ring, Pinky }
    enum Whim { Dangle, Grope, Grab, Knead, Claw, Pluck }

    const int Moves = 12, Whims = 6, Fingers = 5;
    // Seconds each of them takes to follow: the shoulder is heavy, the fingers are quick.
    static readonly float[] Ease = { 0.38f, 0.38f, 0.34f, 0.27f, 0.25f, 0.2f, 0.16f, 0.13f, 0.11f, 0.11f, 0.12f, 0.13f };

    static readonly FastNoiseLite noise = new() { NoiseType = FastNoiseLite.NoiseTypeEnum.Perlin, Frequency = 1f, FractalType = FastNoiseLite.FractalTypeEnum.None };

    readonly float[] now = new float[Moves], speed = new float[Moves], goal = new float[Moves], liking = new float[Whims];
    readonly float pace, weight, drift;
    Rng rng;
    Whim whim = Whim.Dangle;
    float clock, since, length, high, aside, beat;

    public ArmWhims(int seed)
    {
        rng = new Rng(seed);
        pace = rng.Range(0.8f, 1.25f);
        weight = rng.Range(0.85f, 1.25f);
        drift = rng.Range(0f, 200f);
        for (int i = 0; i < Whims; i++) liking[i] = rng.Range(0.4f, 1.6f);
        liking[(int)Whim.Grab] *= 1.8f;
        Choose();
        since = rng.Range(0f, 0.6f) * length; // they do not all begin together
        Wish();
        goal.CopyTo(now, 0);
    }

    public float this[Move move] => now[(int)move];
    public float Finger(int i) => now[(int)Move.Thumb + i];

    public void Step(float dt)
    {
        clock += dt * pace;
        since += dt * pace;
        if (since >= length) Choose();
        Wish();
        for (int i = 0; i < Moves; i++) now[i] = Mathx.Damp(now[i], goal[i], ref speed[i], Ease[i] * weight, dt);
    }

    void Choose()
    {
        float sum = 0f;
        for (int i = 0; i < Whims; i++) if (i != (int)whim) sum += liking[i];
        float left = rng.Value * sum;
        Whim next = whim;
        for (int i = 0; i < Whims; i++)
        {
            if (i == (int)whim) continue;
            next = (Whim)i;
            left -= liking[i];
            if (left <= 0f) break;
        }
        whim = next;
        since = 0f;
        high = rng.Value;
        aside = rng.Range(-1f, 1f);
        beat = rng.Range(2.6f, 4.4f);
        length = whim switch
        {
            Whim.Dangle => rng.Range(1.2f, 2.8f),
            Whim.Grab => rng.Range(2.2f, 3.4f),
            _ => rng.Range(2.5f, 5f)
        };
    }

    /// -1 to 1, wandering, never the same twice.
    float Wander(int which, float often) => Mathf.Clamp(noise.GetNoise2D(drift + clock * often, drift + which * 7.3f) * 1.3f, -1.3f, 1.3f);

    void Arm(float raise, float sweep, float roll, float elbow, float turn, float bend, float splay)
    {
        goal[0] = raise; goal[1] = sweep; goal[2] = roll; goal[3] = Mathf.Clamp(elbow, 0f, 105f); goal[4] = turn; goal[5] = bend; goal[6] = splay;
    }

    void Close(int finger, float share) => goal[(int)Move.Thumb + finger] = Mathx.Clamp01(share);

    void Wish()
    {
        float a = Wander(0, 0.45f), b = Wander(1, 0.4f), c = Wander(2, 0.55f), d = Wander(3, 0.7f);
        switch (whim)
        {
            case Whim.Dangle:
                Arm(6f + 9f * a, 14f * b, 8f * c, 24f + 16f * c, 14f * d, 12f + 10f * a, 0.2f);
                for (int i = 0; i < Fingers; i++) Close(i, 0.27f + 0.14f * Wander(5 + i, 0.6f));
                break;
            case Whim.Grope:
                Arm(28f + 25f * high + 16f * a, 26f * aside + 22f * b, 18f + 24f * c, 48f + 40f * d, 28f * c, 8f + 24f * b, 0.55f);
                for (int i = 0; i < Fingers; i++) Close(i, 0.33f + 0.3f * Mathf.Sin(clock * beat * 1.4f - i * 0.9f)); // one after the other
                break;
            case Whim.Knead:
                Arm(22f + 24f * high + 8f * a, 24f * aside + 10f * b, 28f + 12f * c, 74f + 16f * d, 18f * c, 18f - 30f * Mathf.Cos(since * beat), 0.4f + 0.5f * Mathf.Cos(since * beat));
                for (int i = 0; i < Fingers; i++) Close(i, 0.5f - 0.48f * Mathf.Cos(since * beat - (Fingers - 1 - i) * 0.3f));
                break;
            case Whim.Claw:
                Arm(36f + 24f * high + 8f * a, 28f * aside + 12f * b, 46f + 8f * c, 82f + 18f * d, 30f * b, -14f + 14f * c, 0.85f);
                for (int i = 0; i < Fingers; i++) Close(i, 0.5f + 0.16f * Wander(5 + i, 1.6f));
                break;
            case Whim.Pluck:
            {
                float pinch = 0.5f - 0.5f * Mathf.Cos(since * beat);
                Arm(34f + 22f * high + 8f * a, 32f * aside + 14f * b, 20f + 14f * c, 42f + 22f * pinch, 26f * d, 26f * pinch, 0.5f);
                Close(0, 0.2f + 0.6f * pinch);
                Close(1, 0.12f + 0.5f * pinch);
                for (int i = 2; i < Fingers; i++) Close(i, 0.14f + 0.08f * i + 0.08f * Wander(5 + i, 0.8f));
                break;
            }
            case Whim.Grab: Snatch(a, b); break;
        }
    }

    /// It stretches out with its hand wide open, closes finger by finger, tears what it holds towards itself and lets go.
    void Snatch(float a, float b)
    {
        float u = since / length;
        if (u < 0.42f) Arm(48f + 28f * high + 6f * a, 36f * aside + 8f * b, 6f, 6f, 12f * aside, -24f, 1f);
        else if (u < 0.54f) Arm(48f + 28f * high, 36f * aside, 8f, 14f, 12f * aside, 22f, 0.1f);
        else if (u < 0.84f) Arm(24f + 12f * high, 14f * aside, 38f, 92f + 7f * Mathf.Sin(since * 7f), -24f * aside, 34f, 0f);
        else Arm(26f + 10f * a, 10f * b, 20f, 52f, 0f, 4f, 0.5f);
        for (int i = 0; i < Fingers; i++) Close(i, u < 0.4f ? 0.03f : since < 0.4f * length + (Fingers - 1 - i) * 0.05f ? 0.03f : u < 0.84f ? 0.97f : 0.24f);
    }
}
