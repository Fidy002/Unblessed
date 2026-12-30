using Godot;

namespace Unblessed;

/// Everything that flies about and leaves its marks. One of each serves the whole arena, and hangs here.
public static class Stage
{
    static Node3D root;
    public static Node3D Root
    {
        get
        {
            if (GodotObject.IsInstanceValid(root) && root.IsInsideTree()) return root;
            root = new Node3D { Name = "Effects", ProcessMode = Node.ProcessModeEnum.Pausable };
            Session.Instance.AddChild(root);
            return root;
        }
    }

    public static T Add<T>(T node) where T : Node { Root.AddChild(node); return node; }
    /// Blood, scraps and whatever still flies or sticks somewhere is gone.
    public static void Clear()
    {
        Blood.Clear();
        foreach (Node one in Root.GetChildren()) if (one is Arrow or Missile or Shock) one.QueueFree();
    }
    public static T Texture<T>(string name) where T : Resource => GD.Load<T>("res://Art/Effects/" + name + ".png");
}

/// Dust and grit thrown up by anything heavy.
public static class Dust
{
    static Motes puffs, grit;

    static void Prepare()
    {
        if (GodotObject.IsInstanceValid(puffs)) return;
        puffs = Stage.Add(new Motes(420, false, Stage.Texture<Texture2D>("Mist")) { Drag = 1.9f, Gravity = -0.12f, Grows = 2.4f, Tint = new Color(1f, 1f, 1f, 0.34f) });
        ((ShaderMaterial)((QuadMesh)puffs.Multimesh.Mesh).Material).SetShaderParameter("tint", new Color(0.62f, 0.55f, 0.47f));
        grit = Stage.Add(new Motes(200, false, Stage.Texture<Texture2D>("BloodDrop")) { Gravity = 9.8f, Tint = Colors.White });
        ((ShaderMaterial)((QuadMesh)grit.Multimesh.Mesh).Material).SetShaderParameter("tint", new Color(0.3f, 0.27f, 0.23f));
        ((ShaderMaterial)((QuadMesh)grit.Multimesh.Mesh).Material).SetShaderParameter("soft", 0.02f);
    }

    /// force: about 0.3 for a light step, 1 for a giant's, 2 for a landing. Where snow lies it is that which flies.
    public static void Burst(Vector3 at, float force)
    {
        if (Sea.Depth(at) > 0.03f) { Splash.Burst(at, Vector3.Zero, force); return; }
        if (Snow.Blow(at, 0.3f + 0.6f * force, force)) return;
        Prepare();
        float half = force * 0.5f, turn = Chance.Range(0f, 360f);
        int count = Mathf.RoundToInt(Mathx.Lerp(5f, 26f, half));
        for (int i = 0; i < count; i++)
        {
            Vector3 away = Mathx.Way(turn + 360f * i / count + Chance.Range(-14f, 14f));
            puffs.Throw(at + away * Chance.Range(0.1f, 0.3f) + Vector3.Up * Chance.Range(0.12f, 0.3f),
                away * (Chance.Range(0.7f, 1.8f) * Mathx.Lerp(0.6f, 1.9f, half) * 1.6f) + Vector3.Up * Chance.Range(0.15f, 0.7f),
                Chance.Range(0.45f, 0.95f) * Mathx.Lerp(0.6f, 1.7f, half), Chance.Range(0.8f, 1.7f));
        }
        for (int i = Mathf.RoundToInt(force * 9f); i > 0; i--)
        {
            Vector3 away = Mathx.Way(Chance.Range(0f, 360f));
            grit.Throw(at + away * 0.15f + Vector3.Up * 0.05f, away * Chance.Range(0.5f, 2f) + Vector3.Up * (Chance.Range(1f, 2.6f) * Mathx.Lerp(0.8f, 1.5f, half)), Chance.Range(0.02f, 0.06f), Chance.Range(0.4f, 0.9f));
        }
    }

    /// One breath of it, where something tears along the ground.
    public static void Puff(Vector3 at, Vector3 speed, float size)
    {
        if (Sea.Depth(at) > 0.03f) return;
        Prepare();
        puffs.Throw(at, speed, size, Chance.Range(0.6f, 1.2f));
    }
}
