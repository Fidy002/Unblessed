using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// A warlord's visible body: a reshaped human on a human skeleton, moved by the same clips as the hero.
/// Purely local presentation: gameplay tells it what is happening, it never decides anything.
/// Clip times are set by hand, so a blow lands exactly in the window its AttackDef says.
public sealed partial class FiendRig : WarlordBody
{
    /// What it plays whatever it holds: files in Animations/<kind>.
    public static readonly string[] Clips = { "Idle", "Walk", "Run", Ahead, Behind, "Kneel_Down", "Kneel_Loop" };
    const string Ahead = "Arms_Ahead", Behind = "Arms_Behind"; // the rest of it, while arms that have grown on it strike
    /// Only the Veil was born with arms that have something to do of their own.
    public static string[] ClipsOf(string kind) => kind == nameof(Kind.Veil) ? Clips.Append(GrownArm.Gropes).ToArray() : Clips;

    // Seen at the size of a man: the speeds at which it only walks and only runs.
    const float WalkPace = 0.95f, JogPace = 5.1f;
    /// Degrees its back is bent in the movements all share, and in those of its kind.
    const float UsualHunch = 10f;
    public static float HunchOf(Kind kind) => kind switch { Kind.Bell => 13f, Kind.Saint => 4f, Kind.Root => 23f, Kind.Wax => 17f, Kind.Koloss => 10f, _ => 6f };

    enum Doing { Nothing, Attack, Arms, Stunned, Threat }

    Doing doing;
    Strike strike;
    AttackDef attack;
    float time, length, freeze, phase, yaw, hunch, size, crown;
    float usual, usualPace, hurry, hurryPace; // the bend of its back that lies in what it plays, and how much its speed bends it on top
    float reaching, reachingPace, reachTime; // how much of the stoop of its other arms there is
    Strike reach;
    float crouches; // seconds until it leaps, below 0 if it does not
    string moves; // where the movements of its weapon lie
    float cut; // the clips change with the next picture, and the old movement settles within this many seconds
    Figure figure;
    /// Its bones.
    public override Figure Body => figure;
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

    Joint[] spine, arms; // arms: both, from the shoulders down to the hands
    Quaternion[] held; // how the clip holds them, seen from its feet
    Joint head, armL, armR, foreL, foreR, handL, handR;
    readonly List<GeometryInstance3D> blades = new();
    Shine shine;

    /// Height of the topmost thing on it, above its feet.
    public override float Top => crown * size;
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
    public override float Limp => kneel.Share;

    // ---------- setup ----------

    public override void Build(WarlordGenome g, Vector3 where, float yawNow)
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
        arms = new[] { armR, foreR, handR, armL, foreL, handL };
        held = new Quaternion[arms.Length];
        spine = new[] { figure[Unblessed.Bone.Spine], figure[Unblessed.Bone.Chest], figure[Unblessed.Bone.UpperChest] }.Where(j => j != null).ToArray();
        moves = g.Weapon + "/";
        mixer = new Mixer(g.Kind.ToString(), figure, ClipsOf(g.Kind.ToString()).Concat(WarlordMoves.Names(g).Distinct().Select(n => moves + n)).ToArray());
        usual = UsualHunch;
        figure.Stand(where, Mathx.Yaw(facing), size);

        Lead = new ArmLead(this, spine[^1]);
        // Only a Veil has them: in pairs, the topmost first.
        grown = figure.Joints.Where(j => j.Name.StartsWith("extra_") && j.Name.Length == 8).OrderBy(j => j.Name, StringComparer.Ordinal).Select((upper, i) =>
        {
            Joint Below(Joint of) => Array.Find(figure.Joints, j => j.Parent == of);
            Joint fore = Below(upper), hand = Below(fore);
            float side = figure.Root.InverseTransformPoint(upper.Position).X > 0f ? -1f : 1f;
            return new GrownArm(Lead, mixer, upper, fore, hand, new[] { Below(hand) }, side, 0.05f + 0.07f * (i / 2) + (side < 0f ? 0.03f : 0f), 26f - 6f * (i / 2), i / 2 == 1);
        }).ToArray();
        Hold(g, 'r');
        if (g.Weapon == Weapon.TwinBlades) Hold(g, 'l');
        recoil = new Recoil(spine, head, armL, armR);
        footing = new Footing(figure);
        wade = Wade.Of(figure, size);
        kneel = new Kneel(figure, mixer, true) { Landed = () => Stomp(at + figure.Root.Forward * (0.3f * size), Mathx.Lerp(0.7f, 1.3f, Heft), false) };
        gait = new Gait(figure);
        stoop = new Stoop(figure, mixer);
        momentum = new Momentum(figure);
        Wear(g, parts);
        // No two have the same build. Only whole limbs grow, so nothing shears when they bend. The weapon keeps its size.
        head.LocalScale *= g.HeadScale;
        armL.LocalScale *= g.ArmLeft;
        armR.LocalScale *= g.ArmRight;
        weapons[0].It.LocalScale /= g.Weapon == Weapon.Bow ? g.ArmLeft : g.ArmRight;
        if (weapons.Count > 1) weapons[1].It.LocalScale /= g.ArmLeft;

        float girth = Mathx.Lerp(0.95f, 1.35f, Mathx.Inverse(0.8f, 1.55f, g.Bulk));
        FleshParts = new HurtBody(figure, size, girth);
        AddChild(corpse = new Corpse(figure, size, girth));
        Length = weapons[0].Tool?.Length ?? weapons[0].Tip * size;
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

    /// A Koloss carries weapons of its own.
    public static string ModelOf(Weapon weapon, bool koloss) => $"res://Art/{(koloss && weapon != Weapon.TwinBlades ? "Koloss" : "Arms")}/Models/{(weapon == Weapon.TwinBlades ? "Blade" : weapon)}.glb";

    void Hold(WarlordGenome g, char side)
    {
        if (Arming.Moves(g.Weapon))
        {
            var tool = new Wielded(new HeldWeapon(WeaponType.Called(g.Weapon.ToString()), figure, this), handR);
            tool.Grow();
            carried.Add(tool.Held.Body);
            weapons.Add(new Weaponry(tool));
            return;
        }
        Joint held = Grip(figure, side);
        steel = GD.Load<PackedScene>(ModelOf(g.Weapon, g.Kind == Kind.Koloss));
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

    public override void Attack(in AttackDef def, int move)
    {
        if (ArmMoves.Is(move)) StrikeSpare(def, move - ArmMoves.First);
        else StrikeOwn(def, move);
    }
    void StrikeOwn(in AttackDef def, int move)
    {
        attack = def;
        strike = WayOf(moves + WarlordMoves.NameOf(Genome, move));
        shoots = Arming.Shoots(Genome.Weapon, WarlordMoves.ArtOf(Genome, move));
        crouches = move == WarlordMoves.LeapIndex ? WarlordMoves.Crouch(Genome) : -1f;
        Begin(Doing.Attack, def.Duration, Mathf.Clamp((def.Windup - def.Hold) * 0.7f, 0.12f, 0.8f));
    }
    /// When it is drawn back and when it cuts is told by the markers in the movement itself.
    Strike WayOf(string clip)
    {
        string kind = Genome.Kind.ToString();
        return new Stroke(clip, GD.Load<Animation>(ClipLibrary.Path(kind, clip)), Array.Empty<string>()).Way;
    }
    readonly Dictionary<int, float> best = new();
    public override float Best(int move)
    {
        School school = WarlordMoves.Of(Genome);
        if (move < 0 || move >= school.Strokes.Length) return base.Best(move);
        if (best.TryGetValue(move, out float known)) return known;
        figure.Stand(Vector3.Zero, Quaternion.Identity, size);
        float there = Meeting.Of(mixer, school.Strokes[move], school.Bearings[move], weapons.ConvertAll(w => (weapons.IndexOf(w) == 0 ? "right" : "left", (Func<Edge>)(() =>
        {
            Vector3 fist = w.It.Position, along = w.Along * size;
            return new Edge(fist + along * w.Heel, fist + along * w.Tip);
        }))));
        figure.Stand(at, Mathx.Yaw(facing), size);
        return best[move] = there > 0f ? there : base.Best(move);
    }
    /// It strikes with its spare arms. which: see ArmBlows. The rest of it goes on walking.
    void StrikeSpare(in AttackDef def, int which) { attack = def; Begin(Doing.Arms, def.Duration, 0.35f); spare.Begin(which); reach = WayOf(spare.Backwards ? Behind : Ahead); }
    /// All it can do with them.
    public override ArmBlow[] ArmBlows => spare?.Blows ?? Array.Empty<ArmBlow>();
    /// Seconds since it began to strike with them. Below 0: it does not.
    public float ArmTime => doing == Doing.Arms ? time : -1f;
    public AttackDef ArmDef => attack;
    /// Down on its knees for so long.
    public override void Stun(float seconds) { Begin(Doing.Stunned, seconds, 0.3f); kneel.Set(true); }
    /// It is held down for at least so much longer.
    public override void Stay(float seconds) { if (doing == Doing.Stunned) length = Mathf.Max(length, time + seconds); }
    /// Where it is open while it kneels.
    public override Vector3 Weak => FleshParts.Belly(figure.Root.Forward);
    /// The edge of its weapon as it is now.
    public override Edge Blade => weapons[0].Trace.Now;
    public override float Size => size;
    /// A blow goes through it, whatever it is doing.
    public override void Flinch(Vector3 away, float degrees) => recoil.Hit(away, degrees);
    /// Gathers itself, then rears up with its arms wide. Held until the last moment.
    public override void Threaten(float seconds) => Begin(Doing.Threat, seconds, 0.5f);
    public void Rest() { kneel.Set(false); if (doing != Doing.Nothing) { doing = Doing.Nothing; cut = 0.6f; } }
    /// It dies of this blow and comes apart, unless the weapon was blunt.
    public override void Fall(Vector3 push, bool whole = false)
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
    public override void Freeze(float seconds) => freeze = Mathf.Max(freeze, seconds);

    protected override void Give() => gait.Give(0.06f);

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
    public override void Step(float dt, Vector3 where, float yawNow)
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
        weapons[0].Tool?.Step(freeze > 0f ? 0f : dt, doing == Doing.Attack ? time : -1f, attack, shoots, at, Facing);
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
            case Doing.Threat: mixer.Show(moves + "Threaten", time / length * mixer.Length(moves + "Threaten"), 1f); break;
            case Doing.Stunned: mixer.Loop("Idle", Clock.Now, 1f); break;
            default: Walk(dt); break;
        }
        if (doing is not (Doing.Nothing or Doing.Arms)) yaw = Mathx.Damp(yaw, 0f, ref yawPace, 0.14f, dt);

        // A new movement takes over at once and Momentum hides the seam. Within one, paces blend into each other.
        float step = cut > 0f ? 1f : Mathx.Fade(9f, dt);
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

    void PlayAttack() => mixer.Show(strike.Clip, strike.At(time, attack, crouches), 1f);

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
        phase = Mathx.Repeat(phase + direction * speed / Mathx.Lerp(mixer.Stride("Walk"), mixer.Stride("Run"), jog) * dt, 1f);
        mixer.Loop("Idle", Clock.Now, 1f - moving);
        mixer.Show("Walk", phase * mixer.Length("Walk"), moving * (1f - jog));
        mixer.Show("Run", phase * mixer.Length("Run"), moving * jog);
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
        figure.Stand(at, Mathx.Yaw(facing + yaw), size);
        Ground = Floor.Under(at, 0.5f, 14.5f, out float floor) ? floor : at.Y;
        if (dt <= 0f) return 0f; // the still of a hit
        momentum.Apply(dt);
        for (int i = 0; i < held.Length; i++) held[i] = (figure.Root.Rotation.Inverse() * arms[i].Rotation).Normalized();
        Vector3 up = Vector3.Up, right = figure.Root.Right;
        float pace = velocity.Length();
        int foot = gait.Step(dt, at.Y, size, right);
        if (foot >= 0 && at.Y - Ground < 0.4f) Stomp(gait.Foot(foot), Mathx.Lerp(0.3f, 1f, Heft) * Mathx.Lerp(0.7f, 1.1f, pace / 3f), true);
        Lean(dt, pace, up, right);
        Crouch(dt);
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
            (Heel, Thick) = Arming.Steel(kind);
        }

        /// One with something on it that moves by itself.
        public readonly Wielded Tool;
        public Weaponry(Wielded tool) => (Tool, It, Heel, Tip, Thick) = (tool, tool.Held.Grip, tool.Held.Type.Heel, tool.Held.Type.Tip, tool.Thick);

        public Vector3 Along => Tool?.Held.Along ?? It.TransformDirection(Vector3.Up);
    }

    readonly List<Weaponry> weapons = new();
    readonly List<Edge> edges = new();
    PackedScene steel;
    Color hot; // the colour of its element, as bright as it gets
    bool bare, shoots;
    float sweptAt;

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
    public override Vector3 Hand => weapons[0].It.Position;

    /// It has thrown its weapon, or has it back.
    public override void Disarm(bool gone)
    {
        bare = gone;
        foreach (GeometryInstance3D blade in blades) blade.Visible = !gone;
    }

    /// Its weapon once more, glowing, to be thrown: the point ahead, the middle of it where the object is. share: of its size.
    public override Node3D Copy(float share = 1f)
    {
        if (weapons[0].Tool != null) return weapons[0].Tool.Copy(share);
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

    /// Metres from its middle to where a blow from above meets the ground.
    public override float Front => Reach * 0.75f;

    Wade wade;

    void Sweep(float dt)
    {
        bool blow = doing == Doing.Attack;
        bool live = blow && !bare && !shoots && attack.WasLive(sweptAt, time), near = blow && !bare && !shoots && time > attack.Windup - 0.07f && time < attack.Windup + attack.Active + 0.04f;
        sweptAt = blow ? time : 0f;
        foreach (Weaponry w in weapons)
        {
            Vector3 fist = w.It.Position, along = w.Along * size;
            w.Trace.Push(w.Tool?.Now(blow ? 1f + attack.Longer : 1f) ?? new Edge(fist + along * w.Heel, fist + along * (w.Tip * (blow ? 1f + attack.Longer : 1f))), dt);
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
        if (w.Tool != null) return;
        Vector3 fist = w.It.Position, along = w.Along * (w.Tip * size);
        float drop = Ground + 0.04f * size - fist.Y;
        if (along.Y >= drop) return;
        drop = Mathf.Max(drop, -along.Length() * 0.99f);
        Vector3 flat = along.Flat().Normalized() * Mathf.Sqrt(along.LengthSquared() - drop * drop);
        TwoBone.Aim(w.It.Parent, along, flat + Vector3.Up * drop, 1f);
    }

    bool Thrusting => doing == Doing.Attack && attack.Swing == Swing.Thrust;
    bool Casting => doing == Doing.Attack && attack.Swing == Swing.Cast;

    /// The movements hold it as all of its kind stand. This one may be bent more or less, looks ahead while it walks sideways,
    /// and leans into its step. Its arms strike where they strike in the movement, however bent its back is.
    void Lean(float dt, float pace, Vector3 up, Vector3 right)
    {
        bool blow = doing is Doing.Attack or Doing.Threat;
        hurry = Mathx.Damp(hurry, doing == Doing.Attack ? 1f : 0f, ref hurryPace, 0.2f, dt);
        usual = Mathx.Damp(usual, blow ? UsualHunch : HunchOf(Genome.Kind), ref usualPace, 0.2f, dt);
        float more = (hunch - usual) * (1f - 0.6f * striking) * (1f - threat), each = 1f / spine.Length;
        foreach (Joint bone in spine) bone.Rotation = Mathx.Turn(-yaw * each, up) * Mathx.Turn((more + pace * hurry) * each, right) * bone.Rotation;
        head.Rotation = Mathx.Turn(-0.7f * more, right) * head.Rotation;
        float firm = Mathf.Max(striking, threat);
        if (firm > 0.002f) for (int i = 0; i < arms.Length; i++) arms[i].Rotation = Mathx.Between(arms[i].Rotation, figure.Root.Rotation * held[i], firm);
    }

    /// Its spare arms strike: the rest of it goes down for that, and goes on walking.
    void Crouch(float dt)
    {
        bool on = doing == Doing.Arms;
        if (on) reachTime = reach.At(time, attack);
        reaching = Mathx.Damp(reaching, on ? 1f : 0f, ref reachingPace, on ? 0.05f : 0.25f, dt);
        if (reach.Clip != null) stoop.Add(reach.Clip, reachTime, reaching);
    }
}
