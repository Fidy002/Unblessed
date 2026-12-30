using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// A warlord's visible body: a reshaped human on a human skeleton, moved by the same clips as the hero.
/// Purely local presentation: gameplay tells it what is happening, it never decides anything.
/// Clip times are set by hand, so a blow lands exactly in the window its AttackDef says.
public sealed partial class FiendRig : Node3D, IHitStop
{
    static Strike StrikeOf(in AttackDef def) => def.Swing switch
    {
        Swing.Side => new Strike("Sword_Regular_A", 0f, 0.15f, 0.2f, 0.31f, 0.43f),
        Swing.Back => new Strike("Sword_Regular_B", 0.02f, 0.16f, 0.2f, 0.325f, 0.5f),
        // The clip itself turns it once around. Never turn the body as well: the two cancel each other out.
        Swing.Spin => new Strike("Sword_Heavy_Combo", 1.42f, 1.68f, 1.74f, 1.94f, 2.12f),
        Swing.Thrust => new Strike("Sword_Regular_C", 0.78f, 0.78f, 0.78f, 0.8f, 1.6f), // see Stab()
        _ => new Strike("Sword_Heavy_Combo", 1.95f, 2.42f, 2.53f, 2.655f, 3.6f)
    };

    // The same clips as the hero's: metres one full cycle covers, and the speed it was made for.
    const float WalkStride = 1.26f, JogStride = 4.75f, WalkPace = 0.95f, JogPace = 5.1f;
    const float Stature = 1.81f; // metres to the top of the skull, before it is scaled
    const float DeathTime = 3.4f, DeathClip = 2.35f;

    enum Doing { Nothing, Attack, Stunned, Threat, Dying }

    Doing doing;
    Strike strike;
    AttackDef attack;
    float time, length, freeze, phase, yaw, hunch, size, crown;
    float cut; // the clips change with the next picture, and the old movement settles within this many seconds
    Figure figure;
    /// Its bones.
    public Figure Body => figure;
    Mixer mixer;
    Momentum momentum;
    Recoil recoil;
    Kneel kneel;
    Gait gait;
    Stoop stoop;
    Footing footing;
    float threat, striking, glow; // eased, never switched
    float threatPace, strikingPace, yawPace;
    Vector3 velocity, lastPosition, at;
    float facing; // degrees
    bool anew, fallen;

    Joint[] spine;
    Joint head, armL, armR, foreL, foreR, handL, handR;
    readonly List<GeometryInstance3D> blades = new();
    Shine shine;

    /// Height of the topmost thing on it, above its feet.
    public float Top => crown * size;
    /// 0 for the slightest of them, 1 for a giant.
    public float Heft { get; private set; }
    /// 0 to 1 while it kneels stunned.
    public float Limp => kneel.Share;
    public WarlordGenome Genome { get; private set; }
    /// The height of the floor below it, also in mid leap.
    public float Ground { get; private set; }

    // ---------- setup ----------

    public void Build(WarlordGenome g, Vector3 where, float yawNow)
    {
        Genome = g;
        at = lastPosition = where;
        facing = yawNow;
        string folder = "res://Art/" + g.Kind + "/Models/";
        Node3D model = GD.Load<PackedScene>(folder + g.Kind + ".glb").Instantiate<Node3D>();
        AddChild(model);
        figure = new Figure((Skeleton3D)model.FindChildren("*", "Skeleton3D", true, false)[0]);
        var parts = model.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>().ToArray();
        crown = parts.Where(p => p.Name == "Body" || p.Name == "Head" + g.Mask).Max(p => p.GetAabb().End.Y);

        size = 1.8f * g.Height / Stature;
        hunch = g.Hunch;
        Heft = g.Heft;
        Ground = where.Y;
        head = figure[Bone.Head];
        armL = figure[Bone.LeftUpperArm]; armR = figure[Bone.RightUpperArm];
        foreL = figure[Bone.LeftLowerArm]; foreR = figure[Bone.RightLowerArm];
        handL = figure[Bone.LeftHand]; handR = figure[Bone.RightHand];
        spine = new[] { figure[Bone.Spine], figure[Bone.Chest], figure[Bone.UpperChest] }.Where(j => j != null).ToArray();
        mixer = new Mixer(g.Kind.ToString(), figure, "Sword_Idle", "Walk_Loop", "Jog_Fwd_Loop", "Sword_Regular_A", "Sword_Regular_B", "Sword_Regular_C", "Sword_Heavy_Combo", "Death01");
        figure.Stand(where, Mathx.Yaw(facing), size);

        Hold(g, folder);
        recoil = new Recoil(spine, head, armL, armR);
        footing = new Footing(figure);
        kneel = new Kneel(figure, spine, true) { Landed = () => Stomp(at + figure.Root.Forward * (0.3f * size), Mathx.Lerp(0.7f, 1.3f, Heft), false) };
        gait = new Gait(figure);
        stoop = new Stoop(figure, spine);
        momentum = new Momentum(figure);
        Wear(g, parts);
        // No two have the same build. Only whole limbs grow, so nothing shears when they bend. The weapon keeps its size.
        head.LocalScale *= g.HeadScale;
        armL.LocalScale *= g.ArmLeft;
        armR.LocalScale *= g.ArmRight;
        held.LocalScale /= g.ArmRight;

        FleshParts = new HurtBody(figure, size, Mathx.Lerp(0.95f, 1.35f, Mathx.Inverse(0.8f, 1.55f, g.Bulk)));
        Length = tip * size;
        Reach = 0.7f * size + Length;
        trail = Stage.Add(new BladeTrail(shine.Rim * 1.1f, 0.3f));
        Step(1e-3f, where, yawNow);
    }

    public override void _ExitTree()
    {
        if (IsInstanceValid(trail)) trail.QueueFree();
    }

    /// The grip runs from the little finger to the index finger, and the edge leads with the knuckles.
    void Hold(WarlordGenome g, string folder)
    {
        (heel, thick, tip) = g.Weapon switch
        {
            Weapon.Cleaver => (0.15f, 0.1f, 1.218f),
            Weapon.Maul => (0.25f, 0.17f, 1.368f),
            _ => (0.2f, 0.07f, 1.716f)
        };
        Vector3 Rest(string name) => figure.Rest[figure.Find(name).Index].Origin;
        Transform3D hand = figure.Rest[handR.Index];
        Vector3 up = (Rest("index_01_r") - Rest("pinky_01_r")).Normalized(), along = (Rest("middle_01_r") - hand.Origin).Normalized();
        Quaternion turned = Mathx.Look(Mathx.Cross(-along, up), up), from = hand.Basis.GetRotationQuaternion().Inverse();
        held = new Joint("weapon", handR)
        {
            LocalPosition = from * (hand.Origin.Lerp(Rest("middle_01_r"), 0.85f) + Vector3.Down * 0.035f - hand.Origin),
            LocalRotation = from * turned
        };
        Node3D weapon = GD.Load<PackedScene>(folder + g.Weapon + ".glb").Instantiate<Node3D>();
        AddChild(weapon);
        figure.Carry(held, weapon);
        foreach (Node part in weapon.FindChildren("*", "MeshInstance3D", true, false)) blades.Add((GeometryInstance3D)part);
    }

    /// Armour, adornment and colours.
    void Wear(WarlordGenome g, MeshInstance3D[] parts)
    {
        shine = Elements.Of(g.Element);
        Color cloth = Mathx.Lerp(Colors.White, g.Paint, 0.65f) * 1.25f;
        foreach (MeshInstance3D part in parts)
        {
            string name = part.Name;
            part.Visible = name switch
            {
                "Plate" => g.ChestPlate,
                "PauldronL" => g.PauldronLeft,
                "PauldronR" => g.PauldronRight,
                "Robe" => g.Robe,
                "Back" => g.Mantle,
                "BracerL" => g.BracerLeft,
                "BracerR" => g.BracerRight,
                _ => !name.StartsWith("Head") || name == "Head" + g.Mask
            };
            if (name == "Body") part.SetInstanceShaderParameter("dye", g.Skin);
            else if (name is "Skirt" or "Robe") part.SetInstanceShaderParameter("dye", cloth);
            // The skeleton stands wherever the body goes, but the engine only knows the box of the bind pose.
            part.ExtraCullMargin = 6f;
        }
        float most = Mathf.Max(shine.Rim.R, Mathf.Max(shine.Rim.G, shine.Rim.B));
        foreach (GeometryInstance3D blade in blades) blade.SetInstanceShaderParameter("glow_colour", new Color(shine.Rim.R / most, shine.Rim.G / most, shine.Rim.B / most));
        if (g.Mask == Mask.Skull && !g.Mantle) return; // nothing burns on that one
        // What burns on it also lights it.
        var lamp = new OmniLight3D { LightColor = g.Mask == Mask.Diver ? new Color(0.35f, 1f, 0.6f) : new Color(1f, 0.55f, 0.25f), OmniRange = 10.5f, LightEnergy = 5f, OmniAttenuation = 1.4f };
        AddChild(lamp);
        figure.Carry(head, lamp, new Transform3D(Basis.Identity, figure.Rest[head.Index].Basis.GetRotationQuaternion().Inverse() * new Vector3(0f, 0.15f, 0.4f)));
    }

    // ---------- cues from gameplay ----------

    public void Attack(in AttackDef def) { attack = def; strike = StrikeOf(def); anew = true; Begin(Doing.Attack, def.Duration, Mathf.Clamp((def.Windup - def.Hold) * 0.7f, 0.12f, 0.8f)); }
    /// Down on its knees for so long.
    public void Stun(float seconds) { Begin(Doing.Stunned, seconds, 0.3f); kneel.Set(true); }
    /// It is held down for at least so much longer.
    public void Stay(float seconds) { if (doing == Doing.Stunned) length = Mathf.Max(length, time + seconds); }
    /// Where it is open while it kneels.
    public Vector3 Weak => FleshParts.Belly(figure.Root.Forward);
    /// The edge of its weapon as it is now.
    public Edge Blade => trace.Now;
    public float Size => size;
    /// A blow goes through it, whatever it is doing.
    public void Flinch(Vector3 away, float degrees) => recoil.Hit(away, degrees);
    /// Gathers itself, then rears up with its arms wide. Held until the last moment.
    public void Threaten(float seconds) => Begin(Doing.Threat, seconds, 0.5f);
    public void Rest() { kneel.Set(false); if (doing != Doing.Nothing) { doing = Doing.Nothing; cut = 0.6f; } }
    /// So much weight takes its time to go down.
    public void Fall()
    {
        if (doing == Doing.Dying) return;
        Begin(Doing.Dying, float.PositiveInfinity, 0.7f);
        fallen = false;
    }
    /// Hit-stop on this body only, so one player's hit never pauses another's game.
    public void Freeze(float seconds) => freeze = Mathf.Max(freeze, seconds);

    /// Something of its weight hits the ground: a foot, a weapon, or all of it. force 1 is a giant's step.
    public void Stomp(Vector3 where, float force, bool step)
    {
        where.Y = Ground;
        Dust.Burst(where, 2f * force);
        Sfx.Play(step ? Sound.Stomp : Sound.Slam, where, Mathx.Clamp01(force), Mathx.Lerp(0.95f, 0.75f, Heft));
        if (!step) gait.Give(0.06f);
        Player me = Player.Local;
        if (me == null || PlayerCamera.Instance == null) return;
        float near = Mathx.Clamp01(1f - me.GlobalPosition.DistanceTo(where) / 32f);
        if (force * near > 0.15f) PlayerCamera.Instance.Kick(0.26f * force * near * near);
    }

    void Begin(Doing next, float seconds, float settle)
    {
        kneel.Set(false);
        doing = next;
        time = 0f;
        length = Mathf.Max(seconds, 0.01f);
        cut = settle;
    }

    // ---------- animation ----------

    /// One picture. where and yawNow: its feet, and the way it looks.
    public void Step(float dt, Vector3 where, float yawNow)
    {
        if (dt <= 0f) return;
        at = where;
        facing = yawNow;
        Animate(dt);
        Settle(dt);
        figure.Show();
        Sweep(dt);
        trail.Draw(dt);
    }

    void Animate(float dt)
    {
        Vector3 moved = (at - lastPosition).Flat();
        lastPosition = at;
        velocity = Mathx.Lerp(velocity, moved / dt, Mathx.Fade(9f, dt));
        if (freeze > 0f) return;

        mixer.Clear();
        time += dt;
        if (time >= length) Rest();
        switch (doing)
        {
            case Doing.Attack: PlayAttack(); break;
            case Doing.Stunned:
            case Doing.Threat: mixer.Loop("Sword_Idle", Clock.Now, 1f); break;
            case Doing.Dying:
                mixer.Show("Death01", Mathf.Min(DeathClip, DeathClip * time / DeathTime), 1f);
                if (!fallen && time > DeathTime * 0.62f) { fallen = true; Stomp(at + Mathx.Way(facing) * (0.4f * size), 1.7f, false); }
                break;
            default: Walk(dt); break;
        }
        if (doing != Doing.Nothing) yaw = Mathx.Damp(yaw, 0f, ref yawPace, 0.14f, dt);

        // A new movement takes over at once and Momentum hides the seam. Within one, paces blend into each other.
        float step = cut > 0f || Thrusting ? 1f : Mathx.Fade(9f, dt);
        if (cut > 0f) { momentum.Change(cut); cut = 0f; }
        mixer.Pose(step);

        bool rearing = doing == Doing.Threat && time > 0.4f && time < length - 0.45f || Casting && time > 0.1f && time < attack.Windup - 0.6f;
        threat = Mathx.Damp(threat, rearing ? 1f : 0f, ref threatPace, rearing ? 0.24f : 0.28f, dt);
        bool blow = doing == Doing.Attack && time < attack.Windup + attack.Active + attack.Recovery * 0.4f;
        striking = Mathx.Damp(striking, blow ? 1f : 0f, ref strikingPace, blow ? 0.2f : 0.35f, dt);
        // The blade burns just before it can hurt: the moment to dodge.
        bool warn = doing == Doing.Attack && time > attack.Windup - 0.36f && time < attack.Windup + attack.Active;
        glow = Mathf.MoveToward(glow, warn ? 1f : threat * 0.7f, dt * (warn ? 9f : 4f));
        foreach (GeometryInstance3D blade in blades) blade.SetInstanceShaderParameter("heat", glow);
    }

    void PlayAttack()
    {
        float when = strike.At(time, attack);
        if (!Thrusting) { mixer.Show(strike.Clip, when, 1f); return; }
        float gone = Mathx.Clamp01(Extended());
        mixer.Show("Sword_Regular_A", 0.15f * Mathx.Smooth(0f, 1f, time / ((attack.Windup - attack.Hold) * 0.8f)), 1f - gone);
        mixer.Show(strike.Clip, when, gone);
    }

    void Walk(float dt)
    {
        // Big bodies take long steps.
        float speed = velocity.Length() / size, turn = 0f, direction = 1f;
        if (speed > 0.25f)
        {
            turn = Mathx.SignedAngle(Mathx.Way(facing), velocity, Vector3.Up);
            if (Mathf.Abs(turn) > 100f) { turn -= 180f * Mathf.Sign(turn); direction = -1f; }
        }
        yaw = Mathx.Damp(yaw, Mathf.Clamp(turn, -80f, 80f), ref yawPace, 0.18f, dt);
        float moving = Mathx.Smooth(0f, 1f, speed / WalkPace), jog = Mathx.Smooth(0f, 1f, Mathx.Inverse(WalkPace * 1.2f, JogPace * 0.8f, speed));
        phase = Mathx.Repeat(phase + direction * speed / Mathx.Lerp(WalkStride, JogStride, jog) * dt, 1f);
        mixer.Loop("Sword_Idle", Clock.Now * 0.8f, 1f - moving);
        mixer.Show("Walk_Loop", phase * mixer.Length("Walk_Loop"), moving * (1f - jog));
        mixer.Show("Jog_Fwd_Loop", phase * mixer.Length("Jog_Fwd_Loop"), moving * jog);
    }

    void Settle(float passed)
    {
        float dt = freeze > 0f ? 0f : passed;
        if (freeze > 0f) { freeze -= passed; momentum.ShowAgain(); }
        // Its blows from above come down to the left of it, the more it stoops: it turns in, so they come down in front.
        if (dt > 0f) aside = Mathx.Damp(aside, doing == Doing.Attack && attack.Swing is Swing.Overhead or Swing.Cast ? (6f + 0.25f * hunch) * striking : 0f, ref asidePace, 0.15f, dt);
        figure.Stand(at, Mathx.Yaw(facing + yaw + aside), size);
        Ground = Floor.Under(at, 0.5f, 14.5f, out float floor) ? floor : at.Y;
        if (dt <= 0f) return; // the still of a hit
        momentum.Apply(dt);
        if (doing == Doing.Dying)
        {
            recoil.Apply(passed);
            momentum.Remember();
            return;
        }
        Vector3 up = Vector3.Up, right = figure.Root.Right, ahead = figure.Root.Forward;
        float pace = velocity.Length();
        int foot = gait.Step(dt, at.Y, size, Heft, Mathx.Clamp01(pace / size), right);
        if (foot >= 0 && at.Y - Ground < 0.4f) Stomp(gait.Foot(foot), Mathx.Lerp(0.3f, 1f, Heft) * Mathx.Lerp(0.7f, 1.1f, pace / 3f), true);
        float breath = Mathf.Sin(Clock.Now * 1.8f);
        float lean = Mathx.Lerp(hunch * (1f - 0.6f * striking) + breath * 1.5f + pace, -16f, threat);
        float each = 1f / spine.Length;
        foreach (Joint bone in spine)
            bone.Rotation = Mathx.Turn(-yaw * each, up) * Mathx.Turn(lean * each, right) * Mathx.Turn(gait.Roll * each, ahead) * bone.Rotation;
        head.Rotation = Mathx.Turn(-hunch * 0.7f * (1f - threat) + 20f * threat, right) * Mathx.Turn(6f * threat, ahead) * head.Rotation;
        Spread(armL, foreL, handL, -right, up, ahead);
        Spread(armR, foreR, handR, right, up, ahead);
        if (threat > 0.001f) TwoBone.Aim(handR, Along, up + right * 0.45f, threat);
        Bend(dt, ahead, right);
        Stab(dt);
        KeepOffGround();
        recoil.Apply(passed);
        kneel.Apply(dt, Ground);
        footing.Apply(dt, size, kneel.Share < 0.1f);
        momentum.Remember();
    }

    // ---------- the weapon ----------

    Joint held;
    BladeTrail trail;
    readonly BladeTrace trace = new();
    float heel, tip, thick; // metres of the model
    float sweptAt, stab, stabPace, aside, asidePace, course;

    Vector3 Along => held.TransformDirection(Vector3.Up);
    /// Metres from its middle to the point of its weapon, arm stretched out.
    public float Reach { get; private set; }
    /// Metres from its fist to that point.
    public float Length { get; private set; }
    /// Metres from its middle to where a blow from above meets the ground.
    public float Front => Reach * 0.75f;
    /// Where it can be hit.
    public HurtBody FleshParts { get; private set; }
    /// Called after it has moved, for each picture in which its weapon can cut: the way of the blade, and how thick it is.
    public Action<BladeTrace, float> Swept { get; set; }

    void Sweep(float dt)
    {
        bool blow = doing == Doing.Attack;
        bool live = blow && attack.WasLive(sweptAt, time), near = blow && time > attack.Windup - 0.07f && time < attack.Windup + attack.Active + 0.04f;
        sweptAt = blow ? time : 0f;
        Vector3 fist = held.Position, along = Along * size;
        trace.Push(new Edge(fist + along * heel, fist + along * (tip * (blow ? 1f + attack.Longer : 1f))), dt);
        float light = live && trace.Cuts ? attack.Heavy ? 1.3f : 1f : near ? 0.1f : 0f;
        if (Thrusting) trail.AddStab(trace, 2f * thick * size, light * 1.5f, dt);
        else trail.Add(trace, light, dt);
        if (live) Swept?.Invoke(trace, thick * size);
    }

    /// Stone stops steel: a point that would go under slides along the ground instead.
    void KeepOffGround()
    {
        Vector3 fist = held.Position, along = Along * (tip * size);
        float drop = Ground + 0.04f * size - fist.Y;
        if (along.Y >= drop) return;
        drop = Mathf.Max(drop, -along.Length() * 0.99f);
        Vector3 flat = along.Flat().Normalized() * Mathf.Sqrt(along.LengthSquared() - drop * drop);
        TwoBone.Aim(handR, along, flat + Vector3.Up * drop, 1f);
    }

    bool Thrusting => doing == Doing.Attack && attack.Swing == Swing.Thrust;
    bool Casting => doing == Doing.Attack && attack.Swing == Swing.Cast;

    // How far a sweep has come: a little back from where it begins, 0 drawn back, 1 all the way round. See Strike.
    static readonly Strike Course = new("", 0.3f, 0f, 0.1f, 0.9f, 1f);

    /// Down to the size of men for every blow. A sweep mows low from one side to the other; what comes from above rears up
    /// first and then goes down with the whole body.
    void Bend(float dt, Vector3 ahead, Vector3 right)
    {
        bool blow = doing == Doing.Attack, above = blow && attack.Swing is Swing.Overhead or Swing.Cast, spins = blow && attack.Swing == Swing.Spin;
        float live = attack.Windup + attack.Active;
        bool down = blow && time < live + attack.Recovery * 0.45f && (!above || time > attack.Windup - 0.2f);
        float knees = down ? 1f : above && time < attack.Windup ? 0.25f : 0f;
        // Turning around itself it stays more upright.
        stoop.Bow(dt, knees, knees * (spins ? 0.6f : 1f), above && down ? 0.12f : down ? 0.26f : 0.4f, size, ahead, right);

        if (blow) course = Course.At(time, attack); // cut short, it stays where it was until it has faded
        float p = course, round = stoop.Outward(0, ahead);
        Vector3 way = attack.Swing switch
        {
            Swing.Spin => new Vector3(round, round, 0.8f),
            Swing.Side => new Vector3(Mathx.Lerp(85f, -35f, p), Mathx.Lerp(120f, -75f, p), 0.7f),
            Swing.Back => new Vector3(Mathx.Lerp(-35f, 80f, p), Mathx.Lerp(-110f, 110f, p), 0.7f),
            _ => new Vector3(-8f, -4f, 0.1f)
        };
        bool low = blow && attack.Swing != Swing.Thrust && (!above || time > attack.Windup + attack.Active * 0.1f) && time < live + attack.Recovery * 0.45f;
        stoop.Guide(0, dt, low ? 1f : 0f, above && low ? 0.07f : low ? 0.2f : spins ? 0.25f : 0.35f, anew, way, ahead, Ground, size, held, Vector3.Up, Length);
        anew = false;
    }

    /// No clip stabs. So the body goes from drawn back to a deep lunge, and arm and point go straight for the prey.
    void Stab(float dt)
    {
        bool on = Thrusting && time < attack.Windup + attack.Active + attack.Recovery * 0.35f;
        stab = Mathx.Damp(stab, on ? 1f : 0f, ref stabPace, on ? 0.18f : 0.3f, dt);
        if (stab < 0.002f) return;
        Vector3 ahead = figure.Root.Forward, right = figure.Root.Right, shoulder = armR.Position;
        float arm = armR.Position.DistanceTo(foreR.Position) + foreR.Position.DistanceTo(handR.Position);
        // At the knees of a man, as far out as its weapon goes, and from a fist that is low itself: so all of the shaft comes down among them.
        Vector3 goal = at + ahead * (Reach * 0.95f);
        goal.Y = Ground + 0.6f;
        Vector3 back = shoulder - ahead * (0.5f * arm) + right * (0.25f * arm) + Vector3.Down * (0.55f * arm);
        Vector3 hand = Mathx.Blend(back, shoulder + (ahead * 0.55f + Vector3.Down * 0.83f) * (0.97f * arm), Extended());
        TwoBone.Bend(armR, foreR, handR, hand, right * 0.7f + Vector3.Down * 0.6f - ahead * 0.4f, stab);
        TwoBone.Aim(handR, Along, (goal - hand).Normalized(), stab);
    }

    /// 0 drawn back, 1 stretched out. Just before it lets go it draws back a last bit further.
    float Extended()
    {
        const float further = -0.12f;
        if (time < attack.Windup) return further * Mathx.Smooth(0f, 1f, time / attack.Windup);
        float left = 1f - Mathx.Clamp01((time - attack.Windup) / attack.Active);
        return Mathx.Lerp(further, 1f, 1f - left * left);
    }

    void Spread(Joint upper, Joint fore, Joint hand, Vector3 side, Vector3 up, Vector3 ahead)
    {
        if (threat <= 0.001f) return;
        TwoBone.Aim(upper, fore.Position - upper.Position, side + up * 0.12f - ahead * 0.15f, threat);
        TwoBone.Aim(fore, hand.Position - fore.Position, side * 0.55f + up * 0.75f + ahead * 0.25f, threat);
    }
}
