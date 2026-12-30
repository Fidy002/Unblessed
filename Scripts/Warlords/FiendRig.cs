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
    /// All it plays. A file of that name in Animations/<kind> is played instead of the one from the library.
    public static readonly string[] Clips = { "Sword_Idle", "Walk_Loop", "Jog_Fwd_Loop", "Sword_Regular_A", "Sword_Regular_B", "Sword_Regular_C", "Sword_Heavy_Combo" };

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

    enum Doing { Nothing, Attack, Arms, Stunned, Threat }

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
    Corpse corpse;
    readonly List<Node3D> carried = new(); // what it holds
    Gait gait;
    Stoop stoop;
    Footing footing;
    float threat, striking, glow; // eased, never switched
    float threatPace, strikingPace, yawPace;
    Vector3 velocity, lastPosition, at;
    float facing; // degrees
    bool anew;

    Joint[] spine;
    Joint head, armL, armR, foreL, foreR, handL, handR;
    readonly List<GeometryInstance3D> blades = new();
    Shine shine;

    /// Height of the topmost thing on it, above its feet.
    public float Top => crown * size;
    /// 0 for the slightest of them, 1 for a giant.
    public float Heft { get; private set; }
    /// Metres to the top of the skull of its model, before it is scaled.
    public float Stature { get; private set; }
    /// 0 to 1 while it rears up, and while it strikes.
    public float Threat => threat;
    public float Striking => striking;
    public Vector3 Velocity => velocity;
    /// Its feet, and the way they go.
    public Vector3 At => at;
    public float Yaw => facing;
    public Quaternion Facing => Mathx.Yaw(facing);
    public ArmLead Lead { get; private set; }
    /// The average colour of its skin.
    public Color Flesh { get; private set; }
    /// The parts of it that are bare skin, and what covers them, if anything. Whatever grows skin of its own later puts it on as well.
    public MeshInstance3D[] Skin { get; private set; }
    public SkinCoat Coat { get; set; }
    static bool IsSkin(string part) => part == "Body" || part.StartsWith("Arms") && !part.StartsWith("ArmsGear");
    /// A die of its own, so names and traits stay as they are whatever can grow.
    public static Rng GrowthDie(WarlordGenome g) => new(unchecked(g.Seed * 486187739 + 7));
    public Joint Bone(Unblessed.Bone bone) => figure[bone];
    /// From now on this node goes wherever that joint goes.
    public void Carry(Joint joint, Node3D node) => figure.Carry(joint, node);

    BodyMap map;
    GrownArm[] grown;
    List<Growth> growths;
    SpareArmGrowth spare; // null: it has only the arms it was born with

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
        crown = parts.Where(p => p.Name == "Body" || p.Name == "Crown" || p.Name == "Head" + g.Mask).Max(p => p.GetAabb().End.Y);

        head = figure[Unblessed.Bone.Head];
        Stature = figure.Rest[head.Index].Origin.Y + 0.21f;
        size = 1.8f * g.Height / Stature;
        hunch = g.Hunch;
        Heft = g.Heft;
        Ground = where.Y;
        armL = figure[Unblessed.Bone.LeftUpperArm]; armR = figure[Unblessed.Bone.RightUpperArm];
        foreL = figure[Unblessed.Bone.LeftLowerArm]; foreR = figure[Unblessed.Bone.RightLowerArm];
        handL = figure[Unblessed.Bone.LeftHand]; handR = figure[Unblessed.Bone.RightHand];
        spine = new[] { figure[Unblessed.Bone.Spine], figure[Unblessed.Bone.Chest], figure[Unblessed.Bone.UpperChest] }.Where(j => j != null).ToArray();
        mixer = new Mixer(g.Kind.ToString(), figure, Clips);
        figure.Stand(where, Mathx.Yaw(facing), size);

        Lead = new ArmLead(this, spine[^1]);
        // Only a Veil has them: in pairs, the topmost first.
        grown = figure.Joints.Where(j => j.Name.StartsWith("extra_") && j.Name.Length == 8).OrderBy(j => j.Name, StringComparer.Ordinal).Select((upper, i) =>
        {
            Joint Below(Joint of) => Array.Find(figure.Joints, j => j.Parent == of);
            Joint fore = Below(upper), hand = Below(fore);
            float side = figure.Root.InverseTransformPoint(upper.Position).X > 0f ? -1f : 1f;
            return new GrownArm(Lead, upper, fore, hand, new[] { Below(hand) }, side, 0.05f + 0.07f * (i / 2) + (side < 0f ? 0.03f : 0f), 26f - 6f * (i / 2), i / 2 == 1, i * 1.9f);
        }).ToArray();
        Hold(g, 'r');
        if (g.Weapon == Weapon.TwinBlades) Hold(g, 'l');
        recoil = new Recoil(spine, head, armL, armR);
        footing = new Footing(figure);
        wade = Wade.Of(figure, size);
        kneel = new Kneel(figure, spine, true) { Landed = () => Stomp(at + figure.Root.Forward * (0.3f * size), Mathx.Lerp(0.7f, 1.3f, Heft), false) };
        gait = new Gait(figure);
        stoop = new Stoop(figure, spine);
        momentum = new Momentum(figure);
        Wear(g, parts);
        // No two have the same build. Only whole limbs grow, so nothing shears when they bend. The weapon keeps its size.
        head.LocalScale *= g.HeadScale;
        armL.LocalScale *= g.ArmLeft;
        armR.LocalScale *= g.ArmRight;
        weapons[0].It.LocalScale /= g.ArmRight;
        if (weapons.Count > 1) weapons[1].It.LocalScale /= g.ArmLeft;

        float girth = Mathx.Lerp(0.95f, 1.35f, Mathx.Inverse(0.8f, 1.55f, g.Bulk));
        FleshParts = new HurtBody(figure, size, girth);
        AddChild(corpse = new Corpse(figure, size, girth));
        Length = weapons[0].Tip * size;
        Reach = 0.7f * size + Length;
        foreach (Weaponry w in weapons) w.Trail = Stage.Add(new BladeTrail(shine.Rim * 1.1f, 0.3f));

        map = new BodyMap(g.Kind, figure, name => Array.Exists(parts, p => p.Name == name && p.Visible));
        Flesh = g.Skin * map.Flesh;
        Skin = parts.Where(p => IsSkin(p.Name)).ToArray();
        // The model of the Koloss comes in its clean skin, which only a coat of bone brings out.
        if (g.Kind == Kind.Koloss) foreach (MeshInstance3D part in Skin) part.MaterialOverride = GD.Load<ShaderMaterial>("res://Art/Koloss/Materials/Painted.tres");
        Rng die = GrowthDie(g);
        growths = SkinCoat.Heed(Growth.Draw(g.Kind, ref die));
        foreach (Growth growth in growths)
        {
            growth.Attach(this, map, ref die);
            if (growth is SpareArmGrowth arms) spare = arms;
        }
        Step(1e-3f, where, yawNow);
    }

    public override void _ExitTree()
    {
        foreach (Weaponry w in weapons) if (IsInstanceValid(w.Trail)) w.Trail.QueueFree();
        foreach (Growth growth in growths) growth.Gone();
    }

    /// The grip runs from the little finger to the index finger, and the edge leads with the knuckles.
    public static Joint Grip(Figure figure, char side)
    {
        Vector3 Rest(string name) => figure.Rest[figure.Find(name).Index].Origin;
        Joint fist = figure.Find("hand_" + side);
        Transform3D hand = figure.Rest[fist.Index];
        Vector3 up = (Rest("index_01_" + side) - Rest("pinky_01_" + side)).Normalized(), along = (Rest("middle_01_" + side) - hand.Origin).Normalized();
        Quaternion turned = Mathx.Look(Mathx.Cross(-along, up), up), from = hand.Basis.GetRotationQuaternion().Inverse();
        return new Joint("weapon", fist)
        {
            LocalPosition = from * (hand.Origin.Lerp(Rest("middle_01_" + side), 0.85f) + Vector3.Down * 0.035f - hand.Origin),
            LocalRotation = from * turned
        };
    }

    void Hold(WarlordGenome g, char side)
    {
        Joint held = Grip(figure, side);
        // A Koloss carries weapons of its own.
        steel = GD.Load<PackedScene>($"res://Art/{(g.Kind == Kind.Koloss ? "Koloss" : "Arms")}/Models/{(g.Weapon == Weapon.TwinBlades ? "Blade" : g.Weapon)}.glb");
        Node3D weapon = steel.Instantiate<Node3D>();
        AddChild(weapon);
        carried.Add(weapon);
        figure.Carry(held, weapon);
        var metal = weapon.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>().ToArray();
        blades.AddRange(metal);
        weapons.Add(new Weaponry(held, g.Weapon, metal.Max(m => m.GetAabb().End.Y)));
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
                "CandlesL" => !g.PauldronLeft,
                "CandlesR" => !g.PauldronRight,
                "Extra" => g.Adorned,
                "Robe" => g.Robe,
                "Back" => g.Mantle,
                "BracerL" => g.BracerLeft,
                "BracerR" => g.BracerRight,
                _ when name.StartsWith("Head") => name == "Head" + g.Mask,
                _ => g.Arms >= 6 || !name.StartsWith("Arms3") && !name.StartsWith("ArmsGear3")
            };
            if (IsSkin(name)) Dye(part, g.Skin);
            else if (name is "Skirt" or "Robe") Dye(part, cloth);
            // The skeleton stands wherever the body goes, but the engine only knows the box of the bind pose.
            part.ExtraCullMargin = 6f;
        }
        float most = Mathf.Max(shine.Rim.R, Mathf.Max(shine.Rim.G, shine.Rim.B));
        hot = new Color(shine.Rim.R / most, shine.Rim.G / most, shine.Rim.B / most);
        foreach (GeometryInstance3D blade in blades) blade.SetInstanceShaderParameter("glow_colour", hot);
        if (g.Kind == Kind.Koloss && g.Mask == Mask.Skull && !g.Mantle) return; // nothing burns on that one
        // What burns on it also lights it.
        var lamp = new OmniLight3D { LightColor = g.Kind == Kind.Veil ? new Color(0.45f, 0.65f, 1f) : g.Kind == Kind.Koloss && g.Mask == Mask.Diver ? new Color(0.35f, 1f, 0.6f) : new Color(1f, 0.55f, 0.25f), OmniRange = 10.5f, LightEnergy = 5f, OmniAttenuation = 1.4f };
        AddChild(lamp);
        figure.Carry(head, lamp, new Transform3D(Basis.Identity, figure.Rest[head.Index].Basis.GetRotationQuaternion().Inverse() * new Vector3(0f, 0.15f, 0.4f)));
    }

    /// The clean materials know what of them takes a colour, the painted skins take it all over.
    static void Dye(GeometryInstance3D part, Color colour)
    {
        part.SetInstanceShaderParameter("dye", colour);
        Color linear = colour.SrgbToLinear();
        part.SetInstanceShaderParameter("tint", new Vector3(linear.R, linear.G, linear.B));
    }

    // ---------- cues from gameplay ----------

    public void Attack(in AttackDef def) { attack = def; strike = StrikeOf(def); anew = true; Begin(Doing.Attack, def.Duration, Mathf.Clamp((def.Windup - def.Hold) * 0.7f, 0.12f, 0.8f)); }
    /// It strikes with its spare arms. which: see ArmBlows. The rest of it goes on walking.
    public void Attack(in AttackDef def, int which) { attack = def; anew = true; Begin(Doing.Arms, def.Duration, 0.35f); spare.Begin(which); }
    /// All it can do with them.
    public ArmBlow[] ArmBlows => spare?.Blows ?? Array.Empty<ArmBlow>();
    /// Seconds since it began to strike with them. Below 0: it does not.
    public float ArmTime => doing == Doing.Arms ? time : -1f;
    public AttackDef ArmDef => attack;
    /// Down on its knees for so long.
    public void Stun(float seconds) { Begin(Doing.Stunned, seconds, 0.3f); kneel.Set(true); }
    /// It is held down for at least so much longer.
    public void Stay(float seconds) { if (doing == Doing.Stunned) length = Mathf.Max(length, time + seconds); }
    /// Where it is open while it kneels.
    public Vector3 Weak => FleshParts.Belly(figure.Root.Forward);
    /// The edge of its weapon as it is now.
    public Edge Blade => weapons[0].Trace.Now;
    public float Size => size;
    /// A blow goes through it, whatever it is doing.
    public void Flinch(Vector3 away, float degrees) => recoil.Hit(away, degrees);
    /// Gathers itself, then rears up with its arms wide. Held until the last moment.
    public void Threaten(float seconds) => Begin(Doing.Threat, seconds, 0.5f);
    public void Rest() { kneel.Set(false); if (doing != Doing.Nothing) { doing = Doing.Nothing; cut = 0.6f; } }
    /// It dies of this blow and comes apart, unless the weapon was blunt.
    public void Fall(Vector3 push, bool whole = false)
    {
        if (corpse.Lies) return;
        velocity = Vector3.Zero;
        foreach (GeometryInstance3D blade in blades) blade.SetInstanceShaderParameter("heat", 0f);
        foreach (Growth growth in growths) growth.Die();
        var more = new List<SpareLimb>();
        foreach (GrownArm arm in grown) if (Array.IndexOf(grown, arm) < 4 || Genome.Arms >= 6) more.Add(new SpareLimb(arm.Upper, arm.Fore, arm.Hand));
        foreach (Growth growth in growths) more.AddRange(growth.Limbs);
        corpse.Fall(push, whole ? 0 : Chance.Range(2, 5), carried, more);
    }
    /// Hit-stop on this body only, so one player's hit never pauses another's game.
    public void Freeze(float seconds) => freeze = Mathf.Max(freeze, seconds);

    /// Something of its weight hits the ground: a foot, a weapon, or all of it. force 1 is a giant's step.
    public void Stomp(Vector3 where, float force, bool step)
    {
        where.Y = Ground;
        Dust.Burst(where, 2f * force);
        Sfx.Play(step ? Sound.Stomp : Sound.Slam, where, Mathx.Clamp01(force), Mathx.Lerp(0.95f, 0.75f, Heft));
        if (Snow.At(where)) Sfx.Play(Sound.SnowLand, where, Mathx.Clamp01(force) * 0.8f, 0.7f);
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
        if (corpse.Lies)
        {
            corpse.Follow();
            map.Follow();
            foreach (Growth growth in growths) growth.Follow(dt);
            foreach (Weaponry w in weapons) w.Trail.Draw(dt);
            return;
        }
        Animate(dt);
        Settle(dt);
        wade.Step(dt);
        figure.Show();
        Sweep(dt);
        foreach (Weaponry w in weapons) w.Trail.Draw(dt);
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
            default: Walk(dt); break;
        }
        if (doing is not (Doing.Nothing or Doing.Arms)) yaw = Mathx.Damp(yaw, 0f, ref yawPace, 0.14f, dt);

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
        phase = Mathx.Repeat(phase + direction * speed / Mathx.Lerp(mixer.Stride("Walk_Loop", WalkStride), mixer.Stride("Jog_Fwd_Loop", JogStride), jog) * dt, 1f);
        mixer.Loop("Sword_Idle", Clock.Now * 0.8f, 1f - moving);
        mixer.Show("Walk_Loop", phase * mixer.Length("Walk_Loop"), moving * (1f - jog));
        mixer.Show("Jog_Fwd_Loop", phase * mixer.Length("Jog_Fwd_Loop"), moving * jog);
    }

    void Settle(float passed)
    {
        float dt = Stance(passed);
        map.Follow();
        foreach (Growth growth in growths) growth.Follow(dt);
    }

    /// Returns how much of that time has gone by for it.
    float Stance(float passed)
    {
        float dt = freeze > 0f ? 0f : passed;
        if (freeze > 0f) { freeze -= passed; momentum.ShowAgain(); }
        // Its blows from above come down to the left of it, the more it stoops: it turns in, so they come down in front.
        if (dt > 0f) aside = Mathx.Damp(aside, doing == Doing.Attack && attack.Swing is Swing.Overhead or Swing.Cast ? (6f + 0.25f * hunch) * striking : 0f, ref asidePace, 0.15f, dt);
        figure.Stand(at, Mathx.Yaw(facing + yaw + aside), size);
        Ground = Floor.Under(at, 0.5f, 14.5f, out float floor) ? floor : at.Y;
        if (dt <= 0f) return 0f; // the still of a hit
        momentum.Apply(dt);
        Vector3 up = Vector3.Up, right = figure.Root.Right, ahead = figure.Root.Forward;
        float pace = velocity.Length();
        int foot = gait.Step(dt, at.Y, size, Heft, Mathx.Clamp01(pace / size), right);
        if (foot >= 0 && at.Y - Ground < 0.4f) Stomp(gait.Foot(foot), Mathx.Lerp(0.3f, 1f, Heft) * Mathx.Lerp(0.7f, 1.1f, pace / 3f), true);
        float breath = Mathf.Sin(Clock.Now * 1.8f);
        float lean = Mathx.Lerp(hunch * (1f - 0.6f * striking) + breath * 1.5f + pace + (spare?.Push ?? 0f), -16f, threat);
        float each = 1f / spine.Length;
        foreach (Joint bone in spine)
            bone.Rotation = Mathx.Turn(-yaw * each, up) * Mathx.Turn(lean * each, right) * Mathx.Turn(gait.Roll * each, ahead) * bone.Rotation;
        head.Rotation = Mathx.Turn(-hunch * 0.7f * (1f - threat) + 20f * threat, right) * Mathx.Turn(6f * threat, ahead) * head.Rotation;
        Spread(armL, foreL, handL, -right, up, ahead);
        Spread(armR, foreR, handR, right, up, ahead);
        if (threat > 0.001f)
            for (int i = 0; i < weapons.Count; i++) TwoBone.Aim(weapons[i].It.Parent, weapons[i].Along, up + right * (i == 0 ? 0.45f : -0.45f), threat);
        Bend(dt, ahead, right);
        Stab(dt);
        foreach (Weaponry w in weapons) KeepOffGround(w);
        recoil.Apply(passed);
        kneel.Apply(dt, Ground);
        footing.Apply(dt, size, kneel.Share < 0.1f);
        Lead.Record(dt);
        foreach (GrownArm arm in grown) arm.Pose(Lead, dt, striking, threat, Limp);
        momentum.Remember();
        return dt;
    }

    // ---------- the weapon ----------

    /// What it holds, and how much of it cuts, in metres of the model.
    sealed class Weaponry
    {
        public readonly Joint It;
        public readonly float Heel, Tip, Thick;
        public readonly BladeTrace Trace = new();
        public BladeTrail Trail;

        public Weaponry(Joint it, Weapon kind, float tip)
        {
            It = it;
            Tip = tip;
            (Heel, Thick) = kind switch
            {
                Weapon.Cleaver => (0.15f, 0.1f),
                Weapon.Maul => (0.25f, 0.17f),
                Weapon.Spear => (0.2f, 0.07f),
                _ => (0.12f, 0.07f)
            };
        }

        public Vector3 Along => It.TransformDirection(Vector3.Up);
    }

    readonly List<Weaponry> weapons = new();
    readonly List<Edge> edges = new();
    PackedScene steel;
    Color hot; // the colour of its element, as bright as it gets
    bool bare;
    float sweptAt, stab, stabPace, aside, asidePace, course;

    /// All it cuts with, as it is right now. Nothing while it has thrown its weapon.
    public IReadOnlyList<Edge> Edges
    {
        get
        {
            edges.Clear();
            if (!bare) foreach (Weaponry w in weapons) edges.Add(w.Trace.Now);
            return edges;
        }
    }

    /// Where it holds its weapon.
    public Vector3 Hand => weapons[0].It.Position;

    /// It has thrown its weapon, or has it back.
    public void Disarm(bool gone)
    {
        bare = gone;
        foreach (GeometryInstance3D blade in blades) blade.Visible = !gone;
    }

    /// Its weapon once more, glowing, to be thrown: the point ahead, the middle of it where the object is. share: of its size.
    public Node3D Copy(float share = 1f)
    {
        float scale = size * share;
        var root = new Node3D();
        Node3D it = steel.Instantiate<Node3D>();
        root.AddChild(it);
        it.Transform = new Transform3D(new Basis(Mathx.FromTo(Vector3.Up, Mathx.Ahead)).Scaled(Vector3.One * scale), -Mathx.Ahead * (weapons[0].Tip * 0.5f * scale));
        foreach (GeometryInstance3D part in it.FindChildren("*", "MeshInstance3D", true, false).Cast<GeometryInstance3D>())
        {
            part.SetInstanceShaderParameter("glow_colour", hot);
            part.SetInstanceShaderParameter("heat", 0.75f);
        }
        return root;
    }

    /// Metres from its middle to the point of its weapon, arm stretched out.
    public float Reach { get; private set; }
    /// Metres from its fist to that point.
    public float Length { get; private set; }
    /// Metres from its middle to where a blow from above meets the ground.
    public float Front => Reach * 0.75f;
    /// Where it can be hit.
    public HurtBody FleshParts { get; private set; }
    /// Called after it has moved, once for each weapon and picture in which that can cut: the way of the blade, and how thick it is.
    public Action<BladeTrace, float> Swept { get; set; }

    Wade wade;

    void Sweep(float dt)
    {
        bool blow = doing == Doing.Attack;
        bool live = blow && !bare && attack.WasLive(sweptAt, time), near = blow && !bare && time > attack.Windup - 0.07f && time < attack.Windup + attack.Active + 0.04f;
        sweptAt = blow ? time : 0f;
        foreach (Weaponry w in weapons)
        {
            Vector3 fist = w.It.Position, along = w.Along * size;
            w.Trace.Push(new Edge(fist + along * w.Heel, fist + along * (w.Tip * (blow ? 1f + attack.Longer : 1f))), dt);
            float light = live && w.Trace.Cuts ? attack.Heavy ? 1.3f : 1f : near ? 0.1f : 0f;
            if (Thrusting) w.Trail.AddStab(w.Trace, 2f * w.Thick * size, light * 1.5f, dt);
            else w.Trail.Add(w.Trace, light, dt);
            if (!live) continue;
            Swept?.Invoke(w.Trace, w.Thick * size);
            Snow.Cut(w.Trace, w.Thick * size);
        }
    }

    /// Stone stops steel: a point that would go under slides along the ground instead.
    void KeepOffGround(Weaponry w)
    {
        Vector3 fist = w.It.Position, along = w.Along * (w.Tip * size);
        float drop = Ground + 0.04f * size - fist.Y;
        if (along.Y >= drop) return;
        drop = Mathf.Max(drop, -along.Length() * 0.99f);
        Vector3 flat = along.Flat().Normalized() * Mathf.Sqrt(along.LengthSquared() - drop * drop);
        TwoBone.Aim(w.It.Parent, along, flat + Vector3.Up * drop, 1f);
    }

    bool Thrusting => doing == Doing.Attack && attack.Swing == Swing.Thrust;
    bool Casting => doing == Doing.Attack && attack.Swing == Swing.Cast;

    // How far a sweep has come: a little back from where it begins, 0 drawn back, 1 all the way round. See Strike.
    static readonly Strike Course = new("", 0.3f, 0f, 0.1f, 0.9f, 1f);

    /// Down to the size of men for every blow. A sweep mows low from one side to the other; what comes from above rears up
    /// first and then goes down with the whole body.
    void Bend(float dt, Vector3 ahead, Vector3 right)
    {
        bool blow = doing == Doing.Attack, arms = doing == Doing.Arms, above = blow && attack.Swing is Swing.Overhead or Swing.Cast, spins = blow && attack.Swing == Swing.Spin;
        float live = attack.Windup + attack.Active;
        bool down = blow && time < live + attack.Recovery * 0.45f && (!above || time > attack.Windup - 0.2f) || arms && time < live + attack.Recovery * 0.3f;
        float knees = down ? 1f : above && time < attack.Windup ? 0.25f : 0f;
        // An arm in its back strikes at whoever stands there: then it only goes into its knees. Turning around itself it stays more upright.
        stoop.Bow(dt, knees, knees * (arms && spare.Backwards ? 0f : spins ? 0.6f : 1f), above && down ? 0.12f : down ? 0.26f : 0.4f, size, ahead, right);

        if (blow) course = Course.At(time, attack); // cut short, it stays where it was until it has faded
        float p = course;
        bool twins = weapons.Count > 1;
        for (int i = 0; i < weapons.Count; i++)
        {
            // The left blade does what the right one does, mirrored; with two of them the cut from the other side is its own.
            float side = i == 0 ? 1f : -1f, round = stoop.Outward(i, ahead);
            bool leads = attack.Swing switch
            {
                Swing.Side => i == 0,
                Swing.Back => i == (twins ? 1 : 0),
                Swing.Thrust => false,
                _ => true
            };
            Vector3 way = attack.Swing switch
            {
                Swing.Spin => new Vector3(round, round, 0.8f),
                Swing.Side => new Vector3(Mathx.Lerp(85f, -35f, p) * side, Mathx.Lerp(120f, -75f, p) * side, 0.7f),
                Swing.Back when twins => new Vector3(Mathx.Lerp(85f, -35f, p) * side, Mathx.Lerp(120f, -75f, p) * side, 0.7f),
                Swing.Back => new Vector3(Mathx.Lerp(-35f, 80f, p), Mathx.Lerp(-110f, 110f, p), 0.7f),
                _ => new Vector3(-8f * side, -4f * side, 0.1f)
            };
            bool low = blow && leads && !bare && (!above || time > attack.Windup + attack.Active * 0.1f) && time < live + attack.Recovery * 0.45f;
            stoop.Guide(i, dt, low ? 1f : 0f, above && low ? 0.07f : low ? 0.2f : spins ? 0.25f : 0.35f, anew, way, ahead, Ground, size, weapons[i].It, Vector3.Up, weapons[i].Tip * size);
        }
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
        TwoBone.Aim(handR, weapons[0].Along, (goal - hand).Normalized(), stab);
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
