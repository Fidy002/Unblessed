using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// The player's visible body. Purely local presentation: gameplay tells it what is happening, it decides nothing.
/// Clip times are set by hand every picture, so a swing lands exactly in the window its AttackDef says,
/// however long the original animation was.
public sealed partial class HeroRig : Node3D, IHitStop
{
    // Metres per second: from here on he walks, up to here he only walks, here he runs, up to here he only runs, here he sprints.
    const float Stands = 0.95f, Walks = 1.8f, Runs = 4.2f, StillRuns = 5.6f, Sprints = 7.5f;

    static readonly string[] own =
    {
        "Idle_Loop", "Walk", "Run", "Sprint", "Idle_Shield_Loop", "Jump_Start", "Roll", "Consume", "Hit_Head", "Death01", "Climb/Up_1m",
        "Sword/Idle", "Sword/Block", "Old/Sword_Attack", "Climb/Up", "Climb/Down", "Climb/Left", "Climb/Right", "Climb/Hang", "WallKick_L", "WallKick_R",
        "Kneel_Down", "Kneel_Loop", Pulls, Carries
    };

    Figure figure;
    Mixer mixer;
    Momentum momentum;
    Recoil recoil;
    Kneel kneel;
    Footing footing;
    Cape cape;
    Corpse corpse;
    Drenched blood; // only on players

    // What the body is doing. No clip means standing or moving.
    string actionClip, recoveryClip;
    Strike strike;
    AttackDef attack;
    bool striking, blocking, down, hold, reeling, charging, thudded;
    float clipFrom, clipTo, actionTime, actionLength, freeze, phase, yaw, yawPace, shieldBlend, shieldPace;
    float cut; // the clips change with the next picture, and the old movement settles within this many seconds
    Vector3 velocity, lastPosition, at;
    float facing, moving; // moving: 0 where he stands, 1 as soon as he walks

    Joint chest, head, armR;
    int[] leftArm, rightArm;

    /// Where he can be hit.
    public HurtBody Flesh { get; private set; }
    public Figure Body => figure;

    /// Everything he can play. Each lies in Animations/Hero, to be changed there by hand.
    public static string[] Clips(PlayerClass kind)
    {
        IEnumerable<WeaponMove> moves = WeaponType.All.SelectMany(w => w.Moves).Concat(new[] { kind.Skill, kind.Defiance, kind.Ultimate }.Where(a => a != null).Select(a => a.Move));
        return own.Concat(Stance.Clips).Concat(moves.SelectMany(m => new[] { m.Clip, m.Rest })).Concat(WeaponType.All.SelectMany(w => new[] { w.ChargeClip, w.Ease, w.Idle, w.GuardClip, w.Carry })).Concat(Own.Clips).Where(c => c != "").Distinct().ToArray();
    }

    // ---------- setup ----------

    public void Build(PlayerClass kind, Color accent, Vector3 where, float yawNow, Look look = default)
    {
        at = lastPosition = where;
        facing = yawNow;
        Node model = GetNode("Model");
        figure = new Figure((Skeleton3D)model.FindChildren("*", "Skeleton3D", true, false)[0]);
        if (HasNode("Cape")) Wardrobe.Bring(figure); // soldiers never wear it
        var parts = model.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>().ToArray();
        foreach (MeshInstance3D part in parts) part.ExtraCullMargin = 2f;
        wardrobe = new Wardrobe(figure, parts);
        wardrobe.Wear(look);
        spotless = Wardrobe.Spotless(look);
        built = look;
        dye = accent * 0.95f;

        mixer = new Mixer("Hero", figure, Clips(kind));

        Joint[] spine = new[] { figure[Bone.Spine], figure[Bone.Chest], figure[Bone.UpperChest] }.Where(j => j != null).ToArray();
        chest = figure[Bone.UpperChest];
        head = figure[Bone.Head];
        armR = figure[Bone.RightUpperArm];
        figure.Stand(Vector3.Zero, Quaternion.Identity, 1f);
        level = head.Rotation.Inverse();
        Take(kind.Weapon);
        recoil = new Recoil(spine, head, figure[Bone.LeftUpperArm], armR);
        Measure();
        upperBody = figure.Joints.Where(j => Under(j, figure[Bone.Spine])).Select(j => j.Index).ToArray();
        leftArm = figure.Joints.Where(j => Under(j, figure[Bone.LeftShoulder])).Select(j => j.Index).ToArray();
        rightArm = figure.Joints.Where(j => Under(j, figure[Bone.RightShoulder])).Select(j => j.Index).ToArray();

        cape = GetNodeOrNull<Cape>("Cape"); // soldiers have none
        if (cape != null)
        {
            Fit();
            cape.Visible = Wardrobe.Worn(look).Any(p => p.Slot == Slot.Cape);
        }
        Shape(Wardrobe.StatureOf(look));
        steelLight = Mathx.Lerp(new Color(0.8f, 0.9f, 1f), accent * 2f, 0.3f) * 1.1f; // steel, tinted with his colour
        slash = Stage.Add(new BladeTrail(steelLight, 0.2f));
        Step(1f / 60f, where, yawNow);
    }

    // ---------- how he is built ----------

    Stature stature; // null: as he was made
    Fitting fitting;

    /// Times the height of the hero.
    public float Tall => fitting?.Tall ?? 1f;

    /// Everything that is measured on his bones, while he stands with his arms out.
    void Measure()
    {
        FindLimbs();
        FindLeftHand();
        kneel = new Kneel(figure, mixer) { Landed = () => { Dust.Burst(at, 0.5f); Sfx.Play(Sound.Down, at, 0.5f); } };
        footing = new Footing(figure);
        wade = Wade.Of(figure, Tall);
        momentum = new Momentum(figure);
        Flesh = new HurtBody(figure, 1f, 1f, stature);
        corpse?.QueueFree();
        AddChild(corpse = new Corpse(figure, Tall, stature == null ? 1f : (stature.ArmGirth + stature.LegGirth) * 0.5f));
    }

    /// Other bones, at any time but while he lies there: then as soon as he is up again.
    void Shape(Stature wanted)
    {
        if (wanted == stature || corpse.Lies) return;
        stature = wanted;
        figure.Stand(Vector3.Zero, Quaternion.Identity, 1f);
        fitting = figure.Shape(stature);
        figure.Spread();
        mixer.Fitting = fitting;
        Measure();
        TakeAgain();
        cut = 0f;
    }

    // ---------- what he wears ----------

    Wardrobe wardrobe;
    Color dye;
    string cutFor;
    bool spotless; // he has a jointed doll on: no blood stays on it, and what it holds may be white
    Look built; // the look he was given last
    static readonly Dictionary<string, CapeFit> fits = new(); // whoever wears the same pieces shares one

    /// From now on blood stays on him.
    public Drenched Bleeds()
    {
        AddChild(blood = new Drenched(figure, cape));
        blood.Dress(wardrobe.Seen, spotless);
        blood.Arm(held);
        return blood;
    }

    /// Another look, at any time. What he holds is not changed here, only whether it is white.
    public void Wear(Look look)
    {
        bool white = Wardrobe.Spotless(look);
        (Stature wanted, built) = (Wardrobe.StatureOf(look), look);
        bool other = white != spotless;
        spotless = white;
        if (wanted != stature) Shape(wanted);
        else if (other) TakeAgain();
        if (cape == null) { wardrobe.Wear(look); return; }
        cape.Visible = Wardrobe.Worn(look).Any(p => p.Slot == Slot.Cape);
        if ((wardrobe.Wear(look) || cape.Visible && cutFor != wardrobe.Outline) && !spotless) Fit(); // a doll wears none
        blood?.Dress(wardrobe.Seen, spotless);
    }

    /// The cloak is cut and laid on him for what he has on, while he stands with his arms down.
    void Fit()
    {
        string outline = wardrobe.Outline;
        if (cutFor == outline) return;
        cutFor = outline;
        if (!fits.TryGetValue(outline, out CapeFit fit))
        {
            figure.Stand(Vector3.Zero, Quaternion.Identity, 1f);
            mixer.Clear();
            mixer.Show("Idle_Loop", 0f, 1f);
            mixer.Pose(1f);
            fits[outline] = fit = new CapeFit(figure, wardrobe.Seen, cape.Length, name => name.StartsWith("Head") || name.StartsWith("Hood"));
            cut = 0.3f;
        }
        cape.Hang(figure, fit, dye);
    }

    /// Hears what he wears.
    public ArmourVoice Voice(bool ownBody) => new(figure[Bone.LeftFoot], figure[Bone.RightFoot], at, ownBody);

    static bool Under(Joint joint, Joint top)
    {
        for (; joint != null; joint = joint.Parent) if (joint == top) return true;
        return false;
    }

    float faded;

    /// Lets him vanish with all he wears and holds, 0 to 1, for an eye that is too close to him. His shadow stays.
    public void Fade(float share)
    {
        if (share < 0.005f) share = 0f;
        if (share == faded) return;
        faded = share;
        foreach (Node part in FindChildren("*", "GeometryInstance3D", true, false)) ((GeometryInstance3D)part).Transparency = share;
    }

    public override void _ExitTree()
    {
        if (IsInstanceValid(slash)) slash.QueueFree();
        PutAway();
    }

    // ---------- cues from gameplay ----------

    public void Attack(WeaponMove move, in AttackDef def)
    {
        strike = move.Show;
        if (move.Arrows > 0 && stance != null)
        {
            if (strike.Clip == "") { Draw(def.Windup * 0.3f, def.Windup * 0.6f); return; }
            // His legs do it with him, and from the hips up he aims.
            Begin(strike.Clip, strike.From, strike.To, def.Duration, 0.25f);
            stance.Draw(strike, def.Windup);
            return;
        }
        attack = def;
        Begin(strike.Clip, 0f, 0f, def.Duration, Mathf.Clamp(def.Windup * 0.9f, 0.1f, 0.26f));
        recoveryClip = strike.Recovery;
        striking = true;
        thudded = false;
    }

    /// Where his next blows go: he leads the whole swing through it, however high or low it is. Null: straight ahead.
    public Vector3? Goal { get; set; }
    Vector3 goal;
    float lead, leadPace;

    void Lead(float dt)
    {
        bool on = striking && (pounding || Goal.HasValue) && (stance == null || pounding) && actionTime < attack.Windup + attack.Active + 0.05f;
        if (on) goal = pounding ? wound() : Goal.Value;
        lead = Mathx.Damp(lead, on ? 1f : 0f, ref leadPace, on ? 0.05f : 0.14f, dt);
        if (lead < 0.002f) return;

        // The chest leans that way, and the arm does the rest. With a blade in each hand it is up to the chest.
        bool pair = Type.Hands == Hands.Pair;
        chest.Rotation = Mathx.Turn((pair ? -0.6f : -0.3f) * lead * Mathf.Clamp(Rise(goal - armR.Position), -50f, 60f), Mathx.Yaw(facing) * Mathx.Right) * chest.Rotation;
        if (pair) return;

        // The part of the blade that is as far from the shoulder as what he wants to strike.
        Vector3 shoulder = armR.Position, to = goal - shoulder, fist = Sword.Position, along = Along, now = fist + along * Type.Tip;
        for (float far = Type.Heel; far < Type.Tip; far += 0.1f)
            if ((fist + along * far - shoulder).Length() >= to.Length()) { now = fist + along * far; break; }
        now -= shoulder;

        // A blow from the side sweeps past at that height. One from above comes down on it, from over it to under it.
        Vector3 way = attack.Swing == Swing.Overhead ? to : now;
        float rise = Rise(to);
        if (attack.Swing == Swing.Overhead) rise = Mathf.Min(88f, rise + Mathx.Lerp(50f, -35f, Mathx.Inverse(attack.Windup, attack.Windup + attack.Active, actionTime)));
        way.Y = 0f;
        if (way.LengthSquared() < 1e-4f) return;
        Vector3 wanted = Mathx.Turn(-rise, Mathx.Cross(Vector3.Up, way)) * way;
        Quaternion turn = Mathx.FromTo(now, wanted);
        float angle = Mathx.Angle(now, wanted);
        armR.Rotation = Mathx.Part(turn, lead * (angle > 85f ? 85f / angle : 1f)) * armR.Rotation;
    }

    /// Degrees above the horizon.
    static float Rise(Vector3 way) => Mathf.Atan2(way.Y, way.Flat().Length()) * Mathx.Deg;

    /// Wound up low, the blade behind him. Heavy and ChargedHeavy both go on from here.
    public void Charge()
    {
        float all = mixer.Length(Type.ChargeClip);
        Begin(Type.ChargeClip, 0f, End, all, 0.2f, true); // just as it is in the editor
        charging = true;
    }

    /// How far his attack has come. The owner's machine says so, because a hit or a long fall holds it up.
    public void Keep(float seconds) { if (striking) kept = seconds; }
    /// Hands to the ledge, then up and over it.
    public void Climb(float pull, float over)
    {
        Begin("Climb/Up_1m", 0.08f, 0.15f, pull, 0.2f, true);
        climbOver = over;
    }
    /// On a wall this far in front of him, see Touch().
    public void Cling(float distance) { Rest(); clinging = true; wallDistance = distance; }
    public void Jump(float seconds) => Begin("Jump_Start", 0.14f, 1f, seconds, 0.2f, true);
    /// One foot against a wall this far in front of him, the other one the next time, and up.
    public void Kick(float distance, float seconds)
    {
        kickLeg = 5 - kickLeg;
        string clip = kickLeg == 2 ? "WallKick_L" : "WallKick_R";
        Begin(clip, 0f, End, seconds, 0.2f, true);
        kicking = true;
        wallDistance = distance;
        Dust.Burst(at + Mathx.Way(facing) * distance + Mathx.Yaw(facing) * Mathx.Right * (kickLeg == 2 ? -0.12f : 0.12f) + Vector3.Up * 0.75f, 0.2f);
    }
    public void Fall() => Begin("Jump_Start", 0.5f, 1f, 0.35f, 0.4f, true);
    public void Dodge(float seconds) => Begin("Roll", 0.08f, 1.02f, seconds, 0.16f);
    public void Drink(float seconds) => Begin("Consume", 0f, 1.33f, seconds, 0.35f);
    /// Thrown back by a blow: he stumbles with it, half knocked out, and swings upright again.
    public void Stagger(Vector3 away, bool heavy, float seconds)
    {
        Begin("Hit_Head", 0f, 0.43f, seconds, 0.13f);
        reeling = true;
        Flinch(away, heavy ? 40f : 27f);
    }
    /// A blow goes through him, whatever he is doing.
    public void Flinch(Vector3 away, float degrees) => recoil.Hit(away, degrees);
    /// On his knees until the next cue.
    public void Stun() { Rest(); kneel.Set(true); }
    public void Rest() { kneel.Set(false); stance?.Rest(); clinging = kicking = reeling = charging = finishing = pounding = false; climbOver = 0f; actionClip = recoveryClip = null; striking = false; kept = -1f; cut = 0.42f; }
    public void SetBlocking(bool value) => blocking = value;
    /// Hit-stop on this body only, so one player's hit never pauses another's game.
    public void Freeze(float seconds) => freeze = Mathf.Max(freeze, seconds);

    public void SetDown(bool value)
    {
        if (value && !down && !corpse.Lies) Begin("Death01", 0f, 2.35f, 1.5f, 0.25f, true); // for those who did not see the blow
        if (!value && corpse.Lies)
        {
            corpse.Rise();
            Rest();
            Shape(Wardrobe.StatureOf(built));
            if (held.Plain != White) TakeAgain();
            cape?.Lay();
            Take(waits); // he may have been given another one while he lay there
            waits = null;
        }
        down = value;
    }

    /// He dies of this blow. A blade takes limbs with it. SetDown(false) puts him together again.
    public void Fall(Vector3 push, bool cut)
    {
        if (corpse.Lies) return;
        down = true;
        Rest();
        corpse.Fall(push, cut ? Chance.Range(1, 4) : 0, held.Pieces);
    }

    const float End = -1f; // of the clip, however long it is

    void Begin(string clip, float from, float to, float seconds, float settle, bool holdLast = false)
    {
        actionClip = clip;
        recoveryClip = null;
        clinging = kicking = reeling = charging = striking = finishing = pounding = false;
        stance?.Rest();
        climbOver = 0f;
        kept = -1f;
        sweptAt = 0f;
        kneel.Set(false);
        float fits = mixer.Fits(clip);
        clipFrom = from * fits;
        clipTo = to == End ? mixer.Length(clip) : to * fits;
        actionTime = 0f;
        actionLength = Mathf.Max(seconds, 0.01f);
        cut = settle;
        hold = holdLast;
    }

    // ---------- animation ----------

    /// One picture. where and yawNow: his feet, and the way he looks.
    public void Step(float dt, Vector3 where, float yawNow)
    {
        if (dt <= 0f) return;
        at = where;
        facing = yawNow;
        if (corpse.Lies)
        {
            lastPosition = at;
            velocity = Vector3.Zero;
            corpse.Follow();
            Vector3 lies = chest.Position; // on a step, or beside it
            cape?.Swing(Mathf.Min(dt, 0.033f), Floor.Under(lies with { Y = at.Y }, 0.5f, 0.6f, out float under) ? under : at.Y);
            slash.Draw(dt);
            blood?.Step(dt, at.Y);
            return;
        }
        bool still = freeze > 0f;
        Animate(dt);
        Settle(dt, still);
        wade.Step(dt);
        figure.Show();
        held.Show();
        blood?.Step(dt, at.Y);
        Sweep(dt);
        slash.Draw(dt);
    }

    /// Stands as this skeleton does, whose joints have the same names and order, with nothing in his hands. For a picture of him.
    /// dt: seconds for his cloak. 0: it waits.
    public void Mimic(Skeleton3D other, float dt)
    {
        Transform3D stands = other.GlobalTransform;
        figure.Stand(stands.Origin, stands.Basis.GetRotationQuaternion(), stands.Basis.Scale.X);
        for (int i = 0; i < figure.Joints.Length; i++) (figure.Joints[i].LocalPosition, figure.Joints[i].LocalRotation) = (other.GetBonePosePosition(i), other.GetBonePoseRotation(i));
        foreach (Node3D piece in held.Pieces) piece.Visible = false;
        if ((stands.Origin - at).LengthSquared() > 4f) cape?.Lay();
        at = stands.Origin;
        cape?.Swing(Mathf.Min(dt, 0.033f), stands.Origin.Y);
        figure.Show();
    }

    void Animate(float dt)
    {
        Vector3 moved = at - lastPosition;
        lastPosition = at;
        // Where he stops, his hands and feet stay on the holds they have.
        Vector2 climbed = clinging ? new Vector2(Mathx.Dot(moved, Mathx.Yaw(facing) * Mathx.Right), moved.Y) : Vector2.Zero;
        climbRate = Mathx.Lerp(climbRate, climbed.Length() / dt, Mathx.Fade(9f, dt));
        effort = Mathx.Damp(effort, Mathx.Clamp01(climbRate / 1.2f), ref effortPace, 0.18f, dt);
        if (clinging) holds = Mathx.Repeat(holds + climbRate * dt / HoldStride(), 1f);
        if (climbed.Length() / dt > 0.3f) reach = reach.Lerp(climbed.Normalized(), Mathx.Fade(6f, dt));
        moved = moved.Flat();
        if (moved.LengthSquared() > 4f) { moved = Vector3.Zero; cape?.Lay(); } // placed, not walked
        velocity = Mathx.Lerp(velocity, moved / dt, Mathx.Fade(14f, dt));
        if (freeze > 0f) { freeze -= dt; return; }

        mixer.Clear();
        if (actionClip != null)
        {
            actionTime = kept >= 0f ? kept : actionTime + dt;
            if (climbOver > 0f && actionTime >= actionLength)
            {
                float spare = actionTime - actionLength;
                Begin("Climb/Up_1m", 0.15f, 0.65f, climbOver, 0.2f, true);
                actionTime = spare;
            }
            if (pounding && !again && actionTime >= attack.Duration) { float spare = actionTime - attack.Duration; Pound(true); actionTime = spare; }
            if (actionTime >= actionLength && !hold) Rest();
        }
        Relax(dt);
        if (clinging)
        {
            yaw = Mathx.Damp(yaw, 0f, ref yawPace, 0.12f, dt);
            foreach ((string clip, float share) in Climbing()) mixer.Show(clip, holds * mixer.Length(clip), share);
            // One hand after the other takes hold.
            if (Mathf.FloorToInt(holds * 2f) != grips) { grips = Mathf.FloorToInt(holds * 2f); Sfx.Play(Sound.Grab, at + Vector3.Up * 1.5f, 0.3f); }
        }
        else if (actionClip != null) PlayAction(dt);
        else if (easy) { yaw = Mathx.Damp(yaw, 0f, ref yawPace, 0.09f, dt); mixer.Loop(Type.Ease, eased, 1f); }
        else PlayMovement(dt);

        // A new movement takes over at once and Momentum hides the seam. Within one, paces blend into each other.
        float step = cut > 0f ? 1f : Mathx.Fade(12f, dt);
        if (cut > 0f) { momentum.Change(cut); cut = 0f; }
        mixer.Pose(step);
        if (clinging) mixer.Add("Climb/Hang", Mathx.Repeat(Clock.Now, mixer.Length("Climb/Hang")));
        shieldBlend = Mathx.Damp(shieldBlend, blocking && !BothHands ? 1f : 0f, ref shieldPace, 0.06f, dt);
        bladeBlend = Mathx.Damp(bladeBlend, blocking && BothHands ? 1f : 0f, ref bladePace, 0.06f, dt);
        mixer.Over("Idle_Shield_Loop", Clock.Now % 2.5f, shieldBlend, leftArm);
        if (Type.GuardClip == "") mixer.Over("Sword/Block", 0.4f, bladeBlend, upperBody);
        else mixer.Over(Type.GuardClip, Mathx.Repeat(Clock.Now, mixer.Length(Type.GuardClip)), bladeBlend, upperBody);
    }

    // ---------- at ease ----------

    const float Settles = 3f; // seconds he stands before he makes himself comfortable
    bool easy;
    float stood, eased;

    /// Nobody is after him, and he has nothing to do.
    public bool Calm { get; set; }

    void Relax(float dt)
    {
        bool idle = Calm && !down && !blocking && actionClip == null && !clinging && kneel.Share < 0.1f && Type.Ease != "" && velocity.Length() < 0.15f;
        stood = idle ? stood + dt : 0f;
        eased += dt;
        if (easy == stood > Settles) return;
        easy = !easy;
        if (easy) eased = 0f;
        cut = Mathf.Max(cut, easy ? 1.1f : 0.3f); // he takes his time for it, and is back at once
    }

    void PlayAction(float dt)
    {
        yaw = Mathx.Damp(yaw, 0f, ref yawPace, 0.07f, dt);
        if (reeling) PlayMovement(dt); // his feet catch him while the clip has his body
        if (!striking)
        {
            float share = Mathx.Clamp01(actionTime / actionLength), when = Mathx.Lerp(clipFrom, clipTo, share);
            mixer.Show(actionClip, when, 1f);
            return;
        }
        float moment = strike.At(actionTime, attack), end = mixer.Length(strike.Clip);
        if (recoveryClip != null && moment > end) mixer.Show(recoveryClip, moment - end, 1f);
        else mixer.Show(strike.Clip, moment, 1f);
    }

    void PlayMovement(float dt)
    {
        float speed = velocity.Length(), turn = 0f, direction = 1f;
        if (speed > 0.4f)
        {
            // Only forward cycles exist: the legs turn towards the way he goes, the chest stays on the enemy.
            turn = Mathx.SignedAngle(Mathx.Way(facing), velocity, Vector3.Up);
            if (Mathf.Abs(turn) > 100f) { turn -= 180f * Mathf.Sign(turn); direction = -1f; }
        }
        yaw = Mathx.Damp(yaw, Mathf.Clamp(turn, -85f, 85f), ref yawPace, 0.09f, dt);

        moving = Mathx.Clamp01(speed / Stands);
        float run = Mathx.Inverse(Walks, Runs, speed), sprint = Mathx.Inverse(StillRuns, Sprints, speed);
        float stride = Mathx.Lerp(Mathx.Lerp(mixer.Stride("Walk"), mixer.Stride("Run"), run), mixer.Stride("Sprint"), sprint);
        phase = Mathx.Repeat(phase + direction * speed / stride * dt, 1f);
        mixer.Loop(Type.Idle != "" ? Type.Idle : twoHanded ? "Sword/Idle" : "Idle_Loop", Clock.Now, 1f - moving);
        Cycle("Walk", moving * (1f - run));
        Cycle("Run", moving * run * (1f - sprint));
        Cycle("Sprint", moving * sprint);
    }

    void Cycle(string clip, float weight) => mixer.Show(clip, phase * mixer.Length(clip), weight);

    void Settle(float dt, bool still)
    {
        figure.Stand(at - Mathx.Way(facing) * Belly, Mathx.Yaw(facing + yaw), 1f);
        float ground = Floor.Under(at, 0.5f, 0.3f, out float drawn) ? drawn : at.Y;
        if (still) momentum.ShowAgain();
        else
        {
            momentum.Apply(dt);
            if (Mathf.Abs(yaw) > 0.5f) chest.Rotation = Mathx.Turn(-yaw, Vector3.Up) * chest.Rotation;
            fitting?.Feet();
            Lead(dt);
            fitting?.Hands(held);
            stance?.Apply(dt, held, AimWay ?? Mathx.Way(facing));
            Thrust(dt);
            Shoulder(dt);
            recoil.Apply(dt);
            kneel.Apply(dt, ground);
            footing.Apply(dt, 1f, !clinging && wallBlend < 0.1f && kneel.Share < 0.1f);
            PushOff(dt);
            Touch(dt);
            Haul(dt);
            held.Flail?.Swing(dt, Drag(), charging, at, Mathx.Yaw(facing));
            momentum.Remember();
        }
        cape?.Swing(Mathf.Min(dt, 0.033f), ground, onWall);
    }

    // ---------- the end of a warlord on its knees ----------

    bool finishing;
    Func<Vector3> wound;
    float grip, gripPace, tear, tearPace;

    /// Draws back, drives the blade into this point, leans in and turns it, and tears it out upwards: all that is the clip Finisher.
    /// Timed by the move: Windup until it is in, Active until it comes out.
    public void Finish(WeaponMove move, in AttackDef def, Func<Vector3> where)
    {
        wound = where;
        Strike shown = move.Show;
        if (Type.Blunt && Type.Hands is (Hands.Both or Hands.One)) { finish = def; pounds = shown; Pound(false); return; }
        Begin(shown.Clip, shown.From, shown.To, def.Duration, 0.3f);
        attack = def;
        finishing = true;
        tear = tearPace = 0f;
    }

    /// No clip knows where the wound is: as long as the blade is in, his hand goes with it.
    void Thrust(float dt)
    {
        float inside = attack.Windup, away = attack.Windup + attack.Active;
        bool on = finishing && actionTime < away + attack.Recovery * 0.35f;
        grip = Mathx.Damp(grip, on ? 1f : 0f, ref gripPace, on ? 0.09f : 0.17f, dt);
        if (grip < 0.002f || wound == null) return;

        float drive = Mathx.Smooth(0f, 1f, Mathx.Inverse(inside - 0.13f, inside + 0.03f, actionTime));
        float deeper = Mathx.Smooth(0f, 1f, Mathx.Inverse(inside + 0.22f, away - 0.18f, actionTime));
        tear = Mathx.Damp(tear, !finishing || actionTime > away - 0.05f ? 1f : 0f, ref tearPace, 0.06f, dt);

        Vector3 right = Mathx.Yaw(facing) * Mathx.Right, up = Vector3.Up;
        Limb arm = limbs[1];
        Vector3 goal = wound(), aim = (goal - arm.Upper.Position).Normalized();
        float holds = grip * drive * (1f - tear);
        // Of a sword most goes in, of a crossbow only its foremost end.
        bool rams = Type.Hands == Hands.Crossbow;
        float off = Type.Tip < 0.5f ? Mathx.Lerp(Type.Tip - 0.1f, Type.Tip - 0.2f, deeper) : rams ? Mathx.Lerp(Type.Tip - 0.08f, Type.Tip - 0.2f, deeper) : Mathx.Lerp(0.3f, 0.22f, deeper);
        TwoBone.Bend(arm.Upper, arm.Lower, arm.End, goal - aim * off, right * 0.8f + Vector3.Down * 0.6f, holds);
        // An archer does it with an arrow.
        if (stance == null || rams) { TwoBone.Aim(arm.End, Along, aim, holds); return; }
        Vector3 thrust = Mathx.Arc(aim, (up + right * 0.6f - Mathx.Way(facing) * 0.15f).Normalized(), tear);
        held.ShowArrow(true);
        held.Lay(arm.End.Position - thrust * 0.35f, thrust);
    }

    // ---------- climbing ----------

    struct Limb
    {
        public Joint Upper, Lower, End;
        public bool Hand;
        public readonly float Length => Upper.Position.DistanceTo(Lower.Position) + Lower.Position.DistanceTo(End.Position);
    }

    Limb[] limbs;
    Vector2 reach;
    bool clinging, stowed;
    float holds, onWall, wallBlend, wallDistance, climbRate, climbOver, effort, effortPace;
    int grips;

    void FindLimbs()
    {
        Limb Make(Bone upper, Bone lower, Bone end, bool hand) => new() { Upper = figure[upper], Lower = figure[lower], End = figure[end], Hand = hand };
        limbs = new[]
        {
            Make(Bone.LeftUpperArm, Bone.LeftLowerArm, Bone.LeftHand, true),
            Make(Bone.RightUpperArm, Bone.RightLowerArm, Bone.RightHand, true),
            Make(Bone.LeftUpperLeg, Bone.LeftLowerLeg, Bone.LeftFoot, false),
            Make(Bone.RightUpperLeg, Bone.RightLowerLeg, Bone.RightFoot, false)
        };
    }

    /// What he climbs with, and how much of each: all four go hand in hand, so between them he gets anywhere.
    (string clip, float share)[] Climbing()
    {
        Vector2 way = reach.LengthSquared() > 0.01f ? reach : new Vector2(0f, 1f);
        float all = Mathf.Abs(way.X) + Mathf.Abs(way.Y);
        return new[]
        {
            ("Climb/Up", Mathf.Max(way.Y, 0f) / all), ("Climb/Down", Mathf.Max(-way.Y, 0f) / all),
            ("Climb/Right", Mathf.Max(way.X, 0f) / all), ("Climb/Left", Mathf.Max(-way.X, 0f) / all)
        };
    }

    /// Metres he gets while every hand and foot moves once. Taken from the clips, so that hands stay where they hold.
    float HoldStride()
    {
        float metres = 0f;
        foreach ((string clip, float share) in Climbing())
            metres += share * mixer.Climbs(clip, clip switch { "Climb/Up" => Vector3.Up, "Climb/Down" => Vector3.Down, "Climb/Right" => Mathx.Right, _ => -Mathx.Right });
        return metres;
    }

    // Metres from the wall at which a wrist and an ankle are when hand and foot lie on it.
    const float WristOff = 0.06f, AnkleOff = 0.2f;
    /// How far his spine keeps from the wall, so that a round belly has room.
    float Belly => stature is { Round: true } ? onWall * Mathf.Max(0f, stature.Belly.Z + stature.BellyAt.Z + 0.12f - wallDistance) : 0f;

    /// The clips move him. This only makes sure of the stone: no hand and no foot goes into it, and where he rests all of them lie on it.
    void Touch(float dt)
    {
        wallBlend = Mathf.MoveToward(wallBlend, clinging ? 1f : 0f, dt * 5f);
        onWall = Mathx.Smooth(0f, 1f, wallBlend);
        if (wallBlend <= 0f) { Stow(false); return; }
        Vector3 ahead = Mathx.Way(facing);
        foreach (Limb limb in limbs)
        {
            Vector3 now = limb.End.Position;
            float far = Mathx.Dot(now - at, ahead), most = wallDistance - (limb.Hand ? WristOff : AnkleOff);
            Bring(limb, now + ahead * (Mathx.Lerp(most, Mathf.Min(far, most), effort) - far), onWall);
        }
        Stow(onWall > 0.4f); // after the hands have moved, which carry both
    }

    /// Hand or foot goes there, turned as it is, and elbow or knee points where it pointed.
    static void Bring(in Limb limb, Vector3 goal, float share)
    {
        Quaternion turned = limb.End.Rotation;
        Vector3 bent = limb.Lower.Position - (limb.Upper.Position + limb.End.Position) * 0.5f;
        TwoBone.Bend(limb.Upper, limb.Lower, limb.End, goal, bent, share);
        limb.End.Rotation = turned;
    }

    const float KickTime = 0.1f; // seconds his foot stays on the stone
    bool kicking;
    int kickLeg = 2; // which of the limbs: 2 left, 3 right
    float push, pushPace;

    /// As long as he pushes himself off, his foot is on the stone, however far that is.
    void PushOff(float dt)
    {
        bool on = kicking && actionTime < KickTime;
        push = Mathx.Damp(push, on ? 1f : 0f, ref pushPace, on ? 0.025f : 0.08f, dt);
        if (push < 0.002f) return;
        Vector3 ahead = Mathx.Way(facing), foot = limbs[kickLeg].End.Position;
        Bring(limbs[kickLeg], foot + ahead * (wallDistance - 0.12f - Mathx.Dot(foot - at, ahead)), push);
    }

    /// Both hands free: sword and shield hang on his back.
    void Stow(bool away)
    {
        if (!away)
        {
            if (!stowed) return;
            stowed = false;
            held.Home();
            return;
        }
        stowed = true;
        Vector3 back = -Mathx.Way(facing), right = Mathx.Yaw(facing) * Mathx.Right, on = chest.Position;
        Sword.Rotation = Mathx.FromTo(Along, Vector3.Down - right * 0.5f) * Sword.Rotation;
        Sword.Position = on + back * ((cape?.Depth ?? 0f) + 0.03f) + Vector3.Up * 0.42f + right * 0.2f;
        if (Shield == null) return;
        if (Type.Hands == Hands.Pair)
        {
            Shield.Rotation = Mathx.FromTo(Shield.Forward, Vector3.Down + right * 0.5f) * Shield.Rotation;
            Shield.Position = on + back * ((cape?.Depth ?? 0f) + 0.03f) + Vector3.Up * 0.42f - right * 0.2f;
            return;
        }
        Shield.Rotation = Mathx.FromTo(Shield.Up, back) * Shield.Rotation;
        Shield.Position = on + back * ((cape?.Depth ?? 0f) + 0.1f) + Vector3.Up * 0.08f;
    }

    // ---------- the blade ----------

    Color steelLight;
    /// The edge of his sword as it is now.
    public Edge Blade => blade.Now;
    /// What the light of his cuts is made of. None: steel.
    public void Imbue(Element e) => slash.Tint = e < Element.None ? Elements.Of(e).Rim * 1.3f : steelLight;

    readonly BladeTrace blade = new(), hurts = new(true, HitShape.Most - 1); // the steel, and what of it hurts: see HitShape
    readonly Edge[] shape = new Edge[HitShape.Most];
    Wade wade;
    BladeTrail slash;
    float kept = -1f, sweptAt;

    /// Called after he has moved, for every picture in which his blade can cut.
    public Action<BladeTrace> Swept { get; set; }

    /// The blade as it is now, and everything it has passed since the last picture.
    void Sweep(float dt)
    {
        Vector3 fist = Sword.Position, along = Along;
        blade.Push(held.Flail?.Edge ?? new Edge(fist + along * Type.Heel, fist + along * (Type.Tip * (striking ? 1f + attack.Longer : 1f))), dt);
        int lines = HitShape.Of(held, chest.Position, striking ? attack.Longer : 0f, shape);
        for (int i = 0; i < HitShape.Most; i++) (i == 0 ? hurts : hurts.With[i - 1]).Push(shape[Mathf.Min(i, lines - 1)], dt);
        bool live = striking && attack.WasLive(sweptAt, actionTime), near = striking && actionTime > attack.Windup - 0.05f && actionTime < attack.Windup + attack.Active + 0.03f;
        bool torn = finishing && stance == null && actionTime > attack.Windup + attack.Active - 0.04f && actionTime < attack.Windup + attack.Active + 0.2f;
        slash.Add(blade, torn ? 1.6f : live ? attack.Heavy ? 1.5f : 1f : near ? 0.12f : 0f, dt);
        sweptAt = actionTime;
        if (!live) return;
        Swept?.Invoke(hurts);
        Snow.Cut(blade, attack.Heavy ? 0.16f : 0.11f);
        // A heavy blow from above ends in the ground.
        if (thudded || !attack.Heavy || attack.Swing != Swing.Overhead || blade.Now.Tip.Y > at.Y + 0.3f) return;
        thudded = true;
        var hit = new Vector3(blade.Now.Tip.X, at.Y, blade.Now.Tip.Z);
        Dust.Burst(hit, 0.6f);
        Sparks.Burst(hit, Vector3.Up, 0.35f);
        Sfx.Play(Sound.Slam, hit, 0.35f, 1.25f);
    }
}
