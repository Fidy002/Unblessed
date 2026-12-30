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
    // Metres one full cycle covers in the original animation. Keeps the feet from sliding.
    const float WalkStride = 1.26f, JogStride = 4.75f, SprintStride = 4.9f;
    /// How much of the jog there is in his normal run; the rest is walk. All of it would be leaps of two and a half metres.
    const float JogShare = 0.6f;
    const float WalkPace = 0.95f, JogPace = 5.1f, SprintPace = 7f;

    static readonly string[] own =
    {
        "Idle_Loop", "Walk_Loop", "Jog_Fwd_Loop", "Sprint_Loop", "Idle_Shield_Loop", "Jump_Start", "Roll", "Consume", "Hit_Head", "Death01"
    };

    Figure figure;
    Mixer mixer;
    Momentum momentum;
    Recoil recoil;
    Kneel kneel;
    Footing footing;
    Cape cape;
    WeaponType weapon;
    readonly List<Node3D> all = new();

    // What the body is doing. No clip means standing or moving.
    string actionClip, recoveryClip;
    Strike strike;
    AttackDef attack;
    bool striking, blocking, down, hold, reeling, charging, thudded;
    float clipFrom, clipTo, actionTime, actionLength, freeze, phase, yaw, yawPace, shieldBlend, shieldPace;
    float cut; // the clips change with the next picture, and the old movement settles within this many seconds
    Vector3 velocity, lastPosition, at;
    float facing;

    Joint chest, head, armR, sword, shield;
    int[] leftArm;

    /// Where he can be hit.
    public HurtBody Flesh { get; private set; }

    // ---------- setup ----------

    public void Build(PlayerClass kind, Color accent, Vector3 where, float yawNow)
    {
        weapon = kind.Weapon;
        at = lastPosition = where;
        facing = yawNow;
        Node model = GetNode("Model");
        figure = new Figure((Skeleton3D)model.FindChildren("*", "Skeleton3D", true, false)[0]);
        var parts = model.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>().ToArray();
        foreach (MeshInstance3D part in parts) part.ExtraCullMargin = 2f;

        var clips = own.ToList();
        IEnumerable<WeaponMove> moves = weapon.Moves.Concat(kind.Abilities.Select(a => a.Move));
        foreach (string clip in moves.SelectMany(m => new[] { m.Clip, m.Rest }).Append(weapon.ChargeClip)) if (clip != "" && !clips.Contains(clip)) clips.Add(clip);
        mixer = new Mixer("Hero", figure, clips.ToArray());

        Joint[] spine = new[] { figure[Bone.Spine], figure[Bone.Chest], figure[Bone.UpperChest] }.Where(j => j != null).ToArray();
        chest = figure[Bone.UpperChest];
        head = figure[Bone.Head];
        armR = figure[Bone.RightUpperArm];
        figure.Stand(Vector3.Zero, Quaternion.Identity, 1f);
        Hold();
        recoil = new Recoil(spine, head, figure[Bone.LeftUpperArm], armR);
        kneel = new Kneel(figure, spine) { Landed = () => { Dust.Burst(at, 0.5f); Sfx.Play(Sound.Down, at, 0.5f); } };
        footing = new Footing(figure);
        momentum = new Momentum(figure);
        Flesh = new HurtBody(figure, 1f, 1f);
        leftArm = figure.Joints.Where(j => Under(j, figure[Bone.LeftShoulder])).Select(j => j.Index).ToArray();

        // With his arms down, as he will wear it.
        mixer.Show("Idle_Loop", 0f, 1f);
        mixer.Pose(1f);
        cape = GetNode<Cape>("Cape");
        cape.Hang(figure, new CapeFit(figure, parts, cape.Length, name => name.StartsWith("Head") || name.StartsWith("Hood")), accent * 0.95f);
        slash = Stage.Add(new BladeTrail(Mathx.Lerp(new Color(0.8f, 0.9f, 1f), accent * 2f, 0.3f) * 1.1f, 0.2f)); // steel, tinted with his colour
        Step(1f / 60f, where, yawNow);
    }

    static bool Under(Joint joint, Joint top)
    {
        for (; joint != null; joint = joint.Parent) if (joint == top) return true;
        return false;
    }

    public override void _ExitTree()
    {
        if (IsInstanceValid(slash)) slash.QueueFree();
    }

    /// The grip runs from the little finger to the index finger, and the edge leads with the knuckles. The shield lies on the forearm.
    void Hold()
    {
        Vector3 Rest(string name) => figure.Rest[figure.Find(name).Index].Origin;
        Joint Held(string side, Vector3 place, Quaternion turned, PackedScene scene)
        {
            Joint hand = figure.Find("hand_" + side);
            Transform3D rest = figure.Rest[hand.Index];
            Quaternion from = rest.Basis.GetRotationQuaternion().Inverse();
            var held = new Joint("held_" + side, hand) { LocalPosition = from * (place - rest.Origin), LocalRotation = from * turned };
            Node3D thing = scene.Instantiate<Node3D>();
            AddChild(thing);
            figure.Carry(held, thing);
            return held;
        }
        Vector3 up = (Rest("index_01_r") - Rest("pinky_01_r")).Normalized(), along = (Rest("middle_01_r") - Rest("hand_r")).Normalized();
        sword = Held("r", Rest("hand_r").Lerp(Rest("middle_01_r"), 0.85f) + Vector3.Down * 0.03f, Mathx.Look(up, along), weapon.Model);
        if (weapon.OffHand != null) shield = Held("l", Rest("hand_l") + Vector3.Up * 0.07f, Quaternion.Identity, weapon.OffHand);
    }

    // ---------- cues from gameplay ----------

    public void Attack(WeaponMove move, in AttackDef def)
    {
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
        bool on = striking && Goal.HasValue && actionTime < attack.Windup + attack.Active + 0.05f;
        if (on) goal = Goal.Value;
        lead = Mathx.Damp(lead, on ? 1f : 0f, ref leadPace, on ? 0.05f : 0.14f, dt);
        if (lead < 0.002f) return;

        // The chest leans that way, and the arm does the rest.
        chest.Rotation = Mathx.Turn(-0.3f * lead * Mathf.Clamp(Rise(goal - armR.Position), -50f, 60f), Mathx.Yaw(facing) * Mathx.Right) * chest.Rotation;

        // The part of the blade that is as far from the shoulder as what he wants to strike.
        Vector3 shoulder = armR.Position, to = goal - shoulder, fist = sword.Position, along = Along, now = fist + along * weapon.Tip;
        for (float far = weapon.Heel; far < weapon.Tip; far += 0.1f)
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
    public void Charge() { Begin(weapon.ChargeClip, weapon.ChargeFrom, weapon.ChargeTo, 0.3f, 0.2f, true); charging = true; }

    /// How far his attack has come. The owner's machine says so, because a hit or a long fall holds it up.
    public void Keep(float seconds) { if (striking) kept = seconds; }
    public void Jump(float seconds) => Begin("Jump_Start", 0.14f, 1f, seconds, 0.2f, true);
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
    public void Rest() { kneel.Set(false); reeling = charging = false; actionClip = recoveryClip = null; striking = false; kept = -1f; cut = 0.42f; }
    public void SetBlocking(bool value) => blocking = value;
    /// Hit-stop on this body only, so one player's hit never pauses another's game.
    public void Freeze(float seconds) => freeze = Mathf.Max(freeze, seconds);

    public void SetDown(bool value)
    {
        if (value && !down) Begin("Death01", 0f, 2.35f, 1.5f, 0.25f, true);
        down = value;
    }

    void Begin(string clip, float from, float to, float seconds, float settle, bool holdLast = false)
    {
        actionClip = clip;
        recoveryClip = null;
        reeling = charging = striking = false;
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
        bool still = freeze > 0f;
        Animate(dt);
        Settle(dt, still);
        figure.Show();
        Sweep(dt);
        slash.Draw(dt);
    }

    void Animate(float dt)
    {
        Vector3 moved = (at - lastPosition).Flat();
        lastPosition = at;
        if (moved.LengthSquared() > 4f) { moved = Vector3.Zero; cape.Lay(); } // placed, not walked
        velocity = Mathx.Lerp(velocity, moved / dt, Mathx.Fade(14f, dt));
        if (freeze > 0f) { freeze -= dt; return; }

        mixer.Clear();
        if (actionClip != null)
        {
            actionTime = kept >= 0f ? kept : actionTime + dt;
            if (actionTime >= actionLength && !hold) Rest();
        }
        if (actionClip != null) PlayAction(dt);
        else PlayMovement(dt);

        // A new movement takes over at once and Momentum hides the seam. Within one, paces blend into each other.
        float step = cut > 0f ? 1f : Mathx.Fade(12f, dt);
        if (cut > 0f) { momentum.Change(cut); cut = 0f; }
        mixer.Pose(step);
        shieldBlend = Mathx.Damp(shieldBlend, blocking ? 1f : 0f, ref shieldPace, 0.06f, dt);
        mixer.Over("Idle_Shield_Loop", Clock.Now % 2.5f, shieldBlend, leftArm);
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

        float moving = Mathx.Clamp01(speed / WalkPace), sprint = Mathx.Inverse(JogPace * 1.1f, SprintPace, speed);
        float jog = Mathx.Inverse(WalkPace, JogPace * 0.8f, speed) * Mathx.Lerp(JogShare, 1f, sprint);
        float stride = Mathx.Lerp(Mathx.Lerp(WalkStride, JogStride, jog), SprintStride, sprint);
        phase = Mathx.Repeat(phase + direction * speed / stride * dt, 1f);
        mixer.Loop("Idle_Loop", Clock.Now, 1f - moving);
        Cycle("Walk_Loop", moving * (1f - jog));
        Cycle("Jog_Fwd_Loop", moving * jog * (1f - sprint));
        Cycle("Sprint_Loop", moving * jog * sprint);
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
            recoil.Apply(dt);
            kneel.Apply(dt, ground);
            footing.Apply(dt, 1f, kneel.Share < 0.1f);
            momentum.Remember();
        }
        cape.Swing(Mathf.Min(dt, 0.033f), ground);
    }

    // ---------- the blade ----------

    readonly BladeTrace blade = new();
    BladeTrail slash;
    float kept = -1f, sweptAt;

    Vector3 Along => sword.Forward;

    /// Called after he has moved, for every picture in which his blade can cut.
    public Action<BladeTrace> Swept { get; set; }

    /// The blade as it is now, and everything it has passed since the last picture.
    void Sweep(float dt)
    {
        Vector3 fist = sword.Position, along = Along;
        blade.Push(new Edge(fist + along * weapon.Heel, fist + along * (weapon.Tip * (striking ? 1f + attack.Longer : 1f))), dt);
        bool live = striking && attack.WasLive(sweptAt, actionTime), near = striking && actionTime > attack.Windup - 0.05f && actionTime < attack.Windup + attack.Active + 0.03f;
        slash.Add(blade, live ? attack.Heavy ? 1.5f : 1f : near ? 0.12f : 0f, dt);
        sweptAt = actionTime;
        if (!live) return;
        Swept?.Invoke(blade);
        // A heavy blow from above ends in the ground.
        if (thudded || !attack.Heavy || attack.Swing != Swing.Overhead || blade.Now.Tip.Y > at.Y + 0.3f) return;
        thudded = true;
        var hit = new Vector3(blade.Now.Tip.X, at.Y, blade.Now.Tip.Z);
        Dust.Burst(hit, 0.6f);
        Sparks.Burst(hit, Vector3.Up, 0.35f);
        Sfx.Play(Sound.Slam, hit, 0.35f, 1.25f);
    }
}
