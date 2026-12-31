using System;
using Godot;

namespace Unblessed;

/// The part of the player that aims and shoots, and what weapon he has. His own arrows are judged on his machine, like his blade.
/// The others only see them fly.
public sealed partial class Player
{
    const float Farthest = 80f; // metres the middle of the picture looks for something to shoot at
    const float Eyes = 1.53f; // metres above his feet he shoots from

    bool quick, wantsQuick, loaded = true, twoHanded; // loaded: only matters to what has to be reloaded
    float quiver, drawTempo = 1f;
    int tilt; // degrees he aims up or down, for the others
    Vector3 sight, preyAt, preyPace;
    Foe prey;
    WeaponType armed; // the one his quiver was filled for

    /// The weapon in his hand.
    public WeaponType Type => rig.Type;
    bool Both => Type.Hands == Hands.Both || twoHanded && Type.Hands == Hands.Either;

    /// He holds the button to aim: the view is free, whoever he is locked on to.
    public bool Aiming { get; private set; }
    /// He aims with something that shoots: where the middle of the picture is.
    public bool Sighting => Aiming && Type.Shot != null;
    /// There is somebody in the middle of the picture.
    public bool SightOn { get; private set; }
    /// Whom his moves go for right now.
    Foe Focus => Aiming ? null : Target;

    /// He never runs out of them.
    bool Endless => Type.Shot is { Most: 0 };
    public int Arrows => Endless ? 99 : (int)quiver;
    /// 0 to 1: how much of the next arrow is there.
    public float NextArrow => Type.Shot != null && Arrows < Type.Shot.Most ? quiver - Arrows : 0f;
    /// 0 to 1.
    public float Drawn => Action == PlayerAction.Draw && Type.Shot != null ? Type.Shot.Pulled(actionTime / drawTempo) : 0f;

    /// Another weapon in his hands, on every machine. The owner's machine tells the others which one he has.
    public void Take(WeaponType type)
    {
        if (type == null || type == Type) return;
        rig.Take(type); // if he lies there, once he is up again
        // Whatever he was doing, he did it with the other one.
        if (Mine && (PlayerMoves.IsAttack(Action) || Action is PlayerAction.Charge or PlayerAction.Draw or PlayerAction.Loose or PlayerAction.Reload)) Begin(PlayerAction.Free);
    }

    void FillQuiver()
    {
        armed = Type;
        quiver = Type.Shot?.Most ?? 0f;
        rig.Loaded = loaded = true;
    }

    /// Both hands on the grip and the shield away, or the other way round.
    void Grasp(bool both)
    {
        if (twoHanded == both) return;
        twoHanded = both;
        rig.SetTwoHanded(both);
    }

    /// Once in every picture: whether he aims, how fast his target moves, and where he looks along his arrow.
    void Watch(float dt)
    {
        if (Type != armed) FillQuiver();
        Aiming = input.Held("aim") && !input.Held("event") && Action is not (PlayerAction.Cling or PlayerAction.Climb or PlayerAction.Down or PlayerAction.Finisher);
        if (Type.Shot == null) { rig.AimWay = null; tilt = 0; return; }
        if (Target != null && !IsInstanceValid(Target)) Target = null;
        if (Target != prey) { prey = Target; preyPace = Vector3.Zero; if (prey != null) preyAt = prey.GlobalPosition; }
        if (prey != null)
        {
            preyPace = Mathx.Lerp(preyPace, (prey.GlobalPosition - preyAt) / dt, Mathx.Fade(8f, dt));
            preyAt = prey.GlobalPosition;
        }
        Vector3 way = (Goal(Type.Shot.Speed) - (GlobalPosition + Vector3.Up * Eyes)).Normalized();
        rig.AimWay = way;
        int up = Mathf.Clamp(Mathf.RoundToInt(Mathf.Asin(Mathf.Clamp(way.Y, -1f, 1f)) * Mathx.Deg), -80, 80);
        if (Mathf.Abs(up - tilt) > 1) tilt = up;
    }

    /// What the middle of the picture shows.
    void Sight()
    {
        if (GetViewport().GetCamera3D() is not Camera3D view) return;
        Vector3 ahead = -view.GlobalBasis.Z.Normalized(), from = view.GlobalPosition;
        from += ahead * (Mathf.Max(0f, Mathx.Dot(GlobalPosition + Vector3.Up * Eyes - from, ahead)) + 0.5f); // nothing that is behind him
        float far = Floor.Ray(from, from + ahead * Farthest, out Vector3 stone) ? stone.DistanceTo(from) : Farthest;
        SightOn = false;
        foreach (Foe foe in Foe.All)
        {
            if (!foe.IsAlive) continue;
            foreach (Capsule part in foe.Flesh)
            {
                BladeTrace.Nearest(from, from + ahead * far, part.A, part.B, out Vector3 on, out Vector3 inside);
                if ((on - inside).LengthSquared() > part.Radius * part.Radius) continue;
                far = Mathx.Dot(on - from, ahead);
                SightOn = true;
            }
        }
        sight = from + ahead * far;
    }

    /// The place his arrow is meant for. At whoever he is locked on to he shoots where that one will be.
    Vector3 Goal(float speed)
    {
        if (Sighting) return sight;
        if (Focus == null) return GlobalPosition + Vector3.Up * Eyes + Ahead * 30f;
        Vector3 at = Focus.Aim(Aimed);
        return at + preyPace.Flat() * (0.85f * at.DistanceTo(GlobalPosition) / speed);
    }

    Vector3 Strafe(Vector3 wish)
    {
        if (!IsOnFloor()) return travel;
        return travel = wish * (Type.Shot == null ? 0f : Type.Shot.Walk * (Ails.Has(Element.Frost) ? Elements.Slow : 1f));
    }

    Vector3 DrawStep(Vector3 wish, float dt)
    {
        if (Type.Shot == null) { Begin(PlayerAction.Free); return Vector3.Zero; }
        Turn(AimDirection(wish), 720f, dt);
        if (buffered is PlayerAction.Dodge or PlayerAction.Jump or PlayerAction.Bash && TryBuffered(wish)) return Started();
        bool holds = !quick && input.Held("strong");
        if (!holds && Drawn >= (quick ? Type.Shot.Quick : Type.Shot.Least))
        {
            float share = Type.Shot.Share(Drawn);
            bool full = Drawn >= 0.98f && !(quick && Type.Shot.Reload <= 0f);
            LetFly(1, 0f, false, false, Type.Shot.Damage * share, share, full);
            Begin(PlayerAction.Loose);
        }
        return Strafe(wish);
    }

    Vector3 ReloadStep(Vector3 wish, float dt)
    {
        Shot shot = Type.Shot;
        if (shot == null) { Begin(PlayerAction.Free); return Vector3.Zero; }
        Turn(AimDirection(wish), 500f, dt);
        if (buffered is PlayerAction.Dodge or PlayerAction.Jump or PlayerAction.Bash && TryBuffered(wish)) return Started();
        if (actionTime >= shot.Reload * drawTempo)
        {
            loaded = true;
            Sfx.Play(Sound.Item, GlobalPosition, 0.35f);
            Begin(PlayerAction.Free);
            rig.Loaded = true;
            // Whoever still holds the button wants to aim with it at once.
            if (input.Held("strong")) { wantsQuick = false; Buffer(PlayerAction.Draw); }
        }
        return Strafe(wish) * 0.7f;
    }

    Vector3 LooseStep(Vector3 wish, float dt)
    {
        Turn(AimDirection(wish), 500f, dt);
        if (actionTime >= 0.14f && TryBuffered(wish)) return Started();
        if (Type.Shot == null || actionTime >= Type.Shot.After * drawTempo)
        {
            Begin(PlayerAction.Free);
            if (Type.Shot is { Reload: > 0f } && bufferLeft <= 0f) Buffer(PlayerAction.Draw); // he loads the next one by himself
        }
        return Strafe(wish);
    }

    /// fan: degrees from the first to the last. free: takes none out of the quiver. share: of its full speed.
    void LetFly(int count, float fan, bool free, bool pierces, float damage, float share, bool heavy)
    {
        Shot shot = Type.Shot;
        if (!free) count = Mathf.Min(count, Arrows);
        if (count <= 0) return;
        if (!free && !Endless) quiver -= count;
        loaded = shot.Reload <= 0f;
        float speed = shot.Speed * Mathx.Lerp(share, 1f, 0.35f); // even a weak shot flies fairly straight
        Vector3 chest = GlobalPosition + Vector3.Up * Eyes, from = rig.ArrowFrom;
        if (Floor.Ray(chest, from, out _)) from = chest;
        Vector3 velocity = Arrow.Arch(from, Goal(speed), speed, shot.Gravity) * speed;

        // What it does is settled now, whatever he does until it is there.
        Element element = Blade;
        bool oiled = OilLeft > 0f;
        float gained = gifts.Move;
        bool art = Action == PlayerAction.Ultimate;
        void Hits(Foe foe, Vector3 at, Vector3 way)
        {
            if (!IsInstanceValid(this) || !IsInsideTree()) return;
            Deal(foe, at, foe.SpotAt(at), damage * Class.Strength, heavy, element, oiled, shot.Force, gained, way);
            foe.Struck.Freeze(heavy ? 0.07f : 0.04f);
            Sfx.Play(heavy ? Sound.HeavyHit : Sound.Hit, at, 0.6f, 1.15f);
            if (!art) Charge(damage);
        }
        for (int i = 0; i < count; i++)
            Arrow.Shoot(shot, chest, from, Arrow.Fanned(velocity, i, count, fan), element, pierces, Hits, trace => Stopped(trace, damage, heavy));
        Loosed(from);
        Rpc(MethodName.LooseRpc, from, velocity, count, fan, (int)element, pierces);
        PlayerCamera.Instance?.Kick(heavy ? 0.22f : 0.1f);
    }

    void Loosed(Vector3 from)
    {
        rig.Loose();
        Sfx.Play(Type.Shot is { Magic: true } ? Sound.Magic : Sound.Loose, from, 0.6f);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void LooseRpc(Vector3 from, Vector3 velocity, int count, float fan, int element, bool pierces)
    {
        if (Type.Shot == null) return;
        for (int i = 0; i < Mathf.Min(count, 32); i++) Arrow.Shoot(Type.Shot, from, from, Arrow.Fanned(velocity, i, count, fan), (Element)element, pierces, null, null);
        Loosed(from);
    }

    /// An arrow of his has met something besides a foe. True: it goes no further.
    bool Stopped(BladeTrace trace, float damage, bool heavy)
    {
        if (!IsInstanceValid(this) || !IsInsideTree()) return true;
        if (Breakable.Struck(trace, Arrow.Thick, trace.Now.Tip) is Breakable thing)
        {
            Director.Instance.Smash(thing, GlobalPosition, heavy);
            if (thing.Hard) return true;
        }
        if (Ban.Struck(trace, Arrow.Thick, out Vector3 met) is Ban ban) { ban.Glance(met, heavy ? 1f : 0.55f); return true; }
        var one = new Capsule[1];
        if (Bell.Nearest(trace.Now.Tip) is Bell bell)
        {
            one[0] = bell.Bronze;
            if (trace.Touches(one, Arrow.Thick, out Vector3 dent)) { Director.Instance.StrikeBell(bell, GlobalPosition, dent, heavy); return true; }
        }
        foreach (Player ally in All)
        {
            if (ally == this || !ally.IsDown) continue;
            Vector3 there = ally.GlobalPosition;
            one[0] = new Capsule(there, there + Vector3.Up, 0.55f);
            if (!trace.Touches(one, Arrow.Thick, out Vector3 at)) continue;
            ally.RpcId(ally.Peer, MethodName.BeatAwakeRpc, damage);
            Sfx.Play(Sound.Hit, at, 0.6f);
            return true;
        }
        return false;
    }
}
