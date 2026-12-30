using System;
using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// A warlord's visible body, whatever it has grown into: on two legs, on four, or on none. Purely local presentation: gameplay tells
/// it what is happening, it never decides anything. Its joints, its limbs and the way it moves are its own business.
/// Who has which body: see Breed.
public abstract partial class WarlordBody : Node3D, IHitStop
{
    public WarlordGenome Genome { get; protected set; }
    /// Its bones.
    public abstract Figure Body { get; }
    /// Where it can be hit.
    public HurtBody FleshParts { get; protected set; }
    /// So many times as large as its model.
    public abstract float Size { get; }
    /// 0 for the slightest of them, 1 for a giant.
    public float Heft { get; protected set; }
    /// The height of the floor below it, also in mid leap.
    public float Ground { get; protected set; }
    /// Height of the topmost thing on it, above its feet.
    public abstract float Top { get; }
    /// What has grown over its skin. Null: nothing can.
    public SkinCoat Coat { get; set; }

    // ---------- what it strikes with ----------

    /// Metres from its middle to the furthest point of what it strikes with.
    public float Reach { get; protected set; }
    /// Metres from its middle to a man whom this blow meets best.
    public virtual float Best(int move) => Reach * WarlordMoves.Close;
    /// Metres from where it holds that to its end.
    public float Length { get; protected set; }
    /// Metres from its middle to where a blow from above meets the ground.
    public abstract float Front { get; }
    /// The edge of its weapon as it is now.
    public abstract Edge Blade { get; }
    /// Where it holds its weapon.
    public virtual Vector3 Hand => Blade.Heel;
    /// Called after it has moved, once for each part and picture in which that can hurt: the way of it, and how thick it is.
    public Action<BladeTrace, float> Swept { get; set; }
    /// Called when something else of it begins to cut within the same blow: that can hit once more.
    public Action Again { get; set; }
    /// What it can do with arms it was not born with.
    public virtual ArmBlow[] ArmBlows => Array.Empty<ArmBlow>();
    /// Where it stands on the ground right now, and how thick it is there: nobody walks through that. Empty: one circle around its middle will do.
    public virtual IReadOnlyList<(Vector3 at, float radius)> Posts => Array.Empty<(Vector3, float)>();

    // ---------- cues from gameplay ----------

    /// Once, as soon as it is in the tree.
    public abstract void Build(WarlordGenome g, Vector3 where, float yawNow);
    /// One picture. where and yawNow: its feet, and the way it looks.
    public abstract void Step(float dt, Vector3 where, float yawNow);
    /// move: its number, see Beat.Move. A blow lands exactly in the window its AttackDef says.
    public abstract void Attack(in AttackDef def, int move);
    /// Down for so long, and open.
    public abstract void Stun(float seconds);
    /// It is held down for at least so much longer.
    public abstract void Stay(float seconds);
    /// 0 to 1 while it is down.
    public abstract float Limp { get; }
    /// Where it is open while it is down.
    public abstract Vector3 Weak { get; }
    /// Gathers itself, then rears up. Held until the last moment.
    public abstract void Threaten(float seconds);
    /// A blow goes through it, whatever it is doing.
    public abstract void Flinch(Vector3 away, float degrees);
    /// Hit-stop on this body only, so one player's hit never pauses another's game.
    public abstract void Freeze(float seconds);
    /// It dies of this blow. whole: the weapon was blunt, so nothing comes off.
    public abstract void Fall(Vector3 push, bool whole = false);
    /// It has run into something that did not give way: what is left of its blow is over.
    public virtual void Crash() { }
    /// It has thrown its weapon, or has it back.
    public virtual void Disarm(bool gone) { }
    /// Its weapon once more, glowing, to be thrown: the point ahead, the middle of it where the object is. share: of its size.
    public virtual Node3D Copy(float share = 1f) => new();

    /// Something of its weight hits the ground: a foot, a weapon, or all of it. force 1 is a giant's step.
    public void Stomp(Vector3 where, float force, bool step)
    {
        where.Y = Ground;
        Dust.Burst(where, 2f * force);
        Sfx.Play(step ? Sound.Stomp : Sound.Slam, where, Mathx.Clamp01(force), Mathx.Lerp(0.95f, 0.75f, Heft));
        if (Snow.At(where)) Sfx.Play(Sound.SnowLand, where, Mathx.Clamp01(force) * 0.8f, 0.7f);
        if (!step) Give();
        Player me = Player.Local;
        if (me == null || PlayerCamera.Instance == null) return;
        float near = Mathx.Clamp01(1f - me.GlobalPosition.DistanceTo(where) / 32f);
        if (force * near > 0.15f) PlayerCamera.Instance.Kick(0.26f * force * near * near);
    }

    /// Its own knees feel it as well.
    protected virtual void Give() { }
}
