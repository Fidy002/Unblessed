using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// The body of anything that is a file in Data/Bodies: on two legs or four, with wings, on somebody's back, with as many arms as it likes.
/// How it moves are files in Animations, with few keys. Added here is only what none of them can know: the ground, the pace, who strikes it.
public sealed partial class CreatureRig : WarlordBody
{
    /// Every body has these. Clips of its blows: see its moveset.
    public static readonly string[] Always = { "Idle", "Walk", "Run", "Threat", "Stun", "Leap", "Rite", "Fall" };
    public static readonly string[] InAir = { "Fly", "Glide" }, InSaddle = { "Ride" };
    public static IEnumerable<string> Needs(BodyType type) => Always.Concat(type.Flies ? InAir : Array.Empty<string>()).Concat(type.Mount != "" ? InSaddle : Array.Empty<string>());

    enum Doing { Nothing, Attack, Stunned, Threat, Dead }

    /// What cuts, as long as its blow says so.
    sealed class Claw
    {
        public string Name;
        public Joint On;
        public Vector3 Heel, Tip; // seen from that joint
        public float Thick;
        public readonly BladeTrace Trace = new();
        public BladeTrail Trail;
        public Edge Now(float longer) => Tool?.Now(longer) ?? (Loose != null ? new(Loose.Along(0.35f), Loose.End) : Taut != null ? Taut() : Stiff(longer));
        public Chain Loose; // null: it is not a chain
        public Func<Edge> Taut; // the chain between the two
        public Wielded Tool; // null: it is stiff
        public Edge Stiff(float longer) => Tool?.Stick(longer) ?? (Loose != null ? new(On.Position + On.Forward * (0.35f * Loose.Length), On.Position + On.Forward * (longer * Loose.Length)) : new(On.TransformPoint(Heel), On.TransformPoint(Heel.Lerp(Tip, longer))));
    }

    readonly BodyType type;
    readonly List<Claw> claws = new();
    readonly List<(Vector3, float)> posts = new();
    Figure figure;
    Mixer mixer;
    Momentum momentum;
    Treads treads;
    Coils coils; // null: it stands on legs
    float winds = 1f, windsPace;
    Joint[] spine;
    Joint weak, seat;
    School school;
    Shine shine;
    AttackDef attack;
    Stroke stroke;
    Doing doing;
    float time, length, freeze, sweptAt, cycle, beat, cut;
    float moving, movingPace, run, runPace, going, goingPace, air, airPace, soar, soarPace, lies, liesPace, limp, limpPace, yawRate;
    float facing, lastYaw, falls;
    PackedScene steel; // null: it carries nothing
    readonly List<MeshInstance3D> blades = new();
    Joint hand;
    float tip, crouches = -1f; // crouches: seconds until it leaps, if it does
    Wielded tool; // null: nothing it holds moves by itself
    bool bare; // it has thrown it
    bool shoots; // this blow is a shot
    int cuts; // which of its cuts it is at
    Vector3 at, last, velocity, lean, leanPace, bend, bendPace;
    float walkStride, runStride;

    public CreatureRig() { }
    public CreatureRig(BodyType type) => this.type = type;

    public override Figure Body => figure;
    float size;
    public override float Size => size;
    public override float Top => type.Tall * Size;
    public override float Front => type.Front * Size;
    public override Edge Blade => claws.Count > 0 ? claws[0].Trace.Now : new Edge(at, at + Vector3.Up);
    public override float Limp => limp;
    public override Vector3 Weak => weak.TransformPoint(type.Weak);
    public override Vector3 Hand => hand?.Position ?? Blade.Heel;
    public override void Disarm(bool gone)
    {
        bare = gone;
        foreach (MeshInstance3D blade in blades) blade.Visible = !gone;
    }
    /// It is off the ground, 0 to 1.
    public float Air => air;

    /// Whoever it sits on. Null: it stands on its own feet.
    public CreatureRig On { get; set; }
    /// Whom it holds on its chain. Null: nobody, or nobody any more.
    public CreatureRig Led { get; set; }
    /// Where it holds the chain, or where the chain hangs from it.
    public Vector3 Fist => tied.TransformPoint(type.ChainAt);
    Joint tied;
    Chain leash;
    /// Where somebody sits on it, and how that is turned.
    public (Vector3 at, Quaternion turn) Seat => (seat.TransformPoint(type.Seat), (seat.Rotation * figure.Rest[seat.Index].Basis.GetRotationQuaternion().Inverse()).Normalized());
    /// Metres its hips are above its feet while it sits.
    public float Sits => type.Sits * Size;

    public override IReadOnlyList<(Vector3 at, float radius)> Posts
    {
        get
        {
            posts.Clear();
            if (type.Legs.Length > 2) for (int i = 0; i < treads.Count; i++) posts.Add((treads.At(i), type.Legs[i].Thick * Size));
            for (int i = 2; i < type.Tail.Length; i += 2) posts.Add((figure.Find(type.Tail[i]).Position, 0.13f * Size));
            return posts;
        }
    }

    // ---------- setup ----------

    public override void Build(WarlordGenome g, Vector3 where, float yawNow)
    {
        Genome = g;
        size = 1.8f * g.Height / type.Tall; // as its file says, unless it has been enthroned
        at = last = where;
        facing = lastYaw = yawNow;
        Heft = g.Heft;
        Ground = where.Y;
        shine = Elements.Of(g.Element);
        school = g.Breed.School(g);
        Node3D model = type.Model.Instantiate<Node3D>();
        AddChild(model);
        figure = new Figure((Skeleton3D)model.FindChildren("*", "Skeleton3D", true, false)[0]);
        foreach (GeometryInstance3D part in model.FindChildren("*", "GeometryInstance3D", true, false).Cast<GeometryInstance3D>()) part.ExtraCullMargin = 6f;
        mixer = new Mixer(type.Name, figure, Needs(type).Concat(school.Strokes.Select(s => s.Way.Clip)).ToArray());
        momentum = new Momentum(figure);
        treads = new Treads(figure, type.Legs) { Landed = Tread };
        int[] soles = type.Legs.Select(l => figure.Find(l.Foot).Index).ToArray();
        float Stride(string clip) => Mathf.Max(ClipLibrary.StrideOf(mixer.Clip(clip), figure, Vector3.Up, Mathx.Ahead, soles), 0.3f);
        (walkStride, runStride) = soles.Length > 0 ? (Stride("Walk"), Stride("Run")) : (1.5f, 2.6f);
        if (type.Tail.Length > 0) coils = new Coils(figure, type.Tail);
        spine = Array.ConvertAll(type.Spine, figure.Find);
        weak = figure.Find(type.WeakBone);
        seat = type.SeatBone == "" ? null : figure.Find(type.SeatBone);
        tied = type.ChainBone == "" ? null : figure.Find(type.ChainBone);
        if (type.Leads != "") AddChild(leash = new Chain(type.Leash * Size, 0.17f * Size, type.Trial));
        FleshParts = new HurtBody(figure, Size, type.Flesh);
        foreach (BodyGrip grip in type.Grips)
            if (grip.Kind != GripKind.Own) { if (!grip.Pair || g.Weapon == Weapon.TwinBlades) if (Arming.In(grip, g.Weapon) is Weapon weapon) Hold(weapon, grip); }
            else
            {
                var claw = new Claw { Name = grip.Name, On = figure.Find(grip.Bone), Heel = grip.Heel, Tip = grip.Tip, Thick = grip.Thick };
                if (grip.Loose > 0f) AddChild(claw.Loose = new Chain(grip.Loose * Size, 0.17f * Size, type.Trial));
                else if (grip.Name == "chain" && leash != null) claw.Taut = () => new Edge(Fist, Led?.Fist ?? Fist + Vector3.Down * 0.1f);
                Add(claw);
            }
        Reach = type.Reach * Size;
        Length = tool != null ? tool.Length : steel != null ? tip * type.Arms * Size : claws.Count > 0 ? claws.Max(c => c.Heel.DistanceTo(c.Tip)) * Size : Size;
        beat = (uint)g.Seed % 100 * 0.1f;
        figure.Stand(where, Mathx.Yaw(facing), Size);
        Step(1e-3f, where, yawNow);
    }

    /// A doll has weapons as white as itself.
    Node3D Seen(PackedScene weapon) => type.Trial ? Dummies.Of(weapon) : weapon.Instantiate<Node3D>();

    /// What it carries in this hand. A pair needs two of them.
    void Hold(Weapon weapon, BodyGrip grip)
    {
        if (Arming.Moves(weapon))
        {
            WeaponType kind = WeaponType.Called(weapon.ToString());
            Joint teeth = grip.Kind == GripKind.Maw ? new Joint("weapon", figure.Find(grip.Bone)) { LocalPosition = grip.Heel, LocalRotation = Arming.Bitten(weapon) } : null;
            tool = new Wielded(new HeldWeapon(kind, figure, this, teeth, type.Trial), figure.Find("hand_r"));
            tool.Held.Grip.LocalScale = Vector3.One * type.Arms;
            tool.Grow();
            Add(new Claw { Name = grip.Name, On = tool.Held.Grip, Tool = tool, Thick = tool.Thick });
            hand = tool.Held.Grip;
            return;
        }
        var made = GD.Load<PackedScene>(FiendRig.ModelOf(weapon, false));
        steel ??= made;
        // A hand without fingers holds it across, like the others.
        Joint held = grip.Kind == GripKind.Maw ? new Joint("weapon", figure.Find(grip.Bone)) { LocalPosition = grip.Heel, LocalRotation = Arming.Bitten(weapon) }
            : grip.Bone.StartsWith("hand_") ? FiendRig.Grip(figure, grip.Bone[^1]) : new Joint("weapon", figure.Find(grip.Bone)) { LocalPosition = new Vector3(0f, -0.1f, 0f), LocalRotation = Mathx.Look(Vector3.Up, Mathx.Ahead) };
        held.LocalScale = Vector3.One * type.Arms;
        Node3D it = Seen(made);
        AddChild(it);
        figure.Carry(held, it);
        var metal = it.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>().ToArray();
        float most = Mathf.Max(shine.Rim.R, Mathf.Max(shine.Rim.G, shine.Rim.B));
        foreach (MeshInstance3D part in metal) { part.ExtraCullMargin = 6f; part.SetInstanceShaderParameter("glow_colour", shine.Rim / most); }
        blades.AddRange(metal);
        float end = metal.Max(m => m.GetAabb().End.Y);
        if (tip == 0f) tip = end;
        (float heel, float thick) = Arming.Steel(weapon);
        Add(new Claw { Name = grip.Name, On = held, Heel = Vector3.Up * heel, Tip = Vector3.Up * end, Thick = thick * type.Arms });
        hand ??= held;
    }

    void Add(Claw claw)
    {
        claw.Trail = Stage.Add(new BladeTrail(shine.Rim * 1.1f, 0.3f));
        claws.Add(claw);
    }

    public override void _ExitTree()
    {
        foreach (Claw c in claws) if (IsInstanceValid(c.Trail)) c.Trail.QueueFree();
    }

    readonly Dictionary<int, float> best = new();
    /// Looked up in the movement itself, so that it is right for whatever it holds and however long its arms are.
    public override float Best(int move)
    {
        if (move < 0 || move >= school.Strokes.Length) return base.Best(move);
        int asked = On != null ? -1 - move : move; // from up there it is another matter
        if (best.TryGetValue(asked, out float known)) return known;
        figure.Stand(Vector3.Up * (On != null ? at.Y - Ground : 0f), Quaternion.Identity, Size);
        float there = Meeting.Of(mixer, school.Strokes[move], school.Bearings[move], claws.ConvertAll(c => (c.Name, (Func<Edge>)(() => c.Stiff(1f)))));
        figure.Stand(at, Mathx.Yaw(facing), Size);
        return best[asked] = there > 0f ? there : base.Best(move);
    }

    // ---------- cues from gameplay ----------

    public override void Attack(in AttackDef def, int move)
    {
        attack = def;
        stroke = move switch
        {
            WarlordMoves.LeapIndex => school.Leap,
            WarlordMoves.RiteIndex => school.Rite,
            _ => school.Strokes[move]
        };
        cuts = 0;
        shoots = tool != null && stroke.Way.Clip.StartsWith(Genome.Weapon + "/") && Arming.Shoots(Genome.Weapon, WarlordMoves.ArtOf(Genome, move));
        crouches = move == WarlordMoves.LeapIndex ? WarlordMoves.Crouch(Genome) : -1f;
        Begin(Doing.Attack, def.Duration, Mathf.Clamp((def.Windup - def.Hold) * 0.6f, 0.12f, 0.6f));
    }

    public override void Stun(float seconds) => Begin(Doing.Stunned, seconds, 0.3f);
    public override void Stay(float seconds) { if (doing == Doing.Stunned) length = Mathf.Max(length, time + seconds); }
    public override void Threaten(float seconds) => Begin(Doing.Threat, seconds, 0.5f);
    public override void Freeze(float seconds) => freeze = Mathf.Max(freeze, seconds);
    public override void Crash() { if (doing == Doing.Attack) { time = Mathf.Max(time, attack.Windup + attack.Active); cut = 0.25f; } }

    public override void Flinch(Vector3 away, float degrees)
    {
        // Into its own frame: struck from the front its back gives backwards.
        Vector3 from = figure.Root.Rotation.Inverse() * away;
        bendPace += new Vector3(from.Z, 0f, -from.X) * (degrees * 14f);
    }

    public override void Fall(Vector3 push, bool whole = false)
    {
        if (doing == Doing.Dead) return;
        falls = 0f;
        On = null;
        Begin(Doing.Dead, float.MaxValue, 0.35f);
    }

    protected override void Give() => leanPace += Vector3.Right * 25f;

    void Begin(Doing next, float seconds, float settle)
    {
        doing = next;
        time = 0f;
        sweptAt = 0f;
        length = Mathf.Max(seconds, 0.01f);
        cut = settle;
    }

    void Tread(Vector3 where)
    {
        if (air > 0.3f || On != null) return;
        // More legs share the weight between them.
        float share = Mathf.Sqrt(2f / treads.Count);
        Stomp(where, Mathx.Lerp(0.3f, 1f, Heft) * share * Mathx.Lerp(0.5f, 1.1f, velocity.Length() / (3f * Size)), true);
    }

    // ---------- animation ----------

    public override void Step(float dt, Vector3 where, float yawNow)
    {
        if (dt <= 0f) return;
        // Slain in the air, or in the saddle, it falls: where it lies is known at once, but it takes its time.
        if (doing == Doing.Dead && at.Y > where.Y + 0.02f)
        {
            falls += 25f * dt;
            where.Y = Mathf.Max(where.Y, at.Y - falls * dt);
            if (where.Y - Ground < 0.1f && falls > 6f) { Stomp(where, 1.2f, false); falls = 0f; }
        }
        Vector3 moved = where - last;
        at = last = where;
        if (moved.Length() > 8f) moved = Vector3.Zero; // put somewhere else
        velocity = Mathx.Lerp(velocity, moved / dt, Mathx.Fade(10f, dt));
        yawRate = Mathx.Lerp(yawRate, Mathx.DeltaAngle(lastYaw, yawNow) / dt, Mathx.Fade(10f, dt));
        facing = lastYaw = yawNow;
        if (On == null) Ground = Floor.Under(at, 0.5f, 24f, out float floor) ? floor : at.Y;
        else Ground = On.Ground;

        float passed = freeze > 0f ? 0f : dt;
        freeze -= dt;
        Place(passed);
        if (passed <= 0f) momentum.ShowAgain();
        else Pose(passed);
        figure.Show();
        Swing(passed);
        tool?.Step(passed, doing == Doing.Attack ? time : -1f, attack, shoots, at, Mathx.Yaw(facing));
        Sweep(passed);
        foreach (Claw c in claws) c.Trail.Draw(dt);
    }

    /// What it has on chains.
    void Swing(float dt)
    {
        leash?.Step(dt, doing == Doing.Dead && time > 0.8f ? null : Fist, Led?.Fist);
        foreach (Claw c in claws)
        {
            if (c.Loose == null) continue;
            bool swung = doing == Doing.Attack && Array.Exists(stroke.Cuts, k => k.What.Length == 0 || Array.IndexOf(k.What, c.Name) >= 0);
            float over = time - attack.Windup - attack.Active;
            c.Loose.Step(dt, doing == Doing.Dead && time > 0.8f ? null : c.On.Position, null, c.On.Forward, swung ? Mathx.Smooth(0f, 1f, time / 0.35f) * (1f - Mathx.Smooth(0f, 1f, (over - 0.1f) / 0.4f)) : 0f);
        }
    }

    /// Its feet, or the saddle.
    void Place(float dt)
    {
        if (On != null)
        {
            (Vector3 there, Quaternion turn) = On.Seat;
            Quaternion mine = (turn * Mathx.Yaw(Mathx.DeltaAngle(On.facing, facing))).Normalized();
            figure.Stand(there - turn * Vector3.Up * Sits, mine, Size);
            return;
        }
        if (dt > 0f)
        {
            // It leans into where it goes, and into its turns the more the faster it flies.
            Vector3 mine = Mathx.Yaw(facing).Inverse() * velocity;
            float bank = Mathf.Clamp(yawRate * Mathx.Rad * mine.Z * Mathx.Lerp(0.4f, 2.6f, air), -38f, 38f), dive = air * Mathf.Clamp(-mine.Y * 3.2f, -35f, 45f);
            lean = Mathx.Damp(lean, new Vector3(dive + (1f - air) * Mathf.Clamp(mine.Z * 0.35f, -4f, 6f), 0f, bank), ref leanPace, 0.22f, dt);
        }
        // To its right is -X, so a right turn, that is a positive one, leans it over its ahead axis that way.
        figure.Stand(at, (Mathx.Yaw(facing) * Mathx.Turn(lean.X * air, Mathx.Right) * Mathx.Turn(lean.Z * air, Mathx.Ahead)).Normalized(), Size);
    }

    void Pose(float dt)
    {
        time += dt;
        beat += dt;
        if (doing != Doing.Dead && time >= length) { if (doing != Doing.Nothing) cut = doing == Doing.Stunned ? 0.7f : 0.45f; doing = Doing.Nothing; }

        bool sits = On != null;
        air = Mathx.Damp(air, !sits && doing != Doing.Dead && type.Flies && at.Y - Ground > 0.12f * Size ? 1f : 0f, ref airPace, 0.16f, dt);
        Vector3 flat = velocity.Flat();
        float speed = flat.Length() / Size, effort = speed + Mathf.Abs(yawRate) * Mathx.Rad * 0.25f;
        bool goes = !sits && effort > 0.12f && doing is not (Doing.Stunned or Doing.Dead);
        moving = Mathx.Damp(moving, goes ? Mathx.Clamp01(0.35f + speed / (0.45f * walkStride)) : 0f, ref movingPace, 0.14f, dt);
        run = Mathx.Damp(run, Mathx.Inverse(walkStride * 1.1f, runStride * 1.1f, speed), ref runPace, 0.25f, dt);
        if (speed > 0.1f) going = Mathx.DampAngle(going, Mathx.YawOf(Mathx.Yaw(facing).Inverse() * flat), ref goingPace, 0.15f, dt);
        // A giant's legs do not hurry: below this pace its steps become shorter, not slower.
        float stride = Mathx.Lerp(walkStride, runStride, run), cadence = Mathf.Max(effort / stride, goes ? 0.4f : 0f);
        float reach = cadence > 0f ? Mathf.Min(speed / (cadence * stride * Mathf.Max(moving, 0.35f)), 1.5f) : 0f;
        cycle = Mathx.Repeat(cycle + cadence * dt, 1f);
        // Whoever goes backwards takes the same steps the other way round.
        soar = Mathx.Damp(soar, velocity.Y < 0.6f && speed > 1.6f ? 1f : 0f, ref soarPace, 0.45f, dt);

        mixer.Clear();
        switch (doing)
        {
            case Doing.Attack: mixer.Show(stroke.Way.Clip, stroke.Way.At(time, attack, crouches), 1f); break;
            case Doing.Stunned: mixer.Show("Stun", Mathf.Min(time, mixer.Length("Stun")), 1f); break;
            case Doing.Dead: mixer.Show("Fall", Mathf.Min(time, mixer.Length("Fall")), 1f); break;
            case Doing.Threat: mixer.Show("Threat", mixer.Length("Threat") * Mathx.Clamp01(time / length), 1f); break;
            default:
                if (sits) { mixer.Loop("Ride", beat, 1f); break; }
                float ground = 1f - air;
                mixer.Loop("Idle", beat, (1f - moving) * ground);
                mixer.Loop("Walk", cycle * mixer.Length("Walk"), moving * (1f - run) * ground);
                mixer.Loop("Run", cycle * mixer.Length("Run"), moving * run * ground);
                if (air <= 0.001f) break;
                mixer.Loop("Fly", beat, air * (1f - soar));
                mixer.Loop("Glide", beat, air * soar);
                break;
        }
        if (cut > 0f) { momentum.Change(cut); cut = 0f; }
        mixer.Pose(1f);
        momentum.Apply(dt);
        Strive(dt);
        // Dead, in the saddle or off the ground, its feet are where the animation has them.
        lies = Mathx.Damp(lies, doing == Doing.Dead ? 1f : 0f, ref liesPace, 0.2f, dt);
        float loose = sits ? 1f : Mathf.Max(Mathf.Max(air, lies), Mathx.Smooth(0f, 1f, Mathx.Inverse(0.03f * Size, 0.16f * Size, at.Y - Ground)));
        treads.Apply(dt, velocity, Mathx.Yaw(going), reach, doing == Doing.Nothing ? moving : 0f, loose);
        if (coils != null)
        {
            bool strikes = doing == Doing.Attack && Array.Exists(stroke.Cuts, c => Array.Exists(c.What, w => w.StartsWith("tail_")));
            winds = Mathx.Damp(winds, strikes || at.Y - Ground > 0.5f * Size ? 0f : 1f, ref windsPace, strikes ? 0.16f : 0.3f, dt);
            coils.Apply(winds);
        }
        bool down = doing == Doing.Stunned && time > 0.4f && time < length - 0.3f;
        limp = Mathx.Damp(limp, down ? 1f : 0f, ref limpPace, 0.2f, dt);
        momentum.Remember();
    }

    /// What its back does by itself: it gives under blows, and goes on swinging a little.
    void Strive(float dt)
    {
        bendPace += (bend * -90f - bendPace * 11f) * dt;
        bend = Mathx.Clamp(bend + bendPace * dt, 22f);
        if (spine.Length == 0 || bend.LengthSquared() < 1e-4f) return;
        Quaternion each = Mathx.Turn(bend.X / -spine.Length, figure.Root.Right) * Mathx.Turn(bend.Z / spine.Length, figure.Root.Forward);
        foreach (Joint j in spine) j.Rotation = each * j.Rotation;
    }

    // ---------- what cuts ----------

    void Sweep(float dt)
    {
        bool blow = doing == Doing.Attack && attack.WasLive(sweptAt, time);
        float shown = blow ? stroke.Way.At(time, attack, crouches) : 0f, before = blow ? stroke.Way.At(sweptAt, attack, crouches) : 0f;
        sweptAt = doing == Doing.Attack ? time : 0f;
        foreach (Claw c in claws)
        {
            c.Trace.Push(c.Now(1f + (blow ? attack.Longer : 0f)), dt);
            bool live = false;
            if (blow)
                for (int i = 0; i < stroke.Cuts.Length; i++)
                {
                    (float from, float to, string[] what) = stroke.Cuts[i];
                    if (shoots || bare && blades.Count > 0 && c.On.Name == "weapon" || shown < from || before > to || what.Length > 0 && Array.IndexOf(what, c.Name) < 0) continue;
                    live = true;
                    if (i > cuts) { cuts = i; Again?.Invoke(); }
                }
            c.Trail.Add(c.Trace, live && c.Trace.Cuts ? attack.Heavy ? 1.3f : 1f : 0f, dt);
            if (!live) continue;
            Swept?.Invoke(c.Trace, c.Thick * Size);
            Snow.Cut(c.Trace, c.Thick * Size);
        }
    }

    public override Node3D Copy(float share = 1f)
    {
        if (tool != null && shoots) return tool.Copy(share);
        var root = new Node3D();
        if (steel != null)
        {
            float scale = Size * type.Arms * share;
            Node3D it = Seen(steel);
            root.AddChild(it);
            it.Transform = new Transform3D(new Basis(Mathx.FromTo(Vector3.Up, Mathx.Ahead)).Scaled(Vector3.One * scale), -Mathx.Ahead * (tip * 0.5f * scale));
            foreach (GeometryInstance3D part in it.FindChildren("*", "MeshInstance3D", true, false).Cast<GeometryInstance3D>()) part.SetInstanceShaderParameter("heat", 0.75f);
            return root;
        }
        var mesh = new CylinderMesh { TopRadius = 0.01f * Length, BottomRadius = 0.05f * Length, Height = Length * share, RadialSegments = 8 };
        root.AddChild(new MeshInstance3D { Mesh = mesh, Quaternion = Mathx.FromTo(Vector3.Up, Mathx.Ahead) });
        return root;
    }
}
