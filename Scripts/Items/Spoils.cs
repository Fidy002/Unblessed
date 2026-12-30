using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// What slain warlords leave behind. The host rolls it, and everybody sees the same pieces in the same places. Each takes a copy of his own, so nobody takes anything from the others.
/// A tap of the event button takes what lies before him, another one puts it on.
public sealed partial class Spoils : Node3D
{
    const int Pieces = 2; // from each of them, and one more from the last
    const float Wait = 1.5f, Reach = 2.4f, Offered = 7f; // seconds from its death; metres; seconds in which he can put on what he has just taken

    public static Spoils Instance { get; private set; }

    readonly List<Loot> lying = new();
    readonly List<(Item Item, float Way, float Far)> coming = new(); // still inside of the body; where to, in degrees and metres from its skin
    Vector3 heart;
    float wide, wait;

    /// What he could take right now, or null.
    public Loot Near { get; private set; }
    /// What he has taken last, and for how long he has had it.
    public Item Taken { get; private set; }
    public float TakenFor { get; private set; }
    /// He may still put that on.
    public bool Offers => Taken != null && TakenFor < Offered && Stash.Mine.Worn(Taken.Slot) != Taken;
    /// The event button has something to do here.
    public bool Wanted => Near != null || Offers;

    public override void _EnterTree() => Instance = this;

    /// Whatever ends the game, nothing that was his gets lost.
    public override void _ExitTree()
    {
        Gather();
        if (Instance == this) Instance = null;
    }

    /// Host. What one that has fallen here leaves for all of them: each piece, and after it which way it flies and how far.
    public Godot.Collections.Array Roll(Vector3 at, bool last)
    {
        // Towards whoever is nearest.
        float toward = Chance.Range(0f, 360f), best = float.MaxValue, luck = 0f;
        foreach (Player p in Player.All)
        {
            luck = Mathf.Max(luck, p.Gains.Share(BoonKind.TwicePower));
            Vector3 there = (p.GlobalPosition - at).Flat();
            float far = there.Length();
            if (!p.IsDown && far > 0.5f && far < best) (toward, best) = (Mathx.YawOf(there), far);
        }
        int count = Pieces + (last ? 1 : 0) + (Chance.Value < luck ? 1 : 0);
        var found = new List<Item>();
        for (int i = 0; i < count; i++)
            if (Stash.Mine.Roll(!Session.Instance.IsAlone, coming.Select(c => c.Item).Concat(lying.Select(l => l.Item)).Concat(found)) is Item item) found.Add(item);
        var left = new Godot.Collections.Array();
        for (int i = 0; i < found.Count; i++)
        {
            left.Add(found[i].Told);
            left.Add(toward + (i - (found.Count - 1) * 0.5f) * 40f + Chance.Range(-6f, 6f));
            left.Add(Chance.Range(2.6f, 3.6f));
        }
        return left;
    }

    /// One has fallen here. girth: metres from its middle to its skin. left: see Roll.
    public void Drop(Vector3 at, float girth, Godot.Collections.Array left)
    {
        Release(); // of the one before, should it still be waiting
        for (int i = 0; i + 2 < left.Count; i += 3)
        {
            Item item = Item.From(left[i].AsGodotArray());
            coming.Add((item, left[i + 1].AsSingle(), left[i + 2].AsSingle()));
            Wardrobe.Fetch(item); // read while the body still falls
        }
        (heart, wide, wait) = (at, girth, Wait);
    }

    /// They fly out of the body.
    void Release()
    {
        if (coming.Count == 0) return;
        Vector3 from = heart + Vector3.Up * 1.2f;
        foreach ((Item item, float yaw, float beyond) in coming)
        {
            Vector3 way = Mathx.Way(yaw);
            float far = wide + beyond;
            if (Floor.Ray(from, from + way * (far + 0.8f), out Vector3 wall)) far = Mathf.Max(0.5f, from.DistanceTo(wall) - 0.8f);
            Vector3 to = heart + way * far;
            if (Floor.Under(to, 1.2f, 12f, out float ground)) to.Y = ground;
            var loot = new Loot { Item = item, From = from, To = to };
            AddChild(loot);
            lying.Add(loot);
        }
        coming.Clear();
    }

    public override void _Process(double delta)
    {
        float dt = Clock.Delta;
        TakenFor += dt;
        if (coming.Count > 0 && (wait -= dt) <= 0f) Release();
        Near = null;
        if (Player.Local is not { IsDown: false } me) return;
        float best = Reach;
        foreach (Loot loot in lying)
        {
            float far = loot.To.DistanceTo(me.GlobalPosition);
            if (loot.Rests && far < best) (Near, best) = (loot, far);
        }
    }

    /// From the player on this machine: he has tapped the event button.
    public void Tapped(Player me)
    {
        if (me.IsDown) return;
        if (Near is Loot loot)
        {
            Near = null;
            lying.Remove(loot);
            Stash.Mine.Keep(Taken = loot.Item);
            TakenFor = 0f;
            Sparks.Rise(loot.To + Vector3.Up * 0.8f, Palette.Of(loot.Item.Rarity));
            Sparks.Burst(loot.To + Vector3.Up * 0.8f, Vector3.Up, 0.4f);
            Sfx.Play(Sound.Item, loot.To, 0.8f);
            loot.QueueFree();
        }
        else if (Offers)
        {
            Stash.Mine.See(Taken);
            Stash.Mine.Wear(Taken);
            me.Redress();
            Sfx.PlayFlat(Sound.Confirm, 0.7f);
        }
    }

    /// A hunt is over: what he has left lying goes with him.
    public void Gather()
    {
        foreach (Item item in coming.Select(c => c.Item).Concat(lying.Select(l => l.Item)).ToArray()) Stash.Mine.Keep(item);
        coming.Clear();
        foreach (Loot loot in lying) if (IsInstanceValid(loot)) loot.QueueFree();
        lying.Clear();
        Near = null;
        Taken = null;
    }
}
