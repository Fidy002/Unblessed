using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// The host decides what a warlord does. Every machine plays the announced attack on its own clock,
/// and each player's machine judges whether that attack touched its own player.
public sealed partial class Warlord : Foe
{
    enum Mind : byte { Wait, Intro, Approach, Circle, Attack, Leap, Aloft, Hurled, Stunned, Dead }

    /// Seconds it rises before it fights.
    public const float IntroTime = 2.8f;
    const float StunTime = 4.6f, StunnedDamage = 1.35f;
    const float Told = 1f / 30f, ToldAsleep = 1f; // seconds between two messages about where it is
    const float Rouse = 53f;    // metres from the middle of its arena: whoever comes closer wakes it
    const float Forgets = 7f;   // seconds alone at its post until it waits again, and is whole
    const float Coarse = 140f, Unseen = 360f; // metres from the eye: from here on one that does not fight moves in steps, or is not shown

    static readonly List<Warlord> all = new();

    /// The one that is roused and closest to this place, the living before the dead. Null: none.
    public static Warlord Near(Vector3 to)
    {
        Warlord best = null;
        float least = float.MaxValue;
        foreach (Warlord w in all)
        {
            if (!w.Awake) continue;
            float far = w.GlobalPosition.DistanceSquaredTo(to) + (w.IsAlive ? 0f : 1e9f);
            if (far >= least) continue;
            (best, least) = (w, far);
        }
        return best;
    }
    /// The one the player on this machine has to do with.
    public static Warlord Current => Near(Player.Local?.GlobalPosition ?? Vector3.Zero);
    /// The guardian of this arena is just rising.
    public static bool Rouses(int arena) => all.Exists(w => w.home == arena && w.guards && w.IsAlive && w.JustRoused);

    /// The two fight side by side: at the same bell, or called to the same place for practice.
    public bool With(Warlord other) => other != this && other.home == home && other.guards == guards;
    /// Whoever stands by it and is still alive. Null: it is alone.
    public Warlord Partner => all.Find(w => With(w) && w.IsAlive);

    /// It is after somebody, or has been. A guardian waits at its bell until somebody comes.
    public bool Awake { get; private set; } = true;
    public bool JustRoused => Awake && Clock.Now - roused < IntroTime;
    public override bool Hunts => Awake;
    /// The arena whose bell it guards. -1: none.
    public int Guards => guards ? home : -1;

    public WarlordGenome Genome { get; private set; }
    public WarlordBody Rig { get; private set; }
    public float Health { get; private set; } = 1f;
    public float MaxHealth { get; private set; } = 1f;
    /// How close it is to being stunned, 0 to 1.
    public float Dazed { get; private set; }
    public bool IsStunned { get; private set; }
    /// On its knees, and nobody has gone for its belly yet.
    public bool IsOpen => IsAlive && IsStunned && !seized && Rig.Limp > 0.6f;
    public Vector3 Weak => Rig.Weak;
    public override Element Nature => Genome.Element;
    protected override bool Numb => mind is Mind.Intro or Mind.Wait;
    protected override float Vigour { get => Health; set => Health = value; }
    protected override float Whole => MaxHealth;
    public override bool IsAlive => Health > 0f && !dead;
    /// Of what stands in the way: its legs. Everything above them goes over the heads of men.
    public override float Radius => Genome.Breed.Radius(Genome);
    public override IReadOnlyList<(Vector3 at, float radius)> Posts => Rig.Posts;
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
    Aura aura;
    WeakSpot weak;
    bool guards; // it belongs to a bell
    float roused, unshown; // when it rose; how much time its body has not seen yet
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
    float postYaw, alone; // which way it looks there, and for how long it has been there with nobody about
    float kneels, outOfReach, mindTime, circleFor, circleSide = 1f, fall, reel, steady, telling;
    Beat[][] armsCalm, armsFurious, armsRear; // rows it has made up for the arms that should not be there
    Vector3 preyAt, preyPace; // how its prey moves
    Vector3 aim; // where this blow flies, once it is aimed
    float riteIn; // seconds until it may call its rite again
    bool loosed, aimed;
    readonly Daze daze = new();
    Vector3 shove, pace, pacePush;
    Beat[] row = System.Array.Empty<Beat>(), rowBefore; // the blows it has set its mind on
    int beat;
    Beat[][] known; // the rows this one has learnt
    float eager; // how long it only walks towards somebody far away
    float turnPace;
    bool turned, drank, flying;
    bool Enraged => Health < MaxHealth * 0.5f || Bereft;

    /// The same on every machine, right after it has been made. players: how many it has to hold its own against.
    /// waits: it guards the bell of that arena, and nobody has roused it yet. mount: the seed of the one it rides or leads, which has to be there first. 0: none.
    public void Prepare(int seed, int tier, int players, Vector3 at, float yaw, int arena, bool waits, int mount = 0)
    {
        home = arena;
        guards = waits;
        Awake = !waits;
        roused = Clock.Now;
        if (waits) mind = Mind.Wait;
        Genome = WarlordGenome.Create(seed, tier);
        if (Genome.Breed.Type is { Leads: not "" }) (ledSeed, ProcessPriority) = (mount, 1); // after the beast, or the chain would lag behind it
        else mountSeed = mount;
        Position = toldAt = at;
        Yaw = toldYaw = postYaw = yaw;
        if (guards && home == WorldPlan.Last) Enthrone();
        Measure(players);
        known = WarlordMoves.Known(Genome);
        CollisionLayer = 0; // men are pushed out of its way by hand, see Player
        CollisionMask = Floor.Layer | Floor.Fence;
        FloorMaxAngle = Mathf.DegToRad(60f); // over steps
        FloorSnapLength = 0.4f;
        float height = Mathf.Max(3.2f, 2f * Radius); // only as high as a man can touch, so that no arch and no chain ever holds it up
        AddChild(new CollisionShape3D { Shape = new CapsuleShape3D { Radius = Radius, Height = height }, Position = Vector3.Up * (height * 0.5f) });
    }

    /// The last of them is by far the largest and the hardest. Until it has a body of its own it is one of the others, grown.
    void Enthrone()
    {
        Genome.Height *= 1.55f;
        Genome.MaxHealth *= 2f;
        Genome.DamageScale *= 1.25f;
    }

    /// What it can take, against so many.
    void Measure(int players)
    {
        MaxHealth = Health = Genome.MaxHealth * (1f + 0.7f * (players - 1));
        daze.Limit = 150f * Genome.Bulk * (Genome.Has(Strength.Unshakable) ? 1.7f : 1f) * (1f + 0.5f * (players - 1));
        ails.Limit = Elements.WarlordHolds * Genome.Bulk * (Genome.Has(Strength.Unshakable) ? 1.4f : 1f) * (1f + 0.5f * (players - 1));
    }

    public override void _EnterTree()
    {
        base._EnterTree();
        all.Add(this);
    }

    public override void _ExitTree()
    {
        base._ExitTree();
        all.Remove(this);
        Drop();
        if (Awake && !all.Exists(w => w.Awake && w.IsAlive)) Hazards.Clear();
    }

    public override void _Ready()
    {
        post = GlobalPosition;
        if (!guards) post = post.Lerp(Home, 0.35f);
        AddChild(Rig = Genome.Breed.Body());
        Rig.Build(Genome, GlobalPosition, Yaw);
        Rig.Swept = Judge;
        Rig.Again = () => judged = false;
        if (Awake) Rig.Threaten(IntroTime - 0.2f);
        ArmMoves.Rows(Genome, Rig.ArmBlows, out armsCalm, out armsFurious, out armsRear);
        AddChild(aura = new Aura { Carries = Nature });
        AddChild(weak = new WeakSpot());
    }

    public override void _Process(double delta)
    {
        float dt = Clock.Delta;
        if (dt <= 0f) return;
        if (!dead)
        {
            if (Multiplayer.IsServer()) { Think(dt); Strain(); Tell(dt); }
            else Follow(dt);
        }
        Sit();
        Tie();
        if (showing) ShowAttack(dt);
        if (!Seen(ref dt)) return;
        Rig.Step(dt, GlobalPosition, Yaw);
        aura.Ailing = dead ? 0 : Ailing;
        aura.Step(dt, Rig.FleshParts, Rig.Blade, Rig.Size, !dead);
        weak.Step(dt, Rig.Weak, IsOpen);
        if (!dead) Meadow.Press(GlobalPosition, Radius * 1.5f, Velocity);
    }

    /// Six of them stand about all the time. Those that do nothing cost next to nothing from far away.
    bool Seen(ref float dt)
    {
        float far = PlayerCamera.Instance?.GlobalPosition.DistanceTo(GlobalPosition) ?? 0f;
        bool busy = Awake && !dead;
        Rig.Visible = busy || far < Unseen;
        unshown += dt;
        if (!busy && far > Coarse && (!Rig.Visible || unshown < 0.1f)) return false;
        dt = Mathf.Min(unshown, 0.1f);
        unshown = 0f;
        return true;
    }

    // ---------- every machine ----------

    /// Host. Somebody has come to its bell.
    void Rise()
    {
        Enter(Mind.Intro);
        alone = 0f;
        prey = null;
        Rpc(MethodName.RiseRpc, Director.Instance.Felled, Mathf.Max(1, Player.All.Count), true);
        Director.Instance.GuardianRises();
        foreach (Warlord w in all) if (With(w) && w.mind == Mind.Wait) w.Rise();
    }

    /// felled: how many have been slain before it. The later it is roused, the harder it is. now: false if it has long been fighting.
    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void RiseRpc(int felled, int players, bool now)
    {
        if (guards && home != WorldPlan.Last)
        {
            // Its body stays as it is, only its numbers grow.
            WarlordGenome grown = WarlordGenome.Create(Genome.Seed, Mathf.Max(Director.GuardianTier, felled));
            (Genome.Tier, Genome.MaxHealth, Genome.DamageScale) = (grown.Tier, grown.MaxHealth, grown.DamageScale);
        }
        (tierNow, playersNow) = (felled, players);
        Measure(players);
        Awake = true;
        roused = now ? Clock.Now : -100f;
        if (!now) return;
        Rig.Threaten(IntroTime - 0.2f);
        if (Player.Local is Player me && me.GlobalPosition.DistanceTo(GlobalPosition) < Entrance.Far) me.Meets();
    }
    int tierNow, playersNow = 1;

    /// They have left it alone: it stands before its bell again as if nobody had ever been there.
    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void WaitRpc()
    {
        Awake = false;
        Health = MaxHealth;
        Dazed = 0f;
        IsStunned = false;
        showing = false;
        Drop();
    }

    /// Host. For somebody who has just come into the game.
    public void Greet(long peer)
    {
        if (Awake && guards) RpcId(peer, MethodName.RiseRpc, tierNow, playersNow, false);
        if (dead) RpcId(peer, MethodName.DieRpc, GlobalPosition, Vector3.Zero, true);
    }

    void Tell(float dt)
    {
        if ((telling += dt) < (mind == Mind.Wait ? ToldAsleep : Told) || Multiplayer.GetPeers().Length == 0) return;
        telling = 0f;
        Rpc(MethodName.StateRpc, GlobalPosition, Yaw, Health, Dazed, (IsStunned ? 1 : 0) + (seized ? 2 : 0) + (saddled ? 4 : 0), Ailing);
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
        if (mountSeed != 0) (seated, saddled) = (true, (kneeling & 4) != 0 && Mount != null);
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
        judged = sent = false;
        Drop();
        Rig.Attack(shown, move);
        if (move is WarlordMoves.LeapIndex or WarlordMoves.RiteIndex) Sfx.Play(Sound.Roar, GlobalPosition, 0.8f);
        else if ((Timing)timing != Timing.Quick) Sfx.Play(Sound.Growl, GlobalPosition, 0.7f); // in the middle of a row it has no breath for it
    }

    /// With its weapon or with an arm that should not be there.
    AttackDef BlowOf(int move, bool enraged, Timing timing, bool linked, bool chilled)
    {
        AttackDef blow = ArmMoves.Is(move)
            ? WarlordMoves.Bend(Genome, Rig.ArmBlows[move - ArmMoves.First].Blow, move, enraged, timing, linked)
            : WarlordMoves.Get(Genome, move, enraged, timing, linked);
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

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void StunRpc(float seconds)
    {
        showing = false;
        Drop();
        Rig.Stun(seconds);
        Sfx.Play(Sound.Growl, GlobalPosition, 0.9f);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void DieRpc(Vector3 at, Vector3 push, bool inOnePiece)
    {
        GlobalPosition = at;
        dead = true;
        showing = false;
        Drop();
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
        if (before < shown.Windup && WarlordMoves.ArtOf(Genome, shownMove) == Art.Boulder && !sent) Tear(shownTime / (shown.Windup * 0.6f));
        if (before < shown.Windup && shownTime >= shown.Windup) Sfx.Play(shown.Heavy ? Sound.HeavySwing : Sound.Swing, GlobalPosition, 0.9f);
        // Whatever comes down from above shakes the ground; a leap lands with the whole body.
        bool leap = shownMove == WarlordMoves.LeapIndex, above = shown.Swing is Swing.Overhead or Swing.Cast;
        float down = leap ? shown.Windup : shown.Lands;
        if (above && before < down && shownTime >= down)
        {
            Vector3 at = leap ? GlobalPosition : GlobalPosition + Ahead * Rig.Front;
            at.Y = Rig.Ground;
            if (shown.Shock > 0f) Shock.Send(at, shown.Shock, Nature, ShockPasses);
            Rig.Stomp(at, Mathx.Lerp(0.8f, 1.4f, Genome.Heft) * (leap ? 1.4f : 1f), false);
        }
        if (shownTime >= shown.Duration) showing = false;
    }

    /// The rig calls this while its weapon can cut. Only a player its steel has really passed through is hit.
    void Judge(BladeTrace blade, float thickness)
    {
        if (Multiplayer.IsServer() && IsAlive) // whatever stands in the way of its steel falls to pieces
            while (Breakable.Struck(blade, thickness, GlobalPosition) is Breakable thing) Director.Instance.Smash(thing, GlobalPosition, true);
        Player me = Player.Local;
        if (!judged && IsAlive && me != null && blade.Touches(me.Flesh.Parts, thickness, out Vector3 at)) Hurt(me, at, Arming.Cuts(Genome.Weapon) && !ArmMoves.Is(shownMove));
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
        struckAt = Clock.Now;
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
        if (mind == Mind.Wait && Director.Instance.MayRise(home)) Rise();
        if (mind is Mind.Wait or Mind.Intro) return;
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
        Lose(damage, at, by);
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
        if (full) Stagger();
    }

    void Stagger()
    {
        daze.Limit *= 1.2f; // it learns
        if (saddled) { Unhorse(StunTime); return; }
        kneels = StunTime + (mind == Mind.Aloft || plunges ? 1.4f : 0f); // it has to come down first
        if (mind == Mind.Aloft) { grounded = Chance.Range(15f, 21f); fall = 0f; }
        plunges = mounting = false;
        Rpc(MethodName.StunRpc, kneels);
        Enter(Mind.Stunned);
        IsStunned = true;
    }

    /// Nobody is left to fight.
    void Rest()
    {
        Enter(Mind.Wait);
        ails.Clear();
        Ailing = 0;
        daze.Clear();
        Velocity = pace = pacePush = shove = Vector3.Zero;
        rowBefore = null;
        Rpc(MethodName.WaitRpc);
        Director.Instance.GuardianRests();
    }

    void Enter(Mind next)
    {
        IsStunned = seized = false;
        mind = next;
        mindTime = 0f;
        loosed = aimed = false;
        if (next == Mind.Approach) eager = Chance.Range(0.9f, 2.6f) * (Enraged ? 0.6f : 1f);
        if (flying) { flying = false; fall = 0f; }
    }

    void Think(float dt)
    {
        mindTime += dt;
        if (mind == Mind.Wait)
        {
            Turn(Mathx.Way(postYaw), 40f, dt);
            if (!Loading.Runs && Director.Instance.MayRise(home) && Player.All.Exists(p => !p.IsDown && (p.GlobalPosition - Home).Flat().Length() < Rouse)) Rise();
            return;
        }
        if (!turned) Coast(dt);
        turned = false;
        daze.Tick(dt);
        Ail(dt);
        Dazed = daze.Share;
        reel -= dt;
        steady -= dt;
        riteIn -= dt;
        FollowPrey(dt);
        paired |= Partner != null;
        if (saddled && Mount != null) { Ride(dt); return; }
        if (mind is not Mind.Aloft) grounded -= dt;
        shove *= Mathf.Exp(-6f * dt);
        // Whoever leaves the arena is let go, but not in the middle of a blow.
        if (!IsInstanceValid(prey) || prey.IsDown || mind is Mind.Approach or Mind.Circle or Mind.Aloft && !Within(prey)) prey = ChoosePrey();
        if (mind == Mind.Aloft) { Fly(dt); return; }
        if (mountSeed != 0 && mind is Mind.Approach or Mind.Circle && Remounts(dt)) return;
        if (mind == Mind.Hurled && Dragged(dt)) return;
        if (mind is Mind.Approach or Mind.Circle && !Heeds() && !Obeys) Wields(dt);
        if (Breakable.Underfoot(GlobalPosition, Radius + 0.3f) is Breakable small) Director.Instance.Smash(small, GlobalPosition - Ahead, false);

        Vector3 velocity = Vector3.Zero;
        if (prey != null)
        {
            alone = 0f;
            Vector3 to = prey.GlobalPosition - GlobalPosition;
            float above = to.Y;
            to.Y = 0f;
            float distance = to.Length();
            outOfReach = above > 1.2f ? outOfReach + dt : 0f;
            Vector3 toward = distance > 0.01f ? to / distance : Ahead;
            float turn = (Genome.Weakness == Weakness.HalfBlind ? 60f : 125f) * Genome.Breed.Turns;
            turn *= (Chilled ? Elements.Slow : 1f) * (Rooted ? 0.6f : 1f);

            switch (mind)
            {
                case Mind.Intro:
                    Turn(toward, turn, dt);
                    if (mindTime > IntroTime) Enter(Mind.Approach);
                    break;

                case Mind.Approach or Mind.Circle when Obeys: // see WarlordOrders
                    Turn(toward, turn, dt);
                    break;

                case Mind.Approach:
                    Turn(Pillars.Around(GlobalPosition, toward, distance, Radius), turn, dt);
                    // Across the wide arena it comes running.
                    velocity = Ahead * (Genome.MoveSpeed * Mathx.Lerp(1f, 1.8f, Mathx.Inverse(13f, 24f, distance)));
                    if (Flier && grounded <= 0f && !Rooted && !Yields) TakeOff();
                    else if (Yields) { if (distance < Rig.Reach + 5f) StepAside(); }
                    else if (outOfReach > 1.2f && distance < 14f && !Rooted) StartLeap(prey.GlobalPosition);
                    else if (riteIn <= 0f && !all.Exists(w => w != this && w.InRite) && distance < 22f && Health < MaxHealth * 0.8f) StartRite();
                    else if (above > 1.2f) { if (distance < 2f) velocity = Vector3.Zero; }
                    else if (distance < Rig.Reach * 0.75f + 1.1f || distance < 24f && (mindTime > eager || Drinks())) StartAttack(distance);
                    break;

                case Mind.Circle:
                    Turn(toward, turn, dt);
                    Vector3 side = Mathx.Cross(Vector3.Up, toward) * circleSide;
                    bool scared = Genome.Weakness == Weakness.Craven && Health < MaxHealth * 0.3f;
                    velocity = (side * 0.6f - toward * (scared ? 0.9f : distance < Rig.Reach * 0.4f ? 0.45f : 0f)) * Genome.MoveSpeed;
                    if (!Yields && (mindTime >= circleFor * (scared ? 2f : 1f) || Drinks())) Enter(Mind.Approach);
                    break;

                case Mind.Attack:
                    velocity = Wielding ? Wield(turn, dt) : SwingWeapon(toward, turn, dt);
                    break;

                case Mind.Leap:
                    if (mindTime < WarlordMoves.Crouch(Genome))
                    {
                        Turn(toward, turn * 2f, dt);
                        if (!plunges) break;
                        Hang(dt);
                        leapFrom = GlobalPosition;
                        return;
                    }
                    if (mounting) { if (Mount != null) leapTo = Saddle; else mounting = false; }
                    float air = (mindTime - WarlordMoves.Crouch(Genome)) / WarlordMoves.Flight(Genome);
                    if (air < 1f)
                    {
                        flying = true;
                        pace = pacePush = Vector3.Zero;
                        GlobalPosition = leapFrom.Lerp(leapTo, air) + Vector3.Up * ((plunges ? 2f : mounting ? 6f : WarlordMoves.LeapHigh) * air * (1f - air));
                        return;
                    }
                    if (mounting) { mounting = flying = false; saddled = Mount != null; Enter(Mind.Approach); return; }
                    if (flying) { GlobalPosition = leapTo; flying = plunges = false; fall = 0f; }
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
            else if (guards)
            {
                Turn(Mathx.Way(postYaw), 60f, dt);
                if ((alone += dt) > Forgets) { Rest(); return; }
            }
        }
        else if (mindTime > 6f) Enter(Mind.Approach); // nobody is left, and its blow is long over

        if (Chilled && mind is Mind.Approach or Mind.Circle) velocity *= Elements.Slow;
        if (Rooted) velocity = pace = pacePush = shove = Vector3.Zero; // it still strikes at whoever comes near
        if (reel > 0f && mind is (Mind.Approach or Mind.Circle)) velocity = Vector3.Zero;
        if (mind is not Mind.Stunned && !Rooted) velocity += Apart();
        if (flying) return;
        fall = IsOnFloor() ? -2f : fall - 25f * dt;
        // So much weight neither starts nor stops at once. Only a lunge sets its own speed.
        if (mind == Mind.Attack && velocity != Vector3.Zero) { pace = velocity; pacePush = Vector3.Zero; }
        else pace = Mathx.Damp(pace, velocity, ref pacePush, velocity.LengthSquared() > pace.LengthSquared() ? Mathx.Lerp(0.4f, 0.65f, Genome.Heft) : 0.32f, dt);
        Velocity = Sea.Wade(pace + shove + Vector3.Up * fall, GlobalPosition, 3f);
        MoveAndSlide();
        if (Charges && mindTime > current.Windup && mindTime < current.Windup + current.Active * 0.85f && IsOnWall() && GetRealVelocity().Flat().Length() < 0.4f * pace.Length()) Crash();
    }

    // ---------- two of them ----------

    /// Host. Another one is just striking at the same prey: this one bides its time. It may draw back while the other recovers.
    bool Yields => prey != null && all.Exists(w => w != this && w.IsAlive && w.prey == prey && w.Strikes && !(saddled && w.Charges));
    bool Strikes => mind == Mind.Hurled && mindTime < current.Windup + current.Active || mind == Mind.Attack && (beat + 1 < row.Length || mindTime < current.Windup + current.Active) || mind == Mind.Leap && mindTime < current.Windup + current.Active
        || mind == Mind.Aloft && wing is Wing.Swoop or Wing.Hover && mindTime < current.Windup + current.Active;

    /// Around its prey, away from whoever stands by it, so that they end up on either side.
    void StepAside()
    {
        circleSide = Chance.Value < 0.5f ? -1f : 1f;
        if (Partner is Warlord other && prey != null)
        {
            Vector3 side = Mathx.Cross(Vector3.Up, (prey.GlobalPosition - GlobalPosition).Flat().Normalized());
            circleSide = side.Dot(GlobalPosition - other.GlobalPosition) >= 0f ? 1f : -1f;
        }
        Enter(Mind.Circle);
    }

    /// They do not stand in each other.
    Vector3 Apart()
    {
        Vector3 push = Vector3.Zero;
        foreach (Warlord w in all)
        {
            if (w == this || !w.IsAlive || w.saddled || !w.Blocks) continue;
            Vector3 off = (GlobalPosition - w.GlobalPosition).Flat();
            float away = off.Length(), least = Radius + w.Radius + 1f;
            if (away >= least) continue;
            push += (away > 0.01f ? off / away : Mathx.Way(GetInstanceId() < w.GetInstanceId() ? 0f : 180f)) * Mathf.Min((least - away) * 5f, 12f);
        }
        return push;
    }

    // ---------- running ----------

    bool Charges => mind == Mind.Attack && beat < row.Length && WarlordMoves.ArtOf(Genome, row[beat].Move) == Art.Charge;

    /// Metres from here to the edge of its arena, the way its prey stands.
    float Room()
    {
        if (home < 0) return float.MaxValue;
        Vector3 from = (GlobalPosition - Home).Flat(), way = (prey.GlobalPosition - GlobalPosition).Flat().Normalized();
        float along = from.Dot(way), edge = Arena.Radius - 2f * Radius;
        return -along + Mathf.Sqrt(Mathf.Max(along * along - from.LengthSquared() + edge * edge, 0f));
    }

    /// Whoever leads it against a wall or a pillar has earned something: the charge is over, and its own weight goes to its head.
    void Crash()
    {
        mindTime = current.Windup + current.Active;
        pace = pacePush = Vector3.Zero;
        row = row[..(beat + 1)];
        Rpc(MethodName.CrashRpc);
        if (daze.Add(daze.Limit * 0.45f)) Stagger();
        else Dazed = daze.Share;
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void CrashRpc()
    {
        shownTime = Mathf.Max(shownTime, shown.Windup + shown.Active);
        Rig.Crash();
        Rig.Stomp(GlobalPosition + Ahead * Rig.Front, 1.6f, false);
    }

    Vector3 SwingWeapon(Vector3 toward, float turn, float dt)
    {
        // Where this blow goes, seen from the way it looks: an arm in its back strikes at whoever stands there.
        float bearing = ArmMoves.Is(row[beat].Move) ? Rig.ArmBlows[row[beat].Move - ArmMoves.First].Bearing : WarlordMoves.BearingOf(Genome, row[beat].Move);
        // It tracks you early in the windup, then commits. The last moment is yours to sidestep.
        Aim();
        if (aimed) Turn((aim - GlobalPosition).Flat().Normalized(), turn, dt); // everybody has seen where it goes
        else if (mindTime < current.Windup - (current.Windup - current.Hold) * 0.16f) Turn(Mathx.Yaw(-bearing) * toward, turn, dt); // whoever rolls too early is followed
        if (!loosed && mindTime >= WarlordMoves.Release(current)) Loose();
        if (mindTime < current.Duration) return Mathx.Yaw(bearing) * Ahead * WarlordMoves.StepSpeed(current, mindTime);
        if (beat + 1 < row.Length) { beat++; Strike(); }
        else
        {
            prey = ChoosePrey();
            circleFor = Chance.Range(1f, 2.2f) * (Enraged ? 0.6f : 1f) / (Chilled ? Elements.Slow : 1f);
            StepAside();
        }
        return Vector3.Zero;
    }

    /// One blow, or a whole row of them.
    void StartAttack(float distance)
    {
        int around = WarlordMoves.Around(Genome);
        bool behind = distance < Rig.Reach + 0.5f && Mathx.Angle(Ahead, prey.GlobalPosition - GlobalPosition) > 110f;
        Beat[] arms = null;
        if (behind && armsRear.Length > 0 && Chance.Value < 0.8f) arms = ArmMoves.Choose(Rig.ArmBlows, armsRear, distance, rowBefore);
        else if (!behind && Chance.Value < (Enraged ? 0.5f : 0.4f))
            arms = ArmMoves.Choose(Rig.ArmBlows, Enraged && Chance.Value < 0.6f ? armsFurious : armsCalm, distance, rowBefore);
        if (arms != null) row = rowBefore = arms;
        else if (behind && around >= 0 && Chance.Value < 0.65f) row = new[] { new Beat(around, Timing.Straight) };
        else
        {
            Beat[] next = WarlordMoves.Choose(Genome, known, Enraged, distance, Rig.Reach, rowBefore);
            if (next == null) return;
            // While its rite runs, nothing else bursts out of the ground.
            Beat[] now = Chants ? WarlordMoves.Quiet(Genome, next) : next;
            if (now.Length == 0) return;
            row = WarlordMoves.Pounding(Genome, now, Enraged);
            rowBefore = next;
        }
        beat = 0;
        Strike();
    }

    void Strike()
    {
        float distance = (prey.GlobalPosition - GlobalPosition).Flat().Length();
        // Whoever has got far enough away is not beaten at any longer. This blow is then the last, and it has to recover from it.
        bool again = WarlordMoves.Again(Genome, row[beat].Move); // whoever has run away is still reached by its waves
        bool linked = beat + 1 < row.Length && (WarlordMoves.Again(Genome, row[beat + 1].Move) || distance < (WarlordMoves.Flies(WarlordMoves.ArtOf(Genome, row[beat + 1].Move)) ? 24f : Rig.Reach + 4.5f));
        if (!linked) row = row[..(beat + 1)];
        Beat now = row[beat];
        // Whoever has begun to roll will be on his feet again when a held blow comes down.
        if (prey.IsRolling && !again && now.Timing != Timing.Late && Chance.Value < (Enraged ? 0.7f : 0.45f)) now = new Beat(now.Move, Timing.Held);
        bool chilled = Chilled;
        current = BlowOf(now.Move, Enraged, now.Timing, linked, chilled);
        float reach = ArmMoves.Is(now.Move) ? Rig.ArmBlows[now.Move - ArmMoves.First].Reach : Rig.Best(now.Move) / WarlordMoves.Close;
        bool charges = WarlordMoves.ArtOf(Genome, now.Move) == Art.Charge;
        // In the middle of a row it goes after whoever backs away.
        if (beat > 0 && !again && !WarlordMoves.Flies(WarlordMoves.ArtOf(Genome, now.Move))) current = current.Stepping(current.Lunge + 2f);
        current = current.Stepping(again ? 0f : charges ? WarlordMoves.Run(distance, Room()) : WarlordMoves.Step(current, distance, reach));
        Enter(Mind.Attack);
        Rpc(MethodName.AttackRpc, (int)now.Move, (int)now.Timing, linked, Enraged, chilled, current.Lunge);
    }

    /// It calls its rite, or what it has called is still coming. Two of them never do that at once.
    bool InRite => Chants || mind == Mind.Attack && row[0].Move == WarlordMoves.RiteIndex;

    /// Its rite: long announced, and while it runs its course the warlord itself is open.
    void StartRite()
    {
        riteIn = Chance.Range(16f, 22f) * (Enraged ? 0.75f : 1f);
        row = new[] { new Beat(WarlordMoves.RiteIndex, Timing.Straight) };
        beat = 0;
        current = WarlordMoves.Get(Genome, WarlordMoves.RiteIndex, Enraged);
        Enter(Mind.Attack);
        Rpc(MethodName.AttackRpc, WarlordMoves.RiteIndex, (int)Timing.Straight, false, Enraged, false, 0f);
    }

    /// For trying it out: the rite comes with the next step.
    public void CallRite() { if (Multiplayer.IsServer() && !Chants && mind is Mind.Approach or Mind.Circle or Mind.Intro && prey != null) StartRite(); }

    /// What this blow sends out leaves it now, towards where its prey will be.
    void Loose()
    {
        loosed = true;
        Art art = WarlordMoves.ArtOf(Genome, row[beat].Move);
        if (art == Art.None) return;
        if (!aimed) aim = Reckon(art, 0f);
        bool more = Enraged && (art != Art.Javelin || beat == row.Length - 1); // of several javelins only the last one bursts
        Rpc(MethodName.LooseRpc, (int)art, aim, Chance.Range(1, int.MaxValue), more, prey.Peer);
    }

    /// What goes in a straight line is aimed a moment before it leaves, so that whoever watches it can get out of its way.
    void Aim()
    {
        Art art = WarlordMoves.ArtOf(Genome, row[beat].Move);
        if (aimed || loosed || art is not (Art.Hurl or Art.Javelin or Art.Fan or Art.Crescent or Art.Charge or Art.Furrow)) return;
        float release = WarlordMoves.Release(current), notice = Mathf.Min(0.95f, release * 0.8f);
        if (mindTime < release - notice) return;
        aimed = true;
        float left = Mathf.Max(0.05f, release - mindTime);
        aim = Reckon(art, art == Art.Furrow ? 0f : left); // as wide as that one is, whoever keeps moving gets out of its way
        if (art == Art.Charge) aim = GlobalPosition + (aim - GlobalPosition).Flat().Normalized() * current.Lunge;
    }

    /// Where its prey will be when it gets there. wait: seconds until it leaves.
    Vector3 Reckon(Art art, float wait)
    {
        Vector3 there = prey.GlobalPosition;
        float distance = (there - GlobalPosition).Flat().Length();
        float flight = art switch { Art.Javelin or Art.Fan => distance / JavelinSpeed, Art.Boulder => BoulderFlies(distance), Art.Crescent => distance / CrescentSpeed, _ => 0f };
        there += preyPace * ((flight + wait) * 0.75f);
        if (art is Art.Hail or Art.Rite) return there;
        // It cannot throw at what it has its back to.
        Vector3 to = (there - GlobalPosition).Flat();
        float turn = to.LengthSquared() > 1e-4f ? Mathf.Clamp(Mathx.SignedAngle(Ahead, to, Vector3.Up), -35f, 35f) : 0f;
        return GlobalPosition + Mathx.Yaw(turn) * Ahead * Mathf.Max(distance, 1.5f) + Vector3.Up * (there.Y - GlobalPosition.Y);
    }

    void FollowPrey(float dt)
    {
        if (!IsInstanceValid(prey)) { preyPace = Vector3.Zero; return; }
        Vector3 moved = (prey.GlobalPosition - preyAt).Flat() / Mathf.Max(dt, 1e-4f);
        preyAt = prey.GlobalPosition;
        if (moved.Length() < 14f) preyPace = Mathx.Lerp(preyPace, moved, Mathx.Fade(10f, dt));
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
        // Someone on a wall: up beside them, to swat them off it.
        if (prey?.Action == PlayerAction.Cling) leapTo += (leapFrom - spot).Flat().Normalized() * (Radius + 0.6f);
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
        Rpc(MethodName.AttackRpc, WarlordMoves.LeapIndex, (int)Timing.Straight, false, Enraged, false, 0f);
    }

    bool Within(Player p) => (p.GlobalPosition - Home).Flat().Length() < (home >= 0 ? World.Instance.Arenas[home].Reach : Arena.Radius);

    Player ChoosePrey()
    {
        Player best = null;
        float bestScore = float.MaxValue;
        foreach (Player p in Player.All)
        {
            if (p.IsDown || !Within(p)) continue;
            // Mostly the nearest, with enough doubt that nobody can hold its attention forever.
            float score = p.GlobalPosition.DistanceTo(GlobalPosition) + Chance.Range(0f, 5f);
            if (all.Exists(w => w != this && w.IsAlive && w.prey == p && !w.saddled)) score += 12f; // two of them rather take one each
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
