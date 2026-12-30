using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// Where a blow is aimed at.
public enum Spot : byte { Body, Head, Feet }

/// Whatever stands still for a moment when it is hit or hits.
public interface IHitStop { void Freeze(float seconds); }

/// Anything the players can lock on to, strike and be struck by, large or small.
/// The machine of the host decides what it does; all others are told.
public abstract partial class Foe : CharacterBody3D
{
    public static readonly List<Foe> All = new();

    /// Which way it looks, in degrees. See Mathx.Way.
    public float Yaw { get; protected set; }
    public Vector3 Ahead => Mathx.Way(Yaw);

    public abstract bool IsAlive { get; }
    /// It is after somebody. The view does not lock on to anything else by itself.
    public virtual bool Hunts => true;
    public abstract float Radius { get; }
    /// What men are pushed out of, if one circle around its middle is not what stands there.
    public virtual IReadOnlyList<(Vector3 at, float radius)> Posts => System.Array.Empty<(Vector3, float)>();
    /// Nobody walks through it where it is now.
    public virtual bool Blocks => true;
    /// Where it can be hit right now.
    public abstract IReadOnlyList<Capsule> Flesh { get; }
    public abstract IHitStop Struck { get; }
    /// Its bones: whatever sticks in it goes along with them. Null: none.
    public virtual Figure Body => null;
    /// For those without one: the bone nearest to there, wherever it goes from now on.
    public virtual System.Func<Transform3D> Grip(Vector3 at) => null;
    /// Whether that part of it can be singled out: to look at, and to strike with an effect of its own.
    public virtual bool Exposes(Spot spot) => false;
    /// That part of it, as it is right now. Only for what it exposes.
    public virtual IReadOnlyList<Capsule> Part(Spot spot) => Flesh;
    /// Where a blow at that part goes. The mark of the lock-on sits there.
    public abstract Vector3 Aim(Spot spot);

    /// What a blow that went in there has met.
    public Spot SpotAt(Vector3 at)
    {
        for (Spot spot = Spot.Head; spot <= Spot.Feet; spot++)
            if (Exposes(spot))
                foreach (Capsule part in Part(spot))
                    if (part.Holds(at, 0.03f)) return spot;
        return Spot.Body;
    }

    public override void _EnterTree()
    {
        All.Add(this);
        CollisionMask |= Ban.Layer;
    }
    public override void _ExitTree() => All.Remove(this);

    /// hunting: only what is after somebody.
    public static Foe Nearest(Vector3 from, float within, bool hunting = false)
    {
        Foe best = null;
        foreach (Foe foe in All)
        {
            float distance = from.DistanceTo(foe.GlobalPosition);
            if (!foe.IsAlive || distance > within || hunting && !foe.Hunts) continue;
            within = distance;
            best = foe;
        }
        return best;
    }

    /// The next one to that side of the one looked at. side: 1 to the right, -1 to the left.
    public static Foe Beside(Foe now, Vector3 from, float side, float within)
    {
        Vector3 ahead = (now.GlobalPosition - from).Flat();
        Foe best = null;
        float least = 180f;
        foreach (Foe foe in All)
        {
            if (foe == now || !foe.IsAlive || from.DistanceTo(foe.GlobalPosition) > within) continue;
            float angle = Mathx.SignedAngle(ahead, (foe.GlobalPosition - from).Flat(), Vector3.Up) * side;
            if (angle <= 0f || angle >= least) continue;
            least = angle;
            best = foe;
        }
        return best;
    }

    // ---------- elements ----------

    protected readonly Ailments ails = new(); // host only

    /// What it is made of, strikes with and withstands.
    public virtual Element Nature => Element.None;
    /// What has hold of it, on every machine. See Ailments.Mask.
    public int Ailing { get; protected set; }
    /// Nothing goes in yet.
    protected virtual bool Numb => false;
    protected abstract float Vigour { get; set; }
    protected abstract float Whole { get; }
    /// Times the shares of its life that fire and blood take.
    protected virtual float Frail => 1f;
    protected bool Rooted => ails.Has(Element.Thorn);
    protected bool Chilled => ails.Has(Element.Frost);

    /// Host. What the element makes of a blow. Returns its damage.
    float Touch(Element e, float damage, float soak)
    {
        if (ails.Has(Element.Light)) { ails.End(Element.Light); damage *= Elements.Branded; }
        damage *= Elements.Hurts(e, Nature);
        if (!ails.Add(e, damage * soak * Elements.Soaks(e, Nature))) return damage;
        if (e == Element.Blood) return damage + Bled();
        ails.Limit *= 1.15f; // it learns
        return damage;
    }

    float Bled()
    {
        ails.Limit *= 1.15f;
        return Whole * Elements.BleedShare * Frail;
    }

    /// Host, with every picture.
    protected void Ail(float dt)
    {
        ails.Tick(dt);
        Ailing = ails.Mask;
        if (ails.Has(Element.Fire) && Vigour > 1f) Vigour = Mathf.Max(1f, Vigour - Whole * Elements.BurnShare * Frail * dt);
    }

    // ---------- blows ----------

    /// Whoever strikes it tells the host. from: where he stands. at: where the blade went in.
    /// element: what the blade carries. soak: how much of the damage fills its measure. force: what the weapon does besides. Null: nothing.
    public void TakeHit(float damage, bool heavy, Spot spot, Vector3 from, Vector3 at, Element element, float soak, Force? force = null)
    {
        Force with = force ?? Force.Plain;
        RpcId(1, MethodName.HitRpc, damage, heavy, (int)spot, from, at, (int)element, soak, with.Jolt, with.Bleed, with.Blunt);
    }

    /// Host. The force of the last blow that met it.
    protected Force struckBy = Force.Plain;

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void HitRpc(float damage, bool heavy, int spot, Vector3 from, Vector3 at, int element, float soak, float jolt, float bleed, bool blunt)
    {
        if (!IsAlive || !Multiplayer.IsServer()) return;
        int by = Multiplayer.GetRemoteSenderId();
        if (!Numb)
        {
            float dealt = damage;
            damage = Touch((Element)element, damage, soak);
            if (bleed > 0f && ails.Add(Element.Blood, dealt * bleed * Elements.Soaks(Element.Blood, Nature))) damage += Bled();
        }
        struckBy = new Force(jolt, bleed, blunt);
        Suffer(damage, heavy, (Spot)spot, from, at, by == 0 ? 1 : by);
    }

    /// Host. Everybody but the one who struck, who saw it at once, sees it flinch.
    protected void ShowHit(Vector3 from, Vector3 at, bool heavy, int by) => Rpc(MethodName.FlinchRpc, from, at, heavy, by);

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void FlinchRpc(Vector3 from, Vector3 at, bool heavy, int by)
    {
        if (by != Multiplayer.GetUniqueId()) Flinch(from, at, heavy, (GlobalPosition - from).Normalized());
    }

    /// Host. Takes this from its life. Whoever struck sees how much it was.
    /// critical: no blow is that yet. Whoever settles when one is says so here, and its number turns red.
    protected void Lose(float damage, Vector3 at, int by, bool critical = false)
    {
        Vigour = Mathf.Max(0f, Vigour - damage);
        if (by == Multiplayer.GetUniqueId() || System.Array.IndexOf(Multiplayer.GetPeers(), by) >= 0) RpcId(by, MethodName.DealtRpc, damage, critical, at);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void DealtRpc(float damage, bool critical, Vector3 at) => DamageNumbers.Show(damage, critical, at);

    /// Host. It has been hit.
    protected abstract void Suffer(float damage, bool heavy, Spot spot, Vector3 from, Vector3 at, int by);

    /// It feels the blow and bleeds where the blade went in. Purely for the eye.
    public abstract void Flinch(Vector3 from, Vector3 at, bool heavy, Vector3 way);

    /// Its blow has met the player of this machine. True if the matter is settled: it went in, or it was blocked.
    /// Rolling through is judged every frame, so leaving the roll inside the blade still hurts.
    protected bool Lands(Player me, in AttackDef blow, bool cuts, Vector3 at, out bool blood)
    {
        blood = me.TakeBlow(blow, cuts, GlobalPosition, at, Nature, Elements.ByWeapon);
        return blood || !me.IsRolling && me.Action != PlayerAction.Ultimate;
    }
}
