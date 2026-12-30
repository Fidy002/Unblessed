using System;
using System.Linq;
using Godot;

namespace Unblessed;

/// One of the seven as they stand in the class choice. Its scene in Scenes/Animation is the white doll in its stature, its pose the movement
/// Animations/<Class>/Choice. Once the class has a body of its own, Finished shows that one instead: it follows the skeleton of the doll, so the
/// pose stays the one file it is.
public sealed partial class ClassFigure : Node3D
{
    /// As in Art/Classes and Data/Statures.
    [Export] public string Class = "";
    /// The body from Art/Classes in place of the doll.
    [Export] public bool Finished;
    /// What the doll was only lent, and the finished body brings along itself: names of nodes in this scene.
    [Export] public string[] Lent = Array.Empty<string>();

    Skeleton3D follows;
    Figure figure;
    Wardrobe wardrobe;

    public override void _Ready()
    {
        if (!Finished) return;
        Wardrobe.Part body = Wardrobe.Parts.FirstOrDefault(p => p.Whole && p.Title == Class);
        if (body == null)
        {
            GD.PushWarning($"{Class} has no finished body yet, the doll stays");
            return;
        }
        follows = GetNode<Skeleton3D>("Model/MannequinRig/Skeleton3D");
        foreach (Node child in follows.GetChildren()) if (child is MeshInstance3D doll) doll.Visible = false;
        foreach (string name in Lent) if (FindChild(name, true, false) is Node3D thing) thing.Visible = false;

        var bones = new Skeleton3D();
        AddChild(bones);
        for (int i = 0; i < follows.GetBoneCount(); i++) bones.AddBone(follows.GetBoneName(i));
        for (int i = 0; i < follows.GetBoneCount(); i++)
        {
            bones.SetBoneParent(i, follows.GetBoneParent(i));
            bones.SetBoneRest(i, follows.GetBoneRest(i));
        }
        figure = new Figure(bones);
        wardrobe = new Wardrobe(figure, Array.Empty<MeshInstance3D>());
        wardrobe.Wear(Wardrobe.Dress(new[] { new Item(body.Slot, body.Title, Array.Empty<Boon>()) }));
        ProcessPriority = 1000; // once the movement has posed the doll
    }

    public override void _Process(double delta)
    {
        if (figure == null) return;
        Transform3D stands = follows.GlobalTransform;
        figure.Stand(stands.Origin, stands.Basis.GetRotationQuaternion(), stands.Basis.Scale.X);
        for (int i = 0; i < figure.Own; i++)
        {
            figure.Joints[i].LocalPosition = follows.GetBonePosePosition(i);
            figure.Joints[i].LocalRotation = follows.GetBonePoseRotation(i);
        }
        wardrobe.Hangs?.Swing(Mathf.Min((float)delta, 0.05f), GlobalPosition.Y);
        figure.Show();
    }
}
