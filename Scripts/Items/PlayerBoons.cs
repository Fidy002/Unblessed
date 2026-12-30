using Godot;

namespace Unblessed;

/// What a player's items do in the middle of a fight. The numbers are in Boons. Only the owner has one: it is told what happens
/// to him and answers how that changes his blows, his breath and his elements.
public sealed class PlayerBoons
{
    public BoonSet Set;

    float afterRoll, toll, wall, wrath; // seconds left
    float grudge; // damage he still owes somebody
    float move; // what the blow he is striking has gained, as a share
    float lowered = -10f, raised = -10f; // when he last did that with his guard
    Element lastFed = Element.None;
    bool spared, evaded, called;

    /// Of a new run.
    public void Begin()
    {
        afterRoll = toll = wall = wrath = grudge = move = 0f;
        lastFed = Element.None;
        called = false;
        Rest();
    }

    public void Rest() => spared = false;

    public void Tick(float dt)
    {
        afterRoll -= dt;
        toll -= dt;
        wall -= dt;
        wrath -= dt;
    }

    // ---------- what happens to him ----------

    public void Rolls() => evaded = false;
    public void Rolled() => afterRoll = Boons.RollWindow;
    public void Climbed() => wall = Boons.WallLasts;
    /// The guardian of that bell is dead already: what it gives him waits for the next one.
    public void BellCalled() => called = true;
    /// He stands before a warlord that has just been roused. intro: seconds before it fights.
    public void Meets(float intro)
    {
        if (called) toll = Boons.TollLasts + intro;
        called = false;
    }
    public void AllyFell() => wrath = Boons.WrathLasts;
    public void Guards(bool up) { if (up) { if (Clock.Now - lowered > Boons.Rested) raised = Clock.Now; } else lowered = Clock.Now; }

    /// He is in the middle of a blow and it does not touch him. True once for every roll.
    public bool Evades()
    {
        if (evaded) return false;
        return evaded = true;
    }

    /// True if this block costs him nothing.
    public bool Blocks(float damage)
    {
        grudge = Mathf.Min(Boons.MostGrudge, grudge + damage * Set.Share(BoonKind.Grudge));
        return Set.Has(BoonKind.JustInTime) && Clock.Now - raised < Boons.InTime;
    }

    /// A deadly blow. True if he stands it.
    public bool Withstands()
    {
        if (spared || !Set.Has(BoonKind.NotYet)) return false;
        return spared = true;
    }

    // ---------- his blows ----------

    /// He begins to strike. What only counts for this one blow is settled here, however many it hits.
    public void Strikes(PlayerAction a, bool twoHanded)
    {
        move = 0f;
        if (afterRoll > 0f) move += Set.Share(BoonKind.AfterRoll);
        if (twoHanded) move += Set.Share(BoonKind.TwoHanded);
        if (a == PlayerAction.Light3) move += Set.Share(BoonKind.ThirdBlow);
        if (a == PlayerAction.JumpAttack) move += Set.Share(BoonKind.Plunge);
        afterRoll = 0f;
    }

    /// What the blow he is striking has gained. Whatever flies on after it takes this along.
    public float Move => move;

    /// Damage of a blow that has met this foe. gained: see Move. felled: how many warlords lie dead.
    public float Hits(float damage, bool heavy, Foe foe, Spot spot, float gained, float health, bool ailing, int felled, bool besideAlly)
    {
        float more = gained + Set.Share(BoonKind.Damage) + felled * Set.Share(BoonKind.Hoard) + Set.Share(BoonKind.Reckless);
        if (Set.Has(BoonKind.Cruel)) for (Element e = 0; e < Element.None; e++) if (Ailments.In(foe.Ailing, e)) more += Set.Share(BoonKind.Cruel);
        if (ailing) more += Set.Share(BoonKind.Suffering);
        if (spot != Spot.Body) more += Set.Share(BoonKind.Spots);
        if (health < Boons.LastStandBelow) more += Set.Share(BoonKind.LastStand);
        if (wall > 0f) more += Set.Share(BoonKind.OffTheWall);
        if (toll > 0f) more += Set.Share(BoonKind.Toll);
        if (wrath > 0f) more += Set.Share(BoonKind.Wrath);
        if (besideAlly) more += Set.Share(BoonKind.Kinship);
        damage *= 1f + Mathf.Min(more, Boons.MostDamage);
        if (!heavy) return damage;
        damage += grudge;
        grudge = 0f;
        return damage;
    }

    /// Times what the blow fills in.
    public float Feeds(Element e)
    {
        if (e >= Element.None) return 1f;
        float more = Set.Share(BoonKind.FireFeeds + (byte)e); // they stand in the order of the elements
        if (lastFed != e && lastFed != Element.None) more += Set.Share(BoonKind.Shifting);
        lastFed = e;
        return 1f + more;
    }

    // ---------- the rest of him ----------

    /// Times the damage he takes.
    public float Hurts => (Set.Has(BoonKind.Reckless) ? Boons.RecklessHurts : 1f) * (Set.Has(BoonKind.Anvil) ? Boons.AnvilHurts : 1f);

    /// breath: what it costs with the weapon he holds.
    public float Cost(PlayerAction a, float breath)
    {
        float cost = breath;
        if (a == PlayerAction.Dodge && Set.Has(BoonKind.Anvil)) cost *= Boons.AnvilRoll;
        if (a == PlayerAction.Skill) cost -= Set.Value(BoonKind.LightSkill);
        return cost;
    }

    /// The element he starts with: one his items feed, or any.
    public Element Birthmark()
    {
        if (!Set.Has(BoonKind.BornMarked)) return Element.None;
        Element best = (Element)Chance.Range(0, Elements.Count);
        for (Element e = 0; e < Element.None; e++)
            if (Set[BoonKind.FireFeeds + (byte)e] > Set[BoonKind.FireFeeds + (byte)best]) best = e;
        return best;
    }
}
