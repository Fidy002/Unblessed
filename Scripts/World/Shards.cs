using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// What is left of something broken: tumbles, lies there for a while and then shrinks away.
public sealed partial class Shards : Node3D
{
    const float Lies = 9f, Goes = 1.2f;
    public const uint Layer = 1 << 7; // nobody stumbles over them, and they not over each other

    readonly List<(Node3D look, Vector3 middle, float size)> parts = new();
    float age;

    /// pieces: a model of which every part is one of them. like: where the whole thing stood. away: which way the blow went.
    public static void Throw(PackedScene pieces, Node3D like, Vector3 away, float force, bool heavy)
    {
        if (pieces == null) return;
        var shards = new Shards();
        Stage.Add(shards);
        Node model = pieces.Instantiate();
        Transform3D whole = like.GlobalTransform;
        float size = whole.Basis.Scale.Y;
        whole.Basis = whole.Basis.Orthonormalized();
        foreach (Node part in model.FindChildren("*", "MeshInstance3D", true, false))
        {
            Mesh mesh = ((MeshInstance3D)part).Mesh;
            Aabb box = mesh.GetAabb();
            Vector3 middle = box.GetCenter() * size, from = whole.Basis * middle;
            var look = new MeshInstance3D { Mesh = mesh, Scale = Vector3.One * size, Position = -middle };
            var piece = new RigidBody3D { CollisionLayer = Layer, CollisionMask = Floor.Layer, AngularDamp = 0.4f, Transform = new Transform3D(whole.Basis, whole.Origin + from) };
            piece.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = (box.Size * 0.85f * size).Max(Vector3.One * 0.03f) } });
            piece.AddChild(look);
            shards.AddChild(piece);
            shards.parts.Add((look, middle, size));
            Vector3 way = away * Chance.Range(0.8f, 2.6f) + from.Flat() * Chance.Range(1f, 2.6f) + Vector3.Up * Chance.Range(0.4f, 2.4f);
            piece.LinearVelocity = way * (force * (heavy ? 0.45f + 0.18f * Mathf.Max(0f, from.Y) : 1.1f));
            piece.AngularVelocity = Chance.InSphere() * (heavy ? 2.5f : 8f) * force;
        }
        model.Free();
    }

    public override void _Process(double delta)
    {
        age += Clock.Delta;
        if (age < Lies) return;
        float left = 1f - Mathx.Smooth(0f, 1f, (age - Lies) / Goes);
        if (left <= 0.02f) { QueueFree(); return; }
        foreach ((Node3D look, Vector3 middle, float size) in parts) { look.Scale = Vector3.One * (size * left); look.Position = -middle * left; }
    }
}
