using Godot;

namespace Unblessed;

/// Water thrown up by whoever wades, falls or strikes into the sea.
public static class Splash
{
    static Motes drops, mist;

    static void Prepare()
    {
        if (GodotObject.IsInstanceValid(drops)) return;
        drops = Stage.Add(new Motes(520, false, Stage.Texture<Texture2D>("BloodDrop")) { Gravity = 9.8f, Drag = 0.3f, Streak = 0.03f, Tint = new Color(1f, 1f, 1f, 0.85f) });
        drops.Look.SetShaderParameter("tint", new Color(0.8f, 0.88f, 0.9f));
        drops.Look.SetShaderParameter("soft", 0.02f);
        mist = Stage.Add(new Motes(160, false, Stage.Texture<Texture2D>("Mist")) { Gravity = 2.5f, Drag = 1.6f, Grows = 2f, Tint = new Color(1f, 1f, 1f, 0.4f) });
        mist.Look.SetShaderParameter("tint", new Color(0.86f, 0.91f, 0.93f));
    }

    /// at: anywhere above or below it, the water lies where it lies. way: where whoever does it is going, in metres per second.
    /// force: about 0.3 for a step, 1 for a leap or a giant's step, 2 for a giant's blow.
    /// step: of somebody no larger than a man. It is heard far in the background, deep and quiet like his steps on land.
    public static void Burst(Vector3 at, Vector3 way, float force, bool step = false)
    {
        Prepare();
        at.Y = Coast.Sea + 0.05f;
        float wide = 0.15f + force * 0.35f;
        for (int i = Mathf.RoundToInt(6f + force * 34f); i > 0; i--)
        {
            Vector3 away = Mathx.Way(Chance.Range(0f, 360f));
            drops.Throw(at + away * (wide * Chance.Value), away * (Chance.Range(0.4f, 1.8f) * (0.6f + force)) + way * Chance.Range(0.15f, 0.55f) + Vector3.Up * (Chance.Range(1.2f, 3.6f) * (0.55f + 0.6f * force)),
                Chance.Range(0.018f, 0.05f) * (1f + 0.6f * force), Chance.Range(0.45f, 1f) * (0.8f + 0.4f * force));
        }
        for (int i = Mathf.RoundToInt(force * 7f); i > 0; i--)
        {
            Vector3 away = Mathx.Way(Chance.Range(0f, 360f));
            mist.Throw(at + away * wide, away * (0.8f * force) + way * 0.2f + Vector3.Up * (Chance.Range(0.6f, 2.4f) * force), Chance.Range(0.4f, 0.9f) * (0.6f + force), Chance.Range(0.5f, 1.1f));
        }
        Sea.Stir(at, Mathf.Clamp(force * 1.3f, 0.25f, 1.6f));
        Sfx.Play(Sound.Splash, at, Mathf.Clamp(0.22f + force * 0.4f, 0f, 0.9f) * (step ? 0.2f : 1f), Mathx.Lerp(1.15f, 0.7f, force * 0.5f) * (step ? 0.65f : 1f));
    }
}
