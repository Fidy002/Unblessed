using Godot;

namespace Unblessed;

/// The snow that flies: fine powder that hangs in the air for a while, and clumps that fall down again.
public sealed partial class SnowSpray : Node3D
{
    readonly Motes powder, clumps;
    float owed;

    public SnowSpray()
    {
        Name = "Spray";
        AddChild(powder = new Motes(520, false, Stage.Texture<Texture2D>("Mist")) { Drag = 2.2f, Gravity = 0.7f, Grows = 2.6f, Tint = new Color(1f, 1f, 1f, 0.42f) });
        AddChild(clumps = new Motes(700, false, Stage.Texture<Texture2D>("BloodDrop")) { Drag = 0.5f, Gravity = 9.8f });
        powder.Look.SetShaderParameter("tint", new Color(0.93f, 0.96f, 1f));
        clumps.Look.SetShaderParameter("tint", new Color(0.9f, 0.94f, 1f));
        clumps.Look.SetShaderParameter("soft", 0.02f);
    }

    void Powder(Vector3 at, Vector3 speed, float size) => powder.Throw(at, speed, size, Chance.Range(0.6f, 1.5f));
    void Clump(Vector3 at, Vector3 speed, float size) => clumps.Throw(at, speed, size, Chance.Range(0.5f, 1f));

    /// A body wades through it. deep: metres it is in the snow. way: metres it has gone.
    public void Kick(Vector3 at, Vector3 speed, float radius, float deep, float way)
    {
        float pace = speed.Length();
        if (pace < 1f) return;
        for (owed += Mathf.Min(way, 1f) * deep * (3f + 2.2f * pace) * Mathf.Min(1f + 2f * radius, 3f); owed >= 1f; owed--)
        {
            Vector3 from = at + Mathx.Way(Chance.Range(0f, 360f)) * (radius * Chance.Range(0.4f, 1.1f));
            Vector3 fly = speed.Flat() * Chance.Range(0.25f, 0.75f) + Chance.InSphere() * (0.15f * pace) + Vector3.Up * Chance.Range(0.3f, 0.5f + 0.25f * pace);
            Clump(from, fly, Chance.Range(0.015f, 0.05f) * (1f + radius));
            if (Chance.Value < 0.35f) Powder(from, fly * 0.6f, Chance.Range(0.25f, 0.5f) * (0.7f + radius));
        }
    }

    /// Something fast tears a load of it along.
    public void Fling(Vector3 at, Vector3 speed, float radius)
    {
        speed = Mathx.Clamp(speed, 14f);
        for (int i = 0; i < 5; i++)
            Clump(at + Chance.InSphere() * radius, speed * Chance.Range(0.15f, 0.6f) + Chance.InSphere() * 0.8f + Vector3.Up * Chance.Range(0.8f, 3f), Chance.Range(0.018f, 0.06f) * (1f + radius));
        Powder(at + Vector3.Up * 0.1f, speed * Chance.Range(0.15f, 0.35f) + Vector3.Up * Chance.Range(0.3f, 1.1f), Chance.Range(0.4f, 0.8f) * (0.8f + radius));
    }

    /// It bursts up all around. The heavier the blow and the deeper the snow, the more.
    public void Burst(Vector3 at, float radius, float force, float deep)
    {
        float much = Mathf.Min(force, 3f) * Mathf.Min(1f, 0.4f + deep * 2f), turn = Chance.Range(0f, 360f);
        int count = Mathf.RoundToInt(5f + 13f * much);
        for (int i = 0; i < count; i++)
        {
            Vector3 way = Mathx.Way(turn + 360f * i / count + Chance.Range(-14f, 14f));
            Powder(at + way * (radius * Chance.Range(0.2f, 0.8f)) + Vector3.Up * (deep * Chance.Value),
                way * (Chance.Range(0.8f, 2.2f) * (0.7f + 0.8f * much)) + Vector3.Up * (Chance.Range(0.6f, 2f) * (0.6f + 0.6f * much)), Chance.Range(0.45f, 0.9f) * (0.6f + 0.45f * much));
        }
        for (int i = Mathf.RoundToInt(10f + 32f * much); i > 0; i--)
        {
            Vector3 way = Mathx.Way(Chance.Range(0f, 360f));
            Clump(at + way * (radius * Chance.Range(0.3f, 1f)) + Vector3.Up * deep, way * (Chance.Range(0.6f, 2.8f) * (0.7f + 0.5f * much)) + Vector3.Up * (Chance.Range(1.2f, 3.6f) * (0.7f + 0.4f * much)),
                Chance.Range(0.02f, 0.08f) * (0.8f + 0.3f * much));
        }
    }
}
