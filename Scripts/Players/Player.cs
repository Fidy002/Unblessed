using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// The owner runs his own body: movement, breath, dodging and whether a blow lands on him.
/// That way a dodge that looked right on his screen always counts. The host owns the warlord and the run.
/// Everybody else only sees him: see the messages at the end.
public sealed partial class Player : CharacterBody3D
{
    const float WalkTilt = 0.5f;
    const float DodgeTime = 0.55f, InvulnerableFrom = 0.03f, DodgeSafeTo = 0.38f;
    const float TapTime = 0.22f, ChargeMin = 0.2f, ChargeFull = 0.85f, GuardCounterWindow = 0.7f;
    const float Gravity = 22f, JumpVelocity = 7.6f;
    const float FlaskTime = 1.1f, FlaskAt = 0.7f;
    const float SpeedUp = 55f, SlowDown = 45f, AirSteer = 10f; // metres per second, per second
    const float RollOut = 0.42f; // from here a roll flows into whatever comes next
    const float MoveOut = 0.45f; // share of an attack's recovery after which walking ends it
    const float StunTime = 1.7f, BrokenTime = 1.3f; // on the knees: from too many blows, from a broken guard
    const float DazeLight = 1.4f, DazeHeavy = 2.2f; // how much a blow counts towards the next stun, times its damage
    const float NearDeathFirst = 45f, NearDeathStep = 30f;
    const float LockFrom = 45f, LockTo = 55f, StepUp = 0.45f, Wide = 0.35f;

    static readonly Color[] accents = { Palette.WarPaints[2], Palette.WarPaints[1], Palette.WarPaints[4], Palette.WarPaints[0] };

    public static readonly List<Player> All = new();
    public static Player Local { get; private set; }

    [Export] public PlayerClass Class;

    /// Who plays him: the number of his machine. The number in the group gives him his colour.
    public int Peer { get; private set; } = 1;
    public int Number { get; private set; }

    public PlayerAction Action { get; private set; }
    public float Health { get; private set; }
    /// What allies still have to beat out of a fallen player to raise him.
    public float NearDeath { get; private set; }
    public bool IsDown => Action == PlayerAction.Down;
    public bool IsRolling => Action == PlayerAction.Dodge;
    public float Yaw { get; private set; }
    public Vector3 Ahead => Mathx.Way(Yaw);
    /// Where he can be hit.
    public HurtBody Flesh => rig.Flesh;
    public Color Accent => accents[Number % accents.Length];

    // Only true on his own machine.
    public Breath Breath { get; } = new();
    public int Flasks { get; private set; }
    public Foe Target { get; private set; }
    /// Which part of the target he goes for.
    public Spot Aimed { get; private set; }
    bool Mine => Peer == Multiplayer.GetUniqueId();

    HeroRig rig;
    PlayerInputs input;
    AttackDef attack;
    PlayerAction buffered, lastBlow; // lastBlow: the attack he made last
    float blowOver; // when that was over
    float actionTime, staggerTime, bufferLeft, fall, dodgeHeld, counterLeft, skillLeft, held, unsupported, apex;
    int downs;
    bool applied, surging, dashing, guarding;
    bool locking = true; // R3 turns it off, and only R3 turns it on again
    Vector3 travel, pace, carried; // carried: metres per second he brought into the blow
    Vector3 blownAway; // metres per second the last blow threw him with
    readonly Daze daze = new();
    readonly HashSet<GodotObject> struck = new();

    /// Before he enters the arena, on every machine.
    public void Prepare(int peer, int number, Vector3 at, float yaw)
    {
        Name = "Player" + peer;
        Peer = peer;
        Number = number;
        Position = toldAt = at;
        Yaw = toldYaw = yaw;
        SetMultiplayerAuthority(peer);
    }

    public override void _EnterTree() => All.Add(this);

    public override void _ExitTree()
    {
        All.Remove(this);
        if (Local == this) Local = null;
    }

    public override void _Ready()
    {
        rig = GetNode<HeroRig>("Rig");
        rig.Build(Class, Accent, GlobalPosition, Yaw);
        Breath.Max = Class.Breath;
        daze.Limit = Class.Poise;
        Refresh();
        Blood.Prepare();
        if (!Mine) return;
        Local = this;
        rig.Swept = Strike;
        AddChild(input = new PlayerInputs());
        PlayerCamera.Instance?.Face(Yaw);
    }

    void Refresh()
    {
        Health = Class.Health;
        Flasks = Class.Flasks;
        NearDeath = 0f;
        downs = 0;
        skillLeft = 0f;
        daze.Clear();
        Breath.Fill();
    }

    public override void _Process(double delta)
    {
        float dt = Clock.Delta;
        if (dt <= 0f) return;
        if (Mine) Play(dt);
        else Follow(dt);
        rig.Step(dt, GlobalPosition, Yaw);
        if (!IsDown) Meadow.Press(GlobalPosition, 0.45f, Velocity);
        if (Mine) { Look(); Tell(dt); }
    }

    // ---------- presentation, on every machine ----------

    WeaponMove MoveOf(PlayerAction a) => a == PlayerAction.Skill ? Class.Skill?.Move : Class.Weapon.Of(a);

    void Animate(PlayerAction now, in AttackDef def)
    {
        rig.SetDown(now == PlayerAction.Down);
        Vector3 at = GlobalPosition;
        float pitch = Class.Weapon.Pitch;
        if (PlayerMoves.IsAttack(now))
        {
            rig.Attack(MoveOf(now), def);
            Sfx.Play(def.Heavy ? Sound.HeavySwing : Sound.Swing, at, 0.5f, pitch);
            return;
        }
        switch (now)
        {
            case PlayerAction.Charge: rig.Charge(); break;
            case PlayerAction.Jump: rig.Jump(2f * JumpVelocity / Gravity); break;
            case PlayerAction.Fall: rig.Fall(); break;
            case PlayerAction.Dodge: rig.Dodge(DodgeTime); Sfx.Play(Sound.Dodge, at, 0.5f); break;
            case PlayerAction.Flask: rig.Drink(FlaskTime); Sfx.Play(Sound.Heal, at, 0.6f); break;
            case PlayerAction.Stagger:
                rig.Stagger(blownAway.LengthSquared() > 0.01f ? blownAway : -Ahead, blownAway.Length() > 5f, 0.5f);
                Sfx.Play(Sound.Hurt, at);
                break;
            case PlayerAction.Stunned: rig.Stun(); Sfx.Play(Sound.Hurt, at); break;
            case PlayerAction.Down: Sfx.Play(Sound.Down, at, 0.9f); break;
            default: rig.Rest(); break;
        }
    }

    // ---------- the owner's own body ----------

    void Play(float dt)
    {
        Vector2 stick = input.Move;
        Vector3 wish = (PlayerCamera.Instance?.Heading ?? Quaternion.Identity) * (Mathx.Right * stick.X + Mathx.Ahead * stick.Y);
        if (held > 0f)
        {
            // The blade is in the flesh: for a moment nothing moves on. What he presses meanwhile still counts.
            held -= dt;
            ReadButtons(wish, dt);
            rig.Keep(actionTime);
            return;
        }
        actionTime += dt;
        bufferLeft -= dt;
        counterLeft -= dt;
        skillLeft -= dt;
        daze.Tick(dt);
        if (Target != null && (!IsInstanceValid(Target) || !Target.IsAlive || Target.GlobalPosition.DistanceTo(GlobalPosition) > LockTo)) Target = null;
        if (Target == null && locking) Target = Foe.Nearest(GlobalPosition, LockFrom);
        if (Target == null || !Target.Exposes(Aimed)) Aimed = Spot.Body;
        rig.Goal = Target != null && Aimed != Spot.Body ? HurtBody.Nearest(Target.Part(Aimed), GlobalPosition) : null;
        if (grazed != null && (grazedLeft -= dt) <= 0f) SettleGraze();
        ReadButtons(wish, dt);

        Vector3 velocity = Act(wish, dt);
        if (PlayerMoves.IsAttack(Action)) rig.Keep(actionTime);
        // His own steps gather and lose speed; moves that carry him set it outright.
        if (Action is PlayerAction.Free or PlayerAction.Flask || velocity == Vector3.Zero)
            velocity = pace = pace.MoveToward(velocity, (velocity.LengthSquared() > pace.LengthSquared() ? SpeedUp : SlowDown) * dt);
        else pace = PlayerMoves.IsAttack(Action) ? Vector3.Zero : velocity;
        if (IsOnFloor() && fall < 0f) fall = -2f;
        else fall -= Gravity * dt;
        Velocity = velocity.Flat() + Vector3.Up * fall;
        Stepper.Go(this, StepUp, dt);
        KeepOut();
        Breath.Tick(dt, dashing || surging || IsDown ? 0f : guarding ? 0.35f : 1f);
    }

    /// Nobody walks through the legs of a giant.
    void KeepOut()
    {
        foreach (Foe foe in Foe.All)
        {
            Vector3 off = GlobalPosition - foe.GlobalPosition;
            if (!foe.IsAlive || Mathf.Abs(off.Y) > 3f) continue;
            off.Y = 0f;
            float away = off.Length(), least = foe.Radius + Wide;
            if (away >= least) continue;
            MoveAndCollide((away > 0.01f ? off / away : -Ahead) * (least - away));
        }
    }

    void Look()
    {
        if (PlayerCamera.Instance == null) return;
        if (Target != null && input.Flick() is var flick && flick != Vector2I.Zero)
        {
            if (flick.Y != 0) AimAt(flick.Y);
            else if (Foe.Beside(Target, GlobalPosition, flick.X, LockFrom) is Foe next) { Target = next; Aimed = Spot.Body; }
        }
        // Pushed against its end for long enough the view tears loose. As after R3, only R3 locks on again.
        if (PlayerCamera.Instance.Track(GlobalPosition, input.Look(), Target)) { locking = false; Target = null; }
    }

    /// From the feet to the body to the head and back, as far as there is anything to strike at.
    void AimAt(int up)
    {
        Spot next = Aimed == Spot.Body ? up > 0 ? Spot.Head : Spot.Feet : Aimed == Spot.Head == up > 0 ? Aimed : Spot.Body;
        if (Target.Exposes(next)) Aimed = next;
    }

    void ReadButtons(Vector3 wish, float dt)
    {
        if (input.Pressed("light")) Buffer(PlayerMoves.IsAirborne(Action) ? PlayerAction.JumpAttack : dashing || surging ? PlayerAction.DashAttack : PlayerAction.Light1);
        if (input.Pressed("strong")) Buffer(PlayerMoves.IsAirborne(Action) ? PlayerAction.JumpAttack : counterLeft > 0f ? PlayerAction.GuardCounter : PlayerAction.Charge);
        if (input.Pressed("skill")) Buffer(PlayerAction.Skill);
        // Tap to roll, hold to sprint: the roll comes on release.
        if (input.Held("dodge")) dodgeHeld += dt;
        else if (dodgeHeld > 0f)
        {
            if (dodgeHeld < TapTime) Buffer(PlayerAction.Dodge); // without the stick he rolls the way he faces
            dodgeHeld = 0f;
        }
        if (input.Pressed("jump")) Buffer(PlayerAction.Jump);
        if (input.Pressed("flask")) Buffer(PlayerAction.Flask);
        if (input.Pressed("surge") && wish.LengthSquared() > 0.04f) surging = true;
        if (!input.Pressed("lock_on")) return;
        if (Target != null) { locking = false; Target = null; return; } // and the view stays where it is
        locking = true;
        Target = Foe.Nearest(GlobalPosition, LockFrom);
        if (Target == null) PlayerCamera.Instance?.Recentre(Yaw);
    }

    void Buffer(PlayerAction wanted)
    {
        if (!PlayerMoves.Heeds(Action, actionTime, attack, wanted)) return;
        buffered = wanted;
        bufferLeft = 0.35f;
    }

    /// Returns horizontal velocity for this picture.
    Vector3 Act(Vector3 wish, float dt)
    {
        PlayerAction now = Action;
        if (now != PlayerAction.Free) dashing = surging = false;
        if (IsOnFloor()) { apex = GlobalPosition.Y; unsupported = 0f; }
        else { apex = Mathf.Max(apex, GlobalPosition.Y); unsupported += dt; }

        if (PlayerMoves.IsAttack(now))
        {
            // Plunging: the blade stays raised until just before he lands, and comes down with him.
            if (now == PlayerAction.JumpAttack && !IsOnFloor() && actionTime - dt < attack.Windup && !LandsWithin(attack.Lands - attack.Windup))
                actionTime = Mathf.Min(actionTime, attack.Windup - 0.001f);
            // He follows his enemy while he draws back, less and less.
            if (actionTime < attack.Windup) Turn(AimDirection(wish), Mathx.Lerp(900f, 240f, actionTime / attack.Windup), dt);
            // A hit can be chained or rolled out of once the blade has passed.
            bool passed = actionTime > attack.Windup + attack.Active + (buffered == PlayerAction.Dodge ? 0.02f : 0.08f);
            if (passed && TryBuffered(wish)) return Started();
            bool settled = actionTime > attack.Windup + attack.Active + attack.Recovery * MoveOut;
            if (settled && IsOnFloor() && wish.LengthSquared() > 0.1f)
            {
                bufferLeft = 0f; // he walks away from it
                Begin(PlayerAction.Free);
                return Vector3.Zero;
            }
            if (actionTime >= attack.Duration && IsOnFloor()) { Begin(PlayerAction.Free); return Vector3.Zero; }
            if (now == PlayerAction.JumpAttack) return IsOnFloor() ? Vector3.Zero : travel;
            // The speed he came with runs into the blow instead of stopping dead.
            carried *= Mathf.Exp(-9f * dt);
            return carried + Ahead * attack.LungeSpeed(actionTime - attack.Windup * 0.35f, attack.Windup * 0.65f + attack.Active);
        }

        switch (now)
        {
            case PlayerAction.Charge:
                Turn(AimDirection(wish), 360f, dt);
                if (actionTime >= ChargeFull) Begin(PlayerAction.ChargedHeavy);
                else if (!input.Held("strong") && actionTime >= ChargeMin) Begin(PlayerAction.Heavy);
                return Vector3.Zero;

            case PlayerAction.Jump:
            case PlayerAction.Fall:
                if (wish.LengthSquared() > 0.04f) travel = travel.MoveToward(wish * Mathf.Max(3f, travel.Length()), AirSteer * dt);
                if (TryBuffered(wish)) return travel;
                if (actionTime > 0.1f && IsOnFloor()) Begin(PlayerAction.Free);
                return travel;

            case PlayerAction.Dodge:
                if (actionTime >= RollOut && TryBuffered(wish)) return Started();
                if (actionTime >= DodgeTime || actionTime >= RollOut && wish.LengthSquared() > 0.1f) Begin(PlayerAction.Free);
                return travel * (Class.Roll * Mathx.Clamp01(1.25f - actionTime / DodgeTime));

            case PlayerAction.Flask:
                if (!applied && actionTime >= FlaskAt)
                {
                    applied = true;
                    Flasks--;
                    Health = Mathf.Min(Class.Health, Health + Class.FlaskHeals);
                }
                if (actionTime >= FlaskTime) Begin(PlayerAction.Free);
                return wish * 1.4f;

            case PlayerAction.Stagger:
                float gone = Mathx.Clamp01(actionTime / staggerTime);
                if (actionTime >= staggerTime) Begin(PlayerAction.Free);
                return blownAway * ((1f - gone) * (1f - gone));

            case PlayerAction.Stunned:
                if (actionTime >= staggerTime) Begin(PlayerAction.Free);
                return Vector3.Zero;

            case PlayerAction.Down:
                return Vector3.Zero;
        }

        if (TryBuffered(wish)) return Started();
        Vector3 step = Move(wish, dt);
        // Walked off an edge. Small steps down do not count.
        if (unsupported > 0.1f && !Floor.Ray(GlobalPosition + Vector3.Up * 0.2f, GlobalPosition + Vector3.Down * 0.6f, out _))
        {
            travel = step;
            Begin(PlayerAction.Fall);
        }
        return step;
    }

    /// Speed in the first picture of a move just begun.
    Vector3 Started() => Action == PlayerAction.Jump ? travel : Vector3.Zero;

    Vector3 Move(Vector3 wish, float dt)
    {
        float tilt = wish.Length();
        guarding = input.Held("guard") && Breath.Ready;
        rig.SetBlocking(guarding);
        bool canRun = tilt > 0.2f && Breath.Ready && !guarding;
        surging &= canRun;
        dashing = !surging && canRun && dodgeHeld >= TapTime;
        if (surging || dashing)
        {
            Breath.Take(Class.SprintBreath * dt, 0.4f);
            Turn(wish, 1000f, dt);
            return wish.Normalized() * Class.Sprint;
        }
        Turn(Target != null ? AimDirection(wish) : wish, 1200f, dt);
        // A slight tilt walks, a full one runs.
        return wish * (guarding ? Class.Guard : tilt < WalkTilt ? Class.Run * 0.8f : Class.Run);
    }

    float Cost(PlayerAction a) => a switch
    {
        PlayerAction.Dodge => Class.RollBreath,
        PlayerAction.Jump => Class.JumpBreath,
        PlayerAction.Charge => MoveOf(PlayerAction.Heavy2)?.Breath ?? 0f, // it pays for the blow that comes of it
        _ => MoveOf(a)?.Breath ?? 0f
    };

    bool TryBuffered(Vector3 wish)
    {
        if (bufferLeft <= 0f) return false;
        PlayerAction next = buffered;
        if (PlayerMoves.IsAirborne(Action) && next != PlayerAction.JumpAttack) return false;
        bool possible = next switch
        {
            PlayerAction.Flask => Flasks > 0 && Health < Class.Health,
            PlayerAction.Skill => Class.Skill != null && skillLeft <= 0f,
            PlayerAction.Charge => true,
            _ => !PlayerMoves.IsAttack(next) || MoveOf(next) != null
        };
        if (!possible) { bufferLeft = 0f; return false; }
        if (!Breath.Pay(Cost(next))) return false;
        bufferLeft = 0f;
        switch (next)
        {
            case PlayerAction.Light1: // the row goes on even if he has been walking again for a while
                next = PlayerMoves.IsAttack(Action) ? PlayerMoves.NextLight(Action, 0f) : PlayerMoves.NextLight(lastBlow, Clock.Now - blowOver);
                break;
            case PlayerAction.Charge when Action == PlayerAction.Heavy: next = PlayerAction.Heavy2; break;
            case PlayerAction.GuardCounter: counterLeft = 0f; break;
            case PlayerAction.Skill: skillLeft = Class.Skill.Cooldown; break;
            case PlayerAction.Jump:
                travel = wish * (surging || dashing ? Class.Sprint : Class.Run);
                fall = JumpVelocity;
                break;
            case PlayerAction.Dodge:
                travel = wish.LengthSquared() > 0.04f ? wish.Normalized() : Ahead;
                Yaw = Mathx.YawOf(travel);
                break;
        }
        Begin(next);
        return true;
    }

    void Begin(PlayerAction next)
    {
        SettleGraze();
        if (PlayerMoves.IsAttack(Action)) { lastBlow = Action; blowOver = Clock.Now; }
        if (next is PlayerAction.Stagger or PlayerAction.Stunned or PlayerAction.Down) lastBlow = PlayerAction.Free; // thrown out of the row
        actionTime = 0f;
        applied = false;
        struck.Clear();
        attack = MoveOf(next)?.Blow ?? default;
        if (PlayerMoves.IsAttack(next))
        {
            carried = Mathx.Clamp(pace.Flat(), 5f) * 0.6f;
            if (attack.Lunge > 0f) attack = attack.Stepping(StepFor(attack.Lunge));
        }
        if (next != PlayerAction.Free) { guarding = false; rig.SetBlocking(false); }
        Action = next;
        Animate(next, attack);
        Rpc(MethodName.ActRpc, (int)next, GlobalPosition, Yaw, blownAway);
    }

    Vector3 AimDirection(Vector3 otherwise) => Target != null ? (Target.GlobalPosition - GlobalPosition).Flat().Normalized() : otherwise;

    void Turn(Vector3 direction, float degreesPerSecond, float dt)
    {
        if (direction.LengthSquared() < 0.01f) return;
        Yaw += Mathf.Clamp(Mathx.DeltaAngle(Yaw, Mathx.YawOf(direction)), -degreesPerSecond * dt, degreesPerSecond * dt);
    }

    /// His step brings the blade to the enemy: not past it, and no further than the move can carry him.
    float StepFor(float most)
    {
        if (Target == null) return most;
        float gap = (Target.GlobalPosition - GlobalPosition).Flat().Length() - Target.Radius - 0.75f;
        return Mathf.Clamp(gap, 0.1f, gap > most * 1.3f ? most : most * 1.3f);
    }

    bool LandsWithin(float seconds)
    {
        float drop = -fall * seconds + 0.5f * Gravity * seconds * seconds;
        return fall < 0f && Floor.Ray(GlobalPosition + Vector3.Up * 0.3f, GlobalPosition + Vector3.Down * drop, out _);
    }

    // ---------- his blade ----------

    // He went for the head, and the blade has met a shoulder first: for a moment it may still get there.
    Foe grazed;
    Vector3 grazedAt;
    float grazedLeft;
    const float GrazeTime = 0.07f, SpotSpare = 0.1f; // metres the blade may miss the head by if that is what he goes for

    void SettleGraze()
    {
        Foe foe = grazed;
        grazed = null;
        if (foe != null && IsInstanceValid(foe) && foe.IsAlive && !struck.Contains(foe)) Wound(foe, grazedAt, Spot.Body);
    }

    readonly Capsule[] single = new Capsule[1];

    bool Meets(BladeTrace blade, in Capsule what, out Vector3 at)
    {
        single[0] = what;
        return blade.Touches(single, Class.Weapon.Thickness, out at);
    }

    /// The rig calls this for every picture in which the blade can cut. Only what the steel has passed through is hit.
    void Strike(BladeTrace blade)
    {
        float thick = Class.Weapon.Thickness;
        foreach (Foe foe in Foe.All)
        {
            if (!foe.IsAlive || struck.Contains(foe)) continue;
            if (foe == Target && Aimed != Spot.Body)
            {
                if (blade.Touches(foe.Part(Aimed), thick + SpotSpare, out Vector3 there)) { grazed = null; Wound(foe, there, Aimed); }
                else if (grazed == null && blade.Touches(foe.Flesh, thick, out grazedAt)) { grazed = foe; grazedLeft = GrazeTime; }
                continue;
            }
            if (blade.Touches(foe.Flesh, thick, out Vector3 at)) Wound(foe, at, foe.SpotAt(at));
        }

        Bell bell = Arena.Current?.Bell;
        if (bell != null && !struck.Contains(bell) && Meets(blade, bell.Bronze, out Vector3 dent))
        {
            struck.Add(bell);
            held = attack.Heavy ? 0.2f : 0.11f;
            rig.Freeze(held);
            PlayerCamera.Instance?.Kick(attack.Heavy ? 1.1f : 0.55f);
            Director.Instance.StrikeBell(GlobalPosition, dent, attack.Heavy);
        }

        // Fallen allies are raised the hard way.
        foreach (Player ally in All)
        {
            if (ally == this || !ally.IsDown || struck.Contains(ally)) continue;
            // He lies on the ground: a blade that passes over him is good enough.
            Vector3 there = ally.GlobalPosition;
            if (!Meets(blade, new Capsule(there, there + Vector3.Up * 1.2f, 0.6f), out _)) continue;
            struck.Add(ally);
            ally.RpcId(ally.Peer, MethodName.BeatAwakeRpc, attack.Damage);
            Impact(there, ally.rig);
        }
    }

    void Wound(Foe foe, Vector3 at, Spot spot)
    {
        struck.Add(foe);
        float damage = attack.Damage * Class.Strength;
        // From a ledge the whole fall goes into the blow.
        if (Action == PlayerAction.JumpAttack) damage *= 1f + Mathf.Clamp(0.3f * (apex - foe.GlobalPosition.Y - 1.5f), 0f, 1f);
        foe.Flinch(GlobalPosition, at, attack.Heavy, Ahead);
        foe.TakeHit(damage, attack.Heavy, spot, GlobalPosition, at);
        Impact(at, foe.Struck);
    }

    void Impact(Vector3 at, IHitStop other)
    {
        float stop = held = attack.Heavy ? 0.09f : 0.05f;
        rig.Freeze(stop);
        other.Freeze(stop);
        Sfx.Play(attack.Heavy ? Sound.HeavyHit : Sound.Hit, at, 0.8f);
        PlayerCamera.Instance?.Kick(attack.Heavy ? 0.35f : 0.15f);
    }

    // ---------- what he takes ----------

    bool Invulnerable => Action == PlayerAction.Dodge && actionTime is >= InvulnerableFrom and <= DodgeSafeTo;

    /// Called by a foe's attack on this machine only. at: where it went in. Returns true if it drew blood.
    public bool TakeBlow(in AttackDef blow, bool cuts, Vector3 from, Vector3 at)
    {
        if (!Mine || IsDown || Invulnerable) return false;
        Vector3 toAttacker = (from - GlobalPosition).Flat();
        float damage = blow.Damage;
        bool stunned = Action == PlayerAction.Stunned, broken = false;
        if (guarding && Mathx.Angle(Ahead, toAttacker) < 75f)
        {
            Breath.Take(damage * Class.Weapon.Guard * (blow.Heavy ? 1.5f : 1f), 0.8f);
            counterLeft = GuardCounterWindow;
            Rpc(MethodName.BlockedRpc, at, toAttacker, blow.Heavy);
            PlayerCamera.Instance?.Kick(0.25f);
            if (!Breath.Spent) return false;
            counterLeft = 0f; // guard broken: some of it comes through, and he goes down on his knees
            damage *= 0.5f;
            broken = true;
        }

        PlayerCamera.Instance?.Kick(blow.Heavy ? 0.7f : 0.4f);
        Health = Mathf.Max(0f, Health - damage);
        Vector3 away = -toAttacker.Normalized();
        Rpc(MethodName.BledRpc, at, away, blow.Heavy);
        held = 0f;
        if (Health <= 0f)
        {
            NearDeath = NearDeathFirst + NearDeathStep * downs++;
            daze.Clear();
            rig.Flinch(away, blow.Heavy ? 40f : 27f);
            Begin(PlayerAction.Down);
            return true;
        }
        if (stunned) { rig.Flinch(away, 18f); return true; } // it neither wakes him nor starts anew
        bool full = daze.Add(damage * (blow.Heavy ? DazeHeavy : DazeLight));
        if (full || broken)
        {
            daze.Clear();
            staggerTime = full ? StunTime : BrokenTime;
            rig.Flinch(away, 24f);
            Begin(PlayerAction.Stunned);
            return true;
        }
        staggerTime = blow.Heavy ? 0.75f : 0.5f;
        blownAway = away * (blow.Heavy ? 6f : 4f);
        Begin(PlayerAction.Stagger);
        return true;
    }

    // ---------- messages ----------

    const float Told = 1f / 30f; // seconds between two messages about where he is
    float telling, toldYaw, toldSince;
    Vector3 toldAt, toldPace;

    void Tell(float dt)
    {
        if ((telling += dt) < Told || Multiplayer.GetPeers().Length == 0) return;
        telling = 0f;
        Rpc(MethodName.StateRpc, GlobalPosition, Yaw, Health, NearDeath, guarding);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered)]
    void StateRpc(Vector3 at, float yaw, float health, float nearDeath, bool guards)
    {
        if (toldSince > 0.001f) toldPace = Mathx.Clamp((at - toldAt) / Mathf.Max(toldSince, Told * 0.5f), 14f);
        toldAt = at;
        toldYaw = yaw;
        toldSince = 0f;
        Health = health;
        NearDeath = nearDeath;
        guarding = guards;
        rig.SetBlocking(guards);
        // Whoever joins later has not heard him fall.
        if (health <= 0f && !IsDown) { Action = PlayerAction.Down; Animate(Action, default); }
    }

    /// Between two messages he goes on as he went.
    void Follow(float dt)
    {
        toldSince += dt;
        actionTime += dt;
        Vector3 goal = toldAt + toldPace * Mathf.Min(toldSince, 0.12f), before = GlobalPosition;
        GlobalPosition = before.DistanceTo(goal) > 4f ? goal : Mathx.Lerp(before, goal, Mathx.Fade(18f, dt));
        Velocity = (GlobalPosition - before) / dt;
        Yaw = Mathx.LerpAngle(Yaw, toldYaw, Mathx.Fade(18f, dt));
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void ActRpc(int action, Vector3 at, float yaw, Vector3 away)
    {
        toldAt = at;
        toldYaw = yaw;
        toldSince = 0f;
        blownAway = away;
        Action = (PlayerAction)action;
        actionTime = 0f;
        Animate(Action, MoveOf(Action)?.Blow ?? default);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void BledRpc(Vector3 at, Vector3 away, bool heavy) => Blood.Burst(at, away * 1.6f, heavy ? 0.55f : 0.35f);

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void BlockedRpc(Vector3 at, Vector3 toAttacker, bool heavy)
    {
        Sfx.Play(Sound.Block, GlobalPosition);
        Sparks.Burst(at, toAttacker, heavy ? 0.8f : 0.45f);
        rig.Flinch(-toAttacker, heavy ? 12f : 7f);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void BeatAwakeRpc(float damage)
    {
        if (!Mine || !IsDown) return;
        NearDeath = Mathf.Max(0f, NearDeath - damage);
        if (NearDeath > 0f) return;
        Health = Class.Health * 0.4f;
        Breath.Fill();
        Begin(PlayerAction.Free);
    }

    /// The host sets everybody back to the start.
    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    public void StartOverRpc()
    {
        int by = Multiplayer.GetRemoteSenderId();
        if (!Mine || by > 1) return;
        (Vector3 at, float yaw) = Arena.Current.StartOf(Number);
        GlobalPosition = at;
        Yaw = yaw;
        fall = 0f;
        pace = travel = blownAway = Vector3.Zero;
        Target = null;
        locking = true;
        Refresh();
        Begin(PlayerAction.Free);
        PlayerCamera.Instance?.Face(yaw);
    }
}
