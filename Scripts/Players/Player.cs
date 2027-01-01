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
    public const float Gravity = 22f;
    const float JumpVelocity = 7.6f;
    const float FlaskTime = 1.1f, FlaskAt = 0.7f;
    const float SpeedUp = 55f, SlowDown = 45f, AirSteer = 10f; // metres per second, per second
    const float RollOut = 0.42f; // from here a roll flows into whatever comes next
    // Where no marker says when he can leave a blow: seconds after the blade has passed, and the share of the recovery after which walking ends it.
    const float RollAfter = 0.02f, NextAfter = 0.08f, MoveOut = 0.45f;
    const float StunTime = 1.7f, BrokenTime = 1.3f; // on the knees: from too many blows, from a broken guard
    const float DazeLight = 1.4f, DazeHeavy = 2.2f; // how much a blow counts towards the next stun, times its damage
    const float NearDeathFirst = 45f, NearDeathStep = 30f;
    const float LightMana = 3f, HeavyMana = 5f; // what a hit with an element on the blade costs
    const float LedgeMin = 0.5f, LedgeMax = 1.9f, ClimbPull = 0.28f, ClimbOver = 0.52f;
    const float HangBelow = 0.87f; // how far his feet hang under a ledge while his hands are on it, plus his chest: see Climb/Up_1m
    const float ClimbSpeed = 1.75f, ShimmySpeed = 1.5f, ClimbEase = 7f, ClimbDrain = 11f, HangDrain = 3f, GrabAfter = 0.12f;
    const int MostKicks = 3; // how often he pushes himself up a wall before he has to stand on something again
    const float KickVelocity = 8.4f; // metres per second: a little higher than from the ground
    const float KickFrom = 4f, GrabFrom = 2f; // he rises no faster than this when he kicks again, or takes hold: a jump is not cut short
    const float WallReach = 0.5f, WallGap = 0.08f, High = 1.9f; // how far he can grab, how close he then hangs, how tall he is
    const float HandsAt = 1.6f; // how high above his feet there must be stone for him to climb on
    const float LockFrom = 45f, LockTo = 55f, StepUp = 0.45f;
    public const float Wide = 0.35f;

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
    /// Times the height of the hero.
    public float Tall => rig?.Tall ?? 1f;
    public Color Accent => accents[Number % accents.Length];

    // Only true on his own machine.
    public Breath Breath { get; } = new();
    public int Flasks { get; private set; }
    public int ManaFlasks { get; private set; }
    /// Pays for his spells and for the element on his blade. Without it the blade is plain steel.
    public float Mana { get; private set; }
    /// 0 to 1.
    public float UltimateCharge { get; private set; }
    /// What has hold of him, and how far it has filled.
    public Ailments Ails { get; } = new() { Limit = Elements.PlayerHolds };
    /// What his blade carries, on every machine.
    public Element Blade { get; private set; } = Element.None;
    public Foe Target { get; private set; }
    /// Which part of the target he goes for.
    public Spot Aimed { get; private set; }
    bool Mine => Peer == Multiplayer.GetUniqueId();

    HeroRig rig;
    Drenched blood;
    Aura aura;
    int ailing; // see Ailments.Mask
    readonly bool[] elements = new bool[Elements.Count]; // those he has taken from warlords
    Element chosen = Element.None;
    float defianceLeft, shockIn, swingIn; // swingIn: until the swing is heard
    bool swingHeavy;
    bool drained, wantsMana, drinksMana, winded; // drained: no mana left for his blade. winded: he has to land before he can hold on again
    Warlord victim;
    PlayerInputs input;
    AttackDef attack;
    float rollOut, nextOut, walkOut; // seconds after its blade has passed from which on he can leave it
    PlayerAction buffered, lastBlow; // lastBlow: the attack he made last
    float blowOver; // when that was over
    float actionTime, staggerTime, bufferLeft, fall, dodgeHeld, counterLeft, skillLeft, held, unsupported, apex;
    int downs;
    bool applied, surging, dashing, guarding;
    float strideLeft; // while it lasts he is still in the sprint he has paid for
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
        rig.Build(Class, Accent, GlobalPosition, Yaw, Mine ? Classes.Look() : default);
        blood = rig.Bleeds();
        armour = rig.Voice(Mine);
        armour.Dress(Wardrobe.Worn(default));
        AddChild(aura = new Aura());
        Breath.Max = Class.Breath;
        daze.Limit = Class.Poise;
        Refresh();
        Blood.Prepare();
        if (!Mine) { CallDeferred(MethodName.AskLook); return; }
        Local = this;
        BeginRun(false);
        rig.Swept = Strike;
        AddChild(input = new PlayerInputs());
        // To try one out: --weapon=Bow
        foreach (string order in OS.GetCmdlineUserArgs()) if (order.StartsWith("--weapon=")) Take(WeaponType.Called(order["--weapon=".Length..]));
        PlayerCamera.Instance?.Face(Yaw);
    }

    /// A warlord has fallen: whoever still stands is whole again.
    public void Rest() { if (!IsDown) Refresh(); }

    void Refresh()
    {
        Health = MostHealth;
        Flasks = MostFlasks;
        gifts.Rest();
        System.Array.Fill(items, MostItems);
        NearDeath = 0f;
        downs = 0;
        skillLeft = defianceLeft = 0f;
        ManaFlasks = Class.ManaFlasks;
        FillQuiver();
        Mana = MostMana;
        drained = false;
        Ails.Clear();
        daze.Clear();
        Breath.Fill();
    }

    public override void _Process(double delta)
    {
        float dt = Clock.Delta;
        if (dt <= 0f) return;
        if (Mine) Play(dt);
        else Follow(dt);
        if (swingIn > 0f && (swingIn -= dt) <= 0f) Whoosh(swingHeavy);
        if (shockIn > 0f && (shockIn -= dt) <= 0f) SendShock(MoveOf(Action)?.Shock ?? 0f);
        rig.Calm = Action == PlayerAction.Free && !Aiming && Focus == null && !Hunted();
        rig.Step(dt, GlobalPosition, Yaw);
        rig.StepSecond(dt);
        armour.Step(dt, GlobalPosition);
        aura.Ailing = IsDown ? 0 : Mine ? Ails.Mask : ailing;
        aura.Step(dt, Flesh, rig.Blade, 1f, !IsDown);
        if (!IsDown) Meadow.Press(GlobalPosition, 0.45f, Velocity);
        if (Mine) { Look(); Tell(dt); }
    }

    // ---------- presentation, on every machine ----------

    /// His class, as in Classes, and whom he has to do with, as in Own. On every machine.
    string calling = "", against = "";

    /// As his weapon does it, or else his class, or else a sword. Shown by a movement made just for him, his weapon or that foe, if there is one.
    WeaponMove MoveOf(PlayerAction a)
    {
        WeaponMove move = Type.Of(a) ?? Class.Of(a)?.Move ?? Type.Show(a);
        return move is { Clip: not "" } && Own.Find(a.ToString(), calling, Own.NameOf(Type), against) is string own ? Own.Shown(move, own) : move;
    }
    AttackDef BlowOf(PlayerAction a)
    {
        if (MoveOf(a) is not WeaponMove move) return default;
        AttackDef d = move.Blow;
        return Both ? new AttackDef(d.Swing, d.Windup, d.Active, d.Recovery, d.Damage * 1.2f, d.Lunge, d.Heavy, d.Shock) : d;
    }

    void Animate(PlayerAction now, in AttackDef def)
    {
        rig.Suit(calling, against);
        rig.SetDown(now == PlayerAction.Down);
        armour.Begin(now, def.Heavy);
        shockIn = swingIn = 0f;
        Vector3 at = GlobalPosition;
        float pitch = Type.Pitch;
        if (PlayerMoves.IsAttack(now))
        {
            rig.Attack(MoveOf(now), def);
            if (Type.Looses(now)) Sfx.Play(Sound.Draw, at, 0.5f, pitch);
            else if (Type.Heard >= 0f && def.Windup > Type.Heard) (swingIn, swingHeavy) = (def.Windup - Type.Heard, def.Heavy);
            else Whoosh(def.Heavy);
            if (now is PlayerAction.Ultimate or PlayerAction.Defiance or PlayerAction.Skill) Sfx.Play(Sound.Magic, at, now == PlayerAction.Skill ? 0.35f : 0.7f);
            if (def.Shock > 0f && !Mine) shockIn = def.Lands; // his own comes when his own blow lands
            return;
        }
        switch (now)
        {
            case PlayerAction.Charge: rig.Charge(); break;
            case PlayerAction.Draw when Type.Shot != null:
                rig.Draw(Type.Shot.Nock * drawTempo, Type.Shot.Draw * drawTempo);
                Sfx.Play(Type.Shot.Magic ? Sound.Kindle : Sound.Draw, at, 0.45f);
                break;
            case PlayerAction.Loose: rig.Loose(); break;
            case PlayerAction.Reload when Type.Shot != null: rig.Reload(Type.Shot.Reload * drawTempo); Sfx.Play(Sound.Draw, at, 0.5f, 0.8f); break;
            case PlayerAction.Finisher: rig.Finish(MoveOf(now), def, WoundOfVictim()); Sfx.Play(Sound.HeavySwing, at, 0.5f); break;
            case PlayerAction.Cling: rig.Cling(Wide + WallGap); Sfx.Play(Sound.Grab, at, 0.5f); break;
            case PlayerAction.Climb: rig.Climb(ClimbPull, ClimbOver); Sfx.Play(Sound.Grab, at, 0.5f); break;
            case PlayerAction.Jump: rig.Jump(2f * JumpVelocity / Gravity); break;
            case PlayerAction.WallKick: rig.Kick(Wide + WallGap, 2f * KickVelocity / Gravity); break;
            case PlayerAction.Fall: rig.Fall(); break;
            case PlayerAction.Dodge: rig.Dodge(DodgeTime); Sfx.Play(Sound.Dodge, at, 0.5f); break;
            case PlayerAction.Flask: rig.Drink(FlaskTime); Sfx.Play(Sound.Heal, at, 0.6f); break;
            case PlayerAction.Item: rig.Drink(ItemTime); Sfx.Play(Sound.Item, at, 0.6f); break;
            case PlayerAction.Pull:
                Lever pulled = Portcullis.Pulled(at);
                rig.Pull(PullTime, () => IsInstanceValid(pulled) ? pulled.Grip : GlobalPosition + Ahead * 0.5f + Vector3.Up * 1.2f);
                Sfx.Play(Sound.Grab, at, 0.5f);
                break;
            case PlayerAction.Stagger:
                rig.Stagger(blownAway.LengthSquared() > 0.01f ? blownAway : -Ahead, blownAway.Length() > 5f, 0.5f);
                Sfx.Play(Sound.Hurt, at);
                break;
            case PlayerAction.Stunned: rig.Stun(); Sfx.Play(Sound.Hurt, at); break;
            case PlayerAction.Down: Sfx.Play(Sound.Down, at, 0.9f); break;
            default: rig.Rest(); break;
        }
    }

    void Whoosh(bool heavy) => Sfx.Play(heavy ? Sound.HeavySwing : Sound.Swing, GlobalPosition, 0.5f, Type.Pitch);

    // ---------- the owner's own body ----------

    void Play(float dt)
    {
        Vector2 stick = input.Move;
        Vector3 wish = (PlayerCamera.Instance?.Heading ?? Quaternion.Identity) * (Mathx.Right * stick.X + Mathx.Ahead * stick.Y);
        Watch(dt);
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
        defianceLeft -= dt;
        if (Type.Shot != null) quiver = Mathf.Min(Type.Shot.Most, quiver + dt / Type.Shot.Back);
        if (!IsDown) Mana = Mathf.Min(MostMana, Mana + Class.ManaBack * dt);
        OilLeft = Mathf.Max(0f, OilLeft - dt);
        daze.Tick(dt);
        gifts.Tick(dt);
        Ail(dt);
        if (Target != null && (!IsInstanceValid(Target) || !Target.IsInsideTree() || !Target.IsAlive || Target.GlobalPosition.DistanceTo(GlobalPosition) > LockTo)) Target = null;
        if (Target == null && locking) Target = Foe.Nearest(GlobalPosition, LockFrom, true);
        if (Target == null || !Target.Exposes(Aimed)) Aimed = Spot.Body;
        rig.Goal = Focus != null && Aimed != Spot.Body ? HurtBody.Nearest(Target.Part(Aimed), GlobalPosition) : null;
        if (grazed != null && (grazedLeft -= dt) <= 0f) SettleGraze();
        ReadButtons(wish, dt);

        Vector3 velocity = Act(wish, stick, dt);
        if (PlayerMoves.IsAttack(Action)) rig.Keep(actionTime);
        // His own steps gather and lose speed; moves that carry him set it outright.
        if (Action is PlayerAction.Free or PlayerAction.Flask or PlayerAction.Item or PlayerAction.Draw or PlayerAction.Loose or PlayerAction.Reload || velocity == Vector3.Zero)
            velocity = pace = pace.MoveToward(velocity, (velocity.LengthSquared() > pace.LengthSquared() ? SpeedUp : SlowDown) * dt);
        else pace = PlayerMoves.IsAttack(Action) ? Vector3.Zero : velocity;
        if (Rooted && IsOnFloor() && Action is not (PlayerAction.Dodge or PlayerAction.Finisher or PlayerAction.Jump or PlayerAction.WallKick)) velocity = pace = Vector3.Zero;
        if (Action is PlayerAction.Cling or PlayerAction.Climb) { Velocity = Vector3.Zero; return; } // hands on stone: no gravity, no breath to catch
        if (IsOnFloor()) winded = false;
        if (IsOnFloor() && fall < 0f) fall = -2f;
        else fall -= Gravity * dt;
        Velocity = velocity.Flat() + Vector3.Up * fall;
        Stepper.Go(this, StepUp, dt);
        if (fall > 0f && IsOnCeiling()) fall = 0f;
        KeepOut();
        Breath.Tick(dt, IsDown ? 0f : (guarding ? 0.35f : 1f) * (Ails.Has(Element.Frost) ? Elements.SlowBreath : 1f));
    }

    // ---------- elements ----------

    bool Rooted => Ails.Has(Element.Thorn);

    void SpendMana(float amount) => Mana = Mathf.Max(0f, Mana - amount);
    void Charge(float damage) => Fill(damage / Class.UltimateAfter);

    void Ail(float dt)
    {
        Ails.Tick(dt);
        if (IsDown) Ails.Clear();
        if (Mana <= 0f) drained = true;
        else if (Mana >= HeavyMana * 2f) drained = false; // not on and off with every drop
        Imbue(OilLeft > 0f ? Element.Fire : drained ? Element.None : chosen);
        if (Ails.Has(Element.Fire) && Health > 1f && !Unhurt && !Loading.Runs) Health = Mathf.Max(1f, Health - Elements.BurnPlayer * dt);
    }

    void Imbue(Element now)
    {
        if (Blade == now) return;
        Blade = aura.Carries = now;
        rig.Imbue(now);
    }

    /// It fills him, by so much. Returns the health it takes at once, if this was the blow with which blood breaks out.
    float Soak(Element e, float amount) => Ails.Add(e, amount * Elements.Soaks(e, Blade) * Firm) && e == Element.Blood ? Elements.BleedPlayer : 0f;

    /// The next one he has taken from a warlord, and after the last of them plain steel.
    void SwitchBlade()
    {
        do chosen = chosen >= Element.None ? 0 : chosen + 1;
        while (chosen < Element.None && !elements[(int)chosen] && !Director.Practice);
        Sfx.Play(Sound.Item, GlobalPosition, 0.4f);
    }

    /// From a slain warlord: his blade takes it on at once.
    public void GainElement(Element e)
    {
        if (e >= Element.None) return;
        elements[(int)e] = true;
        chosen = e;
    }

    /// Somebody is after him, or could be.
    bool Hunted()
    {
        const float Near = 30f; // metres
        foreach (Foe foe in Foe.All)
            if (foe is { IsAlive: true, Hunts: true } and not Sandbag && foe.GlobalPosition.DistanceSquaredTo(GlobalPosition) < Near * Near) return true;
        return false;
    }

    // ---------- finishing a warlord ----------

    const float FinishFrom = 2.8f; // metres from its belly where he may begin

    /// The stunned warlord he stands in front of, if there is one.
    public Warlord Finishable
    {
        get
        {
            foreach (Foe foe in Foe.All)
                if (foe is Warlord { IsOpen: true } w && (GlobalPosition - w.Weak).Flat().Length() < FinishFrom && Mathx.Angle(w.Ahead, (GlobalPosition - w.GlobalPosition).Flat()) < 65f) return w;
            return null;
        }
    }

    /// Every machine sees the blade go into the one that kneels in front of him.
    System.Func<Vector3> WoundOfVictim()
    {
        Warlord whose = null;
        foreach (Foe foe in Foe.All)
            if (foe is Warlord { IsAlive: true, IsStunned: true } w && (whose == null || GlobalPosition.DistanceSquaredTo(w.Weak) < GlobalPosition.DistanceSquaredTo(whose.Weak))) whose = w;
        Vector3 last = GlobalPosition + Ahead * Type.StandOff + Vector3.Up;
        return () => whose != null && IsInstanceValid(whose) && whose.IsAlive ? last = whose.Weak : last;
    }

    Vector3 FinishStep(float dt)
    {
        float before = actionTime - dt, away = attack.Windup + attack.Active;
        bool lives = victim != null && IsInstanceValid(victim) && victim.IsAlive;
        if (lives && before < attack.Windup && actionTime >= attack.Windup)
        {
            victim.Flinch(GlobalPosition, victim.Weak, false, Ahead);
            victim.Struck.Freeze(0.1f);
            Jar(0.1f, 0.5f);
            Sfx.Play(Sound.HeavyHit, victim.Weak, 0.8f);
        }
        if (lives && before < away && actionTime >= away)
        {
            Vector3 at = victim.Weak;
            victim.Flinch(GlobalPosition, at, true, Vector3.Up - Ahead);
            Rpc(MethodName.GushRpc, at, (Vector3.Up - Ahead * 0.6f) * 2.4f);
            Sfx.Play(Sound.Gore, at, 0.8f);
            Auras.Burst(Blade, at, Vector3.Up - Ahead, 1.2f);
            victim.Struck.Freeze(0.12f);
            Jar(0.12f, 1f);
            victim.TakeHit(BlowOn(victim, attack.Damage * Class.Strength, true, Spot.Body, gifts.Move), true, Spot.Body, GlobalPosition, at, Blade, 0.5f * gifts.Feeds(Blade), Type.Force);
            MendAll(Gains.Value(BoonKind.FinishMends), true);
        }
        if (actionTime >= attack.Duration) { Begin(PlayerAction.Free); return Vector3.Zero; }
        if (!lives || actionTime > attack.Windup) return Vector3.Zero;
        // To the one place from which it looks right.
        Vector3 way = (victim.Weak + victim.Ahead * Type.StandOff - GlobalPosition).Flat();
        Turn(-victim.Ahead, 720f, dt);
        return Mathx.Clamp(way / Mathf.Max(0.32f - actionTime, 0.08f), 7f);
    }

    // ---------- levers ----------

    const float PullAt = 0.45f, PullTime = 1.5f; // seconds: his hand is on it, and he is done

    Lever lever;

    /// The lever that a tap of the event button would pull now, or null.
    public Lever Handy => Action != PlayerAction.Free || Director.Instance.CanRiseAgain || Spoils.Instance?.Near != null ? null : Portcullis.Near(GlobalPosition);

    Vector3 PullStep(Vector3 wish, float dt)
    {
        if (actionTime >= PullTime || !IsInstanceValid(lever)) { Begin(PlayerAction.Free); return Vector3.Zero; }
        Turn(lever.Way, 720f, dt);
        if (!applied && actionTime >= PullAt)
        {
            applied = true;
            Director.Instance.Raise(lever.GetParent<Portcullis>());
        }
        if (actionTime > PullAt + 0.35f && TryBuffered(wish)) return Started();
        return Mathx.Clamp((lever.Stand - GlobalPosition).Flat() / Mathf.Max(PullAt - actionTime, 0.1f), 4.5f);
    }

    // ---------- climbing ----------

    Vector3 climbFrom, climbHang, climbTo;
    Vector2 climbPace; // sideways and up, metres per second
    Vector3 climbInto; // towards the wall he climbs or kicks
    float climbSide, climbRush; // climbRush: metres per second upwards with which he reaches the ledge
    int kicks; // since he last stood on something

    static Vector3 Into(Vector3 normal) => (-normal).Flat().Normalized();

    /// Steep stone within reach.
    static bool Grip(Vector3 from, Vector3 toward, float reach, out Vector3 at, out Vector3 normal) =>
        Floor.Ray(from, from + toward * (Wide + reach), out at, out normal, out _) && Mathf.Abs(normal.Y) <= 0.35f;

    /// Stone in front of him, in the direction he pushes the stick or, without one, the way he faces.
    bool FindWall(Vector3 wish, out Vector3 at, out Vector3 normal)
    {
        Vector3 toward = wish.LengthSquared() > 0.04f ? wish.Normalized() : Ahead;
        for (float height = 1f; height > 0f; height -= 0.6f)
            if (Grip(GlobalPosition + Vector3.Up * height, toward, WallReach, out at, out normal) && Mathx.Angle(-normal, toward) < 60f) return true;
        at = normal = default;
        return false;
    }

    static readonly PhysicsShapeQueryParameters3D room = new() { Shape = new CapsuleShape3D { Radius = Wide * 0.9f, Height = High - 0.12f }, CollisionMask = Floor.Layer };

    /// Where he looks for room on a ledge: metres behind its edge, and to the side, past a merlon or the end of a wall.
    static readonly (float depth, float aside)[] Holds = { (0.55f, 0f), (0.4f, 0f), (0.55f, 0.4f), (0.55f, -0.4f), (0.4f, 0.4f), (0.4f, -0.4f), (0.55f, 0.8f), (0.55f, -0.8f), (0.4f, 0.8f), (0.4f, -0.8f), (1.2f, 0f) };

    /// A top to that wall which he can reach, and with room to stand on. rush: metres per second he rises, or falls.
    /// pushes: he is steered onto it, so he may as well fly over the edge if he rises that high by himself.
    bool TryLedge(Vector3 wall, Vector3 normal, float rush, bool pushes)
    {
        Vector3 into = Into(normal), here = GlobalPosition;
        Vector3 along = Mathx.Cross(Vector3.Up, into);
        foreach ((float depth, float aside) in Holds)
        {
            Vector3 above = wall + into * depth + along * aside;
            above.Y = here.Y + LedgeMax;
            if (Floor.Ray(here + Vector3.Up * LedgeMax, above, out _)) continue; // not through a wall that goes on
            if (!Floor.Ray(above, above + Vector3.Down * (LedgeMax - LedgeMin), out Vector3 top, out Vector3 flat, out _) || flat.Y < 0.8f) continue;
            room.Transform = new Transform3D(Basis.Identity, top + Vector3.Up * (High * 0.5f + 0.06f));
            if (GetWorld3D().DirectSpaceState.IntersectShape(room, 1).Count > 0) continue;
            if (pushes && rush > 0f && rush * rush / (2f * Gravity) > top.Y - here.Y + 0.15f) return false;
            climbFrom = here;
            climbTo = top + Vector3.Up * 0.03f;
            climbInto = into;
            climbHang = wall + along * aside - into * (Wide + 0.05f);
            // Still rising he does not sink back to hang on his arms first.
            climbHang.Y = Mathf.Clamp(here.Y + Mathf.Max(rush, 0f) * ClimbPull * 0.4f, top.Y - HangBelow, top.Y - 0.35f);
            climbRush = Mathf.Clamp(rush, -4f, 3f * Mathf.Max(climbHang.Y - here.Y, 0f) / ClimbPull);
            bufferLeft = fall = 0f;
            Begin(PlayerAction.Climb);
            return true;
        }
        return false;
    }

    /// Jump pressed in the air at a wall: a foot against it, and straight up. It costs no breath, but he can do it only so often.
    bool TryKick(Vector3 wish)
    {
        if (bufferLeft <= 0f || buffered != PlayerAction.Jump || kicks >= MostKicks || fall > KickFrom || Rooted) return false;
        if (!FindWall(wish, out Vector3 at, out Vector3 normal) && !FindWall(Vector3.Zero, out at, out normal)) return false;
        kicks++;
        bufferLeft = 0f;
        climbInto = Into(normal);
        // Up, and only as much towards the stone as he is away from it.
        travel = climbInto * Mathf.Clamp((Mathx.Dot(at - GlobalPosition, climbInto) - Wide - WallGap) * 4f, 0f, 2f);
        fall = KickVelocity;
        Begin(PlayerAction.WallKick);
        return true;
    }

    /// In the air at a wall. With jump held he takes hold of it. Whoever has kicked himself up pulls himself over the edge
    /// without holding anything, unless he steers away.
    bool TryGrab(Vector3 wish, bool holds)
    {
        bool may = holds && !winded && Breath.Ready;
        if (!may && kicks == 0 || actionTime < GrabAfter || !FindWall(wish, out Vector3 at, out Vector3 normal)) return false;
        float pushed = Mathx.Dot(wish, Into(normal));
        // Up and over an edge only if he is pushed that way. Otherwise he just holds on.
        if (pushed > (kicks > 0 ? -0.2f : 0.3f) && TryLedge(at, normal, fall, pushed > 0.3f)) return true;
        if (!may || fall > GrabFrom) return false;
        climbPace = new Vector2(0f, Mathf.Clamp(fall, -3f, GrabFrom)); // his weight still runs on for a moment
        climbSide = 0f;
        bufferLeft = fall = 0f;
        Begin(PlayerAction.Cling);
        return true;
    }

    /// Holding jump only holds on. The left stick alone says where he climbs: up is up, down is down, sideways is sideways.
    void ClingStep(Vector2 stick, float dt)
    {
        Breath.Take((stick.LengthSquared() > 0.04f ? ClimbDrain : HangDrain) * (1f - Gains.Share(BoonKind.Climber)) * dt, 0.6f);
        winded = Breath.Spent;
        Vector3 at = GlobalPosition;
        if (!input.Held("jump") || winded || !(Grip(at + Vector3.Up, Ahead, WallReach + 0.2f, out Vector3 wall, out Vector3 normal) || Grip(at + Vector3.Up * 0.4f, Ahead, WallReach + 0.2f, out wall, out normal)))
        {
            travel = Vector3.Zero;
            Begin(PlayerAction.Fall);
            return;
        }
        Vector3 into = Into(normal), right = Mathx.Cross(Vector3.Up, into);
        Turn(into, 540f, dt);
        // Right on the stick is right on the screen, even if the camera looks at him from the wall.
        float seen = PlayerCamera.Instance != null ? Mathx.Dot(PlayerCamera.Instance.Heading * Mathx.Right, right) : 1f;
        if (climbSide == 0f || Mathf.Abs(seen) > 0.35f) climbSide = seen < 0f ? -1f : 1f;
        if (stick.LengthSquared() < 0.04f) stick = Vector2.Zero;
        float rise = stick.Y, side = stick.X * climbSide;
        if (rise > 0.4f && TryLedge(wall, normal, climbPace.Y, true)) return;
        // His hands need stone to go to. A little less than he can reach: the top may still rise behind its edge.
        if (rise > 0f && !Grip(at + Vector3.Up * (HandsAt * Tall), into, WallReach + 0.2f, out _, out _)) rise = 0f;
        if (side != 0f && !Grip(at + Vector3.Up * 1.3f + right * (0.45f * Mathf.Sign(side)), into, WallReach + 0.2f, out _, out _)) side = 0f;

        climbPace = climbPace.MoveToward(new Vector2(side * ShimmySpeed, rise * ClimbSpeed), ClimbEase * dt);
        Vector3 step = Mathx.OnPlane(Vector3.Up, normal).Normalized() * climbPace.Y + right * climbPace.X;
        float gap = Mathx.Dot(wall - at, into) - Wide - WallGap;
        Velocity = step + into * Mathf.Clamp(gap * 12f, -3f, 3f);
        MoveAndSlide();
        if (rise < 0f && IsOnFloor()) Begin(PlayerAction.Free);
    }

    /// The pull takes up the speed he comes with and hands it on to the way over the edge: no stop in between.
    void ClimbStep(Vector3 wish, float dt)
    {
        Turn(climbInto, 720f, dt);
        Vector3 over = (climbTo - climbHang) / ClimbOver;
        if (actionTime < ClimbPull)
        {
            float t = actionTime / ClimbPull, t2 = t * t, t3 = t2 * t;
            GlobalPosition = climbFrom * (2f * t3 - 3f * t2 + 1f) + Vector3.Up * (climbRush * ClimbPull * (t3 - 2f * t2 + t))
                + climbHang * (3f * t2 - 2f * t3) + over * (ClimbPull * (t3 - t2));
        }
        else GlobalPosition = climbHang.Lerp(climbTo, Mathx.Clamp01((actionTime - ClimbPull) / ClimbOver));
        if (actionTime < ClimbPull + ClimbOver) return;
        fall = 0f;
        // Only a cornice, and the wall goes on: so does he.
        if (Mathx.Dot(wish, climbInto) > 0.3f && TryGrab(wish, input.Held("jump"))) return;
        fall = -2f;
        unsupported = 0f;
        kicks = 0;
        Begin(PlayerAction.Free);
        pace = wish * (Class.Run * 0.5f); // and he walks on
    }

    /// Nobody walks through the legs of a giant.
    void KeepOut()
    {
        foreach (Foe foe in Foe.All)
        {
            if (!foe.IsAlive || !foe.Blocks) continue;
            var posts = foe.Posts;
            if (posts.Count == 0) KeepOut(foe.GlobalPosition, foe.Radius);
            else foreach ((Vector3 at, float radius) in posts) KeepOut(at, radius);
        }
    }

    void KeepOut(Vector3 of, float radius)
    {
        Vector3 off = GlobalPosition - of;
        if (Mathf.Abs(off.Y) > 3f) return;
        off.Y = 0f;
        float away = off.Length(), least = radius + Wide;
        if (away < least) MoveAndCollide((away > 0.01f ? off / away : -Ahead) * (least - away));
    }

    void Look()
    {
        if (PlayerCamera.Instance == null) return;
        Vector2 look = input.Look();
        // With a stick it is hard to stay on somebody: over a foe the view moves more slowly.
        if (Sighting) look *= SightOn && input.Pad ? 0.4f : 0.7f;
        if (Focus != null && input.Flick() is var flick && flick != Vector2I.Zero)
        {
            if (flick.Y != 0) AimAt(flick.Y);
            else if (Foe.Beside(Target, GlobalPosition, flick.X, LockFrom) is Foe next) { Target = next; Aimed = Spot.Body; }
        }
        // Pushed against its end for long enough the view tears loose. As after R3, only R3 locks on again.
        if (PlayerCamera.Instance.Track(GlobalPosition, look, Target, Aiming, Type.Shot != null)) { locking = false; Target = null; }
        if (Sighting) Sight();
        else SightOn = false;
    }

    /// From the feet to the body to the head and back, as far as there is anything to strike at.
    void AimAt(int up)
    {
        Spot next = Aimed == Spot.Body ? up > 0 ? Spot.Head : Spot.Feet : Aimed == Spot.Head == up > 0 ? Aimed : Spot.Body;
        if (Target.Exposes(next)) Aimed = next;
    }

    /// What means something else while event is held.
    static readonly StringName[] modified = { "light", "strong", "skill", "guard" };
    float eventHeld;

    void ReadButtons(Vector3 wish, float dt)
    {
        // Event is a modifier: held, the other buttons mean something else.
        bool held = input.Held("event");
        Spoils.Instance?.Choose(this, input, held, System.Array.Exists(modified, input.Held), dt);
        // Tapped on its own it takes what lies before him.
        if (held)
        {
            eventHeld += dt;
            foreach (StringName other in modified) if (input.Held(other)) eventHeld = TapTime;
        }
        else
        {
            if (eventHeld > 0f && eventHeld < TapTime) { if (Handy != null) Buffer(PlayerAction.Pull); else Spoils.Instance?.Tapped(this); }
            eventHeld = 0f;
        }
        if (input.Pressed("light"))
        {
            if (held) { if (Action == PlayerAction.Free && Type.Hands == Hands.Either) Grasp(!twoHanded); }
            else if (Type.Shot != null && (Finishable == null || PlayerMoves.IsAirborne(Action))) { wantsQuick = true; Buffer(PlayerAction.Draw); }
            else Buffer(PlayerMoves.IsAirborne(Action) ? PlayerAction.JumpAttack : Finishable != null ? PlayerAction.Finisher : dashing || surging ? PlayerAction.DashAttack : PlayerAction.Light1);
        }
        if (input.Pressed("strong"))
        {
            if (held) Buffer(PlayerAction.Ultimate);
            else if (Type.Shot != null) { wantsQuick = false; Buffer(PlayerAction.Draw); }
            else Buffer( PlayerMoves.IsAirborne(Action) ? PlayerAction.JumpAttack : counterLeft > 0f ? PlayerAction.GuardCounter : PlayerAction.Charge);
        }
        if (input.Pressed("skill")) Buffer(held ? PlayerAction.Defiance : PlayerAction.Skill);
        if (held && input.Pressed("guard")) SwitchBlade();
        else if (Type.Shot != null && input.Pressed("guard")) Buffer(PlayerAction.Bash);
        // Tap to roll, hold to sprint: the roll comes on release.
        if (input.Held("dodge")) dodgeHeld += dt;
        else if (dodgeHeld > 0f)
        {
            if (dodgeHeld < TapTime) Buffer(PlayerAction.Dodge); // without the stick he rolls the way he faces
            dodgeHeld = 0f;
        }
        if (input.Pressed("jump")) Buffer(PlayerAction.Jump);
        if (input.Pressed("flask")) { wantsMana = false; Buffer(PlayerAction.Flask); }
        if (input.Pressed("mana_flask")) { wantsMana = true; Buffer(PlayerAction.Flask); }
        if (input.Pressed("item_left")) { wantedItem = PlayerItem.EmberOil; Buffer(PlayerAction.Item); }
        if (input.Pressed("item_right")) { wantedItem = PlayerItem.GraveSalt; Buffer(PlayerAction.Item); }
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
    Vector3 Act(Vector3 wish, Vector2 stick, float dt)
    {
        PlayerAction now = Action;
        if (now != PlayerAction.Free) dashing = surging = false;
        if (now is not (PlayerAction.Jump or PlayerAction.Fall)) strideLeft -= dt; // a leap does not break the sprint
        if (IsOnFloor()) { apex = GlobalPosition.Y; unsupported = 0f; kicks = 0; }
        else { apex = Mathf.Max(apex, GlobalPosition.Y); unsupported += dt; }

        if (PlayerMoves.IsAttack(now))
        {
            // Plunging: the blade stays raised until just before he lands, and comes down with him.
            if (now == PlayerAction.JumpAttack && !IsOnFloor() && actionTime - dt < attack.Windup && !LandsWithin(attack.Lands - attack.Windup))
                actionTime = Mathf.Min(actionTime, attack.Windup - 0.001f);
            if (Type.Looses(now) && actionTime >= attack.Windup && actionTime - dt < attack.Windup && Type.Of(now) is WeaponMove volley)
                LetFly(volley.Arrows, volley.Fan, volley.Costless, volley.Pierces, attack.Damage, 1f, attack.Heavy);
            if (attack.Shock > 0f && !applied && actionTime >= attack.Lands) { applied = true; SendShock(attack.Shock); }
            // He follows his enemy while he draws back, less and less.
            if (actionTime < attack.Windup) Turn(AimDirection(wish), Mathx.Lerp(900f, 240f, actionTime / attack.Windup), dt);
            // A hit can be chained or rolled out of once the blade has passed.
            float since = actionTime - attack.Windup - attack.Active;
            bool waits = bufferLeft > 0f && now != PlayerAction.Ultimate && since <= (buffered == PlayerAction.Dodge ? rollOut : nextOut);
            if (waits) bufferLeft = Mathf.Max(bufferLeft, 0.1f); // what he has pressed is not forgotten before it can happen
            else if (now != PlayerAction.Ultimate && since > 0f && TryBuffered(wish)) return Started();
            if (since > walkOut && !waits && now != PlayerAction.Ultimate && IsOnFloor() && wish.LengthSquared() > 0.1f)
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

            case PlayerAction.Draw:
                return DrawStep(wish, dt);

            case PlayerAction.Reload:
                return ReloadStep(wish, dt);

            case PlayerAction.Loose:
                return LooseStep(wish, dt);

            case PlayerAction.Finisher:
                return FinishStep(dt);

            case PlayerAction.Cling:
                ClingStep(stick, dt);
                return Vector3.Zero;

            case PlayerAction.Climb:
                ClimbStep(wish, dt);
                return Vector3.Zero;

            case PlayerAction.Jump:
            case PlayerAction.Fall:
            case PlayerAction.WallKick:
                if (now == PlayerAction.WallKick) Turn(climbInto, 900f, dt);
                if (wish.LengthSquared() > 0.04f) travel = travel.MoveToward(wish * Mathf.Max(3f, travel.Length()), AirSteer * dt);
                if (TryKick(wish)) return travel;
                if (TryGrab(wish, input.Held("jump"))) return Vector3.Zero;
                if (TryBuffered(wish)) return travel;
                if (actionTime > 0.1f && IsOnFloor()) Begin(PlayerAction.Free);
                return travel;

            case PlayerAction.Dodge:
                if (Breakable.Underfoot(GlobalPosition, Wide + 0.35f) is Breakable crate) Director.Instance.Smash(crate, GlobalPosition - travel, false);
                if (actionTime >= RollOut && TryBuffered(wish)) return Started();
                if (actionTime >= DodgeTime || actionTime >= RollOut && wish.LengthSquared() > 0.1f) Begin(PlayerAction.Free);
                return travel * (Class.Roll * Mathx.Clamp01(1.25f - actionTime / DodgeTime));

            case PlayerAction.Flask:
                if (!applied && actionTime >= FlaskAt)
                {
                    applied = true;
                    if (drinksMana) { ManaFlasks--; Mana = Mathf.Min(MostMana, Mana + Class.ManaFlaskGives); }
                    else { Flasks--; Mend(Class.FlaskHeals * (Gains.Has(BoonKind.SmallSips) ? Boons.SipShare : 1f)); MendAll(Gains.Value(BoonKind.SharedFlask), false); }
                }
                if (actionTime >= FlaskTime) Begin(PlayerAction.Free);
                return wish * (Gains.Has(BoonKind.RunningSips) && !Rooted ? Class.Run : 1.4f);

            case PlayerAction.Item:
                if (!applied && actionTime >= ItemAt) UseItem();
                if (actionTime >= ItemTime) Begin(PlayerAction.Free);
                return wish * 1.4f;

            case PlayerAction.Pull:
                return PullStep(wish, dt);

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

    const float StrideHolds = 0.25f; // seconds: the stick may cross its middle on a sharp turn

    Vector3 Move(Vector3 wish, float dt)
    {
        float tilt = wish.Length();
        float haste = Ails.Has(Element.Frost) ? Elements.Slow : 1f;
        bool guards = Type.Shot == null && input.Held("guard") && !input.Held("event") && Breath.Ready;
        if (guards != guarding) gifts.Guards(guarding = guards);
        rig.SetBlocking(guarding);
        // The burst may take his last breath: he runs on all the same, but cannot burst again.
        bool canRun = tilt > 0.2f && (Breath.Ready || strideLeft > 0f) && !guarding && !Sighting;
        surging &= canRun;
        dashing = !surging && canRun && dodgeHeld >= TapTime;
        if (surging || dashing)
        {
            if (strideLeft <= 0f && Class.BurstBreath > 0f) Breath.Take(Class.BurstBreath, Breath.Pause);
            strideLeft = StrideHolds;
            Turn(wish, 1000f, dt);
            return wish.Normalized() * (Class.Sprint * haste);
        }
        Turn(AimDirection(wish), Sighting ? 720f : 1200f, dt);
        // A slight tilt walks, a full one runs.
        if (!guarding && !Sighting && tilt > 0.01f && tilt < WalkTilt) return wish / tilt * (Class.Walk * Mathx.Lerp(0.6f, 1f, tilt / WalkTilt * 1.4f) * haste);
        return wish * ((guarding ? Class.Guard : Sighting ? Type.Shot.Walk : Class.Run) * haste);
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
        if (PlayerMoves.IsAirborne(Action) && next is not (PlayerAction.JumpAttack or PlayerAction.Item or PlayerAction.Draw)) return false;
        bool possible = next switch
        {
            PlayerAction.Flask => wantsMana ? ManaFlasks > 0 && Mana < MostMana : Flasks > 0 && Health < MostHealth,
            PlayerAction.Defiance => Class.Defiance != null && defianceLeft <= 0f && Mana >= Class.Defiance.Mana,
            PlayerAction.Ultimate => Class.Ultimate != null && UltimateCharge >= 1f && Mana >= Class.Ultimate.Mana,
            PlayerAction.Item => Count(wantedItem) > 0,
            PlayerAction.Finisher => Finishable != null && IsOnFloor(),
            PlayerAction.Jump => !Rooted,
            PlayerAction.Pull => Handy != null && IsOnFloor(),
            PlayerAction.Skill => Class.Skill != null && skillLeft <= 0f && Mana >= Class.Skill.Mana && (Type.Shot == null || Arrows > 0),
            PlayerAction.Draw => Type.Shot != null && Arrows > 0,
            PlayerAction.Charge => true,
            _ => !PlayerMoves.IsAttack(next) || MoveOf(next) != null
        };
        if (!possible)
        {
            bufferLeft = 0f;
            if (Class.Of(next) is Ability art && Mana < art.Mana) DryAt = Clock.Now;
            return false;
        }
        if (next is PlayerAction.Draw or PlayerAction.Skill && Type.Shot is { Reload: > 0f } && !loaded) next = PlayerAction.Reload;
        if (!Breath.Pay(gifts.Cost(next, Cost(next)))) { RefusedAt = Clock.Now; return false; }
        bufferLeft = 0f;
        switch (next)
        {
            case PlayerAction.Draw:
                quick = wantsQuick;
                drawTempo = Tempo * (Action == PlayerAction.Dodge ? Type.Shot.Nimble : 1f);
                break;
            case PlayerAction.Reload: drawTempo = Tempo; break;
            case PlayerAction.Light1 when Action == PlayerAction.Dodge && Type.Of(PlayerAction.RollAttack) != null: next = PlayerAction.RollAttack; break;
            case PlayerAction.Light1: // the row goes on even if he has been walking again for a while
                next = PlayerMoves.IsAttack(Action) ? PlayerMoves.NextLight(Action, 0f) : PlayerMoves.NextLight(lastBlow, Clock.Now - blowOver);
                break;
            case PlayerAction.Charge when Action == PlayerAction.Heavy: next = PlayerAction.Heavy2; break;
            case PlayerAction.GuardCounter: counterLeft = 0f; break;
            case PlayerAction.Skill: skillLeft = Class.Skill.Cooldown; SpendMana(Class.Skill.Mana); break;
            case PlayerAction.Defiance: defianceLeft = Class.Defiance.Cooldown - Gains.Value(BoonKind.QuickDefiance); SpendMana(Class.Defiance.Mana); break;
            case PlayerAction.Ultimate: UltimateCharge = 0f; SpendMana(Class.Ultimate.Mana); break;
            case PlayerAction.Finisher: victim = Finishable; break;
            case PlayerAction.Item: usedItem = wantedItem; break;
            case PlayerAction.Pull: lever = Handy; break;
            case PlayerAction.Flask: drinksMana = wantsMana; break;
            case PlayerAction.Jump:
                travel = wish * (surging || dashing ? Class.Sprint : Class.Run);
                fall = JumpVelocity;
                break;
            case PlayerAction.Dodge:
                travel = wish.LengthSquared() > 0.04f ? wish.Normalized() : Ahead;
                Yaw = Mathx.YawOf(travel);
                if (Rooted) { Ails.End(Element.Thorn); travel *= Elements.TornRoll; } // it costs him most of the way
                Ails.Shorten(Element.Fire, Elements.RollQuenches);
                if (Gains.Has(BoonKind.Shed)) Ails.Clear();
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
        if (Action == PlayerAction.Dodge) gifts.Rolled();
        if (next == PlayerAction.Dodge) gifts.Rolls();
        if (Action is PlayerAction.Cling or PlayerAction.Climb) gifts.Climbed();
        if (PlayerMoves.IsAttack(next) || next == PlayerAction.Finisher) gifts.Strikes(next, false);
        actionTime = 0f;
        applied = false;
        struck.Clear();
        against = Own.Against(next == PlayerAction.Finisher ? victim : Focus);
        attack = Empowered(next);
        if (PlayerMoves.IsAttack(next))
        {
            carried = Mathx.Clamp(pace.Flat(), 5f) * 0.6f;
            if (attack.Lunge > 0f) attack = attack.Stepping(StepFor(attack.Lunge));
            (float roll, float after, float walk) = MoveOf(next)?.Leaves ?? (-1f, -1f, -1f);
            rollOut = roll < 0f ? RollAfter : roll * Tempo;
            nextOut = after < 0f ? NextAfter : after * Tempo;
            walkOut = walk < 0f ? attack.Recovery * MoveOut : walk * Tempo;
        }
        if (next != PlayerAction.Free && guarding) { gifts.Guards(guarding = false); rig.SetBlocking(false); }
        if (next == PlayerAction.Finisher) victim?.Seize(attack.Duration + 0.2f);
        Action = next;
        Animate(next, attack);
        Rpc(MethodName.ActRpc, (int)next, GlobalPosition, Yaw, blownAway, against);
    }

    Vector3 AimDirection(Vector3 otherwise) => Sighting ? (sight - GlobalPosition).Flat().Normalized() : Focus != null ? (Focus.GlobalPosition - GlobalPosition).Flat().Normalized() : otherwise;

    void Turn(Vector3 direction, float degreesPerSecond, float dt)
    {
        if (direction.LengthSquared() < 0.01f) return;
        Yaw += Mathf.Clamp(Mathx.DeltaAngle(Yaw, Mathx.YawOf(direction)), -degreesPerSecond * dt, degreesPerSecond * dt);
    }

    /// His step brings the blade to the enemy: not past it, and no further than the move can carry him.
    float StepFor(float most)
    {
        if (Focus == null) return most;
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
        return blade.Touches(single, Type.HitThick, out at);
    }

    /// The rig calls this for every picture in which the blade can cut. Only what it has passed through is hit, see HitShape.
    void Strike(BladeTrace blade)
    {
        if (Action == PlayerAction.Finisher) return; // that one is settled in FinishStep
        float thick = Type.HitThick;
        foreach (Foe foe in Foe.All)
        {
            if (!foe.IsAlive || struck.Contains(foe)) continue;
            if (foe == Focus && Aimed != Spot.Body)
            {
                if (blade.Touches(foe.Part(Aimed), thick + SpotSpare, out Vector3 there)) { grazed = null; Wound(foe, there, Aimed); }
                else if (grazed == null && blade.Touches(foe.Flesh, thick, out grazedAt)) { grazed = foe; grazedLeft = GrazeTime; }
                continue;
            }
            if (blade.Touches(foe.Flesh, thick, out Vector3 at)) Wound(foe, at, foe.SpotAt(at));
        }

        // Things that break: several may be in the way.
        while (Breakable.Struck(blade, thick, GlobalPosition) is Breakable thing)
        {
            Director.Instance.Smash(thing, GlobalPosition, attack.Heavy);
            if (thing.Hard) Jar(0.07f, 0.4f);
        }

        if (Ban.Struck(blade, thick, out Vector3 met) is Ban ban)
        {
            if (struck.Contains(ban)) return;
            struck.Add(ban);
            Jar(attack.Heavy ? 0.14f : 0.08f, attack.Heavy ? 0.8f : 0.4f);
            ban.Glance(met, attack.Heavy ? 1f : 0.55f);
            return;
        }

        Bell bell = Arena.Nearest(GlobalPosition)?.Bell;
        if (bell != null && !struck.Contains(bell) && Meets(blade, bell.Bronze, out Vector3 dent))
        {
            struck.Add(bell);
            Jar(attack.Heavy ? 0.2f : 0.11f, attack.Heavy ? 1.1f : 0.55f);
            Director.Instance.StrikeBell(bell, GlobalPosition, dent, attack.Heavy);
        }

        // Fallen allies are raised the hard way.
        foreach (Player ally in All)
        {
            if (ally == this || !ally.IsDown || struck.Contains(ally)) continue;
            // He lies on the ground: a blade that passes over him is good enough.
            Vector3 there = ally.GlobalPosition;
            if (!Meets(blade, new Capsule(there, there + Vector3.Up * 1.2f, 0.6f), out _)) continue;
            Rouse(ally);
        }
    }

    void Rouse(Player ally)
    {
        struck.Add(ally);
        ally.RpcId(ally.Peer, MethodName.BeatAwakeRpc, attack.Damage * (1f + Gains.Share(BoonKind.Rouser)));
        Impact(ally.GlobalPosition, ally.rig);
    }

    /// The blade meets something that does not give way.
    void Jar(float stop, float kick)
    {
        held = stop;
        rig.Freeze(stop);
        PlayerCamera.Instance?.Kick(kick);
    }

    /// Everybody sees it, and only his own machine judges whom it meets.
    void SendShock(float reach)
    {
        if (reach <= 0f) return;
        Shine shine = Blade < Element.None ? Elements.Of(Blade) : new Shine(new Color(0.85f, 0.95f, 1f) * 1.8f, new Color(0.55f, 0.8f, 1f) * 1.3f);
        Shock.Send(GlobalPosition, reach, shine, Mine ? ShockPasses : null);
        if (Mine) PlayerCamera.Instance?.Kick(0.4f);
    }

    void ShockPasses(Shock shock)
    {
        if (!IsInstanceValid(this) || !PlayerMoves.IsAttack(Action)) return;
        foreach (Foe foe in Foe.All)
            if (foe.IsAlive && !struck.Contains(foe) && shock.Touches(foe.GlobalPosition, foe.Radius)) Wound(foe, foe.GlobalPosition + Vector3.Up * 0.6f, Spot.Body);
        foreach (Player ally in All)
            if (ally != this && ally.IsDown && !struck.Contains(ally) && shock.Touches(ally.GlobalPosition, 0.8f)) Rouse(ally);
    }

    void Wound(Foe foe, Vector3 at, Spot spot)
    {
        struck.Add(foe);
        float damage = attack.Damage * Class.Strength;
        // From a ledge the whole fall goes into the blow.
        if (Action == PlayerAction.JumpAttack) damage *= 1f + Mathf.Clamp(0.3f * (apex - foe.GlobalPosition.Y - 1.5f), 0f, 1f);
        Deal(foe, at, spot, damage, attack.Heavy, Blade, OilLeft > 0f, Type.ForceOf(Action), gifts.Move, Ahead);
        if (Action == PlayerAction.GuardCounter) Mend(Gains.Value(BoonKind.CounterMends));
        if (Action == PlayerAction.Bash && Type.Shot != null) quiver = Mathf.Min(Type.Shot.Most, quiver + Type.Shot.PerBash);
        if (Action != PlayerAction.Ultimate) Charge(attack.Damage);
        Impact(at, foe.Struck);
    }

    /// Whatever he hits somebody with.
    /// gained: see PlayerBoons.Move.
    void Deal(Foe foe, Vector3 at, Spot spot, float damage, bool heavy, Element element, bool oiled, Force force, float gained, Vector3 way)
    {
        foe.Flinch(GlobalPosition, at, heavy, way);
        foe.TakeHit(BlowOn(foe, damage, heavy, spot, gained), heavy, spot, GlobalPosition, at, element, (oiled ? Elements.ByOil : 1f) * gifts.Feeds(element), force);
        Auras.Burst(element, at, way, heavy ? 0.8f : 0.45f);
        if (element < Element.None && !oiled) SpendMana(heavy ? HeavyMana : LightMana); // the oil burns by itself
        Mend(3f * Power(Strength.Bloodthirsty));
    }

    void Impact(Vector3 at, IHitStop other)
    {
        float stop = held = attack.Heavy ? Type.StopHeavy : Type.Stop;
        rig.Freeze(stop);
        other.Freeze(stop);
        Sfx.Play(attack.Heavy ? Sound.HeavyHit : Sound.Hit, at, 0.8f);
        PlayerCamera.Instance?.Kick(attack.Heavy ? Type.PushHeavy : Type.Push);
    }

    // ---------- what he takes ----------

    bool Invulnerable => Action switch
    {
        PlayerAction.Dodge => actionTime is >= InvulnerableFrom and <= DodgeSafeTo,
        PlayerAction.Ultimate => actionTime <= attack.Windup + attack.Active,
        PlayerAction.Finisher => true,
        _ => false
    };

    /// Called by a foe's attack on this machine only. at: where it went in. Returns true if it drew blood.
    /// element: what it carries. soak: how much of its damage fills him with it.
    public bool TakeBlow(in AttackDef blow, bool cuts, Vector3 from, Vector3 at, Element element, float soak)
    {
        if (!Mine || IsDown || Loading.Runs) return false; // nobody is hurt by what he cannot see yet
        if (Invulnerable)
        {
            if (!IsRolling || !gifts.Evades()) return false;
            Breath.Give(Gains.Value(BoonKind.NarrowBreath));
            Fill(Gains.Share(BoonKind.NarrowArt));
            return false;
        }
        Vector3 toAttacker = (from - GlobalPosition).Flat();
        float damage = Unhurt ? 0f : blow.Damage * Mathf.Pow(0.85f, Power(Strength.Ironhide)) * Elements.Hurts(element, Blade) * Sheltered();
        bool stunned = Action == PlayerAction.Stunned, broken = false;
        if (guarding && Mathx.Angle(Ahead, toAttacker) < 75f)
        {
            if (!gifts.Blocks(damage)) Breath.Take(damage * (Both || Type.Hands is Hands.One or Hands.Pair ? Type.GuardBoth : Type.Guard) * (blow.Heavy ? 1.5f : 1f) * Firm, 0.8f);
            Fill(Gains.Share(BoonKind.GuardArt));
            counterLeft = GuardCounterWindow;
            Rpc(MethodName.BlockedRpc, at, toAttacker, blow.Heavy);
            PlayerCamera.Instance?.Kick(0.25f);
            float seeps = Soak(element, damage * soak * Elements.ThroughShield);
            if (seeps > 0f) Health = Mathf.Max(1f, Health - seeps);
            if (!Breath.Spent) return false;
            counterLeft = 0f; // guard broken: some of it comes through, and he goes down on his knees
            damage *= 0.5f;
            broken = true;
        }

        PlayerCamera.Instance?.Kick(blow.Heavy ? 0.7f : 0.4f);
        if (Ails.Has(Element.Light)) { Ails.End(Element.Light); damage *= Elements.Branded; }
        if (!broken) damage += Soak(element, damage * soak);
        Health = Mathf.Max(0f, Health - damage);
        Vector3 away = -toAttacker.Normalized();
        Rpc(MethodName.BledRpc, at, away, blow.Heavy, (int)element);
        held = 0f;
        if (Health <= 0f && gifts.Withstands()) Health = 1f;
        if (Health <= 0f)
        {
            NearDeath = NearDeathFirst + NearDeathStep * downs++;
            daze.Clear();
            Rpc(MethodName.FellRpc, away * (blow.Heavy ? 4.6f : 3.2f) + Vector3.Up * 1.2f, cuts);
            Begin(PlayerAction.Down);
            return true;
        }
        if (stunned) { rig.Flinch(away, 18f); return true; } // it neither wakes him nor starts anew
        bool full = daze.Add(damage * (blow.Heavy ? DazeHeavy : DazeLight) * Firm);
        if (full || broken)
        {
            daze.Clear();
            staggerTime = full ? StunTime : BrokenTime;
            rig.Flinch(away, 24f);
            Begin(PlayerAction.Stunned);
            return true;
        }
        if (!blow.Heavy && PlayerMoves.IsAttack(Action) && actionTime < attack.Windup + attack.Active && MoveOf(Action) is { Firm: true }) { rig.Flinch(away, 12f); return true; }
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
        Rpc(MethodName.StateRpc, GlobalPosition, Yaw, Health, NearDeath, guarding, (int)Blade, Ails.Mask, Type.Number, twoHanded, tilt);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered)]
    void StateRpc(Vector3 at, float yaw, float health, float nearDeath, bool guards, int element, int mask, int weapon, bool both, int aims)
    {
        if (weapon >= 0 && weapon < WeaponType.All.Count) Take(WeaponType.All[weapon]);
        Grasp(both);
        tilt = aims;
        if (toldSince > 0.001f) toldPace = Mathx.Clamp((at - toldAt) / Mathf.Max(toldSince, Told * 0.5f), 14f);
        toldAt = at;
        toldYaw = yaw;
        toldSince = 0f;
        Health = health;
        NearDeath = nearDeath;
        guarding = guards;
        rig.SetBlocking(guards);
        ailing = mask;
        Imbue((Element)element);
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
        rig.AimWay = Type.Shot == null ? null : Mathx.Turn(-tilt, Mathx.Yaw(Yaw) * Mathx.Right) * Ahead;
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void ActRpc(int action, Vector3 at, float yaw, Vector3 away, string foe)
    {
        toldAt = at;
        toldYaw = yaw;
        toldSince = 0f;
        blownAway = away;
        against = foe;
        Action = (PlayerAction)action;
        actionTime = 0f;
        Animate(Action, BlowOf(Action));
        if (IsDown) Local?.gifts.AllyFell();
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void BledRpc(Vector3 at, Vector3 away, bool heavy, int element)
    {
        Blood.Burst(at, away * 1.6f, heavy ? 0.55f : 0.35f);
        Auras.Burst((Element)element, at, away, heavy ? 0.8f : 0.5f);
    }

    /// He tears his blade out of a warlord.
    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void GushRpc(Vector3 at, Vector3 push) => Blood.Burst(at, push, 1.5f);

    /// Whoever is smaller has no guts to speak of.
    public const float GutFrom = 1.6f; // times the size of a man
    const float GutChance = 0.5f;

    /// Next to him something has been torn to pieces. size: how much larger than a man it was. Now and then a piece of its gut flies at
    /// him and stays there, never two at once. His own machine rolls for it, the others are told.
    public void Gutted(Vector3 at, float size)
    {
        if (!Mine || IsDown || blood.Hangs || size < GutFrom || (at - GlobalPosition).Flat().Length() > 1.5f * size + 1.5f || Chance.Value > GutChance) return;
        Rpc(MethodName.GutRpc, Chance.Range(0, (int)BowelPlace.Neck + 1), Chance.Range(0, int.MaxValue), at);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void GutRpc(int place, int seed, Vector3 from) => blood.Hang((BowelPlace)place, seed, from);

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void WashRpc() => blood.Wash();

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void FellRpc(Vector3 push, bool cut) => rig.Fall(push, cut);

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
        Health = MostHealth * 0.4f;
        Breath.Fill();
        Begin(PlayerAction.Free);
    }

    /// Something throws him into the air. velocity: metres per second. False: he cannot be thrown just now.
    public bool Launch(Vector3 velocity)
    {
        if (!Mine || fall > 5f || Action is PlayerAction.Down or PlayerAction.Stunned or PlayerAction.Finisher or PlayerAction.Climb or PlayerAction.Cling) return false;
        travel = pace = velocity.Flat();
        Begin(PlayerAction.Jump);
        fall = velocity.Y;
        bufferLeft = 0f;
        if (travel.LengthSquared() > 0.01f) Yaw = Mathx.YawOf(travel);
        return true;
    }

    /// Stands somewhere else from one moment to the next. On his own machine.
    public void Place(Vector3 at, float yaw)
    {
        GlobalPosition = at;
        Yaw = yaw;
        fall = 0f;
        pace = travel = blownAway = Vector3.Zero;
        Target = null;
        locking = true;
        PlayerCamera.Instance?.Face(yaw);
    }

    /// A new run: to the fire where every one of them begins, with nothing gained yet. On his own machine.
    public void StartOver()
    {
        (Vector3 at, float yaw) = World.Beginning(Number);
        Place(at, yaw);
        Grasp(false);
        BeginRun(true);
        Rpc(MethodName.WashRpc);
        Begin(PlayerAction.Free);
    }
}
