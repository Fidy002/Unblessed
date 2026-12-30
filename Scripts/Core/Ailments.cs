using System;
using Godot;

namespace Unblessed;

/// What the elements do to one body: how far each has filled it, and which have hold of it.
/// The host keeps those of the foes, every player's machine its own. Everybody else only sees Mask.
public sealed class Ailments
{
    const float Hold = 4f, Drain = 0.15f; // seconds before a measure drains, and the share it then loses each second

    readonly float[] filled = new float[Elements.Count], hold = new float[Elements.Count], left = new float[Elements.Count];

    /// How much it takes until one takes hold.
    public float Limit = 100f;

    /// Seconds.
    public float Left(Element e) => e < Element.None ? left[(int)e] : 0f;
    public bool Has(Element e) => Left(e) > 0f;
    /// 0 to 1: how far it has filled.
    public float Share(Element e) => e < Element.None ? Mathx.Clamp01(filled[(int)e] / Limit) : 0f;

    /// One bit for each that has hold of the body.
    public int Mask
    {
        get
        {
            int mask = 0;
            for (int i = 0; i < left.Length; i++) if (left[i] > 0f) mask |= 1 << i;
            return mask;
        }
    }
    public static bool In(int mask, Element e) => e < Element.None && (mask & 1 << (int)e) != 0;

    /// True if this was the blow with which it takes hold. While it has hold, nothing more of it goes in.
    public bool Add(Element e, float amount)
    {
        if (e >= Element.None || amount <= 0f || Has(e)) return false;
        int i = (int)e;
        filled[i] += amount;
        hold[i] = Hold;
        if (filled[i] < Limit) return false;
        filled[i] = 0f;
        left[i] = Elements.Lasts(e);
        // One puts out the other.
        if (e == Element.Fire) End(Element.Frost);
        if (e == Element.Frost) End(Element.Fire);
        return true;
    }

    public void End(Element e) { if (e < Element.None) left[(int)e] = 0f; }
    public void Shorten(Element e, float seconds) { if (e < Element.None) left[(int)e] = Mathf.Max(0f, left[(int)e] - seconds); }

    public void Clear()
    {
        Array.Clear(filled);
        Array.Clear(left);
    }

    public void Tick(float dt)
    {
        for (int i = 0; i < left.Length; i++)
        {
            left[i] = Mathf.Max(0f, left[i] - dt);
            if ((hold[i] -= dt) <= 0f) filled[i] = Mathf.Max(0f, filled[i] - Limit * Drain * dt);
        }
    }
}
