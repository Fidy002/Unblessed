using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// One of the small things that sit around the fires in the wild. They come in packs, see StrayPack, doze until somebody comes near,
/// hunt each in the way of its kind, and never more than two of them attack at once. Host and machines share the work as with the Warlord.
public sealed partial class Stray : Foe
{
    enum Mind : byte { Doze, Stalk, Attack, Reel, Dead }

    const int MostAttackers = 2;
    const float LiesFor = 7f;
    const float Hears = 13f, Follows = 42f; // metres: what wakes it, and how far from its fire it hunts
    const float Told = 1f / 30f, ToldAsleep = 0.5f; // seconds between two messages about where it is

    public StrayGenome Genome { get; private set; }
    public StrayRig Rig { get; private set; }
    public override bool IsAlive => health > 0f && !dead;
    public override bool Hunts => awake;
    public override float Radius => 0.33f * Genome.Size;
    public override IReadOnlyList<Capsule> Flesh => Rig.Parts;
    public override Vector3 Aim(Spot spot) => Rig.Middle;
    public override IHitStop Struck => Rig;
    public override System.Func<Transform3D> Grip(Vector3 at) => Rig.Grip(at);
    protected override float Vigour { get => health; set => health = value; }
    protected override float Whole => Genome.MaxHealth;
    protected override float Frail => Elements.StrayShare;

    // Every machine: the attack being shown.
    AttackDef blow;
    StrayAct act;
    CoatKind coat;
    Aura aura;
    float health = 1f, shownTime;
    bool showing, judged, awake, dead, loosed;

    // Everybody but the host: where it is said to be.
    Vector3 toldAt, toldPace;
    float toldYaw, toldSince;

    // Host only.
    Mind mind;
    Player prey;
    float mindTime, rest, fall, turnPace, side = 1f, held, telling; // held: for how long something has been in its way
    Vector3 pace, pacePush, shove, leapFrom, leapTo;
    bool flying;

    int pack; // those with the same number wake together
    Vector3 home;
    float seat;

    static int Attackers
    {
        get
        {
            int busy = 0;
            foreach (Foe foe in All) if (foe is Stray { mind: Mind.Attack }) busy++;
            return busy;
        }
    }

    /// The same on every machine, right after it has been made. number: which of the pack it is. fire: which pack.
    public void Prepare(int seed, int tier, int players, int number, int fire, StrayKind kind, CoatKind covers, Vector3 at, float yaw)
    {
        Genome = StrayGenome.Create(seed, tier, kind);
        blow = Genome.Attack;
        coat = covers;
        pack = fire;
        Position = home = toldAt = at;
        Yaw = seat = toldYaw = yaw;
        health = Genome.MaxHealth * (1f + 0.5f * (players - 1));
        ails.Limit = Elements.StrayHolds * (1f + 0.5f * (players - 1));
        rest = 0.8f + 0.9f * number;
        side = number % 2 == 0 ? 1f : -1f;
        CollisionLayer = 0; // men are pushed out of its way by hand, see Player and MakeRoom
        CollisionMask = Floor.Layer | Floor.Fence;
        FloorSnapLength = 0.3f;
        float height = Mathf.Max(2f * Radius, Genome.Size * Genome.Kind switch { StrayKind.Sexton => 1.7f, StrayKind.Pilgrim => 0.7f, _ => 0.95f });
        AddChild(new CollisionShape3D { Shape = new CapsuleShape3D { Radius = Radius, Height = height }, Position = Vector3.Up * (height * 0.5f + 0.03f) });
    }

    public override void _Ready()
    {
        AddChild(Rig = new StrayRig());
        Rig.Build(Genome, coat, GlobalPosition, Yaw);
        Rig.Swept = Judge;
        AddChild(aura = new Aura());
    }

    public override void _Process(double delta)
    {
        float dt = Clock.Delta;
        if (dt <= 0f || !Stirs(!awake && !dead, ref dt)) return;
        if (Multiplayer.IsServer()) { Think(dt); Tell(dt); }
        else if (!dead) Follow(dt);
        Rig.Dozes = !awake;
        if (showing) ShowAttack(dt);
        Rig.Step(dt, GlobalPosition, Yaw);
        aura.Ailing = dead ? 0 : Ailing;
        aura.Step(dt, Rig, new Edge(Rig.Middle, Rig.Middle), Genome.Size, !dead);
        if (!dead) Meadow.Press(GlobalPosition, Radius * 1.5f, Velocity);
    }

    // ---------- every machine ----------

    void Tell(float dt)
    {
        if (dead || (telling += dt) < (awake ? Told : ToldAsleep) || Multiplayer.GetPeers().Length == 0) return;
        telling = 0f;
        Rpc(MethodName.StateRpc, GlobalPosition, Yaw, health, awake, Ailing);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered)]
    void StateRpc(Vector3 at, float yaw, float left, bool up, int ailing)
    {
        if (toldSince > 0.001f) toldPace = Mathx.Clamp((at - toldAt) / Mathf.Max(toldSince, Told * 0.5f), 30f);
        toldAt = at;
        toldYaw = yaw;
        toldSince = 0f;
        health = Mathf.Max(left, 0.01f); // that it is dead it hears by itself
        awake = up;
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

    void ShowAttack(float dt)
    {
        float before = shownTime;
        shownTime += dt;
        if (before < blow.Windup && shownTime >= blow.Windup)
        {
            if (Genome.Of(act)?.Shoots == true) { }
            else if (act == StrayAct.Stab || Genome.Of(act) != null) Sfx.Play(Sound.HeavySwing, GlobalPosition, 0.6f, 1.05f);
            else Sfx.Play(Sound.Swing, GlobalPosition, act == StrayAct.Snap ? 0.35f : 0.5f, act is StrayAct.Snap or StrayAct.Dart ? 1.6f : 1.3f);
        }
        if (shownTime >= blow.Duration) showing = false;
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void AttackRpc(int which)
    {
        act = (StrayAct)which;
        blow = Genome.Blow(act);
        shownTime = 0f;
        showing = true;
        judged = false;
        Rig.Attack(act);
        Sfx.Play(Sound.Growl, GlobalPosition, act == StrayAct.Snap ? 0.3f : 0.45f, Voice / Genome.Size);
    }

    /// How high it growls. One hears which of them is about to do something, also behind one's back.
    float Voice => Genome.Kind switch { StrayKind.Wolf => 1.25f, StrayKind.Pilgrim => 2.3f, StrayKind.Sexton => 0.75f, _ => 1.75f };

    void Judge(BladeTrace what, float thickness)
    {
        Player me = Player.Local;
        if (judged || !showing || !IsAlive || me == null || !what.Touches(me.Flesh.Parts, thickness, out Vector3 at)) return;
        if (!Lands(me, blow, Genome.Cuts(act), at, out bool blood)) return;
        judged = true;
        if (blood) Rig.Freeze(0.05f);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void DieRpc(Vector3 push)
    {
        dead = true;
        showing = false;
        health = 0f;
        Rig.Fall(push);
        Sfx.Play(Sound.Gore, GlobalPosition, 0.6f, 1.2f);
        Sfx.Play(Sound.Death, GlobalPosition, 0.4f, (Voice + 0.05f) / Genome.Size);
    }

    public override void Flinch(Vector3 from, Vector3 at, bool heavy, Vector3 way)
    {
        Vector3 away = (GlobalPosition - from).Flat().Normalized();
        Rig.Flinch(away, heavy ? 1.5f : 1f);
        Blood.Burst(at, way * 1.2f - away * 0.8f, heavy ? 0.55f : 0.35f);
    }

    // ---------- host ----------

    protected override void Suffer(float damage, bool heavy, Spot spot, Vector3 from, Vector3 at, int by)
    {
        Wake();
        ShowHit(from, at, heavy, by);
        Vector3 away = (GlobalPosition - from).Flat().Normalized();
        Lose(damage, at, by);
        if (health <= 0f)
        {
            Rpc(MethodName.DieRpc, away * (heavy ? 5f : 3.4f));
            Enter(Mind.Dead);
            foreach (Foe foe in All)
                if (foe is Stray other && other.pack == pack && other.IsAlive) return;
            Director.Instance.PackFell();
            return;
        }
        // It weighs little: every blow throws it back, and out of whatever it was about to do. Only in mid leap it flies on.
        if (mind == Mind.Attack && mindTime >= blow.Windup) return;
        if (Genome.Stubborn && !heavy)
        {
            shove = away * 1.6f;
            return;
        }
        if (mind == Mind.Attack) Rpc(MethodName.CalmRpc);
        shove = away * (heavy ? 8f : 5f);
        rest = Mathf.Max(rest, 0.7f);
        Enter(Mind.Reel);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void CalmRpc()
    {
        showing = false;
        Rig.Calm();
    }

    void Enter(Mind next)
    {
        mind = next;
        mindTime = 0f;
    }

    /// One of them hears something, and all of them are up.
    void Wake()
    {
        foreach (Foe foe in All)
            if (foe is Stray other && other.pack == pack && other.IsAlive && !other.awake)
            {
                other.awake = true;
                other.Enter(Mind.Stalk);
            }
    }

    void Doze(float dt)
    {
        if (!IsOnFloor() || fall < -2.5f)
        {
            fall = IsOnFloor() ? -2f : fall - 25f * dt;
            Velocity = Vector3.Up * fall;
            MoveAndSlide();
        }
        else Velocity = Vector3.Zero;
        foreach (Player p in Player.All)
            if (!p.IsDown && (p.GlobalPosition - GlobalPosition).LengthSquared() < Hears * Hears) { Wake(); return; }
    }

    /// They have got away: back to the fire. If the way is barred it lies down where it is.
    Vector3 Return(float dt)
    {
        Vector3 back = (home - GlobalPosition).Flat();
        if (back.Length() > 0.8f && mindTime < 25f)
        {
            Vector3 way = Past(back.Normalized(), back.Length());
            Turn(way, 420f, dt);
            return way * (Genome.Speed * 0.8f);
        }
        Turn(Mathx.Way(seat), 200f, dt);
        if (mindTime < 1f || Mathf.Abs(Mathx.DeltaAngle(Yaw, seat)) > 5f && mindTime < 27f) return Vector3.Zero;
        awake = false;
        Enter(Mind.Doze);
        return Vector3.Zero;
    }

    void Think(float dt)
    {
        mindTime += dt;
        if (mind == Mind.Doze) { Doze(dt); return; }
        if (mind == Mind.Dead)
        {
            if (mindTime > LiesFor) QueueFree();
            return;
        }
        Ail(dt);
        rest -= dt;
        shove *= Mathf.Exp(-7f * dt);
        if (!IsInstanceValid(prey) || prey.IsDown || mind == Mind.Stalk && !Reaches(prey)) prey = ChoosePrey();
        Vector3 to = prey != null ? prey.GlobalPosition - GlobalPosition : Ahead;
        float above = prey != null ? to.Y : 0f;
        to.Y = 0f;
        float distance = to.Length();
        Vector3 toward = distance > 0.01f ? to / distance : Ahead;
        Vector3 velocity = Vector3.Zero;

        switch (mind)
        {
            case Mind.Stalk when prey == null:
                velocity = Return(dt);
                break;

            case Mind.Stalk:
                mindTime = 0f; // it only counts while nobody is there
                velocity = Genome.Kind switch
                {
                    StrayKind.Wolf => Circle(toward, distance, dt),
                    StrayKind.Pilgrim => Creep(toward, distance),
                    StrayKind.Sexton => March(toward, distance),
                    _ => Stalk(toward, distance)
                };
                // A wolf runs where it looks. A pilgrim crawls sideways and never takes its eyes off anybody.
                bool ahead = Genome.Kind switch { StrayKind.Wolf => velocity.Length() > 1.6f, StrayKind.Pilgrim => distance > 10f, _ => distance > 6f };
                Turn(ahead && velocity.LengthSquared() > 0.1f ? velocity.Normalized() : toward, Genome.Kind == StrayKind.Sexton ? 170f : 420f, dt);
                if (rest <= (Genome.Kind == StrayKind.Pilgrim && Seen(toward) ? -2.4f : 0f) && Attackers < MostAttackers && Choose(toward, distance, above, out StrayAct next)) StartAttack(next);
                break;

            case Mind.Reel:
                if (mindTime > 0.38f) Enter(Mind.Stalk);
                break;

            case Mind.Attack:
                if (mindTime < blow.Windup * 0.8f) Turn(toward, act == StrayAct.Stab ? 150f : 300f, dt);
                if (act == StrayAct.Leap && mindTime >= blow.Windup && mindTime < blow.Windup + blow.Active) { Leap((mindTime - blow.Windup) / blow.Active); return; }
                if (flying) { GlobalPosition = leapTo; flying = false; fall = 0f; }
                // Whoever strikes where he stands steps in with it. The others throw their whole body forward.
                if (Genome.Of(act) is StrayBlow learnt)
                {
                    float runs = Mathf.Min(0.12f + 0.07f * blow.Lunge, blow.Windup * 0.5f);
                    velocity = Ahead * blow.LungeSpeed(mindTime - blow.Windup + runs, runs + blow.Active);
                    if (learnt.Shoots && !loosed && mindTime >= blow.Windup) Loose(distance, above);
                }
                else if (act is StrayAct.Slam or StrayAct.Snap or StrayAct.Stab) velocity = Ahead * blow.LungeSpeed(mindTime - blow.Windup + 0.12f, blow.Active + 0.14f);
                else if (act is StrayAct.Charge or StrayAct.Dart) velocity = Ahead * blow.LungeSpeed(mindTime - blow.Windup, blow.Active);
                if (act == StrayAct.Leap && mindTime < blow.Windup && mindTime + dt >= blow.Windup) Aim(distance, above);
                if (mindTime >= blow.Duration)
                {
                    rest = Genome.Kind switch
                    {
                        StrayKind.Wolf => act == StrayAct.Snap ? Chance.Range(0.9f, 1.8f) : Chance.Range(1.7f, 3.4f),
                        StrayKind.Pilgrim => Chance.Range(1.5f, 3f),
                        StrayKind.Sexton => Chance.Range(0.5f, 1.3f),
                        _ => Chance.Range(1.1f, 2.6f)
                    };
                    if (Genome.Of(act)?.Shoots == true) rest += 1.2f;
                    side = -side;
                    prey = ChoosePrey();
                    Enter(Mind.Stalk);
                }
                break;
        }

        if (Chilled) velocity *= Elements.Slow;
        if (Rooted) velocity = pace = pacePush = shove = Vector3.Zero;
        fall = IsOnFloor() ? -2f : fall - 25f * dt;
        if (mind == Mind.Attack && velocity != Vector3.Zero) { pace = velocity; pacePush = Vector3.Zero; }
        else pace = Mathx.Damp(pace, velocity, ref pacePush, 0.12f, dt);
        Velocity = pace + shove + Vector3.Up * fall;
        Stepper.Go(this, 0.3f, dt);
        MakeRoom();
    }

    /// Around whatever stands in the way.
    Vector3 Past(Vector3 straight, float distance) => Pillars.Around(GlobalPosition, straight, distance, Radius);

    /// Towards the prey, then around it at a jump's distance, away from the others.
    Vector3 Stalk(Vector3 toward, float distance)
    {
        float ring = Genome.Slams && rest <= 0f ? 1.5f : 3.1f;
        Vector3 way = distance > ring + 1.2f ? Past(toward, distance) : toward * Mathf.Clamp((distance - ring) * 1.2f, -0.8f, 1f);
        if (distance < ring + 2.5f) way += Mathx.Cross(Vector3.Up, toward) * (side * 0.45f);
        return Mathx.Clamp(way + Apart(1.9f), 1f) * (Genome.Speed * (distance > 9f ? 1.35f : 1f));
    }

    /// Away from the others, the closer they are.
    Vector3 Apart(float wide)
    {
        Vector3 way = Vector3.Zero;
        foreach (Foe foe in All)
        {
            if (foe == this || foe is not Stray || !foe.IsAlive) continue;
            Vector3 apart = (GlobalPosition - foe.GlobalPosition).Flat();
            float gap = apart.Length();
            if (gap > 0.01f && gap < wide) way += apart / gap * (wide - gap);
        }
        return way;
    }

    /// The wolf: around its prey at a run, out of reach, until it comes through. Where something bars its way it turns about.
    Vector3 Circle(Vector3 toward, float distance, float dt)
    {
        const float Ring = 5.4f;
        if (distance > Ring + 3f) return Mathx.Clamp(Past(toward, distance) + Apart(1.6f), 1f) * Genome.Speed;
        Vector3 around = Mathx.Cross(Vector3.Up, toward) * side;
        Vector3 way = Past(around, 2.5f) + toward * Mathf.Clamp((distance - Ring) * 0.55f, -1.3f, 0.9f);
        held = GetRealVelocity().Flat().Length() < 0.3f * pace.Length() && pace.Length() > 1f ? held + dt : 0f;
        if (held > 0.35f) { side = -side; held = 0f; }
        return Mathx.Clamp(way + Apart(1.6f), 1f) * (Genome.Speed * (distance < 3f ? 0.95f : 0.62f));
    }

    /// The pilgrim: behind its prey's back, in a wide bow. Whoever looks at it sees it slow down.
    Vector3 Creep(Vector3 toward, float distance)
    {
        const float Ring = 3f;
        if (distance > 9f) return Mathx.Clamp(Past(toward, distance) + Apart(1.6f), 1f) * (Genome.Speed * 1.3f);
        float left = Mathx.SignedAngle(-toward, -prey.Ahead, Vector3.Up);
        Vector3 around = Mathx.Cross(Vector3.Up, -toward) * Mathf.Clamp(left / 35f, -1f, 1f);
        // Not through its prey: only behind it does it come close.
        float ring = Mathx.Lerp(Ring, Ring + 2f, Mathx.Inverse(50f, 130f, Mathf.Abs(left)));
        if (around.LengthSquared() > 0.01f) around = Past(around.Normalized(), 2f) * around.Length();
        Vector3 way = around + toward * Mathf.Clamp((distance - ring) * 0.8f, -0.8f, 0.8f);
        return Mathx.Clamp(way + Apart(1.7f), 1f) * (Genome.Speed * (Seen(toward) ? 0.5f : 1f));
    }

    /// The sexton: straight on.
    Vector3 March(Vector3 toward, float distance)
    {
        if (distance < 1.5f * Genome.Size) return Vector3.Zero;
        return Mathx.Clamp(Past(toward, distance) + Apart(1.3f) * 0.5f, 1f) * (Genome.Speed * (distance > 12f ? 1.4f : 1f));
    }

    /// Its prey has turned towards it.
    bool Seen(Vector3 toward) => prey != null && Mathx.Dot(prey.Ahead, -toward) > 0.45f;

    /// The first of all it can do that would reach its prey from here.
    bool Choose(Vector3 toward, float distance, float above, out StrayAct next)
    {
        // Whoever carries something mostly uses it, and not always in the same way.
        int learnt = Genome.Learnt.Length, first = learnt > 0 ? Chance.Range(0, learnt) : 0, all = learnt + Genome.Acts.Length;
        bool own = learnt == 0 || Chance.Value < 0.3f;
        for (int i = 0; i < all; i++)
        {
            int at = own ? i - Genome.Acts.Length : i;
            StrayAct one = at < 0 ? Genome.Acts[i] : at < learnt ? (StrayAct)((int)StrayAct.Armed + (first + at) % learnt) : Genome.Acts[at - learnt];
            next = one;
            (float least, float most) = Genome.Reach(one);
            if (distance < least || distance >= most || above >= StrayGenome.Climbs(one)) continue;
            if (Rooted && one is (StrayAct.Leap or StrayAct.Charge or StrayAct.Dart)) continue;
            if ((one is StrayAct.Charge or StrayAct.Dart || Genome.Of(one) is { } weapon && (weapon.Shoots || weapon.Def.Lunge > 2f)) && Barred(toward * distance + Vector3.Up * above)) continue;
            return true;
        }
        next = default;
        return false;
    }

    /// A wall is between them, or it would run its head against it.
    bool Barred(Vector3 way) => Free(GlobalPosition + Vector3.Up * 0.75f, way, 0.25f) < way.Length() - 0.01f;

    // Metres per second, and per second squared: slow enough to see it coming.
    const float ArrowSpeed = 26f, ArrowDrop = 5f;

    void Loose(float distance, float above)
    {
        loosed = true;
        Vector3 from = Rig.ArrowFrom, middle = GlobalPosition + Vector3.Up * 1.2f;
        if (Floor.Ray(middle, from, out _)) from = middle;
        float seconds = Mathf.Max(distance, 1f) / ArrowSpeed, rise = GlobalPosition.Y + above + 1.1f - from.Y;
        Rpc(MethodName.LooseRpc, from, Ahead * ArrowSpeed + Vector3.Up * (rise / seconds + 0.5f * ArrowDrop * seconds));
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void LooseRpc(Vector3 from, Vector3 velocity)
    {
        Sfx.Play(Sound.Loose, from, 0.65f);
        AttackDef def = blow;
        bool Meets(BladeTrace trace)
        {
            Player me = Player.Local;
            if (me == null || me.IsDown || !trace.Touches(me.Flesh.Parts, 0.07f, out Vector3 at)) return false;
            return me.TakeBlow(def, true, from, at, Element.None, 0f) || !me.IsRolling && me.Action != PlayerAction.Ultimate;
        }
        Arrow.Shoot(WeaponType.Called(Genome.Weapon.ToString()).Shot, from, from, velocity, Element.None, false, null, Meets, false, ArrowDrop);
    }

    void StartAttack(StrayAct which)
    {
        loosed = false;
        act = which;
        blow = Genome.Blow(which);
        Enter(Mind.Attack);
        Rpc(MethodName.AttackRpc, (int)which);
    }

    /// At the last moment before it jumps: where to. It cannot change its mind in the air.
    void Aim(float distance, float above)
    {
        leapFrom = GlobalPosition;
        float far = Mathf.Clamp(distance + 0.5f, 1.9f, Genome.Jump);
        // Straight ahead, not at whoever has already stepped aside.
        if (above < 0.7f)
        {
            float free = Free(leapFrom + Vector3.Up * 0.6f, Ahead * far, Radius * 0.8f);
            if (free < far - 0.01f) far = Mathf.Max(0.3f, free - 0.1f);
        }
        leapTo = leapFrom + Ahead * far + Vector3.Up * Mathf.Max(0f, above);
        if (Floor.Ray(leapTo + Vector3.Up * 0.8f, leapTo + Vector3.Down * 5.2f, out Vector3 ground)) leapTo = ground + Vector3.Up * 0.04f;
    }

    void Leap(float air)
    {
        flying = true;
        pace = pacePush = shove = Vector3.Zero;
        Vector3 before = GlobalPosition;
        GlobalPosition = leapFrom.Lerp(leapTo, air) + Vector3.Up * StrayGenome.Arc(leapFrom.DistanceTo(leapTo), air);
        Velocity = (GlobalPosition - before) / Clock.Delta;
    }

    bool Reaches(Player p) => (p.GlobalPosition - home).LengthSquared() < Follows * Follows;

    Player ChoosePrey()
    {
        Player best = null;
        float bestScore = float.MaxValue;
        foreach (Player p in Player.All)
        {
            if (p.IsDown || !Reaches(p)) continue;
            float score = p.GlobalPosition.DistanceTo(GlobalPosition) + Chance.Range(0f, 6f);
            if (score >= bestScore) continue;
            bestScore = score;
            best = p;
        }
        return best;
    }

    void Turn(Vector3 direction, float most, float dt) => Yaw = Mathx.DampAngle(Yaw, Mathx.YawOf(direction), ref turnPace, 0.09f, dt, most);
}
