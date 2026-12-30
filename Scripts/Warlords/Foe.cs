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
    public abstract float Radius { get; }
    /// Where it can be hit right now.
    public abstract IReadOnlyList<Capsule> Flesh { get; }
    public abstract IHitStop Struck { get; }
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

    public override void _EnterTree() => All.Add(this);
    public override void _ExitTree() => All.Remove(this);

    public static Foe Nearest(Vector3 from, float within)
    {
        Foe best = null;
        foreach (Foe foe in All)
        {
            float distance = from.DistanceTo(foe.GlobalPosition);
            if (!foe.IsAlive || distance > within) continue;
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

    // ---------- blows ----------

    /// Whoever strikes it tells the host. from: where he stands. at: where the blade went in.
    public void TakeHit(float damage, bool heavy, Spot spot, Vector3 from, Vector3 at) => RpcId(1, MethodName.HitRpc, damage, heavy, (int)spot, from, at);

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void HitRpc(float damage, bool heavy, int spot, Vector3 from, Vector3 at)
    {
        if (!IsAlive || !Multiplayer.IsServer()) return;
        int by = Multiplayer.GetRemoteSenderId();
        Suffer(damage, heavy, (Spot)spot, from, at, by == 0 ? 1 : by);
    }

    /// Host. Everybody but the one who struck, who saw it at once, sees it flinch.
    protected void ShowHit(Vector3 from, Vector3 at, bool heavy, int by) => Rpc(MethodName.FlinchRpc, from, at, heavy, by);

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void FlinchRpc(Vector3 from, Vector3 at, bool heavy, int by)
    {
        if (by != Multiplayer.GetUniqueId()) Flinch(from, at, heavy, (GlobalPosition - from).Normalized());
    }

    /// Host. It has been hit.
    protected abstract void Suffer(float damage, bool heavy, Spot spot, Vector3 from, Vector3 at, int by);

    /// It feels the blow and bleeds where the blade went in. Purely for the eye.
    public abstract void Flinch(Vector3 from, Vector3 at, bool heavy, Vector3 way);

    /// Its blow has met the player of this machine. True if the matter is settled: it went in, or it was blocked.
    /// Rolling through is judged every frame, so leaving the roll inside the blade still hurts.
    protected bool Lands(Player me, in AttackDef blow, bool cuts, Vector3 at, out bool blood)
    {
        blood = me.TakeBlow(blow, cuts, GlobalPosition, at);
        return blood || !me.IsRolling;
    }
}
