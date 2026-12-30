using System;
using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// A human in armour. He has the skeleton, the clips and the weapons of the players, see HeroRig, but fights at his own calm pace:
/// one of them comes forward while the others wait and circle, and between two blows there is always a breath.
/// Host and machines share the work as with the Warlord: every machine judges the blows against its own player.
public sealed partial class Soldier : Foe
{
    enum Mind : byte { Watch, Stalk, Attack, Reel, Dead }

    const float LiesFor = 9f;
    const float Hears = 15f, Follows = 45f; // metres: what alarms him, and how far from his fire he fights
    const float Pause = 1f; // seconds between the end of a blow and the next one of anybody in his patrol
    const float Shielded = 65f; // degrees to each side of where he looks
    const float ReelTime = 0.85f;
    const float Told = 1f / 30f, ToldAtRest = 0.5f; // seconds between two messages about where he is

    /// What they wear until they have armour of their own, unless they are dolls, see Cast.
    public static readonly string[] Armour = { "Head11", "Chest03", "Shoulders03", "Arms03", "Hips03", "Legs03" };
    static readonly Color dull = new(0.55f, 0.5f, 0.42f);

    public SoldierGenome Genome { get; private set; }
    public HeroRig Rig { get; private set; }
    public override bool IsAlive => health > 0f && !dead;
    public override bool Hunts => awake;
    public override float Radius => 0.35f;
    public override IReadOnlyList<Capsule> Flesh => Rig.Flesh.Parts;
    public override Vector3 Aim(Spot spot) => Rig.Flesh.Middle(spot);
    public override IHitStop Struck => Rig;
    public override Figure Body => Rig.Body;
    protected override float Vigour { get => health; set => health = value; }
    protected override float Whole => Genome.MaxHealth;
    protected override float Frail => Elements.StrayShare;

    // Every machine: the blow being shown.
    SoldierBlow blow;
    ArmourVoice armour;
    Aura aura;
    float health = 1f, shownTime;
    bool showing, judged, awake, guards, dead;
    int aimsAt; // the number of that player's machine. 0: nobody

    // Everybody but the host: where he is said to be.
    Vector3 toldAt, toldPace;
    float toldYaw, toldSince;

    // Host only.
    Mind mind;
    Player prey;
    float mindTime, rest, fall, turnPace, side = 1f, shaken, endedAt = -9f, telling;
    bool loosed, follows;
    Vector3 pace, pacePush, shove;
    int patrol; // those with the same number belong together
    Vector3 home;
    float post;

    /// The same on every machine, right after he has been made. number: which of the patrol he is. fire: which patrol.
    public void Prepare(int seed, int tier, int players, int number, int fire, WeaponKind weapon, Vector3 at, float yaw)
    {
        Genome = SoldierGenome.Create(seed, tier, weapon);
        patrol = fire;
        Position = home = toldAt = at;
        Yaw = post = toldYaw = yaw;
        health = Genome.MaxHealth * (1f + 0.5f * (players - 1));
        ails.Limit = Elements.StrayHolds * 1.5f * (1f + 0.5f * (players - 1));
        rest = 1f + 1.2f * number;
        side = number % 2 == 0 ? 1f : -1f;
    }

    public override void _Ready()
    {
        Rig = GetNode<HeroRig>("Rig");
        var kind = (PlayerClass)GD.Load<PlayerClass>("res://Data/Classes/Wanderer.tres").Duplicate();
        kind.Weapon = Genome.Holds >= WeaponKind.Cleaver ? WeaponType.OfFoes(Genome.Holds.ToString()) : WeaponType.Called(Genome.Holds.ToString());
        Look look = Wardrobe.Of(Cast.Wears);
        Rig.Build(kind, dull, GlobalPosition, Yaw, look);
        Rig.Swept = Judge;
        Measure();
        armour = Rig.Voice(false);
        armour.Dress(Wardrobe.Worn(look));
        AddChild(aura = new Aura());
    }

    public override void _ExitTree()
    {
        base._ExitTree();
        Rig?.PutAway();
    }

    /// How far what he has learnt reaches is seen from the movement.
    void Measure()
    {
        if (Genome.Blows[0].Learnt == null) return;
        Rig.Learn(Array.ConvertAll(Genome.Blows, b => b.Learnt.Way.Clip));
        for (int i = 0; i < Genome.Blows.Length; i++)
        {
            SoldierBlow b = Genome.Blows[i];
            float far = Rig.Meets(b.Learnt, 0f);
            if (far <= 0f) far = Rig.Type.Tip + 0.6f;
            Genome.Blows[i] = new SoldierBlow(b.Learnt, b.Def, b.Cuts, b.Next, b.Def.Lunge > 2.5f ? far + 0.4f : 0f, far + 0.2f + 0.8f * b.Def.Lunge);
        }
    }

    public override void _Process(double delta)
    {
        float dt = Clock.Delta;
        if (dt <= 0f || !Stirs(!awake && !dead, ref dt)) return;
        if (Multiplayer.IsServer()) { Think(dt); Tell(dt); }
        else if (!dead) Follow(dt);
        Rig.SetBlocking(guards && !dead);
        if (Genome.Shoots) Rig.AimWay = Sight();
        if (showing) ShowBlow(dt);
        Rig.Step(dt, GlobalPosition, Yaw);
        Rig.StepSecond(dt);
        if (!dead) armour.Step(dt, GlobalPosition);
        aura.Ailing = dead ? 0 : Ailing;
        aura.Step(dt, Rig.Flesh, new Edge(Rig.Flesh.Middle(Spot.Body), Rig.Flesh.Middle(Spot.Body)), 1f, !dead);
        if (!dead) Meadow.Press(GlobalPosition, Radius * 1.5f, Velocity);
    }

    // ---------- every machine ----------

    void Tell(float dt)
    {
        if (dead || (telling += dt) < (awake ? Told : ToldAtRest) || Multiplayer.GetPeers().Length == 0) return;
        telling = 0f;
        Rpc(MethodName.StateRpc, GlobalPosition, Yaw, health, awake, guards, aimsAt, Ailing);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered)]
    void StateRpc(Vector3 at, float yaw, float left, bool up, bool covers, int aims, int ailing)
    {
        if (toldSince > 0.001f) toldPace = Mathx.Clamp((at - toldAt) / Mathf.Max(toldSince, Told * 0.5f), 30f);
        toldAt = at;
        toldYaw = yaw;
        toldSince = 0f;
        health = Mathf.Max(left, 0.01f); // that he is dead he hears by himself
        (awake, guards, aimsAt, Ailing) = (up, covers, aims, ailing);
    }

    void Follow(float dt)
    {
        toldSince += dt;
        Vector3 goal = toldAt + toldPace * Mathf.Min(toldSince, 0.12f), before = GlobalPosition;
        GlobalPosition = before.DistanceTo(goal) > 6f ? goal : Mathx.Lerp(before, goal, Mathx.Fade(18f, dt));
        Velocity = (GlobalPosition - before) / dt;
        Yaw = Mathx.LerpAngle(Yaw, toldYaw, Mathx.Fade(18f, dt));
    }

    void ShowBlow(float dt)
    {
        float before = shownTime;
        shownTime += dt;
        if (!blow.Shoots && before < blow.Def.Windup && shownTime >= blow.Def.Windup)
            Sfx.Play(blow.Def.Heavy ? Sound.HeavySwing : Sound.Swing, GlobalPosition, 0.5f, Rig.Type.Pitch * 0.92f);
        if (shownTime < blow.Def.Duration) return;
        showing = false;
        armour.Begin(PlayerAction.Free, false);
        if (!blow.Shoots) return;
        Rig.Rest();
        if (Genome.Reload <= 0f) return;
        Rig.Reload(Genome.Reload);
        Sfx.Play(Sound.Draw, GlobalPosition, 0.4f, 0.8f);
    }

    /// Straight ahead of him, as high as whoever he aims at.
    Vector3 Sight()
    {
        foreach (Player p in Player.All)
        {
            if (p.Peer != aimsAt) continue;
            Vector3 to = p.GlobalPosition + Vector3.Up * 1.1f - (GlobalPosition + Vector3.Up * 1.53f);
            return (Ahead + Vector3.Up * Mathf.Clamp(to.Y / Mathf.Max(to.Flat().Length(), 1f), -1f, 1f)).Normalized();
        }
        return Ahead;
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void AttackRpc(int which)
    {
        blow = Genome.Blows[which];
        shownTime = 0f;
        showing = true;
        judged = false;
        armour.Begin(blow.Move, blow.Def.Heavy);
        if (!blow.Shoots) { Rig.Attack(blow.Shown ?? Rig.Type.Show(blow.Move), blow.Def); return; }
        Rig.Draw(blow.Def.Windup * 0.25f, blow.Def.Windup * 0.45f);
        Sfx.Play(Sound.Draw, GlobalPosition, 0.6f);
    }

    void Judge(BladeTrace blade)
    {
        Player me = Player.Local;
        if (judged || !showing || !IsAlive || me == null || !blade.Touches(me.Flesh.Parts, Rig.Type.Thickness, out Vector3 at)) return;
        if (!Lands(me, blow.Def, blow.Cuts, at, out bool blood)) return;
        judged = true;
        if (blood) Rig.Freeze(blow.Def.Heavy ? 0.08f : 0.05f);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void LooseRpc(Vector3 from, Vector3 velocity)
    {
        Rig.Loose();
        Sfx.Play(Sound.Loose, from, 0.65f);
        AttackDef def = blow.Def;
        // He may be dead before it arrives, so it knows everything itself.
        bool Meets(BladeTrace trace)
        {
            Player me = Player.Local;
            if (me == null || me.IsDown || !trace.Touches(me.Flesh.Parts, 0.07f, out Vector3 at)) return false;
            return me.TakeBlow(def, true, from, at, Element.None, 0f) || !me.IsRolling && me.Action != PlayerAction.Ultimate;
        }
        Arrow.Shoot(Rig.Type.Shot, from, from, velocity, Element.None, false, null, Meets, false, Genome.ArrowDrop);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void StaggerRpc(Vector3 away, bool heavy)
    {
        showing = false;
        armour.Begin(PlayerAction.Free, false);
        Rig.Stagger(away, heavy, ReelTime);
        Sfx.Play(Sound.Hurt, GlobalPosition, 0.45f, 0.8f);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void DieRpc(Vector3 push, bool cut)
    {
        dead = true;
        showing = false;
        health = 0f;
        armour.Begin(PlayerAction.Down, false);
        Rig.Fall(push, cut);
        Sfx.Play(Sound.Down, GlobalPosition, 0.8f, 0.95f);
        Sfx.Play(Sound.Hurt, GlobalPosition, 0.5f, 0.7f);
    }

    /// His shield is up, and that comes from in front of him.
    bool Covered(Vector3 from) => guards && Mathx.Angle(Ahead, (from - GlobalPosition).Flat()) < Shielded;

    public override void Flinch(Vector3 from, Vector3 at, bool heavy, Vector3 way)
    {
        Vector3 away = (GlobalPosition - from).Flat().Normalized();
        if (Covered(from))
        {
            Rig.Flinch(away, heavy ? 16f : 7f);
            Sparks.Burst(at, -away, heavy ? 0.8f : 0.45f);
            Sfx.Play(Sound.Block, at, 0.7f);
            return;
        }
        Rig.Flinch(away, heavy ? 26f : 13f);
        Sparks.Burst(at, -way, heavy ? 0.35f : 0.2f); // through the plate
        Blood.Burst(at, way * 1.2f - away * 0.8f, heavy ? 0.45f : 0.28f);
    }

    // ---------- host ----------

    protected override void Suffer(float damage, bool heavy, Spot spot, Vector3 from, Vector3 at, int by)
    {
        Alarm();
        ShowHit(from, at, heavy, by);
        Vector3 away = (GlobalPosition - from).Flat().Normalized();
        bool covered = Covered(from);
        if (covered) damage *= heavy ? 0.4f : 0.12f;
        Lose(damage, at, by);
        if (health <= 0f)
        {
            Rpc(MethodName.DieRpc, away * ((heavy ? 4f : 2.6f) * Mathf.Min(struckBy.Jolt, 1.6f)), !struckBy.Blunt && Chance.Value < 0.35f);
            Enter(Mind.Dead);
            guards = false;
            foreach (Foe foe in All)
                if (foe is Soldier other && other.patrol == patrol && other.IsAlive) return;
            Director.Instance.PackFell();
            return;
        }
        shove = away * (heavy ? 3f : 1.1f);
        if (mind == Mind.Reel) return; // one can keep at him, but not hold him there for ever
        // A shield takes the weight out of light blows, never out of heavy ones.
        shaken += (heavy ? 2.2f : covered ? 0.5f : 1f) * struckBy.Jolt;
        if (shaken < Genome.Balance + (mind == Mind.Attack ? 1f : 0f)) return;
        shaken = 0f;
        shove = away * (heavy ? 4.5f : 3f);
        rest = Mathf.Max(rest, 1.2f);
        Enter(Mind.Reel);
        guards = false;
        Rpc(MethodName.StaggerRpc, away, heavy);
    }

    void Enter(Mind next)
    {
        mind = next;
        mindTime = 0f;
    }

    /// One of them notices something, and all of them are at arms.
    void Alarm()
    {
        foreach (Foe foe in All)
            if (foe is Soldier other && other.patrol == patrol && other.IsAlive && !other.awake)
            {
                other.awake = true;
                other.Enter(Mind.Stalk);
            }
    }

    void Watch(float dt)
    {
        if (!IsOnFloor() || fall < -2.5f)
        {
            fall = IsOnFloor() ? -2f : fall - 25f * dt;
            Velocity = Vector3.Up * fall;
            MoveAndSlide();
        }
        else Velocity = Vector3.Zero;
        foreach (Player p in Player.All)
            if (!p.IsDown && (p.GlobalPosition - GlobalPosition).LengthSquared() < Hears * Hears) { Alarm(); return; }
    }

    void Think(float dt)
    {
        mindTime += dt;
        if (mind == Mind.Watch) { Watch(dt); return; }
        if (mind == Mind.Dead)
        {
            if (mindTime > LiesFor) QueueFree();
            return;
        }
        Ail(dt);
        rest -= dt;
        shaken = Mathf.Max(0f, shaken - 0.45f * dt);
        shove *= Mathf.Exp(-6f * dt);
        if (!IsInstanceValid(prey) || prey.IsDown || mind == Mind.Stalk && !Reaches(prey)) prey = ChoosePrey();
        aimsAt = prey?.Peer ?? 0;
        Vector3 to = prey != null ? prey.GlobalPosition - GlobalPosition : Ahead;
        float above = prey != null ? to.Y : 0f;
        to.Y = 0f;
        float distance = to.Length();
        Vector3 toward = distance > 0.01f ? to / distance : Ahead, velocity = Vector3.Zero;
        bool covers = false;

        switch (mind)
        {
            case Mind.Stalk when prey == null:
                velocity = Return(dt);
                break;

            case Mind.Stalk:
                mindTime = 0f; // it only counts while nobody is there
                bool turn = MyTurn();
                velocity = Genome.Shoots ? Keep(toward, distance, above) : Close(toward, distance, turn);
                bool runs = velocity.Length() > Genome.Walk * 1.4f;
                Turn(runs ? velocity.Normalized() : toward, runs ? 260f : 200f, dt);
                covers = Genome.Guards && distance < 7f && Clock.Now - endedAt > 0.5f;
                if (turn && Choose(toward, distance, above, out int next)) StartAttack(next);
                break;

            case Mind.Reel:
                if (mindTime > ReelTime) Enter(Mind.Stalk);
                break;

            case Mind.Attack:
                AttackDef def = blow.Def;
                if (mindTime < def.Windup * (blow.Shoots ? 0.9f : 0.7f)) Turn(toward, blow.Shoots ? 170f : 140f, dt);
                // He steps in with the blow, but not through anybody.
                if (!blow.Shoots && distance > 0.95f) velocity = Ahead * def.LungeSpeed(mindTime - def.Windup + 0.2f, def.Active + 0.24f);
                if (blow.Shoots && !loosed && mindTime >= def.Windup) { loosed = true; Loose(distance, above); }
                if (follows && mindTime > def.Windup + def.Active + 0.2f * def.Recovery)
                {
                    follows = false;
                    int second = blow.Next >= 0 ? blow.Next : Array.FindIndex(Genome.Blows, b => b.Follows);
                    if (second >= 0 && distance < Genome.Blows[second].Most) { StartAttack(second); break; }
                }
                if (mindTime < def.Duration) break;
                endedAt = Clock.Now;
                rest = Genome.Reload + (Genome.Shoots ? Chance.Range(1.2f, 2.4f) : Chance.Range(1.6f, 3.2f));
                side = -side;
                prey = ChoosePrey();
                Enter(Mind.Stalk);
                break;
        }

        guards = covers;
        if (Chilled) velocity *= Elements.Slow;
        if (Rooted) velocity = pace = pacePush = shove = Vector3.Zero;
        fall = IsOnFloor() ? -2f : fall - 25f * dt;
        pace = Mathx.Damp(pace, velocity, ref pacePush, mind == Mind.Attack ? 0.06f : 0.22f, dt);
        Velocity = pace + shove + Vector3.Up * fall;
        Stepper.Go(this, 0.3f, dt);
        MakeRoom();
    }

    /// Around whatever stands in the way.
    Vector3 Past(Vector3 straight, float distance) => Pillars.Around(GlobalPosition, straight, distance, Radius);

    /// With sword, club or morning star: up to his prey if it is his turn, otherwise around it with the weapon ready.
    Vector3 Close(Vector3 toward, float distance, bool turn)
    {
        if (distance > 7f) return Mathx.Clamp(Past(toward, distance) + Apart(2f), 1f) * Genome.Run;
        float ring = turn ? Genome.Blows[0].Most - 0.5f : 3.7f;
        Vector3 way = turn ? Past(toward, distance) * Mathf.Clamp(distance - ring, -0.5f, 1f)
            : toward * Mathf.Clamp((distance - ring) * 0.8f, -0.8f, 0.8f) + Mathx.Cross(Vector3.Up, toward) * (side * 0.5f);
        return Mathx.Clamp(way + Apart(2.2f), 1f) * (Genome.Walk * (turn ? 1.25f : 1f));
    }

    /// With bow or crossbow: where he can see his prey and it cannot reach him. He gives ground at a walk, so one can catch him.
    Vector3 Keep(Vector3 toward, float distance, float above)
    {
        if (distance > 15f || Barred(toward * distance + Vector3.Up * above))
            return Mathx.Clamp(Past(toward, distance) + Apart(2f), 1f) * (distance > 9f ? Genome.Run : Genome.Walk);
        Vector3 way = distance < 7f ? -toward : Mathx.Cross(Vector3.Up, toward) * (side * 0.45f);
        return Mathx.Clamp(way + Apart(2.5f), 1f) * Genome.Walk;
    }

    /// Away from the others, the closer they are.
    Vector3 Apart(float wide)
    {
        Vector3 way = Vector3.Zero;
        foreach (Foe foe in All)
        {
            if (foe == this || foe is not Soldier || !foe.IsAlive) continue;
            Vector3 apart = (GlobalPosition - foe.GlobalPosition).Flat();
            float gap = apart.Length();
            if (gap > 0.01f && gap < wide) way += apart / gap * (wide - gap);
        }
        return way;
    }

    /// They take turns: for every player one with a blade and one who shoots, and nobody right after somebody else.
    bool MyTurn()
    {
        if (rest > 0f) return false;
        int busy = 0;
        foreach (Foe foe in All)
        {
            if (foe == this || foe is not Soldier other || other.patrol != patrol || !other.IsAlive || other.Genome.Shoots != Genome.Shoots) continue;
            if (other.mind == Mind.Attack) busy++;
            else if (Clock.Now - other.endedAt < Pause) return false;
        }
        return busy < Mathf.Max(1, Player.All.Count);
    }

    /// Any of those that reach his prey from here.
    bool Choose(Vector3 toward, float distance, float above, out int next)
    {
        next = -1;
        int fits = 0;
        for (int i = 0; i < Genome.Blows.Length; i++)
        {
            SoldierBlow one = Genome.Blows[i];
            if (one.Follows || distance < one.Least || distance >= one.Most || Mathx.Angle(Ahead, toward) > 25f) continue;
            if (one.Shoots ? Barred(toward * distance + Vector3.Up * above) : Mathf.Abs(above) > 1.3f) continue;
            if (Chance.Range(0, ++fits) == 0) next = i;
        }
        return next >= 0;
    }

    /// Stone is between them.
    bool Barred(Vector3 way) => Floor.Ray(GlobalPosition + Vector3.Up * 1.5f, GlobalPosition + way + Vector3.Up * 1.2f, out _);

    void StartAttack(int which)
    {
        blow = Genome.Blows[which];
        loosed = false;
        // Some of his light blows are followed by a second one.
        follows = !blow.Follows && !blow.Shoots && !blow.Def.Heavy && Chance.Value < 0.35f;
        Enter(Mind.Attack);
        Rpc(MethodName.AttackRpc, which);
    }

    /// Straight ahead, not at whoever has already stepped aside. Only the height is right for the distance.
    void Loose(float distance, float above)
    {
        Vector3 from = Rig.ArrowFrom, middle = GlobalPosition + Vector3.Up * 1.5f;
        if (Floor.Ray(middle, from, out _)) from = middle;
        float seconds = Mathf.Max(distance, 1f) / Genome.ArrowSpeed, rise = GlobalPosition.Y + above + 1.1f - from.Y;
        Rpc(MethodName.LooseRpc, from, Ahead * Genome.ArrowSpeed + Vector3.Up * (rise / seconds + 0.5f * Genome.ArrowDrop * seconds));
    }

    /// They have got away: back to his post. If the way is barred he keeps watch where he is.
    Vector3 Return(float dt)
    {
        Vector3 back = (home - GlobalPosition).Flat();
        if (back.Length() > 0.8f && mindTime < 40f)
        {
            Vector3 way = Past(back.Normalized(), back.Length());
            Turn(way, 200f, dt);
            return way * (Genome.Walk * 1.2f);
        }
        Turn(Mathx.Way(post), 120f, dt);
        if (mindTime < 1f || Mathf.Abs(Mathx.DeltaAngle(Yaw, post)) > 5f && mindTime < 43f) return Vector3.Zero;
        awake = false;
        Enter(Mind.Watch);
        return Vector3.Zero;
    }

    bool Reaches(Player p) => (p.GlobalPosition - home).LengthSquared() < Follows * Follows;

    Player ChoosePrey()
    {
        Player best = null;
        float bestScore = float.MaxValue;
        foreach (Player p in Player.All)
        {
            if (p.IsDown || !Reaches(p)) continue;
            float score = p.GlobalPosition.DistanceTo(GlobalPosition) + Chance.Range(0f, 5f);
            if (score >= bestScore) continue;
            bestScore = score;
            best = p;
        }
        return best;
    }

    void Turn(Vector3 direction, float most, float dt) => Yaw = Mathx.DampAngle(Yaw, Mathx.YawOf(direction), ref turnPace, 0.14f, dt, most);
}
