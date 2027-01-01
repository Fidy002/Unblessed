#if TOOLS
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// Somebody to be hit: a man, or one of the bosses, as large as in the game and with the same capsules around his bones. He can be put anywhere.
public sealed partial class DollView
{
    string targetName = Nobody, built = Nobody;
    Vector2 place = new(0f, 2f); // metres: to the side, ahead
    Node3D target;
    HurtBody flesh;
    float wide;
    MeshInstance3D[] parts;
    MeshInstance3D wound, ring;
    readonly List<Capsule> stands = new(); // his capsules, seen from his feet

    /// What the game makes of those who have a folder in Art of their own, see WarlordGenome: the middle of what each can be.
    static readonly (Kind kind, float height, float bulk)[] old =
    {
        (Kind.Bell, 1.475f, 1.425f), (Kind.Saint, 1.575f, 0.875f), (Kind.Root, 1.55f, 1.225f), (Kind.Wax, 1.375f, 1.3f), (Kind.Veil, 1.475f, 0.925f), (Kind.Koloss, 1.82f, 1.475f)
    };

    public static string[] Targets() => new[] { Nobody, Man }.Concat(old.Select(o => o.kind.ToString())).Concat(BodyType.All.Select(b => b.Name)).ToArray();

    public void Face(string name, Vector2 where)
    {
        (targetName, place, stale) = (name, where, true);
    }
    public Vector2 Place() => place;
    /// His feet, as they are drawn. What he is pulled by.
    public Vector3 Feet() => target?.GlobalPosition ?? Vector3.Zero;
    /// Metres around them he can be pulled by.
    public float Wide() => Mathf.Max(wide, 0.3f) + 0.08f;
    public bool HasTarget() => target != null && hits;
    /// To this point on the ground.
    public void MoveTo(Vector3 where)
    {
        Vector3 off = follows.GlobalTransform.Basis.GetRotationQuaternion().Inverse() * (where + Ahead() * shownStep - follows.GlobalPosition);
        place = new Vector2(Mathf.Snapped(off.Dot(Mathx.Right), 0.05f), Mathf.Snapped(Mathf.Max(off.Dot(Mathx.Ahead), 0.3f), 0.05f));
        stale = true;
    }
    Vector3 Ahead() => follows.GlobalTransform.Basis.GetRotationQuaternion() * Mathx.Ahead;

    void Aim()
    {
        if (built == targetName) return;
        built = targetName;
        target?.QueueFree();
        (target, flesh, parts) = (null, null, null);
        if (targetName == Nobody) return;

        Node3D model;
        Figure body;
        float size = 1f;
        string folder = targetName, idle = "Idle";
        seen.AddChild(target = new Node3D());
        if (targetName == Man)
        {
            Skeleton3D own = Copy(follows);
            own.AddChild(Wardrobe.Doll(Neutral));
            model = own;
            body = new Figure(own);
            flesh = new HurtBody(body, 1f, 1f);
            (folder, idle, wide) = ("Hero", "Idle_Loop", 0.35f);
        }
        else if (BodyType.Called(targetName) is { } type)
        {
            model = type.Model.Instantiate<Node3D>();
            body = new Figure((Skeleton3D)model.FindChildren("*", "Skeleton3D", true, false)[0]);
            size = type.Size;
            flesh = new HurtBody(body, size, type.Flesh);
            wide = type.Wide * size;
        }
        else
        {
            (Kind kind, float height, float bulk) = old.First(o => o.kind.ToString() == targetName);
            height *= WarlordGenome.Giant;
            model = GD.Load<PackedScene>($"res://Art/{kind}/Models/{kind}.glb").Instantiate<Node3D>();
            body = new Figure((Skeleton3D)model.FindChildren("*", "Skeleton3D", true, false)[0]);
            // They have all the parts that any of them can wear.
            foreach (Node mesh in model.FindChildren("*", "MeshInstance3D", true, false)) ((MeshInstance3D)mesh).Visible = mesh.Name == "Body";
            size = 1.8f * height / (body.Rest[body.IndexOf(Bone.Head)].Origin.Y + 0.21f);
            flesh = new HurtBody(body, size, Mathx.Lerp(0.95f, 1.35f, Mathx.Inverse(0.8f, 1.55f, bulk)));
            wide = 0.18f * height * Mathx.Lerp(1f, bulk, 0.5f);
        }
        body.Skeleton.TopLevel = false;
        target.AddChild(model);

        string file = ClipLibrary.FileOf(folder, idle);
        body.Spread();
        if (ResourceLoader.Exists(file))
        {
            var clip = GD.Load<Animation>(file);
            for (int t = 0; t < clip.GetTrackCount(); t++)
            {
                if (body.Find(clip.TrackGetPath(t).GetConcatenatedSubNames()) is not { } joint || clip.TrackGetKeyCount(t) == 0) continue;
                if (clip.TrackGetType(t) == Animation.TrackType.Rotation3D) joint.LocalRotation = clip.RotationTrackInterpolate(t, 0f);
                else if (clip.TrackGetType(t) == Animation.TrackType.Position3D) joint.LocalPosition = clip.PositionTrackInterpolate(t, 0f);
            }
        }
        body.Stand(Vector3.Zero, Quaternion.Identity, size);
        stands.Clear();
        stands.AddRange(flesh.Parts);
        foreach (Joint j in body.Joints)
        {
            body.Skeleton.SetBonePosePosition(j.Index, j.LocalPosition);
            body.Skeleton.SetBonePoseRotation(j.Index, j.LocalRotation);
        }
        body.Skeleton.Transform = new Transform3D(Basis.FromScale(Vector3.One * size), Vector3.Zero);

        parts = stands.Select(c =>
        {
            var shape = new MeshInstance3D { Mesh = new CapsuleMesh(), MaterialOverride = Glass(0.2f) };
            target.AddChild(shape);
            return shape;
        }).ToArray();
        target.AddChild(wound = new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.07f, Height = 0.14f }, MaterialOverride = Glass(1f), Visible = false });
        ((StandardMaterial3D)wound.MaterialOverride).NoDepthTest = true;
        ((StandardMaterial3D)wound.MaterialOverride).AlbedoColor = Colors.White;
        target.AddChild(ring = new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = Mathf.Max(wide, 0.3f), OuterRadius = Mathf.Max(wide, 0.3f) + 0.05f }, MaterialOverride = Glass(0.9f) });
        ((StandardMaterial3D)ring.MaterialOverride).AlbedoColor = new Color(0.4f, 1f, 0.5f);
        ((StandardMaterial3D)ring.MaterialOverride).NoDepthTest = true;
        foreach (Node mesh in target.FindChildren("*", "MeshInstance3D", true, false)) ((MeshInstance3D)mesh).Layers = 1 << 19; // see flat_views.gd
    }

    /// His feet at the beginning of the blow, turned to whoever strikes.
    Transform3D Start()
    {
        Quaternion facing = follows.GlobalTransform.Basis.GetRotationQuaternion();
        return new Transform3D(new Basis(facing * Mathx.Yaw(180f)), follows.GlobalPosition + facing * (Mathx.Right * place.X + Mathx.Ahead * place.Y));
    }

    float shownStep;

    /// step: metres he has been carried by the blow until now.
    void Stand(float step, Blow blow)
    {
        shownStep = step;
        if (target == null) return;
        Transform3D there = Start();
        target.GlobalTransform = there with { Origin = there.Origin - Ahead() * step };
        for (int i = 0; i < parts.Length; i++)
        {
            Capsule c = stands[i];
            Put(parts[i], new Capsule(target.GlobalTransform * c.A, target.GlobalTransform * c.B, c.Radius), blow != null && blow.Parts.Contains(i) ? cuts with { A = 1.4f } : calm with { A = 0.35f });
        }
        wound.Visible = blow?.Hit != null;
        if (blow?.Hit is { } hit) wound.GlobalPosition = hit.at - Ahead() * step;
    }

    /// As Player has it: the step brings the blade to the enemy, not past him.
    float StepFor(float most)
    {
        if (target == null) return most;
        float gap = place.Length() - wide - 0.75f;
        return Mathf.Clamp(gap, 0.1f, gap > most * 1.3f ? most : most * 1.3f);
    }

    /// Whether the blade has met him in this picture, with the game's own rule.
    void Judge(Blow blow, BladeTrace trace, float moment)
    {
        if (blow.Hit != null) return;
        Transform3D there = Start();
        Capsule[] all = stands.Select(c => new Capsule(there * c.A, there * c.B, c.Radius)).ToArray();
        float thick = held.Type.HitThick;
        foreach (Capsule c in all) foreach (BladeTrace line in trace.With.Prepend(trace))
        {
            BladeTrace.Nearest(line.Now.Heel, line.Now.Tip, c.A, c.B, out Vector3 on, out Vector3 inside);
            blow.Nearest = Mathf.Min(blow.Nearest, Mathf.Max((on - inside).Length() - c.Radius - thick, 0f));
        }
        if (!trace.Touches(all, thick, out Vector3 at)) return;
        blow.Hit = (Mathf.Clamp(moment, blow.Show.Hit, blow.Show.HitEnd), at);
        for (int i = 0; i < all.Length; i++) if (trace.Touches(new[] { all[i] }, thick, out _)) blow.Parts.Add(i);
        // Of() gives the capsules of one spot as they stand in the idle pose, seen from his feet.
        foreach (Spot spot in new[] { Spot.Head, Spot.Feet })
            if (flesh.Of(spot).Any(c => c.Holds(there.AffineInverse() * at, 0.02f))) blow.Spot = spot;
    }
}
#endif
