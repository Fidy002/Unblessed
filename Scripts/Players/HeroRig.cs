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
        "Idle_Loop", "Walk", "Run", "Sprint", "Idle_Shield_Loop", "Jump_Start", "Roll", "Consume", "Hit_Head", "Death01", "ClimbUp_1m",
        "Sword_Idle", "Sword_Block", "Sword_Attack"
    };

    Figure figure;
    Mixer mixer;
    Momentum momentum;
    Recoil recoil;
    Kneel kneel;
    Footing footing;
    Cape cape;
    Corpse corpse;

    // What the body is doing. No clip means standing or moving.
    string actionClip, recoveryClip;
    Strike strike;
    AttackDef attack;
    bool striking, blocking, down, hold, reeling, charging, thudded;
    float clipFrom, clipTo, actionTime, actionLength, freeze, phase, yaw, yawPace, shieldBlend, shieldPace;
    float cut; // the clips change with the next picture, and the old movement settles within this many seconds
    Vector3 velocity, lastPosition, at;
    float facing;

    Joint chest, head, armR;
    int[] leftArm;

    /// Where he can be hit.
    public HurtBody Flesh { get; private set; }
    public Figure Body => figure;

    /// Everything he can play. Each lies in Animations/Hero, to be changed there by hand.
    public static string[] Clips(PlayerClass kind)
    {
        IEnumerable<WeaponMove> moves = WeaponType.All.SelectMany(w => w.Moves).Concat(new[] { kind.Skill, kind.Defiance, kind.Ultimate }.Where(a => a != null).Select(a => a.Move));
        return own.Concat(moves.SelectMany(m => new[] { m.Clip, m.Rest })).Concat(WeaponType.All.Select(w => w.ChargeClip)).Where(c => c != "").Distinct().ToArray();
    }

    // ---------- setup ----------

    public void Build(PlayerClass kind, Color accent, Vector3 where, float yawNow, Look look = default)
    {
        at = lastPosition = where;
        facing = yawNow;
        Node model = GetNode("Model");
        figure = new Figure((Skeleton3D)model.FindChildren("*", "Skeleton3D", true, false)[0]);
        var parts = model.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>().ToArray();
        foreach (MeshInstance3D part in parts) part.ExtraCullMargin = 2f;
        wardrobe = new Wardrobe(parts);
        wardrobe.Wear(look);
        dye = accent * 0.95f;

        mixer = new Mixer("Hero", figure, Clips(kind));

        Joint[] spine = new[] { figure[Bone.Spine], figure[Bone.Chest], figure[Bone.UpperChest] }.Where(j => j != null).ToArray();
        chest = figure[Bone.UpperChest];
        head = figure[Bone.Head];
        armR = figure[Bone.RightUpperArm];
        figure.Stand(Vector3.Zero, Quaternion.Identity, 1f);
        level = head.Rotation.Inverse();
        Take(kind.Weapon);
        FindLimbs();
        FindLeftHand();
        recoil = new Recoil(spine, head, figure[Bone.LeftUpperArm], armR);
        kneel = new Kneel(figure, spine) { Landed = () => { Dust.Burst(at, 0.5f); Sfx.Play(Sound.Down, at, 0.5f); } };
        footing = new Footing(figure);
        wade = Wade.Of(figure, 1f);
        momentum = new Momentum(figure);
        Flesh = new HurtBody(figure, 1f, 1f);
        AddChild(corpse = new Corpse(figure, 1f, 1f));
        upperBody = figure.Joints.Where(j => Under(j, figure[Bone.Spine])).Select(j => j.Index).ToArray();
        leftArm = figure.Joints.Where(j => Under(j, figure[Bone.LeftShoulder])).Select(j => j.Index).ToArray();

        cape = GetNodeOrNull<Cape>("Cape"); // soldiers have none
        if (cape != null)
        {
            Fit();
            cape.Visible = Wardrobe.Worn(look).Any(p => p.Slot == Slot.Cape);
        }
        steelLight = Mathx.Lerp(new Color(0.8f, 0.9f, 1f), accent * 2f, 0.3f) * 1.1f; // steel, tinted with his colour
        slash = Stage.Add(new BladeTrail(steelLight, 0.2f));
        Step(1f / 60f, where, yawNow);
    }

    // ---------- what he wears ----------

    Wardrobe wardrobe;
    Color dye;
    string cutFor;
    static readonly Dictionary<string, CapeFit> fits = new(); // whoever wears the same pieces shares one

    /// Another look, at any time. What he holds is not changed here.
    public void Wear(Look look)
    {
        if (cape == null) { wardrobe.Wear(look); return; }
        cape.Visible = Wardrobe.Worn(look).Any(p => p.Slot == Slot.Cape);
        if (wardrobe.Wear(look) || cape.Visible && cutFor != wardrobe.Outline) Fit();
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
    }

    // ---------- cues from gameplay ----------

    public void Attack(WeaponMove move, in AttackDef def)
    {
        if (move.Arrows > 0 && stance != null) { Draw(def.Windup * 0.3f, def.Windup * 0.6f); return; }
        strike = move.Show;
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
        bool on = striking && (pounding || Goal.HasValue) && stance == null && actionTime < attack.Windup + attack.Active + 0.05f;
        if (on) goal = pounding ? wound() : Goal.Value;
        lead = Mathx.Damp(lead, on ? 1f : 0f, ref leadPace, on ? 0.05f : 0.14f, dt);
        if (lead < 0.002f) return;

        // The chest leans that way, and the arm does the rest.
        chest.Rotation = Mathx.Turn(-0.3f * lead * Mathf.Clamp(Rise(goal - armR.Position), -50f, 60f), Mathx.Yaw(facing) * Mathx.Right) * chest.Rotation;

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
    public void Charge() { Begin(Type.ChargeClip, Type.ChargeFrom, Type.ChargeTo, 0.3f, 0.2f, true); charging = true; }

    /// How far his attack has come. The owner's machine says so, because a hit or a long fall holds it up.
    public void Keep(float seconds) { if (striking) kept = seconds; }
    /// Hands to the ledge, then up and over it.
    public void Climb(float pull, float over)
    {
        Begin("ClimbUp_1m", 0.08f, 0.15f, pull, 0.2f, true);
        climbOver = over;
    }
    /// On a wall this far in front of him. Hands and feet find their own holds, see Reach().
    public void Cling(float distance) { Rest(); clinging = true; wallDistance = distance; }
    public void Jump(float seconds) => Begin("Jump_Start", 0.14f, 1f, seconds, 0.2f, true);
    /// One foot against a wall this far in front of him, the other one the next time, and up.
    public void Kick(float distance, float seconds)
    {
        Jump(seconds);
        kicking = true;
        kickLeg = 5 - kickLeg;
        kickHold = at + Mathx.Way(facing) * (distance - 0.12f) + Mathx.Yaw(facing) * Mathx.Right * (kickLeg == 2 ? -0.12f : 0.12f) + Vector3.Up * 0.75f;
        Dust.Burst(kickHold, 0.2f);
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
        clipFrom = from;
        clipTo = to;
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
            return;
        }
        bool still = freeze > 0f;
        Animate(dt);
        Settle(dt, still);
        wade.Step(dt);
        figure.Show();
        held.Show();
        Sweep(dt);
        slash.Draw(dt);
    }

    void Animate(float dt)
    {
        Vector3 moved = at - lastPosition;
        lastPosition = at;
        // Where he stops, his hands and feet stay on the holds they have.
        Vector2 climbed = clinging ? new Vector2(Mathx.Dot(moved, Mathx.Yaw(facing) * Mathx.Right), moved.Y) : Vector2.Zero;
        climbRate = Mathx.Lerp(climbRate, climbed.Length() / dt, Mathx.Fade(9f, dt));
        effort = Mathx.Damp(effort, Mathx.Clamp01(climbRate / 1.2f), ref effortPace, 0.18f, dt);
        holds = Mathx.Repeat(holds + climbRate * dt / HoldStride, 1f);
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
                Begin("ClimbUp_1m", 0.15f, 0.65f, climbOver, 0.2f, true);
                actionTime = spare;
            }
            if (pounding && !again && actionTime >= SecondPound) { float spare = actionTime - SecondPound; Pound(true); actionTime = spare; }
            if (actionTime >= actionLength && !hold) Rest();
        }
        if (clinging)
        {
            yaw = Mathx.Damp(yaw, 0f, ref yawPace, 0.12f, dt);
            mixer.Loop("Idle_Loop", Clock.Now, 1f);
            // One hand after the other takes hold.
            if (Mathf.FloorToInt(holds * 2f) != grips) { grips = Mathf.FloorToInt(holds * 2f); Sfx.Play(Sound.Grab, at + Vector3.Up * 1.5f, 0.3f); }
        }
        else if (actionClip != null) PlayAction(dt);
        else PlayMovement(dt);

        // A new movement takes over at once and Momentum hides the seam. Within one, paces blend into each other.
        float step = cut > 0f ? 1f : Mathx.Fade(12f, dt);
        if (cut > 0f) { momentum.Change(cut); cut = 0f; }
        mixer.Pose(step);
        shieldBlend = Mathx.Damp(shieldBlend, blocking && !BothHands ? 1f : 0f, ref shieldPace, 0.06f, dt);
        bladeBlend = Mathx.Damp(bladeBlend, blocking && BothHands ? 1f : 0f, ref bladePace, 0.06f, dt);
        mixer.Over("Idle_Shield_Loop", Clock.Now % 2.5f, shieldBlend, leftArm);
        mixer.Over("Sword_Block", 0.4f, bladeBlend, upperBody);
    }

    void PlayAction(float dt)
    {
        yaw = Mathx.Damp(yaw, 0f, ref yawPace, 0.07f, dt);
        if (reeling) PlayMovement(dt); // his feet catch him while the clip has his body
        if (!striking)
        {
            float share = Mathx.Clamp01(actionTime / actionLength), when = Mathx.Lerp(clipFrom, clipTo, charging ? 1f - (1f - share) * (1f - share) : share);
            // Held back he keeps sinking a little and trembles with the strain: never a statue.
            if (charging) when += 0.03f * (1f - Mathf.Exp(-2.5f * actionTime)) + 0.004f * share * Mathf.Sin(actionTime * 31f);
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

        float moving = Mathx.Clamp01(speed / Stands), run = Mathx.Inverse(Walks, Runs, speed), sprint = Mathx.Inverse(StillRuns, Sprints, speed);
        float stride = Mathx.Lerp(Mathx.Lerp(mixer.Stride("Walk"), mixer.Stride("Run"), run), mixer.Stride("Sprint"), sprint);
        phase = Mathx.Repeat(phase + direction * speed / stride * dt, 1f);
        mixer.Loop(twoHanded ? "Sword_Idle" : "Idle_Loop", Clock.Now, 1f - moving);
        Cycle("Walk", moving * (1f - run));
        Cycle("Run", moving * run * (1f - sprint));
        Cycle("Sprint", moving * sprint);
    }

    void Cycle(string clip, float weight) => mixer.Show(clip, phase * mixer.Length(clip), weight);

    void Settle(float dt, bool still)
    {
        figure.Stand(at, Mathx.Yaw(facing + yaw), 1f);
        float ground = Floor.Under(at, 0.5f, 0.3f, out float drawn) ? drawn : at.Y;
        if (still) momentum.ShowAgain();
        else
        {
            momentum.Apply(dt);
            if (Mathf.Abs(yaw) > 0.5f) chest.Rotation = Mathx.Turn(-yaw, Vector3.Up) * chest.Rotation;
            Lead(dt);
            stance?.Apply(dt, held, AimWay ?? Mathx.Way(facing));
            Thrust(dt);
            Shoulder(dt);
            recoil.Apply(dt);
            kneel.Apply(dt, ground);
            footing.Apply(dt, 1f, !clinging && wallBlend < 0.1f && kneel.Share < 0.1f);
            PushOff(dt);
            Reach(dt);
            held.Flail?.Swing(dt, Drag(), charging, at, Mathx.Yaw(facing));
            momentum.Remember();
        }
        cape?.Swing(Mathf.Min(dt, 0.033f), ground, onWall);
    }

    // ---------- the end of a warlord on its knees ----------

    bool finishing;
    Func<Vector3> wound;
    float grip, gripPace, tear, tearPace;

    /// Draws back, drives the blade into this point, leans in and turns it, and tears it out upwards. Timed by the move:
    /// Windup until it is in, Active until it comes out.
    public void Finish(WeaponMove move, in AttackDef def, Func<Vector3> where)
    {
        wound = where;
        if (Type.Hands is Hands.Both or Hands.One) { finish = def; Pound(false); return; }
        Begin(move.Clip, move.From, move.To, def.Duration, 0.3f);
        attack = def;
        finishing = true;
        tear = tearPace = 0f;
    }

    void Thrust(float dt)
    {
        float inside = attack.Windup, away = attack.Windup + attack.Active;
        bool on = finishing && actionTime < away + attack.Recovery * 0.35f;
        grip = Mathx.Damp(grip, on ? 1f : 0f, ref gripPace, on ? 0.09f : 0.17f, dt);
        if (grip < 0.002f || wound == null) return;

        // 0 drawn back, 1 in to the hilt. It gathers for a moment, then goes in at once.
        float drive = Mathx.Smooth(0f, 1f, Mathx.Inverse(inside - 0.13f, inside + 0.03f, actionTime));
        float draw = Mathx.Smooth(0f, 1f, Mathx.Inverse(0.05f, inside - 0.16f, actionTime));
        float turn = Mathx.Smooth(0f, 1f, Mathx.Inverse(inside + 0.22f, away - 0.18f, actionTime));
        tear = Mathx.Damp(tear, !finishing || actionTime > away - 0.05f ? 1f : 0f, ref tearPace, 0.06f, dt);

        Vector3 ahead = Mathx.Way(facing), right = Mathx.Yaw(facing) * Mathx.Right, up = Vector3.Up;
        float lean = Mathx.Lerp(-8f * draw, 26f + 6f * turn, drive) * (1f - tear) - 14f * tear;
        chest.Rotation = Mathx.Turn(grip * lean, right) * Mathx.Turn(grip * (Mathx.Lerp(28f * draw, -24f, drive) * (1f - tear) + 26f * tear), up) * chest.Rotation;

        Limb arm = limbs[1];
        Vector3 shoulder = arm.Upper.Position, goal = wound(), aim = (goal - shoulder).Normalized();
        float length = arm.Length;
        Vector3 back = shoulder - ahead * (0.45f * length) + right * (0.35f * length) + Vector3.Down * (0.45f * length);
        Vector3 sunk = goal - aim * Mathx.Lerp(0.3f, 0.22f, turn), high = shoulder + ahead * (0.45f * length) + right * (0.45f * length) + up * (0.7f * length);
        TwoBone.Bend(arm.Upper, arm.Lower, arm.End, back.Lerp(sunk, drive).Lerp(high, tear), right * 0.8f + Vector3.Down * 0.6f, grip);
        Vector3 thrust = Mathx.Arc(aim, (up + right * 0.6f - ahead * 0.15f).Normalized(), tear);
        // An archer does it with an arrow.
        if (stance != null) { held.ShowArrow(true); held.Lay(arm.End.Position - thrust * 0.35f, thrust); }
        else TwoBone.Aim(arm.End, Along, thrust, grip);
        arm.End.Rotation = Mathx.Turn(75f * turn * (1f - tear) * grip, aim) * arm.End.Rotation;
    }

    // ---------- climbing ----------

    const float HoldStride = 1.3f; // metres he climbs while every hand and foot moves once: long, calm reaches

    struct Limb
    {
        public Joint Upper, Lower, End;
        public Vector2 Rest; // sideways and up, from his feet
        public bool Hand;
        public float Offset;
        public Quaternion Grip; // turns a hand so its palm lies on the wall
        public readonly float Length => Upper.Position.DistanceTo(Lower.Position) + Lower.Position.DistanceTo(End.Position);
    }

    Limb[] limbs;
    Vector2 reach;
    bool clinging, stowed;
    float holds, onWall, wallBlend, wallDistance, climbRate, climbOver, effort, effortPace;
    int grips;

    /// Still in the bind pose: arms out, palms down.
    void FindLimbs()
    {
        Limb Make(Bone upper, Bone lower, Bone end, float x, float y, float offset, bool hand)
        {
            var limb = new Limb { Upper = figure[upper], Lower = figure[lower], End = figure[end], Rest = new Vector2(x, y), Offset = offset, Hand = hand };
            Transform3D wrist = figure.Rest[limb.End.Index];
            Quaternion inverse = wrist.Basis.GetRotationQuaternion().Inverse();
            limb.Grip = Mathx.Inverse(Mathx.Look(inverse * Vector3.Down, inverse * (wrist.Origin - figure.Rest[limb.Lower.Index].Origin)));
            return limb;
        }
        limbs = new[]
        {
            Make(Bone.LeftUpperArm, Bone.LeftLowerArm, Bone.LeftHand, -0.23f, 1.84f, 0f, true),
            Make(Bone.RightUpperArm, Bone.RightLowerArm, Bone.RightHand, 0.25f, 1.71f, 0.5f, true),
            Make(Bone.LeftUpperLeg, Bone.LeftLowerLeg, Bone.LeftFoot, -0.14f, 0.35f, 0.5f, false),
            Make(Bone.RightUpperLeg, Bone.RightLowerLeg, Bone.RightFoot, 0.16f, 0.5f, 0f, false)
        };
    }

    /// Each hand and foot rests on its hold while the body passes it, then lets go and takes the next one.
    void Reach(float dt)
    {
        wallBlend = Mathf.MoveToward(wallBlend, clinging ? 1f : 0f, dt * 5f);
        onWall = Mathx.Smooth(0f, 1f, wallBlend);
        if (wallBlend <= 0f) { Stow(false); return; }
        Vector3 ahead = Mathx.Way(facing), right = Mathx.Yaw(facing) * Mathx.Right;
        Sway(ahead, right);
        foreach (Limb limb in limbs)
        {
            float side = Mathf.Sign(limb.Rest.X), u = Mathx.Repeat(holds + limb.Offset, 1f) * 2f;
            float along = u < 1f ? 0.5f - u : NextHold(u - 1f);
            float off = u < 1f ? 0f : Mathf.Sin((u - 1f) * Mathf.Pi), lift = off * off * 0.09f * effort;
            Vector2 to = limb.Rest + reach * (along * HoldStride * 0.5f);
            Vector3 hold = at + right * to.X + Vector3.Up * to.Y + ahead * (wallDistance - (limb.Hand ? 0.06f : 0.2f) - lift);
            // Elbows hang and knees point up the wall. Spread wide, he would crawl like an insect.
            Vector3 pole = limb.Hand ? right * (side * 0.45f) - Vector3.Up - ahead * 0.35f : right * (side * 0.5f) + ahead * 0.35f + Vector3.Up * 0.5f;
            Quaternion before = limb.End.Rotation, turned = limb.Hand ? Mathx.Look(ahead, Vector3.Up + right * (side * 0.15f)) * limb.Grip : before;
            TwoBone.Bend(limb.Upper, limb.Lower, limb.End, hold, pole, onWall);
            limb.End.Rotation = limb.End.Rotation.Slerp(turned.Normalized(), onWall);
        }
        Stow(onWall > 0.4f); // after the hands have moved, which carry both
    }

    /// From the old hold to the next one, leaving and arriving at the speed the body passes. No jerk at either end.
    static float NextHold(float t)
    {
        float t2 = t * t, t3 = t2 * t;
        return -0.5f * (2f * t3 - 3f * t2 + 1f) - (t3 - 2f * t2 + t) + 0.5f * (3f * t2 - 2f * t3) - (t3 - t2);
    }

    /// The body carries the climb: it swings under the hand that holds, rises with every pull and breathes when he rests.
    /// The hands and feet are placed after this, so they stay on the stone.
    void Sway(Vector3 ahead, Vector3 right)
    {
        float beat = holds * Mathf.Tau, breath = Mathf.Sin(Clock.Now * 1.7f), swing = Mathf.Sin(beat) * effort;
        Vector3 off = right * (-0.055f * swing) + Vector3.Up * (0.03f * Mathf.Sin(beat * 2f - 0.6f) * effort + 0.008f * breath) - ahead * 0.03f;
        Quaternion tilt = Mathx.Yaw(5f * swing * onWall) * Mathx.Turn((4f + 1.2f * breath) * onWall, Mathx.Right) * Mathx.Turn(4.5f * swing * onWall, Mathx.Ahead);
        figure.Stand(at + off * onWall, (Mathx.Yaw(facing + yaw) * tilt).Normalized(), 1f);
        chest.Rotation = Mathx.Turn(-9f * swing * onWall, Vector3.Up) * Mathx.Turn(5f * swing * onWall, ahead) * chest.Rotation;
        // He looks where he is going.
        head.Rotation = Mathx.Turn(-(14f + 12f * reach.Y * effort) * onWall, right) * Mathx.Turn(22f * reach.X * effort * onWall, Vector3.Up) * head.Rotation;
    }

    const float KickTime = 0.1f; // seconds his foot stays on the stone
    bool kicking;
    int kickLeg = 2; // which of the limbs: 2 left, 3 right
    Vector3 kickHold;
    float push, pushPace;

    /// The foot stays where it met the wall while he rises from it, so the leg stretches; then it lets go.
    void PushOff(float dt)
    {
        bool on = kicking && actionTime < KickTime;
        push = Mathx.Damp(push, on ? 1f : 0f, ref pushPace, on ? 0.025f : 0.08f, dt);
        if (push < 0.002f) return;
        Vector3 ahead = Mathx.Way(facing), right = Mathx.Yaw(facing) * Mathx.Right;
        chest.Rotation = Mathx.Turn(-6f * push, right) * chest.Rotation;
        head.Rotation = Mathx.Turn(-16f * push, right) * head.Rotation; // up, where he wants to go
        Limb leg = limbs[kickLeg];
        Quaternion sole = Mathx.Turn(-50f * push, right) * leg.End.Rotation;
        TwoBone.Bend(leg.Upper, leg.Lower, leg.End, kickHold, ahead + Vector3.Up * 0.5f, push);
        leg.End.Rotation = sole.Normalized();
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
        Shield.Rotation = Mathx.FromTo(Shield.Up, back) * Shield.Rotation;
        Shield.Position = on + back * ((cape?.Depth ?? 0f) + 0.1f) + Vector3.Up * 0.08f;
    }

    // ---------- the blade ----------

    Color steelLight;
    /// The edge of his sword as it is now.
    public Edge Blade => blade.Now;
    /// What the light of his cuts is made of. None: steel.
    public void Imbue(Element e) => slash.Tint = e < Element.None ? Elements.Of(e).Rim * 1.3f : steelLight;

    readonly BladeTrace blade = new();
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
        bool live = striking && attack.WasLive(sweptAt, actionTime), near = striking && actionTime > attack.Windup - 0.05f && actionTime < attack.Windup + attack.Active + 0.03f;
        bool torn = finishing && stance == null && actionTime > attack.Windup + attack.Active - 0.04f && actionTime < attack.Windup + attack.Active + 0.2f;
        slash.Add(blade, torn ? 1.6f : live ? attack.Heavy ? 1.5f : 1f : near ? 0.12f : 0f, dt);
        sweptAt = actionTime;
        if (!live) return;
        Swept?.Invoke(blade);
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
