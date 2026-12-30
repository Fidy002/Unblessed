using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// How he holds still for pictures of single pieces, see LookStage.
public sealed partial class HeroRig
{
    Quaternion level; // from his skull to where he faces

    /// Where he looks, however he holds his head.
    public Quaternion Gaze => head.Rotation * level;

    /// Shows this one piece and nothing else of him. Returns the points it reaches to.
    public List<Vector3> Pose(Wardrobe.Part part)
    {
        var points = new List<Vector3>();
        Shape(Stature.Called(part.Build));
        MeshInstance3D[] seen = wardrobe.ShowOnly(part);
        bool cloak = part.Slot == Slot.Cape, armed = part.Weapon != null;
        cape.Visible = cloak;
        Take(part.Weapon);
        Step(1f / 60f, at, facing);
        held.Body.Visible = armed;
        if (held.Shield != null) held.Shield.Visible = armed;
        foreach (MeshInstance3D mesh in seen) points.AddRange(CapeFit.Places(figure, mesh));
        if (cloak) points.AddRange(cape.Places);
        if (!armed) return points;
        foreach (Node3D piece in new[] { held.Body, held.Shield }.Where(p => p != null))
            foreach (MeshInstance3D mesh in piece.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>().Where(m => m.IsVisibleInTree() && m.Mesh != null))
                for (int i = 0; i < 8; i++) points.Add(mesh.GlobalTransform * mesh.GetAabb().GetEndpoint(i));
        return points;
    }
}
