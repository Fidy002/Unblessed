using System.Linq;
using Godot;

namespace Unblessed;

/// Lumps and shreds of flesh that stick to somebody. They go along with him, shreds dangle, and one after the other they drop off.
public sealed partial class Clots : Node3D
{
    const int Most = 14; // on one figure
    const float Weight = 9.81f, Lies = 3f, Shrinks = 0.8f; // Lies: seconds it stays on the ground

    struct Clot
    {
        public bool Sticks, Shred;
        public int Kind; // which of the two meshes
        public int Spot, Hair; // the place on his body, or, if it is not below zero, the root of his pelt it hangs in
        public Quaternion Turn; // lying on a surface that looks up
        public Vector3 Size, At, Tip, TipWas, Pace;
        public float Length, Left, Floor, Rested, Age;
    }

    readonly Clot[] clots = new Clot[Most];
    readonly MultiMeshInstance3D[] shown = new MultiMeshInstance3D[2];
    int count;

    public bool Any => count > 0;

    public override void _Ready()
    {
        TopLevel = true;
        string[] names = { "ScrapA", "ScrapB" };
        for (int k = 0; k < 2; k++)
        {
            Node scene = GD.Load<PackedScene>("res://Art/Gore/" + names[k] + ".glb").Instantiate();
            Mesh mesh = (scene as MeshInstance3D ?? scene.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>().First()).Mesh;
            scene.Free();
            var many = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh, InstanceCount = Most, VisibleInstanceCount = 0 };
            AddChild(shown[k] = new MultiMeshInstance3D
            {
                Multimesh = many, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Layers = 2,
                CustomAabb = new Aabb(Vector3.One * -4f, Vector3.One * 8f)
            });
        }
    }

    public void Clear()
    {
        count = 0;
        foreach (MultiMeshInstance3D one in shown) if (one != null) one.Multimesh.VisibleInstanceCount = 0;
    }

    /// One more. If there are too many the oldest one falls.
    public void Stick(int spot, BloodMap map, Transform3D[] moved, Cape cape)
    {
        if (count == Most)
        {
            int old = -1;
            for (int i = 0; i < count; i++) if (clots[i].Sticks && (old < 0 || clots[i].Left < clots[old].Left)) old = i;
            if (old >= 0) clots[old].Left = 0f;
            return;
        }
        Vector3 at = map.Place(spot, moved);
        int hair = -1;
        if (cape is { Visible: true })
        {
            // What the pelt covers it cannot reach: it stays in the hairs.
            float near = 0.09f * 0.09f;
            Vector3[] skin = cape.Fur.Places;
            Vector3 from = cape.GlobalPosition;
            for (int i = 0; i < skin.Length; i++)
                if ((from + skin[i]).DistanceSquaredTo(at) is var sq && sq < near) (near, hair) = (sq, i);
        }
        bool shred = Chance.Value < 0.4f;
        float size = Mathx.Lerp(0.009f, 0.021f, Mathf.Pow(Chance.Value, 1.6f));
        clots[count++] = new Clot
        {
            Sticks = true, Shred = shred, Kind = Chance.Range(0, 2), Spot = spot, Hair = hair,
            Turn = new Quaternion(Vector3.Up, Chance.Range(0f, Mathf.Tau)),
            Size = shred ? new Vector3(size * 1.5f, size * 0.6f, size * 0.7f) : new Vector3(size, size * Chance.Range(0.9f, 1.5f), size * Chance.Range(0.9f, 1.5f)),
            Length = size * 1.5f * 3.4f, At = at, Tip = at + Vector3.Down * 0.05f, TipWas = at + Vector3.Down * 0.05f, Left = Chance.Range(8f, 16f)
        };
    }

    public void Step(float dt, Figure figure, BloodMap map, Transform3D[] moved, Cape cape, float ground)
    {
        Vector3 middle = figure.Root.Position;
        GlobalTransform = new Transform3D(Basis.Identity, middle);
        int a = 0, b = 0;
        for (int i = 0; i < count; i++)
        {
            ref Clot c = ref clots[i];
            c.Age += dt;
            Basis turned;
            float grown = Mathx.Smooth(0f, 1f, c.Age / 0.12f);
            if (c.Sticks)
            {
                bool hairy = c.Hair >= 0 && cape is { Visible: true };
                Vector3 up = hairy ? cape.Fur.Normals[c.Hair] : map.Turned(c.Spot, moved), was = c.At;
                c.At = hairy ? cape.GlobalPosition + cape.Fur.Places[c.Hair] + up * (cape.Fur.Hair * 0.7f) : map.Place(c.Spot, moved) + up * (c.Size.Y * 0.35f);
                if (dt > 0f) c.Pace = (c.At - was) / dt;
                Vector3 side = moved[hairy ? figure.IndexOf(Bone.UpperChest) : map.Bones[c.Spot * 4]].Basis * Mathx.Ahead;
                if (c.Shred)
                {
                    // It hangs by one end and lies on him with the other.
                    if (c.Age <= dt || c.Pace.LengthSquared() > 900f) c.Tip = c.TipWas = c.At + Vector3.Down * c.Length;
                    Vector3 now = c.Tip;
                    c.Tip += (c.Tip - c.TipWas) * Mathf.Exp(-5f * dt) + Vector3.Down * (Weight * dt * dt);
                    c.TipWas = now;
                    float inside = (c.Tip - c.At).Dot(up);
                    if (inside < 0f) c.Tip -= up * inside;
                    c.Tip = c.At + (c.Tip - c.At).Normalized() * c.Length;
                    turned = Along(c.Tip - c.At, up);
                }
                else turned = Along(Mathx.OnPlane(side, up), up) * new Basis(c.Turn);
                c.Left -= dt;
                if (c.Left <= 0f || moved[map.Bones[c.Spot * 4]].Basis.Scale.X < 0.5f)
                {
                    c.Sticks = false;
                    c.Pace = Mathx.Clamp(c.Pace, 4f) * 0.6f;
                    c.Turn = turned.GetRotationQuaternion().Normalized();
                    c.Floor = Floor.Under(c.At, 0.1f, 4f, out float under) ? under : ground;
                }
            }
            else
            {
                turned = new Basis(c.Turn);
                if (c.At.Y > c.Floor + 0.01f || c.Pace.Y > 0f)
                {
                    c.Pace += Vector3.Down * (Weight * dt);
                    c.At += c.Pace * dt;
                    c.Turn = (new Quaternion(Vector3.Right, 5f * dt) * c.Turn).Normalized();
                    if (c.At.Y < c.Floor + 0.01f) c.At.Y = c.Floor + 0.01f;
                }
                else
                {
                    c.Rested += dt;
                    grown = 1f - Mathx.Inverse(Lies, Lies + Shrinks, c.Rested);
                }
                if (grown <= 0f) { clots[i--] = clots[--count]; continue; }
            }
            // A shred is held by its end, a lump by its middle.
            Vector3 at = c.At + (c.Sticks && c.Shred ? (c.Tip - c.At) * 0.45f : Vector3.Zero);
            var place = new Transform3D(turned * Basis.FromScale(c.Size * Mathf.Max(grown, 0.01f)), at - middle);
            if (c.Kind == 0) shown[0].Multimesh.SetInstanceTransform(a++, place);
            else shown[1].Multimesh.SetInstanceTransform(b++, place);
        }
        shown[0].Multimesh.VisibleInstanceCount = a;
        shown[1].Multimesh.VisibleInstanceCount = b;
    }

    /// The long side of the scrap, x, runs that way, and its y is turned as far up as that allows.
    static Basis Along(Vector3 way, Vector3 up)
    {
        Vector3 x = way.LengthSquared() > 1e-10f ? way.Normalized() : Vector3.Right, z = x.Cross(up);
        z = z.LengthSquared() > 1e-8f ? z.Normalized() : x.Cross(Mathf.Abs(x.Y) < 0.9f ? Vector3.Up : Vector3.Right).Normalized();
        return new Basis(x, z.Cross(x), z);
    }
}
