using System;
using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// A stray's visible body: one closed skin on bones, moved without a single clip. A hand or foot that stands keeps its spot on the
/// ground; the spine sways after the limbs, and every change of posture is damped. How each kind holds itself: StrayStance. Eyes have opened in its flesh wherever they liked,
/// on no two of them in the same places. Purely local presentation. Bodies: Art/Strays.
/// This node is the frame of the body: its feet, turned the way it looks, as large as it is. Everything below lives in there.
public sealed partial class StrayRig : Node3D, IHitStop, IFlesh
{
    const float Sees = 18f; // metres: how near somebody has to be for its eyes to be on them
    const float EyesSeen = 45f; // metres: further away they are smaller than a pixel

    // ---------- the body ----------

    /// Bones lie side by side in the frame. Limbs hang down along their bone, everything faces +Z.
    sealed class Bone
    {
        public readonly int Index;
        public readonly Quaternion Rest;
        public Vector3 At, Size = Vector3.One;
        Quaternion turn;
        public Quaternion Turn { get => turn; set => turn = value.Normalized(); }
        public Bone(int index, Transform3D rest) { Index = index; At = rest.Origin; Rest = turn = rest.Basis.GetRotationQuaternion(); }
        public Vector3 Point(Vector3 p) => At + turn * (Size * p);
    }

    struct LimbShape
    {
        public float First, Second, Rise; // metres; Rise: of the last joint above the sole
        public LimbShape(Vector3 v) { First = v.X; Second = v.Y; Rise = v.Z; }
    }

    sealed class Limb
    {
        public Bone upper, lower, end;
        public LimbShape shape;
        public bool arm;
        public float side, scale, walk, run; // side: 1 right. walk, run: when in the cycle it is its turn
        public Quaternion limp;              // how its end lay on the bone before when it fell
        public Vector3 socket, home;         // socket: from the waist
        public Vector3 foot, from, tip;      // in the world: where it stands, where it set off from; tip: its last joint, as drawn
        public Quaternion turn = Quaternion.Identity, turnFrom = Quaternion.Identity;
        public float swing = 1f;             // 1: it stands
    }

    /// A bone at a joint that turns half as far as the joint is bent, so that the skin rounds it and does not buckle.
    struct Half { public Bone it, above, below; public Quaternion fromAbove, fromBelow; }

    /// A place in the flesh, seen from its bone but not squeezed along with it.
    /// whim: where it looks for no reason, and for how long yet. All directions as seen from its own place in the flesh.
    sealed class Eye
    {
        public Bone on;
        public Vector3 at;
        public Quaternion turn;
        public float size;
        public Vector3 looks = Mathx.Ahead, whim = Mathx.Ahead;
        public float bored, blink, wide, open, openPace;
        public Quaternion ball = Quaternion.Identity, upper = Quaternion.Identity, lower = Quaternion.Identity;
    }

    /// One piece of what is left when it has fallen.
    struct Piece { public Bone bone; public RigidBody3D body; }

    readonly List<Limb> limbs = new();
    readonly List<Eye> eyes = new();
    readonly List<Half> halves = new();
    readonly Dictionary<string, Bone> bones = new();
    readonly List<Capsule> flesh = new(), shins = new();
    readonly List<Bone> tail = new();
    readonly List<Vector3> tailWays = new(), tailPaces = new(); // in the world
    readonly List<Node3D> flames = new();
    readonly List<Piece> pieces = new();
    Bone pelvis, chest, neck, head, jaw;
    Skeleton3D skeleton;
    Node3D crest, remains;
    MeshInstance3D skin;
    MultiMesh mounds, balls, lids;
    float[] moundsAt, ballsAt, lidsAt;
    StrayStance stance;
    StrayMove move;
    StrayAct act;
    StrayShape shape;
    StrayGenome g;
    AttackDef attack;
    Posture now, pace; // pace: how fast each part of it is changing
    float time, freeze, size, beat, cycle, run, runPace, loose, loosePace, aloft, aloftPace, yawRate, tick;
    float twist, twistPace, roll, rollPace, sway, swayPace, glance, glancePace, swings, gape;
    bool attacking, dead, known, wasUp;
    Vector3 lastPosition, velocity, lean, leanPace, shake, shakePace, wind, windPace;
    float lastYaw;
    Vector3 here; // where it stands, and which way it looks. The frame itself may be shaken about
    Quaternion facing = Quaternion.Identity;
    Vector3 frameAt;
    readonly BladeTrace trace = new();
    BladeTrail trail;

    /// It lies by its fire and has noticed nobody.
    public bool Dozes { get; set; }
    public Vector3 Middle => World(chest.Point(stance.middle));
    /// Called for every picture in which it can hurt somebody: the way of what hurts, and how thick it is.
    public Action<BladeTrace, float> Swept { get; set; }

    Vector3 World(Vector3 inFrame) => frameAt + facing * (inFrame * size);
    Vector3 Frame(Vector3 inWorld) => facing.Inverse() * (inWorld - frameAt) / size;

    public IReadOnlyList<Capsule> Parts
    {
        get
        {
            flesh.Clear();
            Add(chest, stance.chest);
            Add(head, stance.skull);
            Add(pelvis, stance.seat);
            // Long legs are something to strike at. On the others they are hardly thicker than the blade.
            if (g.Kind is StrayKind.Sexton or StrayKind.Wolf)
                foreach (Limb l in limbs) if (!l.arm || !stance.upright) flesh.Add(new Capsule(World(l.upper.At), l.tip, 0.07f * size));
            return flesh;

            void Add(Bone bone, in Bulge b) => flesh.Add(new Capsule(World(bone.Point(b.a)), World(bone.Point(b.b)), b.radius * size));
        }
    }

    /// Of its feet: what stands on the ground, the hands too if it walks on them.
    public IReadOnlyList<Capsule> Of(Spot spot)
    {
        if (spot != Spot.Feet) return Parts;
        shins.Clear();
        foreach (Limb l in limbs)
        {
            if (l.arm && stance.upright) continue;
            Vector3 sole = l.tip + Vector3.Down * (l.shape.Rise * l.scale * size);
            shins.Add(new Capsule(sole, sole + Vector3.Up * (0.4f * size), 0.08f * size));
        }
        return shins;
    }

    // ---------- made ----------

    static readonly Dictionary<string, StrayShape> shapes = new();
    static Mesh ball, lid, mound;

    static StrayShape Named(string name) => shapes.TryGetValue(name, out StrayShape s) ? s : shapes[name] = GD.Load<StrayShape>($"res://Art/Strays/{name}/{name}.tres");

    /// One of the bodies of its kind.
    static StrayShape Drawn(StrayGenome g) => g.Kind switch
    {
        StrayKind.Wolf => Named("Wolf"),
        StrayKind.Sexton => Named("Sexton"),
        // The pilgrim has none of its own yet: the croucher's, held in quite another way.
        _ => Named("Croucher")
    };

    static Mesh MeshOf(string path)
    {
        Node scene = GD.Load<PackedScene>(path).Instantiate();
        Mesh mesh = Under<MeshInstance3D>(scene).Mesh;
        scene.Free();
        return mesh;
    }

    static T Under<T>(Node node) where T : Node
    {
        if (node is T found) return found;
        foreach (Node child in node.GetChildren()) if (Under<T>(child) is T deeper) return deeper;
        return null;
    }

    public override void _ExitTree()
    {
        if (IsInstanceValid(trail)) trail.QueueFree();
        if (IsInstanceValid(remains)) remains.QueueFree();
    }

    /// coat: what its pack has grown over with. How much of it, and where, is its own.
    public void Build(StrayGenome genome, CoatKind coat, Vector3 at, float yaw)
    {
        g = genome;
        stance = StrayStance.Of(g.Kind);
        act = g.Acts[0];
        move = stance.moves[act];
        size = g.Size;
        attack = g.Attack;
        now = stance.still;
        loose = stance.upright ? 1f : 0f;
        TopLevel = true;
        here = frameAt = at;
        facing = Mathx.Yaw(yaw);

        shape = Drawn(g);
        Skin(coat);
        pelvis = bones["pelvis"];
        chest = bones["chest"];
        neck = bones["neck"];
        head = bones["head"];
        jaw = bones.GetValueOrDefault("jaw");
        Vector3 trunk = stance.trunk * g.Bulk;
        chest.Size = trunk;
        head.Size = Vector3.One * g.Skull;
        if (jaw != null) jaw.Size = head.Size;
        for (int i = 0; i < 4; i++)
        {
            bool arm = i < 2;
            float side = i % 2 == 0 ? 1f : -1f, scale = arm ? g.Arms * stance.arms : g.Legs * stance.legs;
            string name = (arm ? "arm" : "bein") + (side > 0f ? "R_" : "L_");
            foreach ((string key, Bone bone) in bones) if (key.StartsWith(name)) bone.Size = Slim(scale, key.EndsWith("end") ? Mathf.Sqrt(stance.thin) : stance.thin);
            Vector3 socket = arm ? shape.Shoulder * trunk : shape.Hip;
            limbs.Add(new Limb
            {
                shape = new LimbShape(arm ? shape.Arm : shape.Leg), arm = arm, side = side, scale = scale,
                socket = new Vector3(socket.X * side, socket.Y, socket.Z), home = Out(arm ? stance.hand : stance.foot, side),
                upper = bones[name + "upper"], lower = bones[name + "lower"], end = bones.GetValueOrDefault(name + "end"),
                walk = arm == side > 0f ? 0f : 0.5f, run = (arm ? 0f : 0.48f) + (side > 0f ? 0f : 0.1f)
            });
            AddHalf(name + "root", arm ? "chest" : "pelvis", name + "upper");
            AddHalf(name + "bend1", name + "upper", name + "lower");
            if (bones.ContainsKey(name + "end")) AddHalf(name + "bend2", name + "lower", name + "end");
        }
        for (int i = 1; bones.TryGetValue("tail" + i, out Bone link); i++)
        {
            tail.Add(link);
            tailWays.Add(-(facing * Mathx.Ahead));
            tailPaces.Add(Vector3.Zero);
        }
        if (g.Crested && shape.Crest != null) Crest();
        OpenEyes();
        trail = Stage.Add(new BladeTrail(new Color(1f, 0.36f, 0.12f) * 1.5f, 0.25f));
        beat = g.Seed % 100 * 0.37f;
        cycle = g.Seed % 10 * 0.1f;
        foreach (Limb l in limbs) wade.Add(() => l.tip, 0.09f * size);
        wade.Add(() => World(chest.At), 0.2f * size);
        wade.Add(() => World(head.At), 0.13f * size);
        Step(0f, at, yaw);
    }

    static Vector3 Slim(float length, float thick) => new(length * thick, length, length * thick);
    /// To that side of its middle: right is -X.
    static Vector3 Out(Vector3 v, float side) => new(v.X * -side, v.Y, v.Z);
    static Quaternion Euler(float pitch, float yaw, float roll) => Mathx.Aim(pitch, yaw) * Mathx.Turn(roll, Mathx.Ahead);

    void Skin(CoatKind coat)
    {
        Node body = shape.Body.Instantiate();
        AddChild(body);
        skeleton = Under<Skeleton3D>(body);
        skin = Under<MeshInstance3D>(body);
        for (int i = 0; i < skeleton.GetBoneCount(); i++) bones[skeleton.GetBoneName(i)] = new Bone(i, skeleton.GetBoneRest(i));
        skin.CustomAabb = new Aabb(new Vector3(-1.6f, -1f, -1.5f), new Vector3(3.2f, 3.8f, 3.2f)); // wherever it reaches, and falls
        var rng = new Rng(g.Seed ^ 0xc0a7);
        Coats.Dye(skin, g.Tint);
        Coats.Wear(skin, (ShaderMaterial)skin.Mesh.SurfaceGetMaterial(0), Coats.Roll(coat, ref rng), skin.Mesh.GetAabb().End.Y, stray: true);
    }

    static readonly SphereMesh fire = new() { Radius = 0.013f, Height = 0.075f, RadialSegments = 8, Rings = 6 };

    /// Candles on its back. They lean away from the way it runs, see Burn.
    void Crest()
    {
        AddChild(crest = shape.Crest.Instantiate<Node3D>());
        Coats.Dye(Under<MeshInstance3D>(crest), g.Tint);
        fire.Material ??= GD.Load<Material>("res://Art/Ruins/Materials/CandleFlame.tres");
        foreach (Vector3 _ in shape.Wicks)
        {
            var burns = new Node3D();
            burns.AddChild(new MeshInstance3D { Mesh = fire, Position = Vector3.Up * 0.03f, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = 90f });
            AddChild(burns);
            flames.Add(burns);
        }
    }

    void Burn(float dt)
    {
        if (crest == null) return;
        crest.Transform = new Transform3D(new Basis(chest.Turn) * Basis.FromScale(chest.Size), chest.At);
        wind = Mathx.Damp(wind, dead ? Vector3.Zero : Mathx.Clamp(velocity * -0.16f, 0.9f), ref windPace, 0.18f, Mathf.Max(dt, 1e-5f));
        var leans = new Basis((facing.Inverse() * Mathx.FromTo(Vector3.Up, Vector3.Up + wind)).Normalized());
        for (int i = 0; i < flames.Count; i++)
        {
            float licks = 0.7f * (1f + 0.16f * Mathf.Sin(beat * 13f + i * 2.1f) * Mathf.Sin(beat * 7.7f + i));
            flames[i].Transform = new Transform3D(leans * Basis.FromScale(new Vector3(0.7f, licks, 0.7f)), chest.Point(shape.Wicks[i]));
        }
    }

    void AddHalf(string name, string above, string below) => halves.Add(new Half
    {
        it = bones[name], above = bones[above], below = bones[below],
        fromAbove = bones[above].Rest.Inverse() * bones[name].Rest, fromBelow = bones[below].Rest.Inverse() * bones[name].Rest
    });

    /// Its own number of eyes, each of its own size, in places drawn at random from all that have room.
    void OpenEyes()
    {
        var rng = new Rng(g.Seed ^ 0x5eed);
        var left = new List<int>();
        for (int i = 0; i < shape.SpotBones.Length; i++) left.Add(i);
        var taken = new List<(int bone, Vector3 at, float room)>();
        while (eyes.Count < g.Eyes && left.Count > 0)
        {
            int which = rng.Range(0, left.Count), spot = left[which], bone = shape.SpotBones[spot];
            left.RemoveAt(which);
            Vector3 at = shape.SpotPlaces[spot], way = shape.SpotWays[spot];
            // Few are big, and the first always is.
            float share = eyes.Count == 0 ? 1f : rng.Range(0f, 1f);
            float radius = shape.SpotRooms[spot] * Mathx.Lerp(0.5f, 1.1f, share * share);
            if (taken.Exists(t => t.bone == bone && (t.at - at).Length() < 2f * (t.room + radius))) continue;
            taken.Add((bone, at, radius));

            var eye = new Eye { wide = rng.Range(0.75f, 1.1f), blink = rng.Range(0f, 5f) };
            foreach (Bone b in bones.Values) if (b.Index == bone) eye.on = b;
            // On a bone that is not as thick as long an eye must not be squeezed.
            Vector3 wideAs = eye.on.Size;
            way = (way / wideAs).Normalized();
            radius *= Mathf.Min(wideAs.X, Mathf.Min(wideAs.Y, wideAs.Z));
            Vector3 up = Mathf.Abs(way.Y) > 0.9f ? -Mathx.Ahead : Vector3.Up;
            eye.at = at * wideAs - way * (radius * 0.45f);
            eye.turn = (Mathx.Look(way, up) * Mathx.Turn(rng.Range(-50f, 50f), Mathx.Ahead)).Normalized();
            eye.size = radius;
            eyes.Add(eye);
        }
        if (eyes.Count == 0) return;
        ball ??= MeshOf("res://Art/Strays/Eye/Eye.glb");
        lid ??= MeshOf("res://Art/Strays/Eye/Lid.glb");
        mound ??= MeshOf("res://Art/Strays/Eye/Mound.glb");
        mounds = Many(mound, eyes.Count, true, out moundsAt);
        balls = Many(ball, eyes.Count, false, out ballsAt);
        lids = Many(lid, eyes.Count * 2, true, out lidsAt);
    }

    MultiMesh Many(Mesh mesh, int count, bool dyed, out float[] at)
    {
        var many = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh, InstanceCount = count };
        var shown = new MultiMeshInstance3D { Multimesh = many, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, CustomAabb = skin.CustomAabb, VisibilityRangeEnd = EyesSeen };
        AddChild(shown);
        if (dyed) Coats.Dye(shown, g.Tint);
        at = new float[count * 12];
        return many;
    }

    static void Put(float[] into, int i, Quaternion turn, float size, Vector3 at)
    {
        Basis b = new Basis(turn.Normalized()).Scaled(Vector3.One * size);
        i *= 12;
        (into[i], into[i + 1], into[i + 2], into[i + 3]) = (b.X.X, b.Y.X, b.Z.X, at.X);
        (into[i + 4], into[i + 5], into[i + 6], into[i + 7]) = (b.X.Y, b.Y.Y, b.Z.Y, at.Y);
        (into[i + 8], into[i + 9], into[i + 10], into[i + 11]) = (b.X.Z, b.Y.Z, b.Z.Z, at.Z);
    }

    // ---------- cues from gameplay ----------

    public void Attack(StrayAct which)
    {
        act = which;
        attack = g.Blow(act);
        move = stance.moves[act];
        attacking = true;
        time = 0f;
    }
    /// Knocked out of it before it could begin.
    public void Calm() => attacking = false;
    public void Freeze(float seconds) => freeze = Mathf.Max(freeze, seconds);
    /// A blow knocks it about on its limbs.
    public void Flinch(Vector3 away, float force)
    {
        shakePace += away * (2.1f * force) + Vector3.Up * (0.5f * force);
        Vector3 to = facing.Inverse() * away;
        leanPace += new Vector3(to.Z, 0f, to.X) * (230f * force);
    }

    /// All strength leaves it: from here on its bones just fall.
    public void Fall(Vector3 push)
    {
        if (dead) return;
        dead = true;
        remains = Stage.Add(new Node3D());
        skin.CustomAabb = new Aabb(Vector3.One * -5f, Vector3.One * 10f);
        RigidBody3D trunk = Loosen(chest, 9f, null, 0f, chest.At);
        Fill(trunk, chest, stance.chest, 0.78f);
        RigidBody3D seat = Loosen(pelvis, 4f, trunk, 25f, pelvis.At);
        Fill(seat, pelvis, stance.seat, 0.68f);
        Fill(Loosen(head, 2f, trunk, 25f, neck.At), head, stance.skull, 0.75f);
        foreach (Node3D burning in flames) burning.Visible = false;
        foreach (Limb l in limbs)
        {
            RigidBody3D upper = Loosen(l.upper, 1.6f, l.arm ? trunk : seat, 55f, l.upper.At), lower = Loosen(l.lower, 1.2f, upper, 55f, l.lower.At);
            Round(upper, l.upper, Vector3.Down * (l.shape.First * 0.5f), 0.055f, l.shape.First, false);
            Round(lower, l.lower, Vector3.Down * (l.shape.Second * 0.5f), 0.045f, l.shape.Second, false);
            if (l.end == null) continue;
            l.limp = l.lower.Turn.Inverse() * l.end.Turn;
            float s = size * l.scale;
            lower.AddChild(new CollisionShape3D
            {
                Shape = new BoxShape3D { Size = (l.arm ? new Vector3(0.12f, 0.2f, 0.05f) : new Vector3(0.12f, 0.08f, 0.26f)) * s },
                Position = Vector3.Down * (l.shape.Second * s) + l.limp * (l.arm ? new Vector3(0f, -0.1f, 0f) : new Vector3(0f, -0.12f, 0.07f)) * s,
                Quaternion = l.limp.Normalized()
            });
        }
        Blood.Burst(Middle, push, 0.9f * size);
        Blood.Pool(World(chest.At), 0.6f * size);
        Dust.Burst(here, 0.4f);

        RigidBody3D Loosen(Bone it, float mass, RigidBody3D on, float swing, Vector3 at)
        {
            var body = new RigidBody3D
            {
                Mass = mass, AngularDamp = 1.2f, CollisionLayer = 0, CollisionMask = Floor.Layer,
                LinearVelocity = push * (it == chest ? 1f : Chance.Range(0.6f, 1f)) + Vector3.Up * 1.2f, AngularVelocity = Chance.OnSphere() * 1.5f
            };
            var turn = new Basis((facing * it.Turn).Normalized());
            body.Transform = new Transform3D(turn, World(it.At));
            remains.AddChild(body);
            pieces.Add(new Piece { bone = it, body = body });
            if (on == null) return body;
            // It twists about its right hand and swings about the other two.
            var joint = new ConeTwistJoint3D { Transform = new Transform3D(turn, World(at)) };
            joint.SetParam(ConeTwistJoint3D.Param.SwingSpan, swing * Mathx.Rad);
            joint.SetParam(ConeTwistJoint3D.Param.TwistSpan, 80f * Mathx.Rad);
            remains.AddChild(joint);
            joint.NodeA = joint.GetPathTo(on);
            joint.NodeB = joint.GetPathTo(body);
            return body;
        }

        void Fill(RigidBody3D body, Bone bone, in Bulge b, float share) =>
            Round(body, bone, (b.a + b.b) * 0.5f, b.radius * share, (b.b - b.a).Length() + 2f * b.radius * share, Mathf.Abs(b.b.Y - b.a.Y) <= Mathf.Abs(b.b.Z - b.a.Z));

        void Round(RigidBody3D body, Bone bone, Vector3 middle, float radius, float length, bool ahead)
        {
            Vector3 s = bone.Size * size;
            radius *= Mathf.Max(s.X, ahead ? s.Y : s.Z);
            body.AddChild(new CollisionShape3D
            {
                Shape = new CapsuleShape3D { Radius = radius, Height = Mathf.Max(length * (ahead ? s.Z : s.Y), 2f * radius) },
                Position = middle * s, Quaternion = ahead ? new Quaternion(Vector3.Right, Mathf.Pi * 0.5f) : Quaternion.Identity
            });
        }
    }

    /// What hangs between the falling bones goes along with them.
    void Lie(float dt)
    {
        Quaternion back = facing.Inverse();
        foreach (Piece p in pieces)
        {
            Transform3D at = p.body.GetGlobalTransformInterpolated();
            p.bone.At = Frame(at.Origin);
            p.bone.Turn = back * at.Basis.GetRotationQuaternion();
        }
        neck.At = chest.Point(shape.Neck);
        neck.Turn = chest.Turn.Slerp(head.Turn, 0.5f);
        foreach (Limb l in limbs)
            if (l.end != null) { l.end.At = l.lower.Point(Vector3.Down * l.shape.Second); l.end.Turn = l.lower.Turn * l.limp; }
        Bend();
        if (jaw != null) Chew(dt, 22f);
        Trail(dt);
        Burn(dt);
        foreach (Eye e in eyes) Blink(e, 0.38f, dt);
        Pose();
    }

    /// The bone nearest to there, wherever it goes from now on.
    public System.Func<Transform3D> Grip(Vector3 at)
    {
        Bone best = chest;
        foreach (Bone b in bones.Values) if (World(b.At).DistanceSquaredTo(at) < World(best.At).DistanceSquaredTo(at)) best = b;
        return () => GlobalTransform * new Transform3D(new Basis(best.Turn), best.At);
    }

    /// The pose goes to the engine.
    void Pose()
    {
        GlobalTransform = new Transform3D(new Basis(facing).Scaled(Vector3.One * size), frameAt);
        foreach (Bone b in bones.Values)
        {
            skeleton.SetBonePosePosition(b.Index, b.At);
            skeleton.SetBonePoseRotation(b.Index, b.Turn);
            if (b.Size != Vector3.One) skeleton.SetBonePoseScale(b.Index, b.Size);
        }
        if (eyes.Count == 0) return;
        for (int i = 0; i < eyes.Count; i++)
        {
            Eye e = eyes[i];
            Vector3 at = e.on.At + e.on.Turn * e.at;
            Quaternion seat = e.on.Turn * e.turn;
            Put(moundsAt, i, seat, e.size, at);
            Put(ballsAt, i, seat * e.ball, e.size, at);
            Put(lidsAt, 2 * i, seat * e.upper, e.size, at);
            Put(lidsAt, 2 * i + 1, seat * e.lower, e.size, at);
        }
        mounds.Buffer = moundsAt;
        balls.Buffer = ballsAt;
        lids.Buffer = lidsAt;
    }

    // ---------- movement ----------

    /// Once a picture, after the body has moved. at, yaw: where its feet are now and which way it looks.
    public void Step(float dt, Vector3 at, float yaw)
    {
        trail.Draw(dt);
        tick = dt;
        if (dead) { Lie(dt); wade.Step(dt); return; }
        if (freeze > 0f) { freeze -= dt; return; }
        here = at;
        facing = Mathx.Yaw(yaw);
        if (!known)
        {
            known = true;
            lastPosition = here;
            lastYaw = yaw;
            foreach (Limb l in limbs) { l.foot = OnGround(Home(l)); l.turn = Planted(l); }
        }
        if (dt > 0f)
        {
            velocity = Mathx.Lerp(velocity, (here - lastPosition) / dt, Mathx.Fade(14f, dt));
            yawRate = Mathx.Lerp(yawRate, Mathx.DeltaAngle(lastYaw, yaw) / dt, Mathx.Fade(10f, dt));
        }
        lastPosition = here;
        lastYaw = yaw;
        beat += dt;
        if (attacking && (time += dt) >= attack.Duration) attacking = false;
        bool up = attacking && move.flies && time >= attack.Windup && time < attack.Windup + attack.Active;

        Hold(up, dt);
        Walk(up, dt);
        Carry(dt);
        foreach (Limb l in limbs) Reach(l);
        Bend();
        if (jaw != null) Chew(dt, now.jaw);
        Trail(dt);
        Burn(dt);
        Gaze(dt);
        Pose();
        Sweep(dt);
        wade.Step(dt);
        if (wasUp && !up && dt > 0f)
        {
            pace.pelvis.Y -= 3.6f * stance.still.pelvis.Y; // it lands on all of them and sinks in
            Dust.Burst(here, 0.4f * size);
            Sfx.Play(Sound.PawLand, here, 0.3f, Deep);
        }
        wasUp = up;
    }

    /// Which posture it is on its way to, and how quickly.
    void Hold(bool up, float dt)
    {
        Posture goal = Dozes ? stance.lies : stance.still;
        float quick = Dozes ? 0.45f : 0.16f, free = stance.upright ? 1f : 0f;
        if (attacking)
        {
            // What holds its blow back has gathered itself long before.
            float gather = Mathx.Smooth(0f, 1f, time / ((attack.Windup - attack.Hold) * 0.6f)), since = time - attack.Windup;
            if (since < 0f)
            {
                goal = Posture.Mix(stance.still, move.gathers, gather);
                quick = 0.1f;
                if (move.lifts) free = Mathf.Max(free, gather);
            }
            else if (since < attack.Active) { goal = move.strikes; quick = move.quick; if (move.lifts || move.flies) free = 1f; }
            else if (since < attack.Active + 0.24f) { goal = move.ends; quick = move.settles; if (move.lifts) free = 1f; }
            else quick = stance.upright ? 0.28f : 0.2f; // it gathers itself again, slowly
        }
        float d = Mathf.Max(dt, 1e-5f);
        float To(float from, float to, ref float speed) => Mathx.Damp(from, to, ref speed, quick, d);
        Vector3 Toward(Vector3 from, Vector3 to, ref Vector3 speed) => Mathx.Damp(from, to, ref speed, quick, d);
        now.pelvis = Toward(now.pelvis, goal.pelvis, ref pace.pelvis);
        now.hand = Toward(now.hand, goal.hand, ref pace.hand);
        now.foot = Toward(now.foot, goal.foot, ref pace.foot);
        now.apart = Toward(now.apart, goal.apart, ref pace.apart);
        now.sit = To(now.sit, goal.sit, ref pace.sit);
        now.chest = To(now.chest, goal.chest, ref pace.chest);
        now.neck = To(now.neck, goal.neck, ref pace.neck);
        now.nod = To(now.nod, goal.nod, ref pace.nod);
        now.grip = To(now.grip, goal.grip, ref pace.grip);
        now.jaw = To(now.jaw, goal.jaw, ref pace.jaw);
        loose = Mathx.Damp(loose, free, ref loosePace, free > loose ? 0.08f : 0.07f, d);
        aloft = Mathx.Damp(aloft, up ? 1f : 0f, ref aloftPace, 0.05f, d);
    }

    /// How loudly it treads, and how deep that sounds. Pilgrims creep: one hears them late.
    float Tread => g.Kind switch { StrayKind.Sexton => 0.14f, StrayKind.Pilgrim => 0.05f, _ => 0.07f };
    float Deep => (g.Kind switch { StrayKind.Sexton => 0.8f, StrayKind.Wolf => 1.1f, _ => 1f }) / Mathf.Sqrt(size);

    Vector3 Home(Limb l) => here + facing * (l.home * size);
    Quaternion Planted(Limb l) => (facing * Mathx.Yaw((l.arm ? 12f : 16f) * stance.splay * l.side)).Normalized();
    Vector3 OnGround(Vector3 at) => new(at.X, Floor.Under(at, 0.7f, 0.9f, out float ground) ? ground : here.Y, at.Z);

    /// Slowly it walks crosswise, one hand with the other side's foot. Fast it bounds: both hands, then both feet.
    void Walk(bool up, float dt)
    {
        Vector3 flat = velocity.Flat();
        float speed = flat.Length(), effort = (speed + Mathf.Abs(yawRate) * Mathx.Rad * 0.35f) / size;
        run = Mathx.Damp(run, Mathx.Inverse(stance.runs.X, stance.runs.Y, speed / size), ref runPace, 0.25f, Mathf.Max(dt, 1e-5f));
        float cadence = Mathf.Max(1.1f, effort / Mathx.Lerp(stance.stride.X, stance.stride.Y, run)), stands = Mathx.Lerp(stance.stands.X, stance.stands.Y, run), lasts = (1f - stands) / cadence;
        bool going = effort > 0.2f;
        foreach (Limb l in limbs) if (!l.arm || !stance.upright) going |= l.swing < 1f || Away(l) > 0.13f * size;
        if (going && !up) cycle = Mathx.Repeat(cycle + cadence * dt, 1f);

        foreach (Limb l in limbs)
        {
            if (up || l.arm && loose > 0.5f)
            {
                // It has let go of the ground. Where it comes down again is below where it is by then.
                l.swing = 1f;
                if (!l.arm || !stance.upright) l.foot = OnGround(new Vector3(l.tip.X, here.Y, l.tip.Z));
                l.turn = Planted(l);
                continue;
            }
            float turn = Mathx.Repeat(cycle + Mathx.Lerp(l.walk, l.run, run), 1f) - stands;
            if (l.swing >= 1f && going && turn > 0f && turn < 0.5f * (1f - stands) && (effort > 0.2f || Away(l) > 0.04f * size))
            {
                l.swing = 0f;
                l.from = l.foot;
                l.turnFrom = l.turn;
            }
            if (l.swing >= 1f) continue;
            l.swing = Mathf.Min(1f, l.swing + dt / lasts);
            float left = (1f - l.swing) * lasts;
            // Ahead of its place by half of what the body will travel while it stands.
            Vector3 ahead = Mathx.Clamp(flat * (stands / cadence * 0.5f), 0.4f * size), goal = OnGround(Home(l) + flat * left + ahead);
            float t = l.swing * l.swing * (3f - 2f * l.swing), high = Mathf.Sin(l.swing * Mathf.Pi);
            l.foot = Mathx.Lerp(l.from, goal, t) + Vector3.Up * (high * high * Mathx.Lerp(0.13f, 0.2f, run) * size);
            l.turn = l.turnFrom.Slerp(Planted(l), t).Normalized();
            if (l.swing >= 1f && speed > 0.5f) Sfx.Play(Snow.At(l.foot) ? Sound.PawSnow : Floor.Soft(l.foot) ? Sound.PawSoft : Sound.PawStone, l.foot, Tread * (l.arm ? 1f : 0.7f) * Mathx.Lerp(0.7f, 1.2f, run), Deep);
        }

        float Away(Limb l) => (l.foot - Home(l)).Flat().Length();
    }

    /// The spine: it follows the hands, breathes, leans into its way and gives under blows.
    void Carry(float dt)
    {
        float d = Mathf.Max(dt, 1e-5f);
        Vector3 local = facing.Inverse() * velocity;
        Vector3 goal = new(Mathf.Clamp(local.Z * 1.1f, -5f, 6f), 0f, Mathf.Clamp(local.X * 2f - yawRate * 0.02f, -9f, 9f)); // x: forward, z: to its left
        leanPace += ((goal - lean) * 150f - leanPace * 18f) * dt;
        lean += leanPace * dt;
        shakePace += (shake * -150f - shakePace * 14f) * dt;
        shake = Mathx.Clamp(shake + shakePace * dt, 0.28f * size);

        int lead = stance.upright ? 2 : 0;
        Vector3 right = facing.Inverse() * (limbs[lead].foot - here) / size, left = facing.Inverse() * (limbs[lead + 1].foot - here) / size;
        // On two legs the shoulders turn against the feet instead of along with the hands.
        float held = stance.upright ? 0.6f : 1f - loose, turns = stance.upright ? -0.7f : stance.twist;
        twist = Mathx.Damp(twist, Mathf.Clamp((left.Z - right.Z) * 24f, -13f, 13f) * held * turns, ref twistPace, 0.1f, d);
        roll = Mathx.Damp(roll, Mathf.Clamp((right.Y - left.Y) * 45f, -8f, 8f) * held, ref rollPace, 0.12f, d);
        sway = Mathx.Damp(sway, Mathf.Clamp((left.Y - right.Y) * 0.22f, -0.04f, 0.04f) * held, ref swayPace, 0.14f, d);

        // Bounding, the hump rises over the hands and the pelvis swings in beneath it.
        float bound = run * held, wave = cycle * 2f * Mathf.Pi, breath = Mathf.Sin(beat * (Dozes ? 1.1f : 1.9f));
        float gather = attacking && time < attack.Windup ? time / attack.Windup : 0f;
        float shiver = Mathf.Sin(beat * 31f) * 0.004f * gather;
        Vector3 waist = now.pelvis + new Vector3(shiver - sway, breath * 0.007f + bound * 0.045f * Mathf.Sin(wave + 0.6f) + 0.39f * (g.Legs - 1f), bound * 0.05f * Mathf.Sin(wave - 0.9f));
        float back = now.chest + lean.X + breath * 1.1f + bound * 7f * Mathf.Sin(wave - 0.5f);

        frameAt = here + shake;
        pelvis.At = chest.At = waist;
        pelvis.Turn = Euler(now.sit + lean.X * 0.5f - bound * 9f * Mathf.Sin(wave - 0.5f), -twist * 0.6f, lean.Z * 0.6f - roll * 0.5f);
        chest.Turn = Euler(back, twist, lean.Z + roll);

        // The head keeps still while the body works beneath it, and listens with its whole skull.
        float side = 0f;
        if (!Dozes && Nearest(Sees, out Vector3 prey))
        {
            Vector3 to = facing.Inverse() * (prey - here);
            if (to.Z > -1f) side = Mathf.Clamp(Mathx.YawOf(to), -45f, 45f);
        }
        glance = Mathx.Damp(glance, side, ref glancePace, 0.22f, d);
        neck.At = chest.Point(shape.Neck);
        neck.Turn = Euler(now.neck + back * 0.5f, twist * 0.4f + glance * 0.35f, roll * 0.4f);
        head.At = neck.At + neck.Turn * shape.Nape;
        head.Turn = Euler(now.nod + back * 0.2f + Mathf.Sin(beat * 1.3f) * 2.5f, glance + Mathf.Sin(beat * 0.8f) * 6f * held, Mathf.Sin(beat * 0.57f) * 9f * held);
    }

    /// From its socket to where it stands or is held: two bones and what is at their end.
    void Reach(Limb l)
    {
        Bone on = l.arm ? chest : pelvis;
        Vector3 root = on.At + on.Turn * l.socket;
        float free = l.arm ? loose : aloft, a = l.shape.First * l.scale, b = l.shape.Second * l.scale;
        Vector3 stood = Frame(l.foot) + Vector3.Up * (l.shape.Rise * l.scale), held = Out(l.arm ? Hand(l) : now.foot, l.side);
        Vector3 line = Mathx.Lerp(stood, held, free) - root;
        float length = Mathf.Clamp(line.Length(), 0.3f * (a + b), (a + b) * 0.995f);
        line = line.Normalized();
        Vector3 end = root + line * length, pole = Out(l.arm ? stance.elbow : stance.knee, l.side);
        float cos = Mathf.Clamp((a * a + length * length - b * b) / (2f * a * length), -1f, 1f);
        Vector3 joint = root + line * (a * cos) + Mathx.OnPlane(pole, line).Normalized() * (a * Mathf.Sqrt(1f - cos * cos)), front = Out(new Vector3(0.35f, 0.2f, 1f), l.side);
        l.upper.At = root;
        l.upper.Turn = Hang(joint - root, front);
        l.lower.At = joint;
        l.lower.Turn = Hang(end - joint, front);
        l.tip = World(end);
        if (l.end == null) return;
        // On the ground the palm lies flat; on its way the fingers trail; in the air it is bent back from the arm.
        Quaternion flat = (facing.Inverse() * l.turn).Normalized(), lower = l.lower.Turn;
        float trails = Mathf.Sin(Mathx.Clamp01(l.swing) * Mathf.Pi);
        Quaternion rests = (flat * Mathx.Turn(l.arm ? stance.palm + stance.palmTrails * trails : stance.footTrails * trails, Mathx.Right)).Normalized();
        Quaternion hangs = (lower * Mathx.Turn(l.arm ? now.grip : 28f, Mathx.Right)).Normalized();
        if (l.arm && now.grip < -60f) hangs = hangs.Slerp(rests, Mathx.Inverse(-60f, -82f, now.grip)).Normalized();
        l.end.At = end;
        l.end.Turn = rests.Slerp(hangs, Mathx.Clamp01(free));
    }

    /// Where a loose hand is held. Hanging arms swing against the legs, a little late.
    Vector3 Hand(Limb l)
    {
        Vector3 at = now.hand;
        if (l.side < 0f) at += now.apart;
        if (!stance.upright) return at;
        float pendulum = attacking ? 0f : Mathx.Clamp01(velocity.Flat().Length() / (1.6f * size));
        swings = Mathx.Lerp(swings, pendulum, Mathx.Fade(5f, tick));
        float along = Mathf.Sin((cycle + (l.side > 0f ? 0.5f : 0f) - 0.12f) * 2f * Mathf.Pi);
        return at + new Vector3(0f, 0.03f * along * along, 0.17f * along) * swings + new Vector3(0f, 0f, 0.012f * Mathf.Sin(beat * 1.3f + l.side));
    }

    /// The lower jaw: open is down.
    void Chew(float dt, float open)
    {
        gape = Mathx.Lerp(gape, open + (dead ? 0f : 3f + 3f * Mathf.Sin(beat * 7f) * (attacking ? 0f : 1f)), Mathx.Fade(24f, dt));
        jaw.At = head.Point(shape.Jaw);
        jaw.Turn = head.Turn * Mathx.Turn(gape, Mathx.Right);
    }

    /// Each link of the tail comes after the one before, later the further out it is.
    void Trail(float dt)
    {
        if (tail.Count == 0) return;
        Vector3 at = pelvis.Point(shape.Tail);
        Quaternion seat = (facing * pelvis.Turn).Normalized();
        float wag = dead ? 0f : Mathf.Sin(beat * (attacking ? 9f : 2.6f)) * (attacking ? 0.12f : 0.3f), lifts = dead ? -0.6f : Mathx.Lerp(-0.75f, -0.12f, run) + (attacking ? 0.35f : 0f);
        for (int i = 0; i < tail.Count; i++)
        {
            Vector3 goal = seat * new Vector3(wag * (i + 1) * 0.5f, lifts + 0.22f * i, -1f).Normalized(), pace = tailPaces[i];
            Vector3 way = Mathx.Damp(tailWays[i], goal, ref pace, 0.07f + 0.05f * i, Mathf.Max(dt, 1e-5f)).Normalized();
            tailWays[i] = way;
            tailPaces[i] = pace;
            tail[i].At = at;
            tail[i].Turn = facing.Inverse() * Hang(way, seat * Vector3.Down);
            at += facing.Inverse() * way * shape.TailLink;
        }
    }

    /// Turns a limb so that it runs along down, with its front as near as can be to front.
    static Quaternion Hang(Vector3 down, Vector3 front) => Mathx.Look(Mathx.OnPlane(front, down), -down);

    void Bend()
    {
        foreach (Half h in halves)
        {
            h.it.At = h.below.At;
            h.it.Turn = (h.above.Turn * h.fromAbove).Normalized().Slerp((h.below.Turn * h.fromBelow).Normalized(), 0.5f);
        }
    }

    /// All its eyes are on whoever is near, as far as their lids allow; asleep it opens them for that. With nobody there each wanders about for itself.
    void Gaze(float dt)
    {
        if (eyes.Count == 0) return;
        bool sees = Nearest(Sees, out Vector3 at);
        at = Frame(at + Vector3.Up * 1.3f);
        float follows = Mathx.Fade(sees ? 11f : 8f, dt), wide = attacking ? 1.3f : sees ? Dozes ? 0.8f : 1f : Dozes ? 0f : 0.85f;
        foreach (Eye e in eyes)
        {
            e.bored -= dt;
            e.blink -= dt;
            if (e.bored <= 0f)
            {
                e.bored = Chance.Range(0.35f, 2.4f);
                e.whim = (Mathx.Ahead + Chance.InSphere() * 0.75f).Normalized();
            }
            if (e.blink <= -0.13f) e.blink = Chance.Range(1.5f, 7f);
            Vector3 to = e.whim;
            if (sees)
            {
                Quaternion seat = (e.on.Turn * e.turn).Normalized();
                to = Mathx.TurnToward(Mathx.Ahead, seat.Inverse() * (at - e.on.At - e.on.Turn * e.at), 42f);
            }
            e.looks = Mathx.Arc(e.looks, to, follows).Normalized();
            e.ball = Mathx.FromTo(Mathx.Ahead, e.looks);
            Blink(e, e.blink < 0f ? 0f : wide * e.wide, dt);
        }
    }

    /// The upper lid goes along with the eye when it looks up or down.
    static void Blink(Eye e, float open, float dt)
    {
        e.open = Mathx.Damp(e.open, open, ref e.openPace, 0.045f, Mathf.Max(dt, 1e-5f));
        float follows = Mathf.Asin(Mathf.Clamp(e.looks.Y, -1f, 1f)) * Mathx.Deg * 0.45f * Mathx.Clamp01(e.open);
        e.upper = Mathx.Turn(-Mathf.Max(0f, 36f * e.open + follows), Mathx.Right);
        e.lower = Mathx.Turn(Mathf.Max(0f, 26f * e.open - follows), Mathx.Right) * Mathx.Turn(180f, Mathx.Ahead);
    }

    /// Where the closest player is who is still up, seen from here.
    bool Nearest(float within, out Vector3 at)
    {
        at = here;
        float best = within * within;
        bool any = false;
        foreach (Player p in Player.All)
        {
            float far = (p.GlobalPosition - here).LengthSquared();
            if (p.IsDown || far >= best) continue;
            (best, at, any) = (far, p.GlobalPosition, true);
        }
        return any;
    }

    /// What hurts is what it strikes with: the line between a croucher's two hands, the face of a wolf and a pilgrim, a sexton's forearm down to its fingers.
    readonly Wade wade = new();

    void Sweep(float dt)
    {
        Edge edge;
        float thickness = 0.17f;
        if (g.Kind == StrayKind.Croucher) edge = new Edge(limbs[1].tip, limbs[0].tip);
        else if (g.Kind == StrayKind.Sexton)
        {
            Limb arm = limbs[0];
            edge = new Edge(World(arm.lower.At), arm.end != null ? World(arm.end.Point(Vector3.Down * 0.3f)) : arm.tip);
            thickness = 0.09f;
        }
        else
        {
            Bulge face = stance.biteLine;
            edge = new Edge(World(head.Point(face.a)), World(head.Point(face.b)));
            thickness = face.radius;
        }
        trace.Push(edge, dt);
        bool live = attacking && time >= attack.Windup && time < attack.Windup + attack.Active;
        trail.Add(trace, live && trace.Cuts ? act is StrayAct.Slam or StrayAct.Stab ? 0.8f : 0.35f : 0f, dt);
        if (!live) return;
        Swept?.Invoke(trace, thickness * size);
        Snow.Cut(trace, thickness * size);
    }
}
