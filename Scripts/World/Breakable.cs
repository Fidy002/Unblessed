using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// A crate, a barrel, a statue: struck by steel it falls to pieces. Director tells the other machines.
public sealed partial class Breakable : StaticBody3D
{
    public enum Stuff { Wood, Clay, Stone }

    [Export] public PackedScene Pieces; // see Shards
    [Export] public Stuff Of;
    [Export] public float Height = 1f, Wide = 0.5f;
    /// Metres under its foot where a blow still counts: a statue falls when its pedestal is struck.
    [Export] public float Below;

    static readonly List<Breakable> all = new();
    static readonly Capsule[] one = new Capsule[1];

    /// Its place in the world, the same on every machine.
    public int Number { get; set; } = -1;
    public bool Broken { get; private set; }
    /// Hard enough that a blade stops in it for a moment.
    public bool Hard => Of == Stuff.Stone;

    Vector3 foot;
    float size = 1f;

    public override void _EnterTree() => all.Add(this);
    public override void _ExitTree() => all.Remove(this);
    public override void _Ready() { foot = GlobalPosition; size = GlobalBasis.Scale.Y; }

    Capsule Body
    {
        get
        {
            // Struck at its pedestal, stone gives way as far out as the pedestal reaches.
            float round = (Below > 0f ? 0.9f : Wide) * size, tall = (Height + Below) * size;
            Vector3 low = foot + Vector3.Down * (Below * size);
            return new Capsule(low + Vector3.Up * Mathf.Min(round, tall * 0.5f), low + Vector3.Up * Mathf.Max(tall - round, tall * 0.5f), round);
        }
    }

    /// The next one this blade has gone through, or null. Call it until it finds nothing more.
    public static Breakable Struck(BladeTrace blade, float thickness, Vector3 from)
    {
        foreach (Breakable thing in all)
        {
            if (thing.Broken || thing.foot.DistanceSquaredTo(from) > 256f) continue; // as far as the longest weapon of a giant
            one[0] = thing.Body;
            if (blade.Touches(one, thickness, out _)) return thing;
        }
        return null;
    }

    /// Something light enough to run over, this close to a body. Statues stand firm.
    public static Breakable Underfoot(Vector3 at, float reach)
    {
        foreach (Breakable thing in all)
        {
            if (thing.Broken || thing.Hard) continue;
            Vector3 to = thing.foot - at;
            float near = reach + thing.Wide * thing.size;
            if (Mathf.Abs(to.Y) < 1.2f && to.X * to.X + to.Z * to.Z < near * near) return thing;
        }
        return null;
    }

    /// from: where the blow came from. seen: false for what broke before this machine came along.
    public void Break(Vector3 from, bool heavy, bool seen = true)
    {
        if (Broken) return;
        Broken = true;
        Visible = false;
        CollisionLayer = 0;
        if (World.Instance != null) World.Instance.Fresh = false;
        if (!seen) return;
        Vector3 middle = foot + Vector3.Up * (Height * size * 0.5f);
        Shards.Throw(Pieces, this, (middle - from).Flat().Normalized(), heavy ? 1.5f : 1f, Hard);
        Dust.Burst(foot, Hard ? 1.1f : 0.55f);
        Sfx.Play(Of == Stuff.Wood ? Sound.Splinter : Sound.Crumble, middle, Hard ? 0.5f : 0.3f, Of == Stuff.Clay ? 1.7f : 1f);
    }
}
