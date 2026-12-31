#if TOOLS
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// Writes the movements of a body as files that can be changed by hand in the editor, and the scene to do that in.
/// What is there already is never written again: from then on the file belongs to whoever works on it.
///   godot --headless --path . res://addons/animation_desk/Bake.tscn -- Hero
///   godot --headless --path . res://addons/animation_desk/Bake.tscn -- Koloss Sword_Regular_A
/// A blow with a weapon is there once for everybody, on the mannequin (Movesets). This gives one body its own, to begin with the same:
///   godot --headless --path . res://addons/animation_desk/Bake.tscn -- Koloss Maul/Side
/// The strays (Croucher, Wolf, Pilgrim, Sexton) and the arms that grow on warlords (Arm) have nothing from the library: for them it only makes the scene.
public sealed partial class ClipBaker : Node3D
{
    const float MostOff = 0.015f, MostTurned = 4f; // metres and degrees a movement may change by losing keys

    public override void _Ready()
    {
        string[] args = OS.GetCmdlineUserArgs();
        try { if (args[0] == "Few") Few(args[1], args[2..]); else if (args[0] == "Least") Least(args[1], args[2..]); else if (args[0] == "Pose") Pose(args[1], args[2], args[3]); else if (args[0] == "Poses") Poses(args[1], args[2], args[3..]); else Bake(args[0], args.Skip(1).ToArray()); }
        catch (Exception e) { GD.PrintErr(e); }
        GetTree().Quit();
    }

    void Bake(string kind, string[] wanted)
    {
        if (kind == "Arsenal") { TrialBodies.Arsenal(this); Bake(Everybody, wanted); StageStray(StrayKind.Wolf, Jaws); return; }
        if (kind == "Trials") { TrialBodies.Make(this, StageTrial); return; }
        if (Enum.TryParse(kind, out StrayKind stray)) { StageStray(stray); return; }
        bool hero = kind == "Hero", arm = kind == "Arm";
        var scene = GD.Load<PackedScene>(arm ? "res://Art/Growths/Models/ArmR.glb" : kind == Everybody ? "res://Animations/UAL1_Standard.glb" : $"res://Art/{kind}/Models/{kind}.glb");
        Node model = scene.Instantiate();
        AddChild(model);
        var skeleton = (Skeleton3D)model.FindChildren("*", "Skeleton3D", true, false)[0];
        string path = "Model/" + model.GetPathTo(skeleton);
        var body = new Figure(skeleton);
        if (arm || kind == Everybody) { Stage(kind, scene, body, path); return; }
        string[] names = wanted.Length > 0 ? wanted : hero ? HeroRig.Clips(GD.Load<PlayerClass>("res://Data/Classes/Wanderer.tres")) : FiendRig.ClipsOf(kind);

        DirAccess.MakeDirRecursiveAbsolute($"res://Animations/{kind}");
        var known = new Dictionary<string, Clip>();
        string[] sources = hero ? names.Concat(paces.Select(p => p.From)).ToArray() : names;
        string[] missing = names.Where(n => !FileAccess.FileExists(ClipLibrary.FileOf(kind, n))).ToArray();
        foreach (string name in missing.Where(n => n.Contains('/'))) Own(kind, name, body, path);
        missing = missing.Where(n => !n.Contains('/')).ToArray();
        if (missing.Length > 0) ClipLibrary.FitAll(body, sources, known);
        foreach (string name in names)
        {
            if (!missing.Contains(name)) { GD.Print("kept   ", name); continue; }
            Animation made;
            if (hero && paces.FirstOrDefault(p => p.Name == name) is { } pace)
            {
                Clip cycle = Shorten(known[pace.From], body, pace.Reach, pace.Bounce);
                made = Halves(cycle, body, path, pace);
                Tell(name, made, cycle, body, known[pace.From]);
            }
            else
            {
                made = Thin(known[name], body, path, name.EndsWith("_Loop") || name == "Sword_Idle");
                Tell(name, made, known[name], body, null);
            }
            made.ResourceName = name;
            Error error = ResourceSaver.Save(made, ClipLibrary.FileOf(kind, name));
            if (error != Error.Ok) throw new InvalidOperationException(name + ": " + error);
        }
        Stage(kind, scene, body, path);
    }

    const string Everybody = "Movesets", Jaws = "Jaws"; // what is struck with the teeth is made on the wolf

    /// A blow everybody shares, fitted to this body: poses and markers at the same moments, and from then on its own.
    static void Own(string kind, string name, Figure body, string path)
    {
        var shared = GD.Load<Animation>(ClipLibrary.Shared(name));
        Node scene = GD.Load<PackedScene>("res://Animations/UAL1_Standard.glb").Instantiate();
        Clip clip = ClipLibrary.Fit(name, shared, (Skeleton3D)scene.FindChildren("*", "Skeleton3D", true, false)[0], body, 4f);
        scene.Free();
        int most = Enumerable.Range(0, shared.GetTrackCount()).MaxBy(shared.TrackGetKeyCount);
        float[] at = Enumerable.Range(0, shared.TrackGetKeyCount(most)).Select(k => (float)(shared.TrackGetKeyTime(most, k) / shared.Length)).ToArray();
        Animation made = Write(clip, body, path, at, false, clip.Length);
        made.ResourceName = name.GetFile();
        made.Step = shared.Step;
        foreach (string marker in shared.GetMarkerNames())
        {
            made.AddMarker(marker, shared.GetMarkerTime(marker));
            made.SetMarkerColor(marker, shared.GetMarkerColor(marker));
        }
        string file = ClipLibrary.FileOf(kind, name);
        DirAccess.MakeDirRecursiveAbsolute(file.GetBaseDir());
        GD.Print("own    ", name, " ", ResourceSaver.Save(made, file));
    }

    // ---------- the three paces ----------

    /// From: the clip it is made of. Reach: how much of its step is left. Bounce: how much of its rise and fall.
    sealed record Pace(string Name, string From, float Reach, float Bounce, float Seconds, int Keys);

    static readonly Pace[] paces =
    {
        new("Walk", "Walk_Loop", 1f, 1f, 0.96f, 12),
        new("Run", "Jog_Fwd_Loop", 0.6f, 0.7f, 0.72f, 14),
        new("Sprint", "Sprint_Loop", 0.78f, 0.85f, 0.6f, 10)
    };

    /// The same movement with shorter steps: the feet keep their height and their turn, and the legs follow them.
    static Clip Shorten(Clip clip, Figure body, float reach, float bounce)
    {
        if (reach == 1f && bounce == 1f) return clip;
        var made = new Clip(clip.Name, clip.Length, clip.Bones);
        Joint hips = body[Bone.Hips];
        float middle = clip.Hips.Take(clip.Pictures - 1).Select(h => At(hips, h).Y).Average();
        Vector3 At(Joint j, Vector3 local) => j.Parent.TransformPoint(local);
        for (int p = 0; p < clip.Pictures; p++)
        {
            Pose(clip, body, p);
            var legs = new[] { (Bone.LeftUpperLeg, Bone.LeftLowerLeg, Bone.LeftFoot), (Bone.RightUpperLeg, Bone.RightLowerLeg, Bone.RightFoot) };
            Vector3 centre = hips.Position;
            var goals = legs.Select(l => body[l.Item3].Position).Select(f => new Vector3(f.X, f.Y, centre.Z + (f.Z - centre.Z) * reach)).ToArray();
            hips.Position = centre with { Y = middle + (centre.Y - middle) * bounce };
            for (int l = 0; l < 2; l++)
            {
                Joint thigh = body[legs[l].Item1], calf = body[legs[l].Item2], foot = body[legs[l].Item3];
                Quaternion sole = foot.Rotation;
                Vector3 knee = Mathx.OnPlane(calf.Position - thigh.Position, foot.Position - thigh.Position);
                if (knee.LengthSquared() < 1e-5f) knee = Mathx.Ahead;
                TwoBone.Bend(thigh, calf, foot, goals[l], knee, 1f);
                foot.Rotation = sole;
            }
            for (int i = 0; i < body.Joints.Length; i++) made.Turns[p * made.Bones + i] = body.Joints[i].LocalRotation;
            made.Hips[p] = hips.LocalPosition;
        }
        return made;
    }

    /// The left step has its keys where the right one has them, and each is put where it helps most.
    static Animation Halves(Clip clip, Figure body, string path, Pace pace)
    {
        int last = clip.Pictures - 1, half = last / 2;
        var at = new SortedSet<int> { 0 };
        Animation Made(IEnumerable<int> keys) => Write(clip, body, path, keys.Concat(keys.Select(k => k + half)).Select(p => (float)p / last).ToArray(), true, pace.Seconds);
        while (at.Count * 2 < pace.Keys)
        {
            int best = Enumerable.Range(1, half - 1).Where(p => !at.Contains(p)).MinBy(p => Off(Made(at.Append(p).Order()), clip, body, false).Sum(o => o * o));
            at.Add(best);
        }
        Animation made = Made(at);
        made.Step = pace.Seconds / last;
        return made;
    }

    static void Pose(Clip clip, Figure body, int picture)
    {
        body.Spread();
        for (int i = 0; i < body.Joints.Length; i++) body.Joints[i].LocalRotation = clip.Turns[picture * clip.Bones + i];
        body[Bone.Hips].LocalPosition = clip.Hips[picture];
    }

    // ---------- keys ----------

    /// As few keys as it takes to look the same, and all bones have theirs at the same moments: whole poses, not a thicket.
    static Animation Thin(Clip clip, Figure body, string path, bool loops)
    {
        int last = clip.Pictures - 1;
        var at = new SortedSet<int> { 0 };
        if (loops) { at.Add(last / 3); at.Add(last * 2 / 3); } else at.Add(last);
        while (true)
        {
            Animation made = Write(clip, body, path, at.Select(p => (float)p / last).ToArray(), loops, clip.Length);
            float[] off = Off(made, clip, body);
            int worst = -1;
            for (int p = 0; p <= last; p++) if (off[p] > 1f && !at.Contains(p) && !(loops && p == last) && (worst < 0 || off[p] > off[worst])) worst = p;
            if (worst < 0) return made;
            at.Add(worst);
        }
    }

    /// For every picture how far the keys miss the movement. 1: as far as they may.
    static float[] Off(Animation made, Clip clip, Figure body, bool toes = true)
    {
        Clip read = ClipLibrary.Read(clip.Name, made, body, clip.Pictures);
        var off = new float[clip.Pictures];
        var places = new Vector3[body.Joints.Length];
        for (int p = 0; p < clip.Pictures; p++)
        {
            Pose(clip, body, p);
            for (int i = 0; i < places.Length; i++) places[i] = body.Joints[i].Position;
            Pose(read, body, p);
            for (int i = 0; i < places.Length; i++)
                if (toes || !body.Joints[i].Name.StartsWith("ball")) off[p] = Mathf.Max(off[p], Mathf.Max(places[i].DistanceTo(body.Joints[i].Position) / MostOff, Mathf.RadToDeg(clip.Turns[p * clip.Bones + i].AngleTo(read.Turns[p * clip.Bones + i])) / MostTurned));
        }
        return off;
    }

    /// at: the moments of the keys, 0 to 1. A loop needs none at its end: it runs on into the first one.
    internal static Animation Write(Clip clip, Figure body, string path, float[] at, bool loops, float seconds)
    {
        var made = new Animation { Length = seconds, Step = 1f / Clip.Rate, LoopMode = loops ? Animation.LoopModeEnum.Linear : Animation.LoopModeEnum.None };
        int Track(Animation.TrackType type, Joint joint)
        {
            int t = made.AddTrack(type);
            made.TrackSetPath(t, $"{path}:{joint.Name}");
            made.TrackSetInterpolationType(t, Animation.InterpolationType.Cubic);
            made.TrackSetInterpolationLoopWrap(t, loops);
            return t;
        }
        Joint hips = body[Bone.Hips];
        int place = Track(Animation.TrackType.Position3D, hips);
        foreach (float moment in at)
        {
            (int a, int b, float t) = clip.At(moment * clip.Length);
            made.PositionTrackInsertKey(place, moment * seconds, clip.Hips[a].Lerp(clip.Hips[b], t));
        }
        for (int i = 0; i < body.Joints.Length; i++)
        {
            Quaternion rest = body.Skeleton.GetBoneRest(i).Basis.GetRotationQuaternion(), first = clip.Turns[i];
            float most = 0f;
            for (int p = 0; p < clip.Pictures; p++) most = Mathf.Max(most, first.AngleTo(clip.Turns[p * clip.Bones + i]));
            bool still = most < 0.004f;
            if (still && first.AngleTo(rest) < 0.004f) continue;
            int track = Track(Animation.TrackType.Rotation3D, body.Joints[i]);
            Quaternion before = first;
            foreach (float moment in still ? at.Take(1) : at)
            {
                (int a, int b, float t) = clip.At(moment * clip.Length);
                Quaternion turn = clip.Turns[a * clip.Bones + i].Slerp(clip.Turns[b * clip.Bones + i], t).Normalized();
                if (turn.Dot(before) < 0f) turn = -turn;
                made.RotationTrackInsertKey(track, moment * seconds, before = turn);
            }
        }
        return made;
    }

    static void Tell(string name, Animation made, Clip clip, Figure body, Clip source)
    {
        float[] off = Off(made, clip, body);
        int keys = Enumerable.Range(0, made.GetTrackCount()).Max(made.TrackGetKeyCount);
        string stride = source == null ? "" : $", stride {ClipLibrary.StrideOf(source, body):0.00} -> {ClipLibrary.StrideOf(clip, body):0.00} -> {ClipLibrary.StrideOf(ClipLibrary.Read(name, made, body), body):0.00} m";
        GD.Print($"wrote  {name}: {clip.Pictures} pictures, {keys} keys, {made.GetTrackCount()} tracks, off by at most {off.Max():0.0} of what is allowed{stride}");
    }

    // ---------- the scene to work in ----------

    void Stage(string kind, PackedScene scene, Figure body, string path)
    {
        string file = $"res://Scenes/Animation/{kind}.tscn";
        DirAccess.MakeDirRecursiveAbsolute("res://Scenes/Animation");
        Node root;
        if (FileAccess.FileExists(file)) root = GD.Load<PackedScene>(file).Instantiate(PackedScene.GenEditState.Main);
        else
        {
            root = new Node3D { Name = kind };
            Node model = scene.Instantiate(PackedScene.GenEditState.Instance);
            model.Name = "Model";
            root.AddChild(model);
            model.Owner = root;
            root.SetEditableInstance(model, true);
            var parts = model.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>().ToArray();
            if (kind == "Hero")
            {
                new Wardrobe(body, parts).Wear(default);
                var skeleton = root.GetNode<Skeleton3D>(path);
                foreach (WeaponType type in WeaponType.All)
                {
                    var held = new HeldWeapon(type, body, this);
                    Hang(root, skeleton, type.Model, held.Grip, type.ResourcePath.GetFile().GetBaseName(), type == WeaponType.All[0]);
                    if (type.OffHand != null) Hang(root, skeleton, type.OffHand, held.Guard, "Shield", true);
                    held.Free();
                }
            }
            else if (kind != "Arm" && kind != Everybody)
            {
                string mask = parts.FirstOrDefault(p => p.Name.ToString().StartsWith("Head"))?.Name;
                foreach (MeshInstance3D part in parts) part.Visible = part.Name.ToString() switch
                {
                    // Never worn together, see FiendRig.Wear and the genome.
                    "Plate" => !parts.Any(p => p.Name == "Robe"),
                    "PauldronL" or "PauldronR" => !parts.Any(p => p.Name == "Back" || p.Name == "CandlesL"),
                    string name => !name.StartsWith("Head") || name == mask
                };
            }
            if (kind is not ("Hero" or "Arm")) Scripted(root, "holds.gd");
        }
        if (kind is not ("Hero" or "Arm")) Arm(kind, root, body, path);
        Fill(kind, root, body, path);
    }

    void StageTrial(string kind, Node model, Figure body, string path)
    {
        string file = $"res://Scenes/Animation/{kind}.tscn";
        Node root;
        if (FileAccess.FileExists(file)) root = GD.Load<PackedScene>(file).Instantiate(PackedScene.GenEditState.Main);
        else
        {
            root = new Node3D { Name = kind };
            Node seen = GD.Load<PackedScene>($"res://Art/Trials/{kind}{(ResourceLoader.Exists($"res://Art/Trials/{kind}.glb") ? ".glb" : ".tscn")}").Instantiate(PackedScene.GenEditState.Instance);
            seen.Name = "Model";
            root.AddChild(seen);
            seen.Owner = root;
            root.SetEditableInstance(seen, true);
        }
        Fill(kind, root, body, path);
    }

    /// One of each weapon there is. Which of them is seen depends on the movement that is open, see holds.gd.
    static void Arm(string kind, Node root, Figure body, string path)
    {
        var skeleton = root.GetNode<Skeleton3D>(path);
        foreach (Weapon weapon in Enum.GetValues<Weapon>())
        {
            if (Arming.Moves(weapon))
            {
                if (skeleton.HasNode(weapon.ToString())) continue;
                var home = new Node3D();
                Hang(root, skeleton, WeaponType.Called(weapon.ToString()).Model, new HeldWeapon(WeaponType.Called(weapon.ToString()), body, home).Grip, weapon.ToString(), false);
                home.Free();
                continue;
            }
            string model = FiendRig.ModelOf(weapon, kind == nameof(Kind.Koloss));
            if (!ResourceLoader.Exists(model) || skeleton.HasNode(weapon.ToString())) continue;
            Hang(root, skeleton, GD.Load<PackedScene>(model), FiendRig.Grip(body, 'r'), weapon.ToString(), weapon == Weapon.Cleaver);
            if (weapon == Weapon.TwinBlades) Hang(root, skeleton, GD.Load<PackedScene>(model), FiendRig.Grip(body, 'l'), weapon + "Left", false);
        }
    }

    /// Hangs a script of the desk on a node of the scene.
    static Node Scripted(Node on, string script)
    {
        ulong id = on.GetInstanceId();
        on.SetScript(GD.Load<Script>("res://addons/animation_desk/" + script));
        return (Node)InstanceFromId(id);
    }

    /// In its mesh the bones of a stray lie side by side. Here the mesh hangs on its puppet instead, where a hand follows its arm.
    void StageStray(StrayKind kind, string named = null)
    {
        named ??= kind.ToString();
        string file = $"res://Scenes/Animation/{named}.tscn", path = "Model/Skeleton3D";
        StrayStance stance = StrayStance.Of(kind);
        var shape = StrayRig.ShapeOf(kind);
        Node made = shape.Body.Instantiate(PackedScene.GenEditState.Instance);
        var flat = (Skeleton3D)made.FindChildren("*", "Skeleton3D", true, false)[0];
        Skeleton3D puppet = StrayPuppet.Make(flat, shape, stance, true);
        Node root;
        if (FileAccess.FileExists(file)) root = GD.Load<PackedScene>(file).Instantiate(PackedScene.GenEditState.Main);
        else
        {
            root = new Node3D { Name = named };
            void Own(Node on, Node what) { on.AddChild(what); what.Owner = root; }
            var model = new Node3D { Name = "Model" };
            Own(root, model);
            var body = (Skeleton3D)puppet.Duplicate();
            Own(model, body);
            var halves = new SkeletonModifier3D { Name = "HalfJoints" };
            Own(body, Scripted(halves, "half_joints.gd"));
            made.Name = "Skin";
            Own(root, made);
            root.SetEditableInstance(made, true);
            var mesh = (MeshInstance3D)made.FindChildren("*", "MeshInstance3D", true, false)[0];
            mesh.Skin = Fitted(mesh.Skin, flat, body, stance);
            mesh.Skeleton = mesh.GetPathTo(body);
        }
        var bones = new Figure(puppet);
        if (named == Jaws && !root.HasNode("Model/Skeleton3D/MawCut"))
        {
            Scripted(root, "holds.gd");
            foreach (Weapon weapon in new[] { Weapon.Cleaver, Weapon.Maul, Weapon.Spear })
                Hang(root, root.GetNode<Skeleton3D>(path), GD.Load<PackedScene>(FiendRig.ModelOf(weapon, false)), StrayRig.Teeth(bones, stance, weapon), Arming.Maw(weapon), false);
        }
        Fill(named, root, bones, path);
        puppet.Free();
    }

    /// The same skin on the bones of the puppet, each as long and as thick as this kind has it.
    static Skin Fitted(Skin skin, Skeleton3D flat, Skeleton3D puppet, StrayStance stance)
    {
        var made = new Skin();
        for (int i = 0; i < skin.GetBindCount(); i++)
        {
            string bone = skin.GetBindName(i);
            if (bone == "") bone = flat.GetBoneName(skin.GetBindBone(i));
            made.AddNamedBind(bone, new Transform3D(Basis.FromScale(StrayRig.SizeOf(bone, stance)), Vector3.Zero) * skin.GetBindPose(i));
            if (puppet.FindBone(bone) < 0) throw new InvalidOperationException("There is no bone " + bone);
        }
        return made;
    }

    /// The player with all there is of this body, and the scene goes to its file.
    static void Fill(string kind, Node root, Figure body, string path)
    {
        string file = $"res://Scenes/Animation/{kind}.tscn";
        if (!root.HasNode("Animations"))
        {
            var player = new AnimationPlayer { Name = "Animations", RootNode = "..", ResetOnSave = true };
            root.AddChild(player);
            player.Owner = root;
            player.AddAnimationLibrary("", new AnimationLibrary());
        }
        var plays = root.GetNode<AnimationPlayer>("Animations");
        AnimationLibrary all = plays.GetAnimationLibrary("");
        if (!all.HasAnimation("RESET")) all.AddAnimation("RESET", Rest(body, path));
        string files = kind == Jaws ? Everybody : kind;
        foreach (string name in DirAccess.GetFilesAt($"res://Animations/{files}").Where(f => f.EndsWith(".tres")).Select(f => f.GetBaseName()))
            if (!all.HasAnimation(name)) all.AddAnimation(name, GD.Load<Animation>(ClipLibrary.FileOf(kind, name)));
        foreach (string folder in DirAccess.GetDirectoriesAt($"res://Animations/{files}"))
        {
            if (files == Everybody && folder.StartsWith("Maw") != (kind == Jaws)) continue;
            if (!plays.HasAnimationLibrary(folder)) plays.AddAnimationLibrary(folder, new AnimationLibrary());
            AnimationLibrary set = plays.GetAnimationLibrary(folder);
            foreach (string name in DirAccess.GetFilesAt($"res://Animations/{files}/{folder}").Where(f => f.EndsWith(".tres")).Select(f => f.GetBaseName()))
                if (!set.HasAnimation(name)) set.AddAnimation(name, GD.Load<Animation>(ClipLibrary.FileOf(files, folder + "/" + name)));
        }
        var packed = new PackedScene();
        packed.Pack(root);
        GD.Print("scene  ", ResourceSaver.Save(packed, file));
        root.Free();
    }

    static void Hang(Node root, Skeleton3D skeleton, PackedScene what, Joint at, string name, bool seen)
    {
        var bone = new BoneAttachment3D { Name = name, BoneName = at.Parent.Name, Visible = seen };
        skeleton.AddChild(bone);
        bone.Owner = root;
        Node3D thing = what.Instantiate<Node3D>(PackedScene.GenEditState.Instance);
        thing.Name = "Held";
        thing.Transform = new Transform3D(new Basis(at.LocalRotation), at.LocalPosition);
        bone.AddChild(thing);
        thing.Owner = root;
    }

    /// Arms out, as the body was made. The editor puts it back like this before it saves, so no pose ends up in the scene.
    static Animation Rest(Figure body, string path)
    {
        var made = new Animation { Length = 0.001f };
        void Key(Animation.TrackType type, int bone, Action<int> add)
        {
            int t = made.AddTrack(type);
            made.TrackSetPath(t, $"{path}:{body.Joints[bone].Name}");
            add(t);
        }
        for (int i = 0; i < body.Joints.Length; i++)
        {
            Transform3D rest = body.Skeleton.GetBoneRest(i);
            Key(Animation.TrackType.Position3D, i, t => made.PositionTrackInsertKey(t, 0, rest.Origin));
            Key(Animation.TrackType.Rotation3D, i, t => made.RotationTrackInsertKey(t, 0, rest.Basis.GetRotationQuaternion()));
        }
        return made;
    }
}
#endif
