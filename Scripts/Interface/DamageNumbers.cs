using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// What the blows of this player have taken from whoever they met, as the host has reckoned it. White, and red if it was critical.
/// Each number springs out of the wound, rises and fades. The same in a hunt and on the training ground.
public sealed partial class DamageNumbers : Control
{
    const float Lasts = 1.1f, Rises = 74f; // seconds, pixels
    const int Most = 30;
    static readonly Color critical = new(0xFF3B30FF);

    struct Number { public string Words; public Color Color; public Vector3 At; public float Aside, Age; public int Size; }

    static DamageNumbers here;
    readonly List<Number> all = new();
    int count;

    public override void _EnterTree() => here = this;
    public override void _ExitTree() { if (here == this) here = null; }

    public static void Show(float damage, bool crit, Vector3 at)
    {
        if (here == null || damage <= 0f) return;
        if (here.all.Count >= Most) here.all.RemoveAt(0);
        // Quick blows into the same place stand beside each other.
        float aside = (here.count++ % 3 - 1) * 38f + Chance.Range(-8f, 8f);
        here.all.Add(new Number { Words = Mathf.Max(1, Mathf.RoundToInt(damage)).ToString(), Color = crit ? critical : Colors.White, At = at, Aside = aside, Size = crit ? 52 : 40 });
    }

    public override void _Process(double delta)
    {
        if (all.Count == 0) return;
        for (int i = all.Count - 1; i >= 0; i--)
        {
            Number number = all[i];
            number.Age += (float)delta;
            if (number.Age < Lasts) all[i] = number; else all.RemoveAt(i);
        }
        QueueRedraw(); // also once more when the last one is gone
    }

    public override void _Draw()
    {
        if (Title.Open || Entrance.Runs || GetViewport().GetCamera3D() is not Camera3D eye) return;
        foreach (Number number in all)
        {
            if (eye.IsPositionBehind(number.At)) continue;
            float share = number.Age / Lasts, rise = 1f - Mathf.Pow(1f - share, 3f);
            float seen = Mathx.Smooth(0f, 1f, number.Age / 0.07f) * Mathx.Smooth(0f, 1f, (1f - share) / 0.45f);
            Vector2 at = eye.UnprojectPosition(number.At) + new Vector2(number.Aside * (0.5f + 0.5f * rise), -24f - Rises * rise);
            DrawSetTransform(at, 0f, Vector2.One * (1f + 0.5f * Mathf.Exp(-number.Age * 14f)));
            this.Words(number.Words, new Rect2(-150f, -40f, 300f, 80f), number.Size, number.Color.Dim(seen), HorizontalAlignment.Center);
        }
        DrawSetTransform(Vector2.Zero);
    }
}
