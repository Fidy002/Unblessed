using System;
using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// A cloud of blood that comes from one point, in a few thick jets and a fine rain between them.
public readonly struct Gush
{
    public readonly Vector3 At;
    public readonly float Force;
    readonly float reach, strong, rain;
    readonly Vector3[] ways;
    readonly float[] tight;

    /// force: as for Blood.Burst. around: the middle of the body it flies at.
    public Gush(Vector3 at, float force, Vector3 around)
    {
        At = at;
        Force = force;
        float reaches = 1.5f + 1.1f * Mathf.Min(force, 5f), some = Mathf.Min(force, 1.6f);
        reach = 1f / (reaches * reaches);
        strong = 0.4f + 0.55f * some;
        rain = 0.09f * some;
        ways = new Vector3[4 + Mathf.RoundToInt(3f * some)];
        tight = new float[ways.Length];
        for (int i = 0; i < ways.Length; i++)
        {
            Vector3 goal = around + new Vector3(Chance.Range(-0.35f, 0.35f), Chance.Range(-0.9f, 0.85f), Chance.Range(-0.35f, 0.35f));
            ways[i] = (goal - at).Normalized();
            float wide = Mathx.Lerp(0.06f, 0.2f, Mathf.Pow(Chance.Value, 1.5f)) * (0.8f + 0.3f * some);
            tight[i] = 1f / (wide * wide);
        }
    }

    /// How much of it a surface gets there that looks that way: most where it faces the wound.
    public float On(Vector3 place, Vector3 way)
    {
        Vector3 to = At - place;
        float sq = to.LengthSquared(), near = 1f - sq * reach;
        if (near <= 0f) return 0f;
        near *= near;
        float faces = Mathx.Smooth(0f, 1f, (to.Dot(way) / Mathf.Max(Mathf.Sqrt(sq), 0.01f) + 0.2f) / 0.75f), best = 0f;
        if (faces > 0f)
            for (int i = 0; i < ways.Length; i++)
            {
                float along = -to.Dot(ways[i]);
                if (along <= 0f) continue;
                float off = Mathf.Max(sq - along * along, 0f) * tight[i];
                best = Mathf.Max(best, 1f / (1f + off * off));
            }
        // Where he bleeds himself all of it stays on him.
        return near * (strong * faces * (0.25f + best) + rain) + strong * 0.8f * Mathf.Max(0f, 1f - sq * 25f);
    }
}

/// The blood on one thing: how much lies on every place of it, and since when.
public sealed class BloodCoat
{
    /// Seconds it stays as it is, and after which nothing is left. The shaders have the same numbers.
    public const float Stays = 10f, Gone = 18f;
    const float Oldest = 20f; // as in blood.gdshaderinc

    readonly float[] much, born;
    float now, last = -Gone, told;

    /// The materials it is seen on.
    public readonly List<ShaderMaterial> Looks = new();
    public bool Wet { get; private set; }

    public BloodCoat(int places)
    {
        much = new float[places];
        born = new float[places];
    }

    public float Left(int i) => much[i] * (1f - Mathx.Smooth(0f, 1f, (now - born[i] - Stays) / (Gone - Stays)));

    /// More of it. What is there already is fresh again.
    public void Add(int i, float gain)
    {
        if (gain < 0.004f) return;
        float age = Mathf.Min(now - born[i], Stays) * (1f - Mathf.Min(1f, gain * 6f));
        much[i] = Mathf.Min(1f, Left(i) + gain);
        born[i] = now - age;
        last = now;
        Wet = true;
    }

    /// Two bytes for this place: how much, and how old.
    public void Tell(int i, byte[] into, int at)
    {
        into[at] = (byte)(much[i] * 255f + 0.5f);
        into[at + 1] = (byte)(Mathf.Clamp((now - born[i]) / Oldest, 0f, 1f) * 255f + 0.5f);
    }

    /// All of it has just been told to the shaders.
    public void Told()
    {
        told = now;
        foreach (ShaderMaterial look in Looks)
        {
            look.SetShaderParameter(on, Wet);
            look.SetShaderParameter(since, 0f);
        }
    }

    static readonly StringName on = "blood_on", since = "blood_since";

    /// With every picture. show: tell the shaders how much time has gone by.
    public void Step(float dt, bool show)
    {
        if (!Wet) return;
        now += dt;
        if (now - last > Gone) { Clear(); return; }
        if (!show) return;
        foreach (ShaderMaterial look in Looks) look.SetShaderParameter(since, now - told);
    }

    public void Clear()
    {
        Array.Clear(much);
        Array.Clear(born);
        (now, last, told, Wet) = (0f, -Gone, 0f, false);
        foreach (ShaderMaterial look in Looks) look.SetShaderParameter(on, false);
    }
}
