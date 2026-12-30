#if TOOLS
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;

namespace Unblessed;

/// Makes the placeholder bodies for the boss lab: plain blocks on real bones, their files in Data/Bodies and Data/Movesets, and a first
/// version of every movement they need. They stand in for bodies that do not exist yet. A movement that is there already is never touched.
///   godot --headless --path . res://addons/animation_desk/Bake.tscn -- Trials
static class TrialBodies
{
    const string Art = "res://Art/Trials/";
    static readonly Color stone = new(0.46f, 0.45f, 0.43f), dark = new(0.2f, 0.19f, 0.2f), bright = new(0.72f, 0.5f, 0.2f);

    /// A block from one point to another, seen from its bone. x to its right.
    sealed record Block(string Bone, Vector3 From, Vector3 To, float Wide, float Deep, Color Colour);

    sealed class Plan
    {
        public string Name;
        public readonly List<(string bone, string on, Vector3 at)> Bones = new();
        public readonly List<Block> Blocks = new();
        public readonly List<PoseWriter.Limb> Limbs = new();
        public BodyType Type;
        public Action<Plan, PoseWriter> Moves;
        public void Bone(string bone, string on, float x, float y, float z) => Bones.Add((bone, on, new Vector3(-x, y, z)));
        public void Both(string bone, string on, float x, float y, float z) { foreach ((string s, float m) in new[] { ("r", 1f), ("l", -1f) }) Bone(bone.Replace("*", s), on.Replace("*", s), x * m, y, z); }
        public void Box(string bone, float x, float y, float z, float x2, float y2, float z2, float wide, float deep, Color colour) => Blocks.Add(new Block(bone, new(-x, y, z), new(-x2, y2, z2), wide, deep, colour));
        public void Boxes(string bone, float x, float y, float z, float x2, float y2, float z2, float wide, float deep, Color colour) { foreach ((string s, float m) in new[] { ("r", 1f), ("l", -1f) }) Box(bone.Replace("*", s), x * m, y, z, x2 * m, y2, z2, wide, deep, colour); }
        public void Limb(string upper, string lower, string end, float x, float y, float z) { foreach (string s in new[] { "r", "l" }) Limbs.Add(new(upper.Replace("*", s), lower.Replace("*", s), end.Replace("*", s), new Vector3(x, y, z))); }

        public void Move(PoseWriter writer, string name, float length, bool loops, (float, string)[] poses, params (string, float)[] marks)
        {
            string file = ClipLibrary.FileOf(Name, name);
            if (FileAccess.FileExists(file)) { GD.Print("kept   ", Name, "/", name); return; }
            DirAccess.MakeDirRecursiveAbsolute(file.GetBaseDir());
            Animation made = writer.Write(name, length, loops, poses, marks);
            GD.Print("wrote  ", Name, "/", name, ": ", poses.Length, " keys ", ResourceSaver.Save(made, file));
        }
        public void Blow(PoseWriter writer, string name, float raised, float from, float to, float length, params (float, string)[] poses) =>
            Move(writer, name, length, false, poses, (MovesetMove.Raised, raised), (MovesetMove.HitFrom, from), (MovesetMove.HitTo, to));
    }

    static string N(float f) => f.ToString("0.###", CultureInfo.InvariantCulture);

    public static void Make(Node on, Action<string, Node, Figure, string> stage)
    {
        foreach (Plan plan in new[] { Beast(), Winged(), Rider(), Armed() })
        {
            Node3D model = Built(plan);
            on.AddChild(model);
            var body = new Figure(model.GetNode<Skeleton3D>("Skeleton3D"));
            string scene = Art + plan.Name + ".tscn", file = $"res://Data/Bodies/{plan.Name}.tres";
            var writer = new PoseWriter(body, "Model/Skeleton3D", plan.Limbs);
            plan.Moves(plan, writer);
            // What the engine has done to it meanwhile does not belong in the file.
            Node3D clean = Built(plan);
            foreach (Node node in clean.FindChildren("*", "", true, false)) node.Owner = clean;
            DirAccess.MakeDirRecursiveAbsolute(Art);
            var packed = new PackedScene();
            packed.Pack(clean);
            GD.Print("model  ", ResourceSaver.Save(packed, scene));
            clean.Free();
            string moves = $"res://Data/Movesets/{plan.Name}.tres";
            DirAccess.MakeDirRecursiveAbsolute("res://Data/Movesets");
            if (!FileAccess.FileExists(moves)) GD.Print("moves  ", ResourceSaver.Save(plan.Type.Own, moves));
            if (!FileAccess.FileExists(file))
            {
                plan.Type.Own = GD.Load<Moveset>(moves);
                plan.Type.Model = GD.Load<PackedScene>(scene);
                GD.Print("body   ", ResourceSaver.Save(plan.Type, file));
            }
            stage(plan.Name, model, body, "Model/Skeleton3D");
        }
    }

    static Node3D Built(Plan plan)
    {
        var root = new Node3D { Name = plan.Name };
        var bones = new Skeleton3D { Name = "Skeleton3D" };
        root.AddChild(bones);
        foreach ((string bone, string on, Vector3 at) in plan.Bones)
        {
            int i = bones.AddBone(bone);
            if (on != "") bones.SetBoneParent(i, bones.FindBone(on));
            bones.SetBoneRest(i, new Transform3D(Basis.Identity, at));
        }
        bones.ResetBonePoses();
        foreach (var part in plan.Blocks.GroupBy(b => b.Bone))
        {
            var hold = new BoneAttachment3D { Name = part.Key, BoneName = part.Key };
            bones.AddChild(hold);
            foreach (Block b in part)
            {
                Vector3 way = b.To - b.From;
                var mesh = new BoxMesh { Size = new Vector3(b.Wide, b.Deep, way.Length()), Material = new StandardMaterial3D { AlbedoColor = b.Colour, Roughness = 0.9f } };
                Vector3 up = Mathf.Abs(way.Normalized().Y) > 0.9f ? Mathx.Ahead : Vector3.Up;
                hold.AddChild(new MeshInstance3D { Name = "Block" + hold.GetChildCount(), Mesh = mesh, Transform = new Transform3D(new Basis(Mathx.Look(way, up)), (b.From + b.To) * 0.5f) });
            }
        }
        return root;
    }

    static BodyPart Part(string from, string to, float radius, Spot spot = Spot.Body, bool core = false, float beyond = 1f) => new() { From = from, To = to, Radius = radius, Spot = spot, Core = core, Beyond = beyond };
    static BodyGrip Claw(string name, string bone, Vector3 heel, Vector3 tip, float thick) => new() { Name = name, Bone = bone, Kind = GripKind.Own, Heel = heel, Tip = tip, Thick = thick };
    static MovesetMove Does(string name, Swing swing, float recovery, float damage, float lunge, bool heavy = false, float shock = 0f, Art art = Unblessed.Art.None, float bearing = 0f, params string[] cuts) =>
        new() { Name = name, Swing = swing, Recovery = recovery, Damage = damage, Lunge = lunge, Heavy = heavy, Shock = shock, Art = art, Bearing = bearing, Cuts = cuts };

    // ---------- on four legs ----------

    /// One round of steps. falls: when each foot comes down, front right, front left, hind right, hind left. stands: for which share of it.
    static (float, string)[] Steps(string[] feet, float[] falls, float stands, float far, float high, float length, int keys, Func<float, string> trunk)
    {
        var poses = new (float, string)[keys];
        for (int k = 0; k < keys; k++)
        {
            float phase = k / (float)keys;
            string pose = trunk(phase);
            for (int f = 0; f < feet.Length; f++)
            {
                float own = Mathx.Repeat(phase - falls[f], 1f);
                float z, y = 0f;
                if (own < stands) z = far * (0.5f - own / stands);
                else { float t = (own - stands) / (1f - stands); z = far * (-0.5f + Mathx.Smooth(0f, 1f, t)); y = high * Mathf.Sin(t * Mathf.Pi); }
                pose += $"; {feet[f]} @ 0 {N(y)} {N(z)}";
            }
            poses[k] = (phase * length, pose);
        }
        return poses;
    }

    static float Wave(float phase, float at = 0f) => Mathf.Sin((phase - at) * Mathf.Tau);

    static Plan Beast()
    {
        var p = new Plan { Name = "TrialBeast" };
        p.Bone("pelvis", "", 0f, 1.25f, -0.6f);
        p.Bone("spine", "pelvis", 0f, 0.05f, 0.6f);
        p.Bone("chest", "spine", 0f, 0f, 0.6f);
        p.Bone("neck_1", "chest", 0f, 0.1f, 0.3f);
        p.Bone("neck_2", "neck_1", 0f, 0.3f, 0.32f);
        p.Bone("head", "neck_2", 0f, 0.25f, 0.28f);
        p.Bone("jaw", "head", 0f, -0.1f, 0.05f);
        p.Bone("tail_1", "pelvis", 0f, 0.05f, -0.3f);
        p.Bone("tail_2", "tail_1", 0f, 0f, -0.35f);
        p.Bone("tail_3", "tail_2", 0f, 0f, -0.35f);
        p.Both("front_*_upper", "chest", 0.27f, -0.1f, 0.05f);
        p.Both("front_*_lower", "front_*_upper", 0f, -0.58f, 0f);
        p.Both("front_*_foot", "front_*_lower", 0f, -0.54f, 0f);
        p.Both("hind_*_upper", "pelvis", 0.24f, -0.05f, 0f);
        p.Both("hind_*_lower", "hind_*_upper", 0f, -0.58f, 0f);
        p.Both("hind_*_foot", "hind_*_lower", 0f, -0.54f, 0f);
        p.Limb("front_*_upper", "front_*_lower", "front_*_foot", 0f, 0f, -1f);
        p.Limb("hind_*_upper", "hind_*_lower", "hind_*_foot", 0f, 0f, 1f);
        p.Box("pelvis", 0, 0, -0.3f, 0, 0.05f, 0.35f, 0.5f, 0.5f, stone);
        p.Box("spine", 0, 0, -0.3f, 0, 0, 0.35f, 0.54f, 0.56f, stone);
        p.Box("chest", 0, 0, -0.3f, 0, 0.05f, 0.35f, 0.62f, 0.66f, stone);
        p.Box("neck_1", 0, 0, 0, 0, 0.3f, 0.32f, 0.34f, 0.36f, stone);
        p.Box("neck_2", 0, 0, 0, 0, 0.25f, 0.28f, 0.28f, 0.3f, stone);
        p.Box("head", 0, 0, -0.1f, 0, -0.02f, 0.4f, 0.26f, 0.24f, dark);
        p.Boxes("head", 0.1f, 0.05f, 0.15f, 0.08f, 0.02f, 0.62f, 0.06f, 0.06f, bright);
        p.Box("jaw", 0, 0, 0, 0, -0.04f, 0.3f, 0.2f, 0.07f, dark);
        for (int i = 1; i < 4; i++) p.Box("tail_" + i, 0, 0, 0, 0, 0, -0.35f, 0.14f - 0.03f * i, 0.14f - 0.03f * i, stone);
        foreach (string leg in new[] { "front_*", "hind_*" })
        {
            p.Boxes(leg + "_upper", 0, 0.05f, 0, 0, -0.58f, 0, 0.2f, 0.24f, stone);
            p.Boxes(leg + "_lower", 0, 0, 0, 0, -0.54f, 0, 0.14f, 0.16f, stone);
            p.Boxes(leg + "_foot", 0, -0.03f, -0.1f, 0, -0.03f, 0.2f, 0.22f, 0.1f, dark);
        }
        BodyLeg Leg(string leg, float knee) => new() { Upper = leg + "_upper", Lower = leg + "_lower", Foot = leg + "_foot", Knee = new Vector3(0f, 0f, knee), Thick = 0.16f };
        Vector3 heel = new(0f, 0.12f, 0f), tip = new(0f, -0.03f, 0.22f);
        p.Type = new BodyType
        {
            Title = "Trial: four legs", Trial = true, Size = 3.2f, Tall = 2.1f, Wide = 0.4f, Bulk = 1.5f, Pace = 4.6f, Turns = 0.8f, Front = 1.15f, Reach = 1.75f,
            Spine = new[] { "spine", "chest", "neck_1" }, Legs = new[] { Leg("front_r", -1f), Leg("front_l", -1f), Leg("hind_r", 1f), Leg("hind_l", 1f) },
            WeakBone = "head", Weak = new Vector3(0f, -0.1f, 0.15f), SeatBone = "spine", Seat = new Vector3(0f, 0.3f, 0.1f),
            Grips = new[]
            {
                Claw("horns", "head", new Vector3(0f, 0f, 0.1f), new Vector3(0f, 0f, 0.62f), 0.16f),
                Claw("paw_r", "front_r_foot", heel, tip, 0.13f), Claw("paw_l", "front_l_foot", heel, tip, 0.13f),
                Claw("hoof_r", "hind_r_foot", heel, new Vector3(0f, -0.1f, -0.1f), 0.14f), Claw("hoof_l", "hind_l_foot", heel, new Vector3(0f, -0.1f, -0.1f), 0.14f)
            },
            Flesh = new[]
            {
                Part("pelvis", "spine", 0.27f, core: true), Part("spine", "chest", 0.31f, core: true), Part("neck_1", "head", 0.18f), Part("head", "jaw", 0.2f, Spot.Head, beyond: 3f),
                Part("front_r_upper", "front_r_lower", 0.13f), Part("front_l_upper", "front_l_lower", 0.13f), Part("hind_r_upper", "hind_r_lower", 0.13f), Part("hind_l_upper", "hind_l_lower", 0.13f),
                Part("front_r_lower", "front_r_foot", 0.11f, Spot.Feet), Part("front_l_lower", "front_l_foot", 0.11f, Spot.Feet), Part("hind_r_lower", "hind_r_foot", 0.11f, Spot.Feet), Part("hind_l_lower", "hind_l_foot", 0.11f, Spot.Feet)
            },
            Own = new Moveset
            {
                Moves = new[]
                {
                    Does("Swipe", Swing.Side, 0.8f, 24f, 1.6f, cuts: "paw_r"), Does("SwipeBack", Swing.Back, 0.75f, 24f, 1.6f, cuts: "paw_l"),
                    Does("Butt", Swing.Thrust, 0.8f, 28f, 3f, true, cuts: "horns"), Does("Stomp", Swing.Overhead, 1.2f, 40f, 1f, true, 3.6f, cuts: "paw_r+paw_l"),
                    Does("Kick", Swing.Thrust, 0.9f, 30f, 0f, true, bearing: 180f, cuts: "hoof_r+hoof_l"), Does("Ram", Swing.Thrust, 1.1f, 36f, 0f, true, art: Unblessed.Art.Charge, cuts: "horns")
                },
                Calm = new[] { "Swipe SwipeBack:q", "Butt Swipe:q", "Ram", "Swipe:h Stomp", "Kick SwipeBack", "Stomp:h", "Ram Butt:h" },
                Furious = new[] { "Swipe SwipeBack:q Swipe:q Stomp:h", "Ram Kick:q Stomp", "Butt:q Butt:q Swipe Stomp:l" }
            }
        };
        p.Moves = (plan, w) =>
        {
            w.Base = "pelvis @ 0 -.07 0; tail_1 -35 0 0; tail_2 -15 0 0; neck_1 12 0 0; head 20 0 0; front_*_foot @ 0 0 0; hind_*_foot @ 0 0 0";
            string[] feet = { "front_r_foot", "front_l_foot", "hind_r_foot", "hind_l_foot" };
            plan.Move(w, "Idle", 3.6f, true, new[] { (0f, ""), (1.2f, "pelvis @ 0.02 -.09 0; chest 2 0 0; neck_1 15 4 0; head 20 6 0; tail_1 -33 8 0; tail_2 -15 10 0; jaw 4 0 0"), (2.4f, "pelvis @ -.02 -.075 0; chest -1 0 0; neck_1 10 -5 0; head 22 -5 0; tail_1 -36 -8 0; tail_2 -15 -10 0") });
            plan.Move(w, "Walk", 1.3f, true, Steps(feet, new[] { 0.75f, 0.25f, 0.5f, 0f }, 0.64f, 0.74f, 0.17f, 1.3f, 8, t =>
                $"pelvis @ {N(0.03f * Wave(t))} {N(-0.09f + 0.02f * Wave(2f * t, 0.1f))} 0; pelvis 0 {N(4f * Wave(t, 0.1f))} {N(3f * Wave(t))}; chest 0 {N(-6f * Wave(t, 0.1f))} {N(-3f * Wave(t))}; neck_1 {N(14f + 4f * Wave(2f * t))} 0 0; tail_1 -32 {N(8f * Wave(t, 0.3f))} 0; tail_2 -12 {N(10f * Wave(t, 0.4f))} 0"));
            plan.Move(w, "Run", 0.8f, true, Steps(feet, new[] { 0.5f, 0.38f, 0f, 0.1f }, 0.42f, 0.86f, 0.26f, 0.8f, 8, t =>
                $"pelvis @ 0 {N(-0.1f + 0.06f * Wave(t, 0.1f))} 0; pelvis {N(8f * Wave(t, 0.35f))} 0 0; spine {N(-7f * Wave(t, 0.3f))} 0 0; chest {N(-8f * Wave(t, 0.3f))} 0 0; neck_1 {N(24f + 8f * Wave(t, 0.4f))} 0 0; tail_1 {N(-10f + 10f * Wave(t, 0.5f))} 0 0; tail_2 0 0 0"));
            plan.Move(w, "Threat", 2.6f, false, new[]
            {
                (0f, ""), (0.6f, "pelvis @ 0 -.16 -.1; chest 6 0 0; neck_1 45 0 0; neck_2 25 0 0; head 10 0 0; tail_1 -10 0 0"),
                (1.2f, "pelvis @ 0 -.1 -.05; chest -10 0 0; neck_1 -30 -8 0; neck_2 -12 0 0; head 0 0 0; jaw 32 0 0; tail_1 5 0 0"), (2f, "pelvis @ 0 -.09 -.05; chest -9 0 0; neck_1 -26 10 0; neck_2 -12 0 0; head 2 0 0; jaw 28 0 0; tail_1 0 0 0"), (2.6f, "")
            }, ("raised", 1f), ("hit_from", 1.5f), ("hit_to", 1.8f));
            plan.Move(w, "Stun", 1.1f, false, new[]
            {
                (0f, ""), (0.35f, "pelvis @ .04 -.2 .05; pelvis 4 0 6; neck_1 -10 15 0; jaw 20 0 0"), (0.75f, "pelvis @ 0 -.62 .1; pelvis 3 0 5; neck_1 40 10 0; neck_2 35 0 0; head 10 0 0; tail_1 -30 0 0; front_*_foot @ .12 0 .32; hind_*_foot @ .12 0 .2"),
                (1.1f, "pelvis @ 0 -.68 .1; pelvis 4 0 8; neck_1 62 8 0; neck_2 45 0 0; head -30 0 12; jaw 16 0 0; tail_1 -40 0 0; front_*_foot @ .12 0 .32; hind_*_foot @ .12 0 .2")
            });
            plan.Move(w, "Fall", 1.7f, false, new[]
            {
                (0f, ""), (0.3f, "pelvis @ .05 -.05 -.1; pelvis -8 0 8; neck_1 -30 20 0; jaw 35 0 0; front_r_foot @ 0 .2 .2"),
                (0.85f, "pelvis @ .25 -.6 0; pelvis 0 0 45; neck_1 20 20 0; neck_2 10 0 0; front_*_foot @ .3 0 .2; hind_*_foot @ .35 0 .15"),
                (1.25f, "pelvis @ .45 -.96 0; pelvis 0 0 86; chest 0 6 0; neck_1 30 12 0; neck_2 10 0 0; head 0 0 0; jaw 12 0 0; tail_1 0 -20 0; front_r_foot = -.35 .12 1.1; front_l_foot = -.4 .5 .9; hind_r_foot = -.4 .12 -.35; hind_l_foot = -.45 .45 -.6"),
                (1.7f, "pelvis @ .45 -.98 0; pelvis 0 0 90; chest 0 6 0; neck_1 34 14 0; neck_2 12 0 0; head 4 0 0; jaw 14 0 0; tail_1 0 -20 0; front_r_foot = -.35 .1 1.1; front_l_foot = -.42 .34 .9; hind_r_foot = -.4 .1 -.35; hind_l_foot = -.46 .32 -.6")
            });
            plan.Move(w, "Leap", 2.6f, false, new[]
            {
                (0f, ""), (0.6f, "pelvis @ 0 -.38 -.1; pelvis -4 0 0; neck_1 30 0 0"), (0.8f, "pelvis @ 0 .02 .15; pelvis -20 0 0; neck_1 -10 0 0; front_*_foot @ 0 .5 .3; hind_*_foot @ 0 0 0"),
                (1.1f, "pelvis @ 0 0 0; neck_1 5 0 0; front_*_foot @ 0 .35 .35; hind_*_foot @ 0 .3 -.35"), (1.45f, "pelvis @ 0 -.05 0; pelvis 10 0 0; front_*_foot @ 0 0 .2; hind_*_foot @ 0 .15 .1"),
                (1.65f, "pelvis @ 0 -.42 0; neck_1 40 0 0; front_*_foot @ .06 0 .1; hind_*_foot @ .06 0 .1"), (2.6f, "")
            }, ("jump", 0.8f), ("hit_from", 1.45f), ("hit_to", 1.6f));

            plan.Blow(w, "Swipe", 0.45f, 0.62f, 0.78f, 1.5f, (0f, ""),
                (0.45f, "pelvis @ -.06 -.14 -.12; chest -6 12 -4; neck_1 0 -14 0; front_r_foot @ .55 .5 .1"), (0.62f, "pelvis @ -.05 -.2 0; chest 4 4 6; front_r_foot @ .5 .22 .5"),
                (0.7f, "pelvis @ 0 -.24 .05; chest 8 -8 6; front_r_foot @ -.05 .1 .75"), (0.78f, "pelvis @ .02 -.24 .05; chest 8 -16 4; neck_1 16 -8 0; front_r_foot @ -.6 .16 .5"), (1.05f, "pelvis @ 0 -.15 0; chest 4 -10 0; front_r_foot @ -.35 .05 .3"), (1.5f, ""));
            plan.Blow(w, "SwipeBack", 0.45f, 0.62f, 0.78f, 1.5f, (0f, ""),
                (0.45f, "pelvis @ .06 -.14 -.12; chest -6 -12 4; neck_1 0 14 0; front_l_foot @ -.55 .5 .1"), (0.62f, "pelvis @ .05 -.2 0; chest 4 -4 -6; front_l_foot @ -.5 .22 .5"),
                (0.7f, "pelvis @ 0 -.24 .05; chest 8 8 -6; front_l_foot @ .05 .1 .75"), (0.78f, "pelvis @ -.02 -.24 .05; chest 8 16 -4; neck_1 16 8 0; front_l_foot @ .6 .16 .5"), (1.05f, "pelvis @ 0 -.15 0; chest 4 10 0; front_l_foot @ .35 .05 .3"), (1.5f, ""));
            plan.Blow(w, "Butt", 0.5f, 0.68f, 0.86f, 1.6f, (0f, ""),
                (0.5f, "pelvis @ 0 -.2 -.22; chest -4 0 0; neck_1 -25 0 0; neck_2 -10 0 0; head 45 0 0"), (0.68f, "pelvis @ 0 -.26 .05; chest 12 0 0; neck_1 70 0 0; neck_2 45 0 0; head -70 0 0"),
                (0.86f, "pelvis @ 0 -.24 .2; chest 8 0 0; neck_1 62 0 0; neck_2 18 0 0; head -70 0 0"), (1.1f, "pelvis @ 0 -.15 .1; neck_1 20 0 0; neck_2 0 0 0; head -10 0 0"), (1.6f, ""));
            plan.Blow(w, "Stomp", 0.7f, 1f, 1.16f, 2f, (0f, ""), (0.3f, "pelvis @ 0 -.2 -.05; chest 6 0 0; neck_1 25 0 0"),
                (0.7f, "pelvis @ 0 -.02 -.05; pelvis -46 0 0; spine -8 0 0; chest -8 0 0; neck_1 30 0 0; neck_2 20 0 0; jaw 25 0 0; front_*_foot @ 0 1.35 .2"), (0.95f, "pelvis @ 0 0 -.02; pelvis -48 0 0; spine -8 0 0; chest -8 0 0; neck_1 34 0 0; neck_2 20 0 0; jaw 28 0 0; front_*_foot @ 0 1.5 .35"),
                (1.12f, "pelvis @ 0 -.2 .1; pelvis 2 0 0; chest 6 0 0; neck_1 40 0 0; front_*_foot @ 0 0 .35"), (1.3f, "pelvis @ 0 -.28 .08; chest 6 0 0; neck_1 36 0 0; front_*_foot @ 0 0 .35"), (1.7f, "pelvis @ 0 -.12 0; front_*_foot @ 0 0 .1"), (2f, ""));
            plan.Blow(w, "Kick", 0.45f, 0.62f, 0.78f, 1.6f, (0f, ""), (0.45f, "pelvis @ 0 .02 .15; pelvis 16 0 0; neck_1 25 28 0; tail_1 0 0 0; hind_*_foot @ 0 .45 .45"),
                (0.62f, "pelvis @ 0 -.1 .12; pelvis 10 0 0; neck_1 25 30 0; tail_1 20 0 0; hind_*_foot @ 0 .2 -.1"), (0.76f, "pelvis @ 0 -.2 .08; pelvis 6 0 0; neck_1 20 28 0; tail_1 25 0 0; hind_*_foot @ -.17 .16 -.8"), (1f, "pelvis @ 0 -.05 .05; pelvis 6 0 0; hind_*_foot @ 0 .2 -.2"), (1.6f, ""));
            plan.Blow(w, "Ram", 0.55f, 0.85f, 1.65f, 2.5f, (0f, ""), (0.3f, "pelvis @ 0 -.14 -.15; neck_1 30 0 0; front_r_foot @ 0 .25 .1"), (0.42f, "pelvis @ 0 -.16 -.16; neck_1 45 0 0; neck_2 25 0 0; head -30 0 0; front_r_foot @ 0 0 -.2"),
                (0.55f, "pelvis @ 0 -.2 -.2; chest 4 0 0; neck_1 60 0 0; neck_2 40 0 0; head -55 0 0"), (0.85f, "pelvis @ 0 -.2 0; chest 8 0 0; neck_1 72 0 0; neck_2 45 0 0; head -72 0 0; tail_1 0 0 0"),
                (1.65f, "pelvis @ 0 -.18 .05; chest 6 0 0; neck_1 68 0 0; neck_2 40 0 0; head -74 0 0; tail_1 5 0 0"), (1.95f, "pelvis @ 0 -.2 -.05; chest -4 0 0; neck_1 -5 0 0; head 0 0 0; front_*_foot @ 0 0 .25"), (2.5f, ""));
        };
        return p;
    }

    // ---------- on two legs, with hands ----------

    static Plan Human(string name)
    {
        var p = new Plan { Name = name };
        p.Bone("pelvis", "", 0f, 0.95f, 0f);
        p.Bone("spine_01", "pelvis", 0f, 0.1f, 0f);
        p.Bone("spine_02", "spine_01", 0f, 0.14f, 0f);
        p.Bone("spine_03", "spine_02", 0f, 0.14f, 0f);
        p.Bone("neck_01", "spine_03", 0f, 0.16f, 0f);
        p.Bone("Head", "neck_01", 0f, 0.1f, 0.01f);
        p.Both("clavicle_*", "spine_03", 0.04f, 0.1f, 0f);
        p.Both("upperarm_*", "clavicle_*", 0.15f, 0.02f, 0f);
        p.Both("lowerarm_*", "upperarm_*", 0f, -0.29f, 0f);
        p.Both("hand_*", "lowerarm_*", 0f, -0.27f, 0f);
        p.Both("index_01_*", "hand_*", 0f, -0.09f, 0.035f);
        p.Both("middle_01_*", "hand_*", 0f, -0.095f, 0f);
        p.Both("pinky_01_*", "hand_*", 0f, -0.09f, -0.035f);
        p.Both("thigh_*", "pelvis", 0.1f, -0.02f, 0f);
        p.Both("calf_*", "thigh_*", 0f, -0.43f, 0f);
        p.Both("foot_*", "calf_*", 0f, -0.42f, 0f);
        p.Both("ball_*", "foot_*", 0f, -0.06f, 0.14f);
        p.Limb("thigh_*", "calf_*", "foot_*", 0f, 0f, 1f);
        p.Limb("upperarm_*", "lowerarm_*", "hand_*", 0.5f, -0.4f, -0.8f);
        p.Box("pelvis", 0, -0.08f, 0, 0, 0.12f, 0, 0.32f, 0.22f, stone);
        p.Box("spine_01", 0, 0, 0, 0, 0.15f, 0, 0.28f, 0.2f, stone);
        p.Box("spine_02", 0, 0, 0, 0, 0.15f, 0, 0.32f, 0.22f, stone);
        p.Box("spine_03", 0, 0, 0, 0, 0.17f, 0, 0.36f, 0.24f, stone);
        p.Box("neck_01", 0, 0, 0, 0, 0.1f, 0, 0.12f, 0.12f, stone);
        p.Box("Head", 0, 0, 0, 0, 0.22f, 0, 0.17f, 0.2f, dark);
        p.Boxes("upperarm_*", 0, 0.04f, 0, 0, -0.29f, 0, 0.12f, 0.12f, stone);
        p.Boxes("lowerarm_*", 0, 0, 0, 0, -0.27f, 0, 0.1f, 0.1f, stone);
        p.Boxes("hand_*", 0, 0, 0, 0, -0.13f, 0, 0.06f, 0.1f, dark);
        p.Boxes("thigh_*", 0, 0.03f, 0, 0, -0.43f, 0, 0.16f, 0.16f, stone);
        p.Boxes("calf_*", 0, 0, 0, 0, -0.42f, 0, 0.12f, 0.12f, stone);
        p.Boxes("foot_*", 0, -0.03f, -0.07f, 0, -0.05f, 0.2f, 0.11f, 0.07f, dark);
        p.Type = new BodyType
        {
            Trial = true, Tall = 1.8f, Wide = 0.28f, Spine = new[] { "spine_01", "spine_02", "spine_03" }, WeakBone = "spine_01", Weak = new Vector3(0f, 0.05f, 0.2f),
            Legs = new[] { "r", "l" }.Select(s => new BodyLeg { Upper = "thigh_" + s, Lower = "calf_" + s, Foot = "foot_" + s, Knee = new Vector3(0f, 0f, 1f), Thick = 0.12f }).ToArray(),
            Flesh = new[]
            {
                Part("thigh_l", "Head", 0.16f, core: true, beyond: 0.8f), Part("thigh_r", "Head", 0.16f, core: true, beyond: 0.8f), Part("neck_01", "Head", 0.13f, Spot.Head, beyond: 2.1f),
                Part("thigh_l", "calf_l", 0.1f), Part("thigh_r", "calf_r", 0.1f), Part("calf_l", "foot_l", 0.08f, Spot.Feet), Part("calf_r", "foot_r", 0.08f, Spot.Feet),
                Part("upperarm_l", "lowerarm_l", 0.08f), Part("upperarm_r", "lowerarm_r", 0.08f)
            }
        };
        return p;
    }

    const string Stance = "pelvis @ 0 -.05 0; spine_01 6 0 0; Head 0 0 0; foot_r @ .06 0 -.08; foot_l @ -.06 0 .1; hand_r = .36 1.02 .22 > .1 .1 1; hand_l = -.36 1.05 .2 > 0 .1 1";
    static readonly string[] twoFeet = { "foot_r", "foot_l" };

    /// What everybody on two legs needs. more: what belongs to every pose of it.
    static void Upright(Plan p, PoseWriter w, string lies = "")
    {
        p.Move(w, "Idle", 3.2f, true, new[] { (0f, ""), (1.6f, "pelvis @ .01 -.065 0; spine_02 2 0 0; hand_r = .37 1 .23 > .1 .08 1; hand_l = -.37 1.03 .21 > 0 .08 1") });
        string Swing(float t, float far) => $"hand_r = .34 {N(1f + 0.03f * Wave(t, 0.25f))} {N(0.14f + far * Wave(t, 0.75f))} > .1 -.1 1; hand_l = -.34 {N(1f + 0.03f * Wave(t, 0.75f))} {N(0.14f + far * Wave(t, 0.25f))} > 0 0 1";
        p.Move(w, "Walk", 1.1f, true, Steps(twoFeet, new[] { 0f, 0.5f }, 0.6f, 0.62f, 0.12f, 1.1f, 8, t =>
            $"pelvis @ {N(0.03f * Wave(t, -0.05f))} {N(-0.07f - 0.025f * Mathf.Cos(2f * t * Mathf.Tau))} 0; pelvis 0 {N(-7f * Mathf.Cos(t * Mathf.Tau))} 0; spine_02 0 {N(9f * Mathf.Cos(t * Mathf.Tau))} 0; " + Swing(t, 0.12f)));
        p.Move(w, "Run", 0.76f, true, Steps(twoFeet, new[] { 0f, 0.5f }, 0.38f, 0.8f, 0.3f, 0.76f, 8, t =>
            $"pelvis @ 0 {N(-0.09f - 0.04f * Mathf.Cos(2f * (t - 0.1f) * Mathf.Tau))} 0; pelvis 8 {N(-10f * Mathf.Cos(t * Mathf.Tau))} 0; spine_02 8 {N(14f * Mathf.Cos(t * Mathf.Tau))} 0; Head -12 0 0; " + Swing(t, 0.2f)));
        p.Move(w, "Threat", 2.6f, false, new[]
        {
            (0f, ""), (0.6f, "pelvis @ 0 -.2 0; spine_01 20 0 0; spine_02 10 0 0; hand_r = .2 .95 .35 > .2 -.3 1; hand_l = -.2 .95 .35 > 0 -.3 1"),
            (1.2f, "pelvis @ 0 -.04 0; spine_01 -8 0 0; spine_03 -10 0 0; Head -14 0 0; hand_r = .62 1.5 -.05 > .5 .8 .1; hand_l = -.62 1.45 -.05 > -.5 .6 .1"), (2f, "pelvis @ 0 -.05 0; spine_01 -7 0 0; spine_03 -9 0 0; Head -10 8 0; hand_r = .64 1.46 -.05 > .5 .8 .1; hand_l = -.64 1.42 -.05 > -.5 .6 .1"), (2.6f, "")
        }, ("raised", 1f), ("hit_from", 1.5f), ("hit_to", 1.8f));
        p.Move(w, "Stun", 1.1f, false, new[]
        {
            (0f, ""), (0.35f, "pelvis @ .04 -.12 -.05; spine_01 -6 0 6; Head 10 0 0; hand_r = .45 .9 .1 > .2 -.6 1; hand_l = -.45 .9 .1 > 0 -.6 1"),
            (0.75f, "pelvis @ 0 -.4 -.05; spine_01 14 0 0; Head 24 0 0; hand_r = .38 .5 .25 > .2 -.4 1; hand_l = -.38 .5 .25 > 0 -.4 1; foot_r @ .06 0 -.35; foot_l @ -.06 0 .22"),
            (1.1f, "pelvis @ 0 -.46 -.05; spine_01 18 0 3; spine_02 8 0 0; Head 30 0 6; hand_r = .38 .3 .3 > .2 -.15 1; hand_l = -.38 .35 .3 > 0 -.3 1; foot_r @ .06 0 -.4; foot_l @ -.06 0 .22")
        });
        p.Move(w, "Fall", 1.6f, false, new[]
        {
            (0f, ""), (0.3f, "pelvis @ 0 -.08 -.08; spine_01 -14 0 0; Head -20 0 0; hand_r = .55 1.1 .1 > .4 .2 1; hand_l = -.55 1.1 .1 > 0 .2 1"),
            (0.75f, "pelvis @ 0 -.5 0; pelvis 20 0 0; spine_01 20 0 0; Head 20 0 0; hand_r = .4 .5 .5 > .4 -.2 1; hand_l = -.4 .5 .5 > 0 -.2 1; foot_r @ .06 0 -.45; foot_l @ -.06 0 -.35"),
            (1.15f, "pelvis @ 0 -.8 .1; pelvis 82 0 0; spine_01 4 0 0; Head -10 30 0; hand_r = .5 .1 1 > .6 0 1; hand_l = -.45 .1 .95 > 0 0 1; foot_r @ .06 .05 -.72; foot_l @ -.08 .05 -.7" + lies),
            (1.6f, "pelvis @ 0 -.82 .1; pelvis 86 0 0; spine_01 4 0 0; Head -6 40 0; hand_r = .5 .08 1 > .6 0 1; hand_l = -.45 .08 .95 > 0 0 1; foot_r @ .06 .04 -.72; foot_l @ -.08 .04 -.7" + lies)
        });
        p.Move(w, "Leap", 2.6f, false, new[]
        {
            (0f, ""), (0.6f, "pelvis @ 0 -.32 -.05; spine_01 24 0 0; hand_r = .4 .7 -.2 > .1 -.4 1; hand_l = -.4 .7 -.2 > 0 -.4 1"), (0.8f, "pelvis @ 0 .04 .05; spine_01 -6 0 0; hand_r = .4 1.7 .2 > 0 .9 -.3; hand_l = -.4 1.6 .2 > 0 .9 .3; foot_* @ 0 0 -.05"),
            (1.1f, "pelvis @ 0 .02 0; spine_01 -10 0 0; hand_r = .3 1.85 -.05 > 0 .5 -1; hand_l = -.3 1.8 -.05 > 0 .5 -1; foot_r @ 0 .3 -.25; foot_l @ 0 .4 .1"), (1.45f, "pelvis @ 0 -.05 0; spine_01 16 0 0; hand_r = .3 1.4 .45 > 0 .2 1; hand_l = -.3 1.35 .45 > 0 .2 1; foot_* @ .08 0 .05"),
            (1.6f, "pelvis @ 0 -.38 0; spine_01 40 0 0; hand_r = .25 .5 .6 > 0 -.5 1; hand_l = -.25 .5 .6 > 0 -.5 1; foot_* @ .1 0 .05"), (2.6f, "")
        }, ("jump", 0.8f), ("hit_from", 1.45f), ("hit_to", 1.6f));
    }

    // ---------- with wings ----------

    static Plan Winged()
    {
        Plan p = Human("TrialWinged");
        p.Both("wing_*_1", "spine_03", 0.1f, 0.08f, -0.12f);
        p.Both("wing_*_2", "wing_*_1", 0.55f, 0.3f, 0f);
        p.Both("wing_*_3", "wing_*_2", 0.7f, 0f, 0f);
        p.Boxes("wing_*_1", 0, 0, 0, 0.55f, 0.3f, 0, 0.08f, 0.08f, dark);
        p.Boxes("wing_*_1", 0.05f, 0, -0.22f, 0.55f, 0.28f, -0.25f, 0.42f, 0.02f, bright);
        p.Boxes("wing_*_2", 0, 0, 0, 0.7f, 0, 0, 0.06f, 0.06f, dark);
        p.Boxes("wing_*_2", 0, 0, -0.33f, 0.7f, 0, -0.3f, 0.62f, 0.02f, bright);
        p.Boxes("wing_*_3", 0, 0, 0, 0.75f, 0, -0.1f, 0.04f, 0.04f, dark);
        p.Boxes("wing_*_3", 0, 0, -0.25f, 0.68f, 0, -0.24f, 0.42f, 0.02f, bright);
        BodyType t = p.Type;
        t.Title = "Trial: wings";
        (t.Size, t.Bulk, t.Pace, t.Front, t.Reach, t.Flies) = (3.6f, 1.15f, 4.4f, 0.85f, 1.25f, true);
        Vector3 heel = new(0f, 0.05f, -0.05f), tip = new(0f, -0.06f, 0.12f);
        t.Grips = new[]
        {
            new BodyGrip { Name = "right", Bone = "hand_r", Kind = GripKind.Hand },
            Claw("talon_r", "ball_r", heel, tip, 0.12f), Claw("talon_l", "ball_l", heel, tip, 0.12f),
            Claw("arm_r", "wing_r_2", new Vector3(0f, 0f, -0.1f), new Vector3(-0.7f, 0f, -0.1f), 0.12f), Claw("arm_l", "wing_l_2", new Vector3(0f, 0f, -0.1f), new Vector3(0.7f, 0f, -0.1f), 0.12f),
            Claw("wing_r", "wing_r_3", new Vector3(0f, 0f, -0.1f), new Vector3(-0.72f, 0f, -0.15f), 0.12f), Claw("wing_l", "wing_l_3", new Vector3(0f, 0f, -0.1f), new Vector3(0.72f, 0f, -0.15f), 0.12f)
        };
        t.Own = new Moveset
        {
            Moves = new[]
            {
                Does("TakeOff", Swing.Spin, 0.5f, 10f, 0f, cuts: "wing_r+wing_l"), Does("Swoop", Swing.Thrust, 0.5f, 34f, 0f, true, cuts: "talon_r+talon_l+right"),
                Does("Rain", Swing.Cast, 0.7f, 22f, 0f, true, art: Unblessed.Art.Hail, cuts: "nothing"), Does("WingSlap", Swing.Side, 0.7f, 22f, 1.4f, cuts: "wing_r+arm_r"),
                Does("WingSlapBack", Swing.Back, 0.7f, 22f, 1.4f, cuts: "wing_l+arm_l"), Does("Gale", Swing.Overhead, 1f, 32f, 0.6f, true, 4f, cuts: "wing_r+wing_l+arm_r+arm_l"), Does("Pounce", Swing.Thrust, 1f, 30f, 6f, true, cuts: "talon_r+talon_l")
            },
            Calm = new[] { "WingSlap WingSlapBack:q", "WingSlapBack Gale:h", "Pounce WingSlap:q", "Gale", "WingSlap:h Pounce" },
            Furious = new[] { "WingSlap WingSlapBack:q WingSlap:q Gale:h", "Pounce Gale:q WingSlapBack", "WingSlap:q Pounce Gale:l" },
            Air = new[] { "Rain" }
        };
        p.Moves = (plan, w) =>
        {
            const string folded = "; wing_*_1 0 62 -38; wing_*_2 0 24 78; wing_*_3 0 10 26";
            w.Base = Stance + folded;
            plan.Move(w, "Fall", 1.7f, false, new[]
            {
                (0f, ""), (0.3f, "pelvis @ 0 -.08 -.08; spine_01 -14 0 0; Head -20 0 0; hand_r = .55 1.1 .1 > .4 .2 1; hand_l = -.55 1.1 .1 > 0 .2 1; wing_*_1 0 20 -40; wing_*_2 0 0 0; wing_*_3 0 0 0"),
                (0.75f, "pelvis @ 0 -.5 0; pelvis 20 0 0; spine_01 20 0 0; Head 20 0 0; hand_r = .4 .5 .5 > .4 -.2 1; hand_l = -.4 .5 .5 > 0 -.2 1; foot_r @ .06 0 -.45; foot_l @ -.06 0 -.35; wing_*_1 -30 10 -30; wing_*_2 0 0 0; wing_*_3 0 0 0"),
                (1.15f, "pelvis @ 0 -.8 .1; pelvis 82 0 0; spine_01 4 0 0; Head -10 30 0; hand_r = .5 .1 1 > .6 0 1; hand_l = -.45 .1 .95 > 0 0 1; foot_r @ .06 .05 -.72; foot_l @ -.08 .05 -.7; wing_*_1 0 0 20; wing_*_2 0 0 6; wing_*_3 0 0 6"),
                (1.7f, "pelvis @ 0 -.82 .1; pelvis 86 0 0; spine_01 4 0 0; Head -6 40 0; hand_r = .5 .08 1 > .6 0 1; hand_l = -.45 .08 .95 > 0 0 1; foot_r @ .06 .04 -.72; foot_l @ -.08 .04 -.7; wing_*_1 0 -4 22; wing_*_2 0 -8 8; wing_*_3 0 -6 8")
            });
            Upright(plan, w);
            const string flight = "pelvis 46 0 0; spine_01 4 0 0; spine_03 -8 0 0; Head -34 0 0; hand_r = .3 .75 .45 > .1 -.4 1; hand_l = -.3 .75 .45 > 0 -.4 1; foot_r = .12 .5 -.72; foot_l = -.12 .6 -.7; ";
            plan.Move(w, "Fly", 0.95f, true, new[]
            {
                (0f, flight + "pelvis @ 0 -.04 0; wing_*_1 6 -10 46; wing_*_2 0 0 14; wing_*_3 0 6 4"), (0.22f, flight + "pelvis @ 0 0 0; wing_*_1 10 -22 4; wing_*_2 0 0 10; wing_*_3 0 4 22"),
                (0.44f, flight + "pelvis @ 0 .06 0; wing_*_1 6 -12 -40; wing_*_2 0 6 -8; wing_*_3 0 8 8"), (0.7f, flight + "pelvis @ 0 .02 0; wing_*_1 -10 14 12; wing_*_2 0 26 -26; wing_*_3 0 22 -34")
            });
            const string spread = "; wing_*_1 0 -10 12; wing_*_2 0 0 8; wing_*_3 0 10 -6";
            plan.Move(w, "Glide", 2.4f, true, new[] { (0f, flight + "pelvis 62 0 0" + spread), (1.2f, flight + "pelvis 60 0 0; wing_*_1 0 -8 8; wing_*_2 0 2 10; wing_*_3 0 12 -10") });
            plan.Blow(w, "TakeOff", 0.6f, 0.8f, 1f, 1.6f, (0f, ""), (0.6f, "pelvis @ 0 -.36 -.06; spine_01 28 0 0; Head -20 0 0; hand_* = .4 .55 .1 > 0 -.3 1; wing_*_1 -6 0 56; wing_*_2 0 0 14; wing_*_3 0 0 4"),
                (0.8f, "pelvis @ 0 -.05 0; spine_01 6 0 0; Head -20 0 0; hand_* = .45 .9 .15 > 0 -.3 1; wing_*_1 6 -20 14; wing_*_2 0 0 10; wing_*_3 0 0 24"), (1f, "pelvis @ 0 .04 0; spine_01 0 0 0; hand_* = .42 .85 .1 > 0 -.5 1; foot_* @ 0 .02 -.1; wing_*_1 10 -20 -46; wing_*_2 0 0 -8; wing_*_3 0 0 8"),
                (1.3f, flight + "pelvis @ 0 0 0; pelvis 25 0 0; wing_*_1 -10 12 10; wing_*_2 0 24 -24; wing_*_3 0 20 -30"), (1.6f, flight + "pelvis @ 0 -.04 0; wing_*_1 6 -10 46; wing_*_2 0 0 14; wing_*_3 0 6 4"));
            const string talons = "foot_r = .16 .3 .3; foot_l = -.16 .36 .22; hand_r = .4 .9 .5 > .3 -.5 1; hand_l = -.4 .9 .5 > 0 -.5 1; Head -20 0 0; ";
            plan.Blow(w, "Swoop", 0.75f, 1.05f, 1.75f, 2.3f, (0f, flight + spread), (0.75f, "pelvis -6 0 0; Head 10 0 0; hand_r = .5 1.5 .1 > .3 .8 .2; hand_l = -.5 1.4 .1 > 0 .8 .2; foot_* @ 0 .1 -.2; wing_*_1 -8 0 50; wing_*_2 0 0 14; wing_*_3 0 0 4"),
                (1.05f, flight + "pelvis 78 0 0; wing_*_1 0 12 -54; wing_*_2 0 10 -18; wing_*_3 0 6 -8"), (1.3f, "pelvis 24 0 0; " + talons + "wing_*_1 -10 0 30; wing_*_2 0 0 10; wing_*_3 0 6 8"), (1.5f, "pelvis 20 0 0; " + talons + "wing_*_1 0 -10 12; wing_*_2 0 0 8; wing_*_3 0 6 12"),
                (1.75f, flight + "pelvis 30 0 0; wing_*_1 -6 -12 -40; wing_*_2 0 6 -14; wing_*_3 0 10 -10"), (2.3f, flight + spread));
            plan.Blow(w, "Rain", 0.6f, 0.95f, 1.1f, 1.7f, (0f, flight + spread), (0.6f, "pelvis -4 0 0; spine_02 -12 0 0; Head 24 0 0; hand_r = .4 1.75 0 > .2 1 .2; hand_l = -.4 1.75 0 > 0 1 .2; foot_* @ 0 .1 -.2; wing_*_1 -8 0 46; wing_*_2 0 0 14; wing_*_3 0 0 4"),
                (0.95f, "pelvis -6 0 0; spine_02 -14 0 0; Head 26 0 0; hand_r = .4 1.8 -.05 > .2 1 .1; hand_l = -.4 1.8 -.05 > 0 1 .1; foot_* @ 0 .1 -.22; wing_*_1 -10 0 54; wing_*_2 0 0 14; wing_*_3 0 0 4"),
                (1.1f, "pelvis 14 0 0; spine_02 16 0 0; Head 10 0 0; hand_r = .35 1 .55 > .1 -.6 1; hand_l = -.35 1 .55 > 0 -.6 1; foot_* @ 0 .1 -.3; wing_*_1 10 -30 -36; wing_*_2 0 -6 -6; wing_*_3 0 0 6"), (1.7f, flight + spread));
            plan.Blow(w, "WingSlap", 0.45f, 0.62f, 0.8f, 1.4f, (0f, ""), (0.45f, "pelvis @ 0 -.16 0; pelvis 0 24 0; spine_02 6 16 0; Head 0 -30 0; wing_r_1 0 40 10; wing_r_2 0 0 0; wing_r_3 0 10 0"),
                (0.62f, "pelvis @ 0 -.3 0; pelvis 6 10 14; spine_02 10 6 16; wing_r_1 0 0 -40; wing_r_2 0 0 -22; wing_r_3 0 0 0"), (0.71f, "pelvis @ 0 -.32 .02; pelvis 8 -12 16; spine_02 10 -14 16; wing_r_1 0 -42 -42; wing_r_2 0 -14 -20; wing_r_3 0 0 0"),
                (0.8f, "pelvis @ 0 -.3 .02; pelvis 6 -30 12; spine_02 8 -26 10; Head 0 36 0; wing_r_1 0 -66 -40; wing_r_2 0 -30 -16; wing_r_3 0 -10 0"), (1.05f, "pelvis @ 0 -.16 0; pelvis 0 -14 0; wing_r_1 0 0 -14; wing_r_2 0 24 40; wing_r_3 0 10 20"), (1.4f, ""));
            plan.Blow(w, "WingSlapBack", 0.45f, 0.62f, 0.8f, 1.4f, (0f, ""), (0.45f, "pelvis @ 0 -.16 0; pelvis 0 -24 0; spine_02 6 -16 0; Head 0 30 0; wing_l_1 0 -40 -10; wing_l_2 0 0 0; wing_l_3 0 -10 0"),
                (0.62f, "pelvis @ 0 -.3 0; pelvis 6 -10 -14; spine_02 10 -6 -16; wing_l_1 0 0 40; wing_l_2 0 0 22; wing_l_3 0 0 0"), (0.71f, "pelvis @ 0 -.32 .02; pelvis 8 12 -16; spine_02 10 14 -16; wing_l_1 0 42 42; wing_l_2 0 14 20; wing_l_3 0 0 0"),
                (0.8f, "pelvis @ 0 -.3 .02; pelvis 6 30 -12; spine_02 8 26 -10; Head 0 -36 0; wing_l_1 0 66 40; wing_l_2 0 30 16; wing_l_3 0 10 0"), (1.05f, "pelvis @ 0 -.16 0; pelvis 0 14 0; wing_l_1 0 0 14; wing_l_2 0 -24 -40; wing_l_3 0 -10 -20"), (1.4f, ""));
            plan.Blow(w, "Gale", 0.65f, 0.95f, 1.12f, 1.9f, (0f, ""), (0.65f, "pelvis @ 0 -.05 -.04; spine_01 -10 0 0; spine_03 -8 0 0; Head 14 0 0; hand_* = .45 1.2 -.1 > 0 .2 1; wing_*_1 -6 0 54; wing_*_2 0 0 14; wing_*_3 0 0 4"),
                (0.95f, "pelvis @ 0 0 0; spine_01 -8 0 0; Head 14 0 0; hand_* = .45 1.2 -.1 > 0 .2 1; wing_*_1 -6 -10 60; wing_*_2 0 0 14; wing_*_3 0 0 4"), (1.07f, "pelvis @ 0 -.3 .04; spine_01 30 0 0; spine_02 14 0 0; Head -24 0 0; hand_* = .4 .7 .1 > 0 -.4 1; wing_*_1 0 -40 -48; wing_*_2 0 -10 -8; wing_*_3 0 0 6"),
                (1.2f, "pelvis @ 0 -.34 .04; spine_01 34 0 0; spine_02 14 0 0; Head -24 0 0; hand_* = .4 .7 .1 > 0 -.4 1; wing_*_1 0 -44 -54; wing_*_2 0 -10 -8; wing_*_3 0 0 10"), (1.55f, "pelvis @ 0 -.14 0; spine_01 12 0 0; wing_*_1 0 30 0; wing_*_2 0 24 50; wing_*_3 0 10 20"), (1.9f, ""));
            plan.Blow(w, "Pounce", 0.5f, 0.75f, 0.98f, 1.7f, (0f, ""), (0.5f, "pelvis @ 0 -.32 -.08; spine_01 26 0 0; Head -20 0 0; wing_*_1 -6 0 40; wing_*_2 0 0 10; wing_*_3 0 0 0"),
                (0.75f, "pelvis @ 0 .1 -.1; pelvis -24 0 0; Head 14 0 0; foot_r = .14 .7 .45; foot_l = -.14 .75 .4; hand_* = .5 1.2 -.2 > 0 .2 1; wing_*_1 0 -10 0; wing_*_2 0 0 0; wing_*_3 0 0 0"),
                (0.95f, "pelvis @ 0 -.2 0; pelvis -26 0 0; Head 14 0 0; foot_r = .14 .14 .78; foot_l = -.14 .16 .74; hand_* = .5 1 -.2 > 0 .2 1; wing_*_1 0 -14 14; wing_*_2 0 0 14; wing_*_3 0 0 0"), (1.15f, "pelvis @ 0 -.34 .1; spine_01 24 0 0; foot_* @ .05 0 .15; wing_*_1 0 20 0; wing_*_2 0 24 50; wing_*_3 0 10 20"), (1.7f, ""));
        };
        return p;
    }

    // ---------- with four arms ----------

    static Plan Armed()
    {
        Plan p = Human("TrialArms");
        // The lower pair hangs below the first, a little further back.
        p.Both("low_clavicle_*", "spine_02", 0.04f, 0.02f, -0.02f);
        p.Both("low_upperarm_*", "low_clavicle_*", 0.15f, 0f, 0f);
        p.Both("low_lowerarm_*", "low_upperarm_*", 0f, -0.29f, 0f);
        p.Both("low_hand_*", "low_lowerarm_*", 0f, -0.27f, 0f);
        p.Limb("low_upperarm_*", "low_lowerarm_*", "low_hand_*", 0.6f, -0.3f, -0.7f);
        p.Boxes("low_upperarm_*", 0, 0.04f, 0, 0, -0.29f, 0, 0.11f, 0.11f, bright);
        p.Boxes("low_lowerarm_*", 0, 0, 0, 0, -0.27f, 0, 0.09f, 0.09f, bright);
        p.Boxes("low_hand_*", 0, 0, 0, 0, -0.13f, 0, 0.06f, 0.1f, dark);
        BodyType t = p.Type;
        t.Title = "Trial: four arms";
        (t.Size, t.Bulk, t.Pace, t.Front, t.Reach) = (3.4f, 1.3f, 4f, 0.9f, 1.35f);
        BodyGrip Fist(string name, string bone, int next) => new() { Name = name, Bone = bone, Kind = GripKind.Hand, Next = next };
        t.Grips = new[] { Fist("right", "hand_r", 0), Fist("left", "hand_l", 1), Fist("low_right", "low_hand_r", 2), Fist("low_left", "low_hand_l", 3) };
        t.Own = new Moveset
        {
            Moves = new[]
            {
                Does("Scissors", Swing.Side, 1f, 30f, 2f, true, cuts: new[] { "right+left", "low_right+low_left" }), Does("Mill", Swing.Side, 1.1f, 18f, 2.4f, cuts: new[] { "right", "left", "low_right", "low_left" }),
                Does("AllDown", Swing.Overhead, 1.3f, 42f, 1.2f, true, 4f, cuts: "right+left+low_right+low_left"), Does("Skewer", Swing.Thrust, 0.9f, 28f, 3f, true, cuts: "low_right+low_left"), Does("Whirl", Swing.Spin, 1.1f, 26f, 1f, cuts: "right+left+low_right+low_left")
            },
            Calm = new[] { "Mill", "Skewer Scissors:q", "Scissors", "AllDown:h", "Whirl Skewer:q" },
            Furious = new[] { "Mill AllDown:h", "Skewer Whirl:q AllDown", "Scissors Mill:q Skewer:l" }
        };
        p.Moves = (plan, w) =>
        {
            const string low = "; low_hand_r = .46 .8 .12 > .3 -.2 1; low_hand_l = -.46 .8 .12 > -.2 -.2 1";
            w.Base = Stance.Replace("hand_r = .36 1.02 .22", "hand_r = .42 1.22 .2").Replace("hand_l = -.36 1.05 .2", "hand_l = -.42 1.22 .2") + low;
            Upright(plan, w, "; low_hand_r = .6 .1 .45 > .8 0 .6; low_hand_l = -.6 .1 .4 > -.8 0 .4");
            // The upper pair closes, and as it opens the lower one closes.
            plan.Move(w, "Scissors", 1.9f, false, new[]
            {
                (0f, ""), (0.5f, "pelvis @ 0 -.12 -.05; spine_01 -4 0 0; hand_r = .66 1.3 -.15 > .9 .3 -.4; hand_l = -.66 1.3 -.15 > -.9 .3 -.4; low_hand_r = .56 .85 -.1 > .8 -.3 0; low_hand_l = -.56 .85 -.1 > -.8 -.3 0"),
                (0.7f, "pelvis @ 0 -.28 .02; spine_01 26 0 0; spine_02 12 0 0; Head -20 0 0; hand_r = .55 .8 .4 > 1 -.4 .7; hand_l = -.55 .8 .4 > -1 -.4 .7; low_hand_r = .62 .62 -.15 > 1 -.2 -.1; low_hand_l = -.62 .62 -.15 > -1 -.2 -.1"),
                (0.86f, "pelvis @ 0 -.32 .06; spine_01 30 0 0; spine_02 12 0 0; Head -22 0 0; hand_r = .02 .7 .55 > -.7 -.35 1; hand_l = -.02 .82 .5 > .7 -.35 1; low_hand_r = .64 .55 -.05 > 1 -.2 .1; low_hand_l = -.64 .55 -.05 > -1 -.2 .1"),
                (1.02f, "pelvis @ 0 -.34 .08; spine_01 30 0 0; spine_02 12 0 0; Head -22 0 0; hand_r = .4 .95 .4 > .6 .4 1; hand_l = -.4 .95 .4 > -.6 .4 1; low_hand_r = .5 .5 .35 > .9 -.25 .7; low_hand_l = -.5 .5 .35 > -.9 -.25 .7"),
                (1.18f, "pelvis @ 0 -.34 .1; spine_01 30 0 0; spine_02 12 0 0; Head -22 0 0; hand_r = .5 1.1 .3 > .7 .6 .8; hand_l = -.5 1.1 .3 > -.7 .6 .8; low_hand_r = .06 .45 .6 > -.6 -.25 1; low_hand_l = -.06 .5 .56 > .6 -.25 1"),
                (1.5f, "pelvis @ 0 -.15 .02; spine_01 10 0 0"), (1.9f, "")
            }, ("raised", 0.5f), ("hit_from", 0.7f), ("hit_to", 0.86f), ("hit_from 2", 1.02f), ("hit_to 2", 1.18f));
            // One after the other from above, right, left, and the lower two from the sides.
            plan.Move(w, "Mill", 2.4f, false, new[]
            {
                (0f, ""), (0.45f, "pelvis @ 0 -.1 -.04; pelvis 0 16 0; spine_02 0 12 0; Head 0 -20 0; hand_r = .5 1.65 -.1 > .3 .8 -.6; hand_l = -.45 1.3 .1 > -.2 .8 .4"),
                (0.65f, "pelvis @ 0 -.2 0; pelvis 0 8 0; spine_01 18 0 0; hand_r = .5 1.25 .4 > .3 .2 1; hand_l = -.48 1.5 0 > -.3 .9 -.2"),
                (0.8f, "pelvis @ 0 -.3 .05; pelvis 0 -12 0; spine_01 30 0 0; spine_02 10 -8 0; Head -20 16 0; hand_r = .15 .66 .6 > -.1 -.45 1; hand_l = -.5 1.6 -.05 > -.3 .8 -.6"),
                (0.95f, "pelvis @ 0 -.24 .05; pelvis 0 -10 0; spine_01 22 0 0; hand_r = .25 .8 .4 > .2 -.2 1; hand_l = -.5 1.25 .4 > -.3 .2 1; low_hand_r = .62 .8 -.2 > .9 .1 -.4"),
                (1.1f, "pelvis @ 0 -.3 .08; pelvis 0 12 0; spine_01 30 0 0; spine_02 10 8 0; Head -20 -16 0; hand_r = .4 1 .2 > .3 .3 1; hand_l = -.15 .66 .6 > .1 -.45 1; low_hand_r = .66 .65 -.1 > 1 -.2 -.1"),
                (1.25f, "pelvis @ 0 -.3 .08; pelvis 0 8 0; spine_01 28 0 0; hand_l = -.3 .85 .4 > -.2 0 1; low_hand_r = .55 .55 .3 > .9 -.3 .7; low_hand_l = -.62 .7 -.15 > -.9 0 -.3"),
                (1.4f, "pelvis @ 0 -.32 .1; pelvis 0 -14 0; spine_01 30 0 0; Head -20 14 0; low_hand_r = .05 .48 .6 > -.7 -.3 1; low_hand_l = -.66 .6 -.1 > -1 -.2 -.1"),
                (1.55f, "pelvis @ 0 -.32 .1; pelvis 0 -8 0; spine_01 28 0 0; low_hand_r = .2 .6 .45 > 0 -.1 1; low_hand_l = -.55 .55 .3 > -.9 -.3 .7"),
                (1.7f, "pelvis @ 0 -.32 .1; pelvis 0 14 0; spine_01 30 0 0; Head -20 -14 0; low_hand_r = .4 .7 .25 > .2 0 1; low_hand_l = -.05 .48 .6 > .7 -.3 1"), (2f, "pelvis @ 0 -.14 .03; spine_01 10 0 0"), (2.4f, "")
            }, ("raised", 0.45f), ("hit_from", 0.65f), ("hit_to", 0.8f), ("hit_from 2", 0.95f), ("hit_to 2", 1.1f), ("hit_from 3", 1.25f), ("hit_to 3", 1.4f), ("hit_from 4", 1.55f), ("hit_to 4", 1.7f));
            plan.Blow(w, "AllDown", 0.7f, 1f, 1.16f, 2f, (0f, ""), (0.7f, "pelvis @ 0 -.03 -.05; spine_01 -10 0 0; spine_03 -8 0 0; hand_r = .4 1.8 -.1 > .3 .7 -.8; hand_l = -.4 1.8 -.1 > -.3 .7 -.8; low_hand_r = .62 1.3 .05 > .7 .7 -.4; low_hand_l = -.62 1.3 .05 > -.7 .7 -.4"),
                (1f, "pelvis @ 0 0 -.03; spine_01 -10 0 0; spine_03 -8 0 0; hand_r = .36 1.86 .05 > .2 1 -.3; hand_l = -.36 1.86 .05 > -.2 1 -.3; low_hand_r = .6 1.36 .15 > .6 .9 0; low_hand_l = -.6 1.36 .15 > -.6 .9 0"),
                (1.12f, "pelvis @ 0 -.32 .08; spine_01 36 0 0; spine_02 14 0 0; Head -26 0 0; hand_r = .12 .66 .66 > -.03 -.45 1; hand_l = -.12 .66 .66 > .03 -.45 1; low_hand_r = .45 .5 .5 > .5 -.35 1; low_hand_l = -.45 .5 .5 > -.5 -.35 1"),
                (1.32f, "pelvis @ 0 -.34 .08; spine_01 38 0 0; spine_02 14 0 0; Head -26 0 0; hand_r = .12 .64 .66 > -.03 -.4 1; hand_l = -.12 .64 .66 > .03 -.4 1; low_hand_r = .45 .48 .5 > .5 -.32 1; low_hand_l = -.45 .48 .5 > -.5 -.32 1"), (2f, ""));
            plan.Blow(w, "Skewer", 0.5f, 0.68f, 0.84f, 1.5f, (0f, ""), (0.5f, "pelvis @ 0 -.24 -.12; spine_01 10 0 0; low_hand_r = .4 .72 -.25 > .05 -.1 1; low_hand_l = -.4 .72 -.25 > -.05 -.1 1; hand_r = .55 1.35 0 > .4 .8 .2; hand_l = -.55 1.35 0 > -.4 .8 .2; foot_r @ .06 0 -.2"),
                (0.68f, "pelvis @ 0 -.3 .06; spine_01 22 0 0; Head -16 0 0; low_hand_r = .32 .62 .3 > -.05 -.3 1; low_hand_l = -.32 .62 .3 > .05 -.3 1; foot_l @ -.06 0 .3; foot_r @ .06 0 -.25"),
                (0.84f, "pelvis @ 0 -.34 .14; spine_01 28 0 0; Head -20 0 0; low_hand_r = .18 .6 .68 > -.05 -.3 1; low_hand_l = -.18 .6 .68 > .05 -.3 1; hand_r = .6 1.2 -.1 > .6 .7 0; hand_l = -.6 1.2 -.1 > -.6 .7 0; foot_l @ -.06 0 .34; foot_r @ .06 0 -.28"), (1.5f, ""));
            // All out, and once around.
            const string outward = "hand_r = .62 .86 .02 > 1 -.42 .1; hand_l = -.62 .86 .02 > -1 -.42 .1; low_hand_r = .56 .42 -.08 > 1 -.18 -.2; low_hand_l = -.56 .42 -.08 > -1 -.18 -.2; ";
            plan.Blow(w, "Whirl", 0.55f, 0.75f, 1.35f, 2.1f, (0f, ""), (0.55f, "pelvis @ 0 -.2 0; pelvis 0 -40 0; spine_02 0 -20 0; Head 0 40 0; hand_r = .2 1.1 .5 > -.6 .1 1; hand_l = -.64 1.1 -.1 > -.7 .2 -.8; low_hand_r = .3 .8 .4 > -.4 0 1; low_hand_l = -.6 .7 -.15 > -.7 0 -.8"),
                (0.75f, outward + "pelvis @ 0 -.3 0; pelvis 6 20 0; arms 20"), (0.9f, outward + "pelvis @ 0 -.32 0; pelvis 6 110 0; arms 110"), (1.05f, outward + "pelvis @ 0 -.32 0; pelvis 6 200 0; arms 200"), (1.2f, outward + "pelvis @ 0 -.32 0; pelvis 6 290 0; arms 290"), (1.35f, outward + "pelvis @ 0 -.3 0; pelvis 4 350 0; arms 350"),
                (1.65f, "pelvis @ 0 -.15 0; pelvis 0 372 0; spine_02 0 10 0; arms 370"), (2.1f, "pelvis 0 360 0; arms 360"));
        };
        return p;
    }

    // ---------- in the saddle ----------

    static Plan Rider()
    {
        Plan p = Human("TrialRider");
        BodyType t = p.Type;
        t.Title = "Trial: rider";
        (t.Size, t.Bulk, t.Pace, t.Front, t.Reach, t.Mount, t.Sits, t.Arms) = (2.6f, 1.05f, 4.8f, 1.1f, 1.6f, "TrialBeast", 0.86f, 1.45f);
        t.Grips = new[] { new BodyGrip { Name = "right", Bone = "hand_r", Kind = GripKind.Hand } };
        t.Own = new Moveset
        {
            Moves = new[]
            {
                Does("RideRight", Swing.Side, 0.8f, 26f, 0f, bearing: 45f, cuts: "right"), Does("RideLeft", Swing.Back, 0.8f, 26f, 0f, bearing: -40f, cuts: "right"),
                Does("Cut", Swing.Side, 0.7f, 22f, 1.6f, cuts: "right"), Does("CutBack", Swing.Back, 0.7f, 22f, 1.6f, cuts: "right"), Does("Stab", Swing.Thrust, 0.8f, 28f, 5f, true, cuts: "right"), Does("Hew", Swing.Overhead, 1f, 36f, 1.4f, true, 2.6f, cuts: "right")
            },
            Calm = new[] { "Cut CutBack:q", "Stab Cut:q", "CutBack Hew:h", "Hew", "Cut:h Stab" },
            Furious = new[] { "Cut CutBack:q Cut:q Hew:h", "Stab CutBack:q Hew", "Stab:q Stab Cut:l" },
            Saddle = new[] { "RideRight", "RideLeft", "RideRight RideLeft:q" }
        };
        p.Moves = (plan, w) =>
        {
            const string legs = "; foot_r = .36 .22 .16; foot_l = -.36 .22 .16";
            w.Base = Stance;
            Upright(plan, w);
            plan.Blow(w, "Cut", 0.42f, 0.6f, 0.76f, 1.4f, (0f, ""), (0.42f, "pelvis @ 0 -.12 0; pelvis 0 26 0; spine_02 4 24 0; Head 0 -40 0; hand_r = .62 1.15 -.15 > .9 .4 -.4"), (0.6f, "pelvis @ 0 -.26 .02; pelvis 0 6 0; spine_01 22 0 0; spine_02 14 6 0; hand_r = .6 .72 .3 > 1 -.4 .5"),
                (0.68f, "pelvis @ 0 -.3 .04; pelvis 0 -8 0; spine_01 26 0 0; spine_02 14 -8 0; hand_r = .25 .62 .62 > .1 -.35 1"), (0.76f, "pelvis @ 0 -.28 .04; pelvis 0 -22 0; spine_01 22 0 0; spine_02 12 -22 0; Head 0 30 0; hand_r = -.2 .7 .5 > -1 -.3 .5"), (1f, "pelvis @ 0 -.14 0; pelvis 0 -12 0; spine_02 4 -10 0; hand_r = -.05 .95 .4 > -.6 0 .8"), (1.4f, ""));
            plan.Blow(w, "CutBack", 0.42f, 0.6f, 0.76f, 1.4f, (0f, ""), (0.42f, "pelvis @ 0 -.12 0; pelvis 0 -26 0; spine_02 4 -26 0; Head 0 40 0; hand_r = -.3 1.15 .2 > -.9 .4 -.3"), (0.6f, "pelvis @ 0 -.26 .02; pelvis 0 -8 0; spine_01 22 0 0; spine_02 14 -10 0; hand_r = -.2 .72 .5 > -1 -.4 .5"),
                (0.68f, "pelvis @ 0 -.3 .04; pelvis 0 6 0; spine_01 26 0 0; spine_02 14 6 0; hand_r = .2 .62 .62 > 0 -.35 1"), (0.76f, "pelvis @ 0 -.28 .04; pelvis 0 22 0; spine_01 20 0 0; spine_02 10 24 0; Head 0 -36 0; hand_r = .6 .72 .3 > 1 -.3 .4"), (1f, "pelvis @ 0 -.14 0; pelvis 0 12 0; spine_02 4 10 0; hand_r = .55 .95 .2 > .7 0 .6"), (1.4f, ""));
            plan.Blow(w, "Stab", 0.5f, 0.68f, 0.84f, 1.5f, (0f, ""), (0.5f, "pelvis @ 0 -.2 -.12; pelvis 0 30 0; spine_01 10 0 0; spine_02 6 16 0; Head 0 -42 0; hand_r = .4 .95 -.3 > -.05 -.1 1; foot_r @ .06 0 -.2"), (0.68f, "pelvis @ 0 -.26 .08; pelvis 0 10 0; spine_01 22 0 0; spine_02 10 0 0; hand_r = .3 .75 .35 > 0 -.3 1; foot_l @ -.06 0 .3; foot_r @ .06 0 -.25"),
                (0.84f, "pelvis @ 0 -.3 .16; pelvis 0 -16 0; spine_01 26 0 0; spine_02 14 -16 0; Head -20 24 0; hand_r = .12 .74 .82 > 0 -.3 1; foot_l @ -.06 0 .34; foot_r @ .06 0 -.28"), (1.1f, "pelvis @ 0 -.16 .05; spine_01 12 0 0; hand_r = .3 .9 .4 > 0 -.1 1; foot_l @ -.06 0 .2"), (1.5f, ""));
            plan.Blow(w, "Hew", 0.6f, 0.92f, 1.08f, 1.8f, (0f, ""), (0.6f, "pelvis @ 0 -.04 -.05; spine_01 -10 0 0; spine_02 -8 8 0; hand_r = .25 1.75 -.1 > 0 .6 -1; hand_l = -.4 1.3 .3 > 0 .2 1"), (0.92f, "pelvis @ 0 -.03 -.03; spine_01 -10 0 0; spine_02 -8 8 0; hand_r = .22 1.8 .05 > 0 1 -.5; hand_l = -.4 1.3 .3 > 0 .2 1"),
                (1.04f, "pelvis @ 0 -.32 .08; spine_01 36 0 0; spine_02 16 -6 0; Head -26 0 0; hand_r = .12 .62 .62 > 0 -.45 1"), (1.2f, "pelvis @ 0 -.34 .08; spine_01 38 0 0; spine_02 16 -6 0; Head -26 0 0; hand_r = .12 .58 .62 > 0 -.4 1"), (1.8f, ""));
            // From here on he sits.
            w.Base = "pelvis @ 0 -.09 0; spine_01 6 0 0; hand_r = .42 .98 .2 > .3 .5 .9; hand_l = -.2 1.02 .42 > 0 0 1" + legs;
            plan.Move(w, "Ride", 1.8f, true, new[] { (0f, ""), (0.9f, "pelvis @ 0 -.075 0; spine_01 9 0 0; Head -3 0 0; hand_r = .43 .95 .21 > .3 .48 .9") });
            plan.Blow(w, "RideRight", 0.45f, 0.65f, 0.83f, 1.5f, (0f, ""), (0.45f, "spine_01 4 14 0; spine_02 0 20 0; Head 0 -20 0; hand_r = .6 1.4 -.25 > .4 .7 -.8"), (0.65f, "pelvis @ .06 -.12 0; spine_01 10 10 24; spine_02 6 10 22; Head 0 0 -20; hand_r = .82 .62 -.2 > .5 -1 -.5"),
                (0.74f, "pelvis @ .07 -.13 0; spine_01 14 0 28; spine_02 8 0 24; Head 0 0 -24; hand_r = .86 .48 .12 > .35 -1 .25"), (0.83f, "pelvis @ .06 -.12 0; spine_01 16 -10 24; spine_02 8 -10 20; Head 0 10 -20; hand_r = .74 .62 .45 > .2 -.6 1"), (1.05f, "spine_01 8 -4 6; hand_r = .5 1 .5 > .1 .3 1"), (1.5f, ""));
            plan.Blow(w, "RideLeft", 0.45f, 0.65f, 0.83f, 1.5f, (0f, ""), (0.45f, "spine_01 0 -14 0; spine_02 0 -20 0; Head 0 24 0; hand_r = 0 1.7 0 > -.3 1 -.6"), (0.65f, "pelvis @ -.05 -.12 0; spine_01 14 -20 -22; spine_02 8 -20 -22; Head 0 20 20; hand_r = -.48 .85 -.02 > -.6 -1 -.4"),
                (0.74f, "pelvis @ -.06 -.13 0; spine_01 18 -20 -24; spine_02 10 -16 -22; Head 0 16 20; hand_r = -.52 .72 .28 > -.45 -1 .3"), (0.83f, "pelvis @ -.05 -.12 0; spine_01 18 -12 -18; spine_02 10 -8 -14; hand_r = -.32 .78 .52 > -.3 -.6 1"), (1.05f, "spine_01 8 -4 -4; hand_r = .1 1.05 .5 > 0 .3 1"), (1.5f, ""));
        };
        return p;
    }
}
#endif
