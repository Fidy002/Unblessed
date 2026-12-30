using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// How bodies push the grass aside: a net of springs around the camera. Pressed grass gives way at once and
/// rises again softly, a little beyond upright and back. The net repeats, so it can move along without copying anything.
public sealed class Trample
{
    public const int Cells = 160;
    public const float Size = 48f, Cell = Size / Cells; // metres

    struct Stem { public Vector2 Lean, Speed, Push; public bool Awake; }

    readonly Stem[] stems = new Stem[Cells * Cells];
    readonly List<int> awake = new();
    readonly List<int> changed = new();
    Vector2I corner; // the lowest cell of the window, counted over the whole land

    public Vector2 Middle => ((Vector2)corner + Vector2.One * (Cells * 0.5f)) * Cell;
    /// What the last step moved: numbers of cells, for whoever draws them.
    public IReadOnlyList<int> Changed => changed;

    static int Wrap(int i) => (i % Cells + Cells) % Cells;
    static int Index(int x, int z) => Wrap(z) * Cells + Wrap(x);
    bool Inside(int x, int z) => x >= corner.X && x < corner.X + Cells && z >= corner.Y && z < corner.Y + Cells;

    /// How far the cell of that number leans, in shares of the most there is.
    public Vector2 this[int index] => stems[index].Lean;

    public Vector2 At(Vector2 at)
    {
        int x = Mathf.FloorToInt(at.X / Cell), z = Mathf.FloorToInt(at.Y / Cell);
        return Inside(x, z) ? stems[Index(x, z)].Lean : Vector2.Zero;
    }

    /// Takes the window along. Cells that come in anew stand upright.
    public void Follow(Vector2 middle)
    {
        var to = new Vector2I(Mathf.FloorToInt(middle.X / Cell) - Cells / 2, Mathf.FloorToInt(middle.Y / Cell) - Cells / 2);
        if (to == corner) return;
        Vector2I from = corner;
        corner = to;
        // Only what leans has anything to forget.
        foreach (int i in awake)
        {
            int x = from.X + Wrap(i % Cells - from.X), z = from.Y + Wrap(i / Cells - from.Y);
            if (!Inside(x, z)) stems[i] = new Stem { Awake = true };
        }
    }

    /// A body stands here for this moment. way: where it goes, at most of length 1. It takes the grass along a little.
    public void Press(Vector2 at, float radius, Vector2 way, float strength)
    {
        int reach = Mathf.CeilToInt(radius / Cell), cx = Mathf.FloorToInt(at.X / Cell), cz = Mathf.FloorToInt(at.Y / Cell);
        for (int z = cz - reach; z <= cz + reach; z++)
            for (int x = cx - reach; x <= cx + reach; x++)
            {
                if (!Inside(x, z)) continue;
                Vector2 off = new Vector2((x + 0.5f) * Cell, (z + 0.5f) * Cell) - at;
                float far = off.Length() / radius;
                if (far >= 1f) continue;
                float much = (1f - far * far) * (1f - far * far * far * far);
                Vector2 push = Mathx.Clamp(off / (off.Length() + 0.12f) + way * 0.6f, 1f) * (much * strength);
                int i = Index(x, z);
                if (push.LengthSquared() <= stems[i].Push.LengthSquared()) continue;
                stems[i].Push = push;
                if (stems[i].Awake) continue;
                stems[i].Awake = true;
                awake.Add(i);
            }
    }

    public void Step(float dt)
    {
        changed.Clear();
        for (int k = awake.Count - 1; k >= 0; k--)
        {
            int i = awake[k];
            changed.Add(i);
            Stem s = stems[i];
            bool held = s.Push != Vector2.Zero;
            // Implicit, so a slow frame cannot make it swing up.
            float stiff = held ? 15f : 4.2f, damp = held ? 1f : 0.42f;
            s.Speed = (s.Speed + (s.Push - s.Lean) * (stiff * stiff * dt)) / (1f + 2f * damp * stiff * dt + stiff * stiff * dt * dt);
            s.Lean += s.Speed * dt;
            s.Push = Vector2.Zero;
            if (!held && s.Lean.LengthSquared() < 1e-5f && s.Speed.LengthSquared() < 1e-4f)
            {
                s = default;
                awake[k] = awake[^1];
                awake.RemoveAt(awake.Count - 1);
            }
            stems[i] = s;
        }
    }
}
