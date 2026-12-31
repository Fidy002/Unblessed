#if TOOLS
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// What is seen on the desk instead of the body of the scene and what it holds: a jointed doll in one of the statures, and in its hands whatever
/// belongs to the movement that is open, the ball on its chain included. It follows the skeleton of the scene picture by picture. Nothing of it
/// belongs to the scene or gets into its file, and the movements are only looked at.
[Tool]
public sealed partial class DollView : Node3D
{
    const string Himself = "Hero", Neutral = "Mannequin", Auto = "Of the movement", None = "None";
    static readonly string[] foes = { "Cleaver", "Maul", "Spear", "TwinBlades" };

    /// Weapons nobody can fight with yet.
    static readonly (string Name, string Model, Hands Hands)[] coming = { ("Hammer", "Hammer", Hands.Both) };

    /// What the lists offer.
    public static string[] Dolls() => new[] { Himself, Neutral }.Concat(DirAccess.GetFilesAt("res://Data/Statures").Where(f => f.EndsWith(".tres")).Select(f => f.GetBaseName())).ToArray();
    /// open: the movement. One that belongs to a weapon is only offered with those that play it, first the one it was made for.
    public string[] Weapons(string open)
    {
        string set = open.Contains('/') ? open[..open.IndexOf('/')] : "";
        if (!hero) return Enum.GetNames<Weapon>().Contains(set) ? new[] { set } : Everything();
        if (set == Own.Set && Own.Read(open) is { } tag) return tag.Weapon != "" ? new[] { tag.Weapon } : WeaponType.All.Select(NameOf).ToArray();
        if (set is "" or "Climb") return Everything();
        string[] play = WeaponType.All.OrderBy(w => WeaponNeeds.SetOf(w) == set ? 0 : 1).Where(w => WeaponNeeds.SetOf(w) == set || WeaponNeeds.Plays(w, open)).Select(NameOf).ToArray();
        return play.Length > 0 ? play : Everything();
    }
    string[] Everything() => new[] { Auto, None }.Concat(hero ? WeaponType.All.Select(NameOf).Concat(foes).Concat(coming.Select(c => c.Name)) : Enum.GetNames<Weapon>()).ToArray();
    /// What the game asks of a weapon, see WeaponNeeds. Empty for what no player fights with.
    public Godot.Collections.Array<Godot.Collections.Dictionary> Needs(string name)
    {
        var all = new Godot.Collections.Array<Godot.Collections.Dictionary>();
        if (hero && WeaponType.All.FirstOrDefault(t => NameOf(t) == name) is { } type)
            foreach (WeaponNeeds.Need need in WeaponNeeds.Of(type))
                all.Add(new() { ["name"] = need.Name, ["clip"] = need.Clip, ["state"] = need.State.ToString(), ["from"] = need.From, ["poses"] = need.Poses });
        return all;
    }
    public string[] Armoury() => WeaponType.All.Select(NameOf).ToArray();
    static string NameOf(WeaponType type) => Own.NameOf(type);

    Skeleton3D follows, bones;
    AnimationPlayer player;
    Figure figure;
    Fitting fitting;
    HeldWeapon held;
    readonly List<(Joint joint, Node3D node)> carried = new(); // weapons of foes, which are no more than a model in a fist
    string doll = Himself, weapon = Auto, shown;
    bool hero, white, whiteNow;

    /// body: the skeleton of the scene. ofHero: it is his, not one that all foes share.
    public void Follow(Skeleton3D body, AnimationPlayer plays, bool ofHero)
    {
        (follows, player, hero) = (body, plays, ofHero);
        ProcessPriority = 1000; // once the movement has posed it
        Rebuild();
    }

    /// For the foes: their weapons in white.
    public void White(bool yes) => white = yes;
    public void Hold(string name) => weapon = name;
    public void Wear(string name)
    {
        doll = name;
        Rebuild();
    }
    /// It has bones of its own, on which nothing can be pulled.
    public bool Differs => doll is not (Himself or Neutral);

    void Rebuild()
    {
        Drop();
        bones?.QueueFree();
        AddChild(bones = Copy(follows), false, InternalMode.Back);
        figure = new Figure(bones);
        fitting = figure.Shape(Differs ? Stature.Called(doll) : null);
        if (hero && doll != Himself) bones.AddChild(Wardrobe.Doll(doll));
    }

    void Drop()
    {
        held?.Free();
        held = null;
        foreach ((Joint _, Node3D node) in carried) node.QueueFree();
        carried.Clear();
        shown = null;
        ForgetGhost();
    }

    /// As holds.gd has it: for Maul/Side the maul, for Bow/Draw the bow.
    string Wanted()
    {
        if (weapon != Auto) return weapon;
        string open = player.AssignedAnimation;
        if (open.Contains('/') && open[..open.IndexOf('/')] is var set && set is not ("Sword" or "Climb" or "Old" or Own.Set)) return set;
        return hero ? NameOf(WeaponType.All[0]) : "Cleaver";
    }

    void Take(string name, bool plain)
    {
        Drop();
        (shown, whiteNow) = (name, plain);
        if (name == None) return;
        if (!hero && foes.Contains(name))
        {
            string sides = name == "TwinBlades" ? "rl" : "r";
            var model = GD.Load<PackedScene>(FiendRig.ModelOf(Enum.Parse<Weapon>(name), false));
            foreach (char side in sides)
            {
                Node3D node = plain ? Dummies.Of(model) : model.Instantiate<Node3D>();
                AddChild(node, false, InternalMode.Back);
                node.TopLevel = true;
                carried.Add((FiendRig.Grip(figure, side), node));
            }
            return;
        }
        WeaponType type = foes.Contains(name) ? WeaponType.OfFoes(name) : WeaponType.All.FirstOrDefault(t => NameOf(t) == name);
        if (type == null && coming.FirstOrDefault(c => c.Name == name) is { Model: not null } it)
        {
            var model = GD.Load<PackedScene>($"res://Art/Mannequin/Weapons/{it.Model}.glb");
            type = new WeaponType { Title = name, Model = model, OffHand = it.Hands == Hands.Pair ? model : null, Hands = it.Hands, Tip = Point(model) };
            plain = true;
        }
        if (type != null) held = new HeldWeapon(type, figure, this, plain: plain); // some movements belong to no weapon
    }

    /// How far it reaches from the fist.
    static float Point(PackedScene model)
    {
        Node3D made = model.Instantiate<Node3D>();
        float far = made.FindChild("Tip", true, false) is Node3D tip ? tip.Position.Length() : 0.9f;
        made.Free();
        return far;
    }

    public override void _Process(double delta)
    {
        if (!IsInstanceValid(follows) || !follows.IsInsideTree() || !IsInstanceValid(player)) return;
        bool plain = hero ? doll != Himself : white;
        string wanted = Wanted();
        if (wanted != shown || plain != whiteNow) Take(wanted, plain);
        Hide(false);

        Transform3D stands = follows.GlobalTransform;
        figure.Stand(stands.Origin, stands.Basis.GetRotationQuaternion(), stands.Basis.Scale.X);
        int hips = figure.IndexOf(Bone.Hips);
        for (int i = 0; i < figure.Joints.Length; i++)
        {
            figure.Joints[i].LocalRotation = follows.GetBonePoseRotation(i);
            if (fitting == null) figure.Joints[i].LocalPosition = follows.GetBonePosePosition(i);
            else if (i == hips) figure.Joints[i].LocalPosition = fitting.Seat(follows.GetBonePosePosition(i));
        }
        fitting?.Feet();
        fitting?.Hands(held);
        figure.Show();
        foreach ((Joint joint, Node3D node) in carried) node.GlobalTransform = joint.World;
        if (held != null) Hang((float)delta, stands);
        Hits();
    }

    void Hang(float delta, Transform3D stands)
    {
        Shoot();
        // Nobody swings it here: it hangs and goes along.
        held.Flail?.Swing(Mathf.Min(delta, 0.05f), 0f, false, stands.Origin, stands.Basis.GetRotationQuaternion());
        held.Show();
    }

    /// A bow that is being drawn has its string at the right hand, and a crossbow is loaded.
    void Shoot()
    {
        if (held.Type.Shot == null) return;
        if (held.Type.Hands == Hands.Crossbow)
        {
            held.Bend(held.Latch, 1f, 0f);
            held.ShowArrow(true);
            held.Lay(held.Latch, held.Grip.Forward);
            return;
        }
        string open = player.AssignedAnimation;
        bool draws = open == "Bow/Draw", holds = open == "Bow/Hold";
        if (!draws && !holds) { held.Bend(null, 0f, 0f); held.ShowArrow(false); return; }
        Vector3 hand = figure[Bone.RightHand].Position, grip = held.Grip.Position, aim = (grip - hand).Normalized(), thread = hand + aim * 0.09f;
        held.Bend(thread, holds ? 1f : Mathx.Clamp01((float)(player.CurrentAnimationPosition / Math.Max(player.CurrentAnimationLength, 0.01))), 0f);
        held.ShowArrow(true);
        held.Lay(thread, (grip + Vector3.Up * 0.02f - thread).Normalized());
    }

    /// Only what is drawn changes, nothing in the scene does.
    void Hide(bool again)
    {
        bool body = hero && doll != Himself;
        foreach (Node child in follows.GetChildren())
        {
            if (child is MeshInstance3D part && part.Owner != null) Draw(part, again || !body);
            else if (child is BoneAttachment3D) foreach (Node mesh in child.FindChildren("*", "MeshInstance3D", true, false)) Draw((MeshInstance3D)mesh, again);
        }
        void Draw(MeshInstance3D mesh, bool yes) => RenderingServer.InstanceSetVisible(mesh.GetInstance(), yes && mesh.IsVisibleInTree());
    }

    /// Before the scene is left, or this file is replaced.
    public void Leave()
    {
        if (IsInstanceValid(follows) && follows.IsInsideTree()) Hide(true);
        follows = null;
        if (reads != null) reads.Changed -= Renew;
        reads = null;
        QueueFree();
    }
}
#endif
