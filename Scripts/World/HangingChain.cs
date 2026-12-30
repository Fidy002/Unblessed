using Godot;

namespace Unblessed;

/// A chain from here to its child "End", which can be moved freely. It gets as many links as it needs, sags and swings in the wind.
/// Only for the eye, high above everybody: it stops nobody, and every machine reckons its own.
public sealed partial class HangingChain : MultiMeshInstance3D
{
    const int Most = 1000;    // links
    const float Wakes = 90f;  // metres from the camera; farther away it holds still

    /// Any model of a single link. It finds out by itself how the link lies in it.
    [Export] public PackedScene Link;
    [Export] public Material Look;
    /// Outer length of one link in metres.
    [Export(PropertyHint.Range, "0.05,3")] public float LinkSize = 0.62f;
    /// How much longer than the straight way it is. 0.04 = 4 % longer. More hangs deeper.
    [Export(PropertyHint.Range, "0.002,1.5")] public float Slack = 0.04f;
    /// A light wind, so that it is never quite still.
    [Export(PropertyHint.Range, "0,5")] public float Wind = 0.35f;

    readonly ChainBody body = new();
    VisibleOnScreenNotifier3D seen;
    Vector3 from, to, side;
    Quaternion straight;
    Vector3 scale, middle;
    float[] places;

    public override void _Ready()
    {
        from = GlobalPosition;
        to = GetNode<Node3D>("End").GlobalPosition;
        TopLevel = true;
        GlobalTransform = Transform3D.Identity;

        Node model = Link.Instantiate();
        Mesh link = null;
        foreach (Node part in model.FindChildren("*", "MeshInstance3D", true, false)) link = ((MeshInstance3D)part).Mesh;
        model.Free();
        // The longest side runs along the chain, the thinnest one is its thickness.
        Aabb box = link.GetAabb();
        int along = (int)box.GetLongestAxisIndex(), thin = (int)box.GetShortestAxisIndex();
        float size = LinkSize / box.Size[along], length = from.DistanceTo(to) * (1f + Slack);
        // Each reaches through the other, so two thicknesses are lost.
        float pitch = LinkSize * Mathf.Max(0.2f, 1f - 2f * box.Size[thin] / box.Size[along]);
        body.Lay(from, to, length, Mathf.Clamp(Mathf.RoundToInt(length / pitch), 1, Most), true);
        scale = Vector3.One * size;
        scale[along] *= body.Step / pitch;
        middle = box.GetCenter();
        Vector3 ahead = Vector3.Zero, up = Vector3.Zero;
        ahead[along] = 1f;
        up[thin] = 1f;
        straight = Mathx.Look(ahead, up).Inverse();

        MaterialOverride = Blocks.On ? GD.Load<Material>("res://Art/Blocks/Grey.tres") : Look;
        places = new float[body.Links * 12];
        Aabb whole = new(from, Vector3.Zero);
        foreach (Vector3 at in body.At) whole = whole.Expand(at);
        Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = link, InstanceCount = body.Links, CustomAabb = whole.Grow(1f + LinkSize) };
        AddChild(seen = new VisibleOnScreenNotifier3D { Aabb = whole.Grow(1f) });
        Pose();
    }

    public override void _Process(double delta)
    {
        if (Clock.Delta <= 0f || !seen.IsOnScreen() || GetViewport().GetCamera3D() is not Camera3D eye || eye.GlobalPosition.DistanceSquaredTo(from.Lerp(to, 0.5f)) > Wakes * Wakes) return;
        float t = Clock.Now * 0.45f, own = from.X * 0.13f + from.Z * 0.17f;
        body.Move(from, to, true, Mathf.Min(Clock.Delta, 0.05f), new Vector3(Perlin.Noise(t, own) - 0.5f, 0f, Perlin.Noise(own + 40f, t) - 0.5f) * (2f * Wind));
        Pose();
    }

    /// Every second link stands on its edge. The way they are turned is handed on from link to link, so none ever flips over.
    void Pose()
    {
        Vector3 before = Way(0);
        side = Mathx.OnPlane(side, before);
        if (side.LengthSquared() < 1e-4f) side = Mathx.Cross(before, Mathf.Abs(before.Y) > 0.9f ? Mathx.Ahead : Vector3.Up);
        Vector3 turn = side = side.Normalized();
        for (int i = 0; i < body.Links; i++)
        {
            Vector3 way = Way(i);
            turn = Mathx.OnPlane(new Quaternion(before, way) * turn, way).Normalized();
            before = way;
            float lean = (i & 1) * 90f + (Mathf.PosMod(i * 0.618f, 1f) - 0.5f) * 16f;
            var q = new Basis(Mathx.Look(way, turn) * Mathx.Around(Mathx.Ahead, lean) * straight) * Basis.FromScale(scale);
            Vector3 at = (body.At[i] + body.At[i + 1]) * 0.5f - q * middle;
            int p = i * 12;
            for (int row = 0; row < 3; row++)
            {
                for (int column = 0; column < 3; column++) places[p + row * 4 + column] = q[column][row];
                places[p + row * 4 + 3] = at[row];
            }
        }
        Multimesh.Buffer = places;
    }

    Vector3 Way(int i)
    {
        Vector3 way = body.At[i + 1] - body.At[i];
        return way.LengthSquared() > 1e-10f ? way.Normalized() : Vector3.Down;
    }
}
