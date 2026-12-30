using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// White stand-ins for the models of all weapons, for whoever is seen as a jointed doll. Each has the name of the model it stands for and its
/// measures, so nothing else about a weapon changes. Made by Tools/build_dummy_weapons.py.
public static class Dummies
{
    const string Folder = "res://Art/Mannequin/Weapons/";

    /// The same thing in white. What has no stand-in stays as it is.
    public static Node3D Of(PackedScene scene)
    {
        if (Called(scene.ResourcePath.GetFile().GetBaseName()) is Node3D whole) return whole;
        var held = scene.Instantiate<Node3D>();
        foreach (Node3D part in Parts(held).ToArray())
        {
            if (Called(part.SceneFilePath.GetFile().GetBaseName()) is not Node3D dummy) continue;
            dummy.Transform = part.Transform;
            part.GetParent().AddChild(dummy);
            part.Free();
        }
        return held;
    }

    /// Null: there is none.
    public static Node3D Called(string name)
    {
        string file = $"{Folder}{name}.glb";
        if (name == "" || !ResourceLoader.Exists(file)) return null;
        var made = GD.Load<PackedScene>(file).Instantiate<Node3D>();
        var white = GD.Load<Material>("res://Art/Hero/Materials/Figure01.tres");
        foreach (MeshInstance3D mesh in made.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>()) mesh.MaterialOverride = white;
        return made;
    }

    static IEnumerable<Node3D> Parts(Node under) => under.GetChildren().OfType<Node3D>().SelectMany(n => n.SceneFilePath != "" ? new[] { n } : Parts(n));
}
