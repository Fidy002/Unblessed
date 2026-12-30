using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// The host decides what a warlord does. Every machine plays the announced attack on its own clock,
/// and each player's machine judges whether that attack touched its own player.
public sealed partial class Warlord : Foe
{
    enum Mind : byte { Intro, Approach, Circle, Attack, Leap, Stunned, Dead }

    /// Seconds it stands at the gate before it fights.
    public const float IntroTime = 2.8f;
    const float StunTime = 4.6f, StunnedDamage = 1.35f;
    const float Told = 1f / 30f; // seconds between two messages about where it is

    /// The one that is there. Null: none.
    public static Warlord Current { get; private set; }

    public WarlordGenome Genome { get; private set; }
    public FiendRig Rig { get; private set; }
    public float Health { get; private set; } = 1f;
    public float MaxHealth { get; private set; } = 1f;
    /// How close it is to being stunned, 0 to 1.
    public float Dazed { get; private set; }
    public bool IsStunned { get; private set; }
    /// On its knees, and nobody has gone for its belly yet.
    public bool IsOpen => IsAlive && IsStunned && !seized && Rig.Limp > 0.6f;
    public Vector3 Weak => Rig.Weak;
    public override Element Nature => Genome.Element;
    protected override bool Numb => mind == Mind.Intro;
    protected override float Vigour { get => Health; set => Health = value; }
    protected override float Whole => MaxHealth;
    public override bool IsAlive => Health > 0f && !dead;
    /// Of what stands in the way: its legs. Everything above them goes over the heads of men.
    public override float Radius => 0.18f * Genome.Height * Mathx.Lerp(1f, Genome.Bulk, 0.5f);
    public override IReadOnlyList<Capsule> Flesh => Rig.FleshParts.Parts;
    public override IHitStop Struck => Rig;
    public override Figure Body => Rig.Body;
    public override bool Exposes(Spot spot) => Genome.Exposes(spot);
    public override IReadOnlyList<Capsule> Part(Spot spot) => Rig.FleshParts.Of(spot);
    public override Vector3 Aim(Spot spot) => Rig.FleshParts.Middle(spot);
    /// For the camera: between its skull and the top of what it wears on it.
    public float Tall => Mathx.Lerp(1.8f * Genome.Height, Rig.Top, 0.5f);

    // Every machine: the attack being shown.
    AttackDef shown;
    int shownMove;
    float shownTime;
    bool showing, judged, dead;
    Vector3 landing;
    Omen sign;
    Shine shine;
    Aura aura;
    WeakSpot weak;
    bool seized; // somebody is finishing it, nobody else can

    // Everybody but the host: where it is said to be.
    Vector3 toldAt, toldPace;
    float toldYaw, toldSince;

    // Host only.
    Mind mind = Mind.Intro;
    Player prey;
    AttackDef current;
    int home; // the number of its arena, -1: it was called into the wild and keeps to the spot
    Vector3 Home => home >= 0 ? World.Instance.Arenas[home].GlobalPosition : post;
    Vector3 leapFrom, leapTo, post; // post: where it waits while nobody is there
    float kneels, outOfReach, mindTime, circleFor, circleSide = 1f, fall, reel, steady, telling;
    readonly Daze daze = new();
    Vector3 shove, pace, pacePush;
    Beat[] row = System.Array.Empty<Beat>(), rowBefore; // the blows it has set its mind on
    int beat;
    Beat[][] known; // the rows this one has learnt
    float eager; // how long it only walks towards somebody far away
    float turnPace;
    bool turned, drank, flying;
    bool Enraged => Health < MaxHealth * 0.5f;

    /// The same on every machine, right after it has been made. players: how many it has to hold its own against.
    public void Prepare(int seed, int tier, int players, Vector3 at, float yaw, int arena)
    {
        home = arena;
        Genome = WarlordGenome.Create(seed, tier);
        Position = toldAt = at;
        Yaw = toldYaw = yaw;
        MaxHealth = Health = Genome.MaxHealth * (1f + 0.7f * (players - 1));
        daze.Limit = 150f * Genome.Bulk * (Genome.Has(Strength.Unshakable) ? 1.7f : 1f) * (1f + 0.5f * (players - 1));
        ails.Limit = Elements.WarlordHolds * Genome.Bulk * (Genome.Has(Strength.Unshakable) ? 1.4f : 1f) * (1f + 0.5f * (players - 1));
        known = WarlordMoves.Known(Genome);
        shine = Elements.Of(Genome.Element);
        CollisionLayer = 0; // men are pushed out of its way by hand, see Player
        CollisionMask = Floor.Layer;
        FloorMaxAngle = Mathf.DegToRad(60f); // over steps
        FloorSnapLength = 0.4f;
        float height = Mathf.Max(3.2f, 2f * Radius); // only as high as a man can touch, so that no arch and no chain ever holds it up
        AddChild(new CollisionShape3D { Shape = new CapsuleShape3D { Radius = Radius, Height = height }, Position = Vector3.Up * (height * 0.5f) });
    }

    public override void _EnterTree()
    {
        base._EnterTree();
        Current = this;
    }

    public override void _ExitTree()
    {
        base._ExitTree();
        if (Current == this) Current = null;
        if (IsInstanceValid(sign)) sign.QueueFree();
    }

    public override void _Ready()
    {
        post = GlobalPosition;
        post = post.Lerp(Home, 0.35f);
        AddChild(Rig = new FiendRig());
        Rig.Build(Genome, GlobalPosition, Yaw);
        Rig.Swept = Judge;
        Rig.Threaten(IntroTime - 0.2f);
        sign = Stage.Add(new Omen());
        AddChild(aura = new Aura { Carries = Nature });
        AddChild(weak = new WeakSpot());
    }

    public override void _Process(double delta)
    {
        float dt = Clock.Delta;
        if (dt <= 0f) return;
        if (!dead)
        {
            if (Multiplayer.IsServer()) { Think(dt); Tell(dt); }
            else Follow(dt);
        }
        if (showing) ShowAttack(dt);
        else sign.Visible = false;
        Rig.Step(dt, GlobalPosition, Yaw);
        aura.Ailing = dead ? 0 : Ailing;
        aura.Step(dt, Rig.FleshParts, Rig.Blade, Rig.Size, !dead);
        weak.Step(dt, Rig.Weak, IsOpen);
        if (!dead) Meadow.Press(GlobalPosition, Radius * 1.5f, Velocity);
    }

    // ---------- every machine ----------

    void Tell(float dt)
    {
        if ((telling += dt) < Told || Multiplayer.GetPeers().Length == 0) return;
        telling = 0f;
        Rpc(MethodName.StateRpc, GlobalPosition, Yaw, Health, Dazed, (IsStunned ? 1 : 0) + (seized ? 2 : 0), Ailing);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered)]
    void StateRpc(Vector3 at, float yaw, float health, float dazed, int kneeling, int ailing)
    {
        if (toldSince > 0.001f) toldPace = Mathx.Clamp((at - toldAt) / Mathf.Max(toldSince, Told * 0.5f), 30f);
        toldAt = at;
        toldYaw = yaw;
        toldSince = 0f;
        Health = Mathf.Max(health, 0.01f); // that it is dead it hears by itself
        Dazed = dazed;
        IsStunned = (kneeling & 1) != 0;
        seized = (kneeling & 2) != 0;
        Ailing = ailing;
    }

    void Follow(float dt)
    {
        toldSince += dt;
        Vector3 goal = toldAt + toldPace * Mathf.Min(toldSince, 0.12f), before = GlobalPosition;
        GlobalPosition = before.DistanceTo(goal) > 6f ? goal : Mathx.Lerp(before, goal, Mathx.Fade(18f, dt));
        Velocity = (GlobalPosition - before) / dt;
        Yaw = Mathx.LerpAngle(Yaw, toldYaw, Mathx.Fade(18f, dt));
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void AttackRpc(int move, int timing, bool linked, bool enraged, bool chilled, float lunge)
    {
        shown = BlowOf(move, enraged, (Timing)timing, linked, chilled).Stepping(lunge);
        shownMove = move;
        shownTime = 0f;
        showing = true;
        judged = false;
        Rig.Attack(shown);
        if (move == WarlordMoves.LeapIndex) Sfx.Play(Sound.Roar, GlobalPosition, 0.8f);
        else if ((Timing)timing != Timing.Quick) Sfx.Play(Sound.Growl, GlobalPosition, 0.7f); // in the middle of a row it has no breath for it
    }

    AttackDef BlowOf(int move, bool enraged, Timing timing, bool linked, bool chilled)
    {
        AttackDef blow = WarlordMoves.Get(Genome, move, enraged, timing, linked);
        return chilled ? blow.Slowed(Elements.SlowBlow) : blow;
    }

    /// One of them goes for its belly: it stays on its knees until that is over.
    public void Seize(float seconds) => RpcId(1, MethodName.SeizeRpc, seconds);

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void SeizeRpc(float seconds)
    {
        if (!Multiplayer.IsServer() || mind != Mind.Stunned || seized) return;
        seized = true;
        kneels = Mathf.Max(kneels, mindTime + seconds);
        Rpc(MethodName.StayRpc, seconds);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void StayRpc(float seconds) => Rig.Stay(seconds);

    /// Where its leap is going to end.
    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void LandingRpc(Vector3 at) => landing = at;

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void StunRpc(float seconds)
    {
        showing = false;
        Rig.Stun(seconds);
        Sfx.Play(Sound.Growl, GlobalPosition, 0.9f);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void DieRpc(Vector3 at, Vector3 push, bool inOnePiece)
    {
        GlobalPosition = at;
        dead = true;
        showing = false;
        Health = Dazed = 0f;
        IsStunned = false;
        Velocity = Vector3.Zero;
        Rig.Fall(push, inOnePiece);
        Sfx.Play(Sound.Death, GlobalPosition, 1f);
        PlayerCamera.Instance?.Kick(0.4f);
    }

    void ShowAttack(float dt)
    {
        float before = shownTime;
        shownTime += dt;
        if (before < shown.Windup && shownTime >= shown.Windup) Sfx.Play(shown.Heavy ? Sound.HeavySwing : Sound.Swing, GlobalPosition, 0.9f);
        // Whatever comes down from above shakes the ground; a leap lands with the whole body.
        bool leap = shownMove == WarlordMoves.LeapIndex, above = shown.Swing is Swing.Overhead or Swing.Cast;
        float down = leap ? shown.Windup : shown.Lands;
        Warn(leap, above, down);
        if (above && before < down && shownTime >= down)
        {
            Vector3 at = leap ? GlobalPosition : GlobalPosition + Ahead * Rig.Front;
            at.Y = Rig.Ground;
            if (shown.Shock > 0f) Shock.Send(at, shown.Shock, shine, ShockPasses);
            Rig.Stomp(at, Mathx.Lerp(0.8f, 1.4f, Genome.Heft) * (leap ? 1.4f : 1f), false);
        }
        if (shownTime >= shown.Duration) showing = false;
    }

    /// Where a blow will come down, and how far its wave will run.
    void Warn(bool leap, bool above, float lands)
    {
        float notice = Mathf.Min(leap ? 1.7f : 1.3f, lands * 0.9f), share = 1f - (lands - shownTime) / notice;
        if (shown.Shock <= 0f || !above || shownTime >= lands || share <= 0f) { sign.Visible = false; return; }
        Vector3 at = leap ? landing : GlobalPosition + Ahead * Rig.Front;
        if (!leap) at.Y = Rig.Ground;
        sign.Show(at, shown.Shock, share, 1f, 0.4f, shine, 1f);
    }

    /// The rig calls this while its weapon can cut. Only a player its steel has really passed through is hit.
    void Judge(BladeTrace blade, float thickness)
    {
        Player me = Player.Local;
        if (!judged && IsAlive && me != null && blade.Touches(me.Flesh.Parts, thickness, out Vector3 at)) Hurt(me, at, Genome.Weapon != Weapon.Maul);
    }

    void ShockPasses(Shock shock)
    {
        Player me = Player.Local;
        if (!judged && IsInstanceValid(this) && IsAlive && me != null && shock.Touches(me.GlobalPosition, 0.3f)) Hurt(me, me.GlobalPosition + Vector3.Up * 0.6f, false);
    }

    void Hurt(Player me, Vector3 at, bool cuts)
    {
        if (!Lands(me, shown, cuts, at, out bool blood)) return;
        judged = true;
        if (!blood) return;
        Rig.Freeze(0.06f);
        if (Genome.Has(Strength.Bloodthirsty)) RpcId(1, MethodName.DrankBloodRpc);
    }

    public override void Flinch(Vector3 from, Vector3 at, bool heavy, Vector3 way)
    {
        Vector3 away = (GlobalPosition - from).Flat().Normalized();
        Rig.Flinch(away, (heavy ? 9f : 4f) * Mathx.Lerp(1f, 0.7f, Genome.Heft) * (Genome.Has(Strength.Unshakable) ? 0.5f : 1f));
        Blood.Burst(at, way * 1.2f - away * 0.8f, heavy ? 0.7f : 0.4f);
    }

    // ---------- host ----------

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void DrankBloodRpc()
    {
        if (IsAlive) Health = Mathf.Min(MaxHealth, Health + MaxHealth * 0.03f);
    }

    protected override void Suffer(float damage, bool heavy, Spot spot, Vector3 from, Vector3 at, int by)
    {
        if (mind == Mind.Intro) return;
        Vector3 to = (from - GlobalPosition).Flat();
        float angle = Mathx.Angle(Ahead, to);

        if (Genome.Has(Strength.Ironhide) && !heavy && angle < 70f) damage *= 0.55f;
        // A blow to the skull hurts, one to the feet makes it stumble.
        if (spot == Spot.Head) damage *= 1.4f;
        float weight = damage * (spot == Spot.Feet ? 1.4f : 1f); // most of what reaches it goes there
        if (spot == Spot.Feet) damage *= 0.85f;
        if (mind == Mind.Stunned) damage *= StunnedDamage;
        if (angle > 115f) damage *= Genome.Weakness == Weakness.SoftBack ? 2f : 1.2f;

        ShowHit(from, at, heavy, by);
        Health = Mathf.Max(0f, Health - damage);
        if (Health <= 0f)
        {
            mind = Mind.Dead;
            Vector3 lies = Floor.Ray(GlobalPosition + Vector3.Up * 0.5f, GlobalPosition + Vector3.Down * 30f, out Vector3 ground) ? ground : GlobalPosition; // killed in mid leap
            Rpc(MethodName.DieRpc, lies, -to.Normalized() * ((heavy ? 4.2f : 3f) * Mathf.Min(struckBy.Jolt, 1.5f)) + Vector3.Up * 0.8f, struckBy.Blunt);
            Director.Instance.WarlordFell(this);
            return;
        }

        // Between its own attacks a mighty blow makes it stagger, but it cannot be held there.
        if (heavy && steady <= 0f && mind is Mind.Approach or Mind.Circle && !Genome.Has(Strength.Unshakable))
        {
            reel = 0.45f;
            steady = 4f;
            shove = -to.Normalized() * (1.4f * Mathf.Clamp(struckBy.Jolt, 1f, 1.5f) / Mathf.Max(0.8f, Genome.Bulk));
        }
        if (mind == Mind.Stunned) return;
        bool full = daze.Add(weight * struckBy.Jolt * (heavy ? Genome.Weakness == Weakness.GlassJaw ? 3.4f : 1.6f : 1f));
        Dazed = daze.Share;
        if (!full) return;
        daze.Limit *= 1.2f; // it learns
        kneels = StunTime;
        Rpc(MethodName.StunRpc, StunTime);
        Enter(Mind.Stunned);
        IsStunned = true;
    }

    void Enter(Mind next)
    {
        IsStunned = seized = false;
        mind = next;
        mindTime = 0f;
        if (next == Mind.Approach) eager = Chance.Range(0.9f, 2.6f) * (Enraged ? 0.6f : 1f);
        if (flying) { flying = false; fall = 0f; }
    }

    void Think(float dt)
    {
        mindTime += dt;
        if (!turned) Coast(dt);
        turned = false;
        daze.Tick(dt);
        Ail(dt);
        Dazed = daze.Share;
        reel -= dt;
        steady -= dt;
        shove *= Mathf.Exp(-6f * dt);
        // Whoever leaves the arena is let go, but not in the middle of a blow.
        if (!IsInstanceValid(prey) || prey.IsDown || mind is Mind.Approach or Mind.Circle && !Within(prey)) prey = ChoosePrey();

        Vector3 velocity = Vector3.Zero;
        if (prey != null)
        {
            Vector3 to = prey.GlobalPosition - GlobalPosition;
            float above = to.Y;
            to.Y = 0f;
            float distance = to.Length();
            outOfReach = above > 1.2f ? outOfReach + dt : 0f;
            Vector3 toward = distance > 0.01f ? to / distance : Ahead;
            float turn = Genome.Weakness == Weakness.HalfBlind ? 60f : 125f;
            turn *= (Chilled ? Elements.Slow : 1f) * (Rooted ? 0.6f : 1f);

            switch (mind)
            {
                case Mind.Intro:
                    Turn(toward, turn, dt);
                    if (mindTime > IntroTime) Enter(Mind.Approach);
                    break;

                case Mind.Approach:
                    Turn(Pillars.Around(GlobalPosition, toward, distance, Radius), turn, dt);
                    // Across the wide arena it comes running.
                    velocity = Ahead * (Genome.MoveSpeed * Mathx.Lerp(1f, 1.8f, Mathx.Inverse(13f, 24f, distance)));
                    if (outOfReach > 1.2f && distance < 14f && !Rooted) StartLeap(prey.GlobalPosition);
                    else if (above > 1.2f) { if (distance < 2f) velocity = Vector3.Zero; }
                    else if (distance < Rig.Reach * 0.75f + 1.1f || distance < 24f && (mindTime > eager || Drinks())) StartAttack(distance);
                    break;

                case Mind.Circle:
                    Turn(toward, turn, dt);
                    Vector3 side = Mathx.Cross(Vector3.Up, toward) * circleSide;
                    bool scared = Genome.Weakness == Weakness.Craven && Health < MaxHealth * 0.3f;
                    velocity = (side * 0.6f - toward * (scared ? 0.9f : distance < Rig.Reach * 0.4f ? 0.45f : 0f)) * Genome.MoveSpeed;
                    if (mindTime >= circleFor * (scared ? 2f : 1f) || Drinks()) Enter(Mind.Approach);
                    break;

                case Mind.Attack:
                    velocity = SwingWeapon(toward, turn, dt);
                    break;

                case Mind.Leap:
                    if (mindTime < WarlordMoves.LeapCrouch) { Turn(toward, turn * 2f, dt); break; }
                    float air = (mindTime - WarlordMoves.LeapCrouch) / WarlordMoves.LeapFlight;
                    if (air < 1f)
                    {
                        flying = true;
                        pace = pacePush = Vector3.Zero;
                        GlobalPosition = leapFrom.Lerp(leapTo, air) + Vector3.Up * (WarlordMoves.LeapHigh * air * (1f - air));
                        return;
                    }
                    if (flying) { GlobalPosition = leapTo; flying = false; fall = 0f; }
                    if (mindTime >= current.Duration) { outOfReach = 0f; Enter(Mind.Approach); }
                    break;

                case Mind.Stunned:
                    if (mindTime >= kneels + 0.4f) Enter(Mind.Approach); // back on its feet first
                    break;
            }
        }
        else if (mind is Mind.Approach or Mind.Circle)
        {
            Vector3 back = (post - GlobalPosition).Flat();
            if (back.Length() > 1.5f)
            {
                Turn(Pillars.Around(GlobalPosition, back.Normalized(), back.Length(), Radius), 90f, dt);
                velocity = Ahead * Genome.MoveSpeed;
            }
        }
        else if (mindTime > 6f) Enter(Mind.Approach); // nobody is left, and its blow is long over

        if (Chilled && mind is Mind.Approach or Mind.Circle) velocity *= Elements.Slow;
        if (Rooted) velocity = pace = pacePush = shove = Vector3.Zero; // it still strikes at whoever comes near
        if (reel > 0f && mind is (Mind.Approach or Mind.Circle)) velocity = Vector3.Zero;
        if (flying) return;
        fall = IsOnFloor() ? -2f : fall - 25f * dt;
        // So much weight neither starts nor stops at once. Only a lunge sets its own speed.
        if (mind == Mind.Attack && velocity != Vector3.Zero) { pace = velocity; pacePush = Vector3.Zero; }
        else pace = Mathx.Damp(pace, velocity, ref pacePush, velocity.LengthSquared() > pace.LengthSquared() ? Mathx.Lerp(0.4f, 0.65f, Genome.Heft) : 0.32f, dt);
        Velocity = pace + shove + Vector3.Up * fall;
        MoveAndSlide();
    }

    Vector3 SwingWeapon(Vector3 toward, float turn, float dt)
    {
        // It tracks you early in the windup, then commits. The last moment is yours to sidestep. Whoever rolls too early is followed.
        if (mindTime < current.Windup - (current.Windup - current.Hold) * 0.16f) Turn(toward, turn, dt);
        if (mindTime < current.Duration) return Ahead * WarlordMoves.StepSpeed(current, mindTime);
        if (beat + 1 < row.Length) { beat++; Strike(); }
        else
        {
            prey = ChoosePrey();
            circleFor = Chance.Range(1f, 2.2f) * (Enraged ? 0.6f : 1f) / (Chilled ? Elements.Slow : 1f);
            circleSide = Chance.Value < 0.5f ? -1f : 1f;
            Enter(Mind.Circle);
        }
        return Vector3.Zero;
    }

    /// One blow, or a whole row of them.
    void StartAttack(float distance)
    {
        int around = WarlordMoves.Around(Genome.Weapon);
        bool behind = distance < Rig.Reach + 0.5f && Mathx.Angle(Ahead, prey.GlobalPosition - GlobalPosition) > 110f;
        if (behind && around >= 0 && Chance.Value < 0.65f) row = new[] { new Beat(around, Timing.Straight) };
        else
        {
            Beat[] next = WarlordMoves.Choose(Genome, known, Enraged, distance, Rig.Reach, rowBefore);
            if (next == null) return;
            row = rowBefore = next;
        }
        beat = 0;
        Strike();
    }

    void Strike()
    {
        float distance = (prey.GlobalPosition - GlobalPosition).Flat().Length();
        // Whoever has got far enough away is not beaten at any longer. This blow is then the last, and it has to recover from it.
        bool linked = beat + 1 < row.Length && distance < Rig.Reach + 4.5f;
        if (!linked) row = row[..(beat + 1)];
        Beat now = row[beat];
        // Whoever has begun to roll will be on his feet again when a held blow comes down.
        if (prey.IsRolling && now.Timing != Timing.Late && Chance.Value < (Enraged ? 0.7f : 0.45f)) now = new Beat(now.Move, Timing.Held);
        bool chilled = Chilled;
        current = BlowOf(now.Move, Enraged, now.Timing, linked, chilled);
        // In the middle of a row it goes after whoever backs away.
        if (beat > 0) current = current.Stepping(current.Lunge + 2f);
        current = current.Stepping(WarlordMoves.Step(current, distance, Rig.Reach));
        Enter(Mind.Attack);
        Rpc(MethodName.AttackRpc, (int)now.Move, (int)now.Timing, linked, Enraged, chilled, current.Lunge);
    }

    /// Its prey has just reached for a flask: mostly it does not let that pass.
    bool Drinks()
    {
        bool now = prey.Action == PlayerAction.Flask, seen = now && !drank;
        drank = now;
        return seen && Chance.Value < 0.7f;
    }

    /// No ledge is a safe place: after a moment it comes up after you, with a long and loud warning.
    void StartLeap(Vector3 spot)
    {
        leapFrom = GlobalPosition;
        leapTo = spot;
        float nearest = float.MaxValue;
        for (int i = 0; i < 12; i++)
        {
            Vector3 beside = spot + Mathx.Way(i * 30f) * (0.6f + Radius);
            if (!Floor.Ray(beside + Vector3.Up, beside + Vector3.Down * 0.4f, out Vector3 ground)) continue;
            if (TestMove(new Transform3D(Basis.Identity, ground + Vector3.Up * 0.15f), Vector3.Up * 0.05f)) continue;
            float distance = ground.DistanceTo(leapFrom);
            if (distance >= nearest) continue;
            nearest = distance;
            leapTo = ground + Vector3.Up * 0.05f;
        }
        current = WarlordMoves.Get(Genome, WarlordMoves.LeapIndex, Enraged);
        row = System.Array.Empty<Beat>();
        Enter(Mind.Leap);
        Rpc(MethodName.LandingRpc, leapTo);
        Rpc(MethodName.AttackRpc, WarlordMoves.LeapIndex, (int)Timing.Straight, false, Enraged, false, 0f);
    }

    bool Within(Player p) => (p.GlobalPosition - Home).Flat().Length() < Arena.Radius;

    Player ChoosePrey()
    {
        Player best = null;
        float bestScore = float.MaxValue;
        foreach (Player p in Player.All)
        {
            if (p.IsDown || !Within(p)) continue;
            // Mostly the nearest, with enough doubt that nobody can hold its attention forever.
            float score = p.GlobalPosition.DistanceTo(GlobalPosition) + Chance.Range(0f, 5f);
            if (score >= bestScore) continue;
            bestScore = score;
            best = p;
        }
        return best;
    }

    /// The heavier, the longer it takes to swing round, and to stop swinging.
    void Turn(Vector3 direction, float degreesPerSecond, float dt)
    {
        turned = true;
        Yaw = Mathx.DampAngle(Yaw, Mathx.YawOf(direction), ref turnPace, Mathx.Lerp(0.28f, 0.45f, Genome.Heft), dt, degreesPerSecond * Mathx.Lerp(1f, 0.75f, Genome.Heft));
    }

    /// Committed to a blow, it no longer follows anyone, but it does not freeze either.
    void Coast(float dt)
    {
        turnPace *= Mathf.Exp(-6f * dt);
        Yaw += turnPace * dt;
    }
}
