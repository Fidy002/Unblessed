using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// What slain warlords leave behind. The host rolls it, and everybody sees the same: one sign, and in it several pieces of which each may take one.
/// What one has taken is still there for the others. The event button takes it when it is held, for the rest is lost then; a tap after it puts it on.
/// A piece that lies alone is taken with a tap.
public sealed partial class Spoils : Node3D
{
    const int Pieces = 3; // to choose from
    const float HoldTime = 0.6f; // seconds
    const float Wait = 1.5f, Reach = 2.4f, Offered = 7f; // seconds from its death; metres; seconds in which he can put on what he has just taken

    public static Spoils Instance { get; private set; }

    readonly List<Loot> lying = new();
    readonly List<(Item[] Items, float Way, float Far)> coming = new(); // still inside of the body; where to, in degrees and metres from its skin
    Vector3 heart;
    float wide, wait;

    /// What he could take right now, or null.
    public Loot Near { get; private set; }
    /// What he has taken last, and for how long he has had it.
    public Item Taken { get; private set; }
    public float TakenFor { get; private set; }
    Loot chosenFrom;
    bool armed; // the button has been up since he stands here
    float held;
    /// How far he has held the button, 0 to 1.
    public float Holding => Mathx.Clamp01(held / HoldTime);
    /// Up and down go through what he may choose.
    public static bool Choosing => Instance?.Near is { IsChoice: true } && !WorldMap.Open;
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

    IEnumerable<Item> Lies => coming.SelectMany(c => c.Items).Concat(lying.SelectMany(l => l.Items));

    /// Host. What one that has fallen here leaves for all of them: which way it flies, how far, and then every piece in it.
    public Godot.Collections.Array Roll(Vector3 at)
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
        int count = Pieces + (Chance.Value < luck ? 1 : 0);
        var found = new List<Item>();
        for (int i = 0; i < count; i++)
        {
            Item item = null;
            // Rather something for another place than the ones before.
            for (int k = 0; k < 8 && (item == null || found.Exists(f => f.Slot == item.Slot)); k++) item = Stash.Mine.Roll(!Session.Instance.IsAlone, Lies.Concat(found));
            if (item != null) found.Add(item);
        }
        var left = new Godot.Collections.Array { toward, Chance.Range(2.6f, 3.6f) };
        foreach (Item item in found.OrderByDescending(f => f.Rarity)) left.Add(item.Told);
        return left;
    }

    /// One has fallen here. girth: metres from its middle to its skin. left: see Roll.
    public void Drop(Vector3 at, float girth, Godot.Collections.Array left)
    {
        Release(); // of the one before, should it still be waiting
        Item[] items = left.Skip(2).Select(told => Item.From(told.AsGodotArray())).ToArray();
        if (items.Length == 0) return;
        coming.Add((items, left[0].AsSingle(), left[1].AsSingle()));
        foreach (Item item in items) Wardrobe.Fetch(item); // read while the body still falls
        (heart, wide, wait) = (at, girth, Wait);
    }

    /// It flies out of the body.
    void Release()
    {
        if (coming.Count == 0) return;
        Vector3 from = heart + Vector3.Up * 1.2f;
        foreach ((Item[] items, float yaw, float beyond) in coming)
        {
            Vector3 way = Mathx.Way(yaw);
            float far = wide + beyond;
            if (Floor.Ray(from, from + way * (far + 0.8f), out Vector3 wall)) far = Mathf.Max(0.5f, from.DistanceTo(wall) - 0.8f);
            Vector3 to = heart + way * far;
            if (Floor.Under(to, 1.2f, 12f, out float ground)) to.Y = ground;
            var loot = new Loot { Items = items, From = from, To = to };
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
        Loot last = Near;
        Near = null;
        if (Player.Local is not { IsDown: false } me) return;
        float best = Reach;
        foreach (Loot loot in lying)
        {
            float far = loot.To.DistanceTo(me.GlobalPosition) - (loot == last ? 0.3f : 0f); // no coming and going at the edge
            if (loot.Rests && far < best) (Near, best) = (loot, far);
        }
    }

    /// From the player on this machine, in every picture. held: the event button. other: together with one that means something else then.
    public void Choose(Player me, PlayerInputs input, bool held, bool other, float dt)
    {
        Loot from = Choosing && !me.IsDown ? Near : null;
        if (from != chosenFrom)
        {
            input.Step(); // whatever the wheel has turned before
            (chosenFrom, armed, this.held) = (from, false, 0f);
        }
        if (from == null) return;
        if (input.Step() is var step && step != 0)
        {
            from.Pick = Mathf.PosMod(from.Pick + step, from.Items.Count);
            (armed, this.held) = (false, 0f);
            Sfx.PlayFlat(Sound.Move, 0.6f);
        }
        if (!held || other) (armed, this.held) = (!held, 0f);
        else if (armed && (this.held += dt) >= HoldTime)
        {
            (chosenFrom, armed, this.held) = (null, false, 0f);
            Take(from);
        }
    }

    void Take(Loot loot)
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

    /// From the player on this machine: he has tapped the event button.
    public void Tapped(Player me)
    {
        if (me.IsDown) return;
        if (Near is Loot loot)
        {
            if (!loot.IsChoice) Take(loot);
        }
        else if (Offers)
        {
            Stash.Mine.See(Taken);
            Stash.Mine.Wear(Taken);
            Classes.Found(Taken);
            me.Redress();
            Sfx.PlayFlat(Sound.Confirm, 0.7f);
        }
    }

    /// A hunt is over: what he has left lying goes with him, and where he has not chosen the rarest.
    public void Gather()
    {
        foreach (Item item in coming.Select(c => c.Items[0]).Concat(lying.Select(l => l.Items[0])).ToArray()) Stash.Mine.Keep(item);
        coming.Clear();
        foreach (Loot loot in lying) if (IsInstanceValid(loot)) loot.QueueFree();
        lying.Clear();
        Near = null;
        Taken = null;
    }
}
