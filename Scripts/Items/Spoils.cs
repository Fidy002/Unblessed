using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// What slain warlords leave behind. Everybody finds things of his own and sees only those, so nobody takes anything from the others.
/// A tap of the event button takes what lies before him, another one puts it on.
public sealed partial class Spoils : Node3D
{
    const int Pieces = 2; // from each of them, and one more from the last
    const float Wait = 1.5f, Reach = 2.4f, Offered = 7f; // seconds from its death; metres; seconds in which he can put on what he has just taken

    public static Spoils Instance { get; private set; }

    readonly List<Loot> lying = new();
    readonly List<Item> coming = new(); // still inside of the body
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

    /// One has fallen here. girth: metres from its middle to its skin.
    public void Drop(Vector3 at, float girth, bool last)
    {
        Release(); // of the one before, should it still be waiting
        BoonSet luck = Stash.Mine.Gained;
        int count = Pieces + (last ? 1 : 0) + (Chance.Value < luck.Share(BoonKind.TwicePower) ? 1 : 0);
        for (int i = 0; i < count; i++)
            if (Stash.Mine.Roll(!Session.Instance.IsAlone, coming.Concat(lying.Select(l => l.Item))) is Item item)
            {
                coming.Add(item);
                Wardrobe.Fetch(item); // read while the body still falls
            }
        (heart, wide, wait) = (at, girth, Wait);
    }

    /// They fly out of the body, towards him.
    void Release()
    {
        if (coming.Count == 0) return;
        float toward = Player.Local is Player me && (me.GlobalPosition - heart).Flat().Length() > 0.5f ? Mathx.YawOf((me.GlobalPosition - heart).Flat()) : Chance.Range(0f, 360f);
        Vector3 from = heart + Vector3.Up * 1.2f;
        for (int i = 0; i < coming.Count; i++)
        {
            Vector3 way = Mathx.Way(toward + (i - (coming.Count - 1) * 0.5f) * 40f + Chance.Range(-6f, 6f));
            float far = wide + Chance.Range(2.6f, 3.6f);
            if (Floor.Ray(from, from + way * (far + 0.8f), out Vector3 wall)) far = Mathf.Max(0.5f, from.DistanceTo(wall) - 0.8f);
            Vector3 to = heart + way * far;
            if (Floor.Under(to, 1.2f, 12f, out float ground)) to.Y = ground;
            var loot = new Loot { Item = coming[i], From = from, To = to };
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
        foreach (Item item in coming.Concat(lying.Select(l => l.Item)).ToArray()) Stash.Mine.Keep(item);
        coming.Clear();
        foreach (Loot loot in lying) if (IsInstanceValid(loot)) loot.QueueFree();
        lying.Clear();
        Near = null;
        Taken = null;
    }
}
