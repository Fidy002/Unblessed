using System.Linq;
using Godot;

namespace Unblessed;

/// A heavy cloak on any human skeleton. It is no part of the model: the game cuts the cloth itself, holds it at the collar
/// and lets it lie on the body. Where the collar runs and how thick the body is, CapeFit has measured on the model.
/// Whoever moves the body calls Swing once the pose of the picture is final.
public sealed partial class Cape : MeshInstance3D
{
    [ExportGroup("Cut, in metres")]
    [Export] public float Length = 1.298f;
    /// Cloth at the collar for every metre of collar. More makes deeper folds.
    [Export] public float Gather = 1.2f;
    [Export] public float Hem = 0.8f;
    [Export(PropertyHint.Range, "2,7")] public int Folds = 5;

    [ExportGroup("Feel")]
    /// Pull towards the ground, metres per second, per second.
    [Export] public float Weight = 15f;
    /// How hard the wind takes hold of it, per second.
    [Export] public float Air = 2f;
    /// Share of his running that the cloth feels.
    [Export(PropertyHint.Range, "0,1")] public float Drag = 0.3f;
    /// Share of the leaning and swaying of his body, not of its bobbing, that it feels.
    [Export(PropertyHint.Range, "0,1")] public float Sway = 0.4f;
    /// How unevenly the wind blows while he runs.
    [Export(PropertyHint.Range, "0,1")] public float Gust = 0.6f;
    /// How soon it stops rippling, per second.
    [Export] public float Stiff = 200f;
    /// How soon it hangs still again after a swing, per second.
    [Export] public float Calm = 0.9f;
    /// How much the air under it slows it when it sinks back onto him, per second. This is what makes it heavy at a run:
    /// it rides on his heels instead of slapping against them with every step.
    [Export] public float Fall = 8f;
    /// How much it straightens itself from top to bottom: thick cloth bends in wide curves.
    [Export(PropertyHint.Range, "0,1")] public float Bend = 0.1f;

    const int Stitches = CapeFit.Stitches;

    CapeCloth cloth;
    CapeFit fit;
    FurCollar fur;
    Figure body;
    Joint chest, hip, shoulderL, shoulderR;
    ArrayMesh mesh;
    byte[] places, looks;
    Vector3 lastRoot, lastCollar, wind;
    Quaternion lastTurn;
    float clock;
    bool fresh;

    /// Metres from the middle of his chest to his back, with all he wears.
    public float Depth => fit?.Depth ?? 0.2f;

    public CapeCloth Cloth => cloth;
    public FurCollar Fur => fur ??= GetNode<FurCollar>("Fur");

    /// Where every point of the cloth and of the pelt is right now.
    public Vector3[] Places => System.Array.ConvertAll(cloth.Points.Concat(fur.Places).ToArray(), p => p + GlobalPosition);

    public void Hang(Figure on, CapeFit measured, Color color)
    {
        body = on;
        fit = measured;
        TopLevel = true;
        chest = on[Bone.UpperChest];
        hip = on[Bone.Hips];
        shoulderL = on[Bone.LeftShoulder];
        shoulderR = on[Bone.RightShoulder];
        float wide = 0f;
        for (int i = 1; i < Stitches; i++) wide += Mathx.Distance(Stitch(i - 1), Stitch(i));
        cloth = new CapeCloth(Length, wide * Gather, Hem, fit.Barrels.Length);
        fit.Radii.CopyTo(cloth.Radii, 0);
        for (int i = 0; i < fit.Barrels.Length; i++) cloth.Bumps[i].Most = fit.Most[i];
        Weave();
        SetInstanceShaderParameter("dye", color);
        Fur.Grow(body, fit.Fur);
        Lay();
    }

    void Weave()
    {
        const int points = CapeCloth.Sheet.Points;
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        var uv = new Vector2[points];
        var across = new float[points * 4];
        for (int i = 0; i < points; i++)
        {
            int k = i % CapeCloth.Sheet.Side;
            uv[i] = new Vector2(k % CapeCloth.Sheet.Wide / (CapeCloth.Sheet.Wide - 1f), k / CapeCloth.Sheet.Wide / (CapeCloth.Sheet.High - 1f));
            across[i * 4] = across[i * 4 + 3] = 1f;
        }
        var ups = new Vector3[points];
        System.Array.Fill(ups, Vector3.Up);
        arrays[(int)Mesh.ArrayType.Vertex] = new Vector3[points];
        arrays[(int)Mesh.ArrayType.Normal] = ups;
        arrays[(int)Mesh.ArrayType.Tangent] = across;
        arrays[(int)Mesh.ArrayType.TexUV] = uv;
        arrays[(int)Mesh.ArrayType.Index] = CapeCloth.Sheet.Triangles();
        mesh = new ArrayMesh();
        mesh.Fill(arrays, flags: (Mesh.ArrayFormat)Mesh.ArrayFormat.FlagUseDynamicUpdate);
        mesh.CustomAabb = new Aabb(Vector3.One * -Length * 1.2f, Vector3.One * (Length * 2.4f));
        Mesh = mesh;
        places = new byte[points * 12];
        looks = new byte[points * 8];
    }

    void Draw()
    {
        System.Runtime.InteropServices.MemoryMarshal.AsBytes<Vector3>(cloth.Points).CopyTo(places);
        for (int i = 0; i < CapeCloth.Sheet.Points; i++)
        {
            Vector4 t = cloth.Tangents[i];
            Pack.Normal(looks, i * 8, cloth.Normals[i]);
            Pack.Tangent(looks, i * 8 + 4, new Vector3(t.X, t.Y, t.Z), t.W);
        }
        // The engine keeps places first, then normals and tangents, in one buffer.
        RenderingServer.MeshSurfaceUpdateVertexRegion(mesh.GetRid(), 0, 0, places);
        RenderingServer.MeshSurfaceUpdateVertexRegion(mesh.GetRid(), 0, places.Length, looks);
    }

    /// He was put somewhere else: with the next picture it hangs there as if it always had.
    public void Lay() => fresh = true;

    /// loaded: 0 to 1, how much what hangs on his back presses it flat. ground: height of the floor.
    public void Swing(float dt, float ground, float loaded = 0f)
    {
        if (cloth == null || dt <= 0f) return;
        Vector3 back = chest.TransformDirection(fit.ChestBack), up = chest.TransformDirection(fit.ChestUp), root = body.Root.Position;
        Quaternion turn = Mathx.Look(back, up);
        Pin(back, up);
        Vector3 middle = cloth.Pins[CapeCloth.Columns / 2];

        var feel = new CapeCloth.Feel
        {
            Weight = Weight, Catch = Air, Rub = Stiff, Calm = Calm, Fall = Fall, Bend = Bend, Gust = Gust,
            Chest = chest.Position, ChestBack = back, ChestUp = up,
            Hip = hip.TransformPoint(fit.HipMiddle), HipBack = hip.TransformDirection(fit.HipBack), HipUp = hip.TransformDirection(fit.HipUp),
            Away = -body.Root.Forward, Outside = Mathx.Lerp(fit.Depth + 0.6f, fit.Depth, loaded),
            Ground = ground + 0.02f, Time = clock += dt
        };
        bool placed = fresh;
        Vector3 collarPace = fresh ? Vector3.Zero : (middle - lastCollar) / dt;
        if (fresh)
        {
            fresh = false;
            wind = Vector3.Zero;
            cloth.Lay(feel);
        }
        else
        {
            // The clips and the controls move him faster than any real body. All of it would tear the cloth straight,
            // so most of his way carries the cloth along and it feels only the rest. In a roll it goes round with him;
            // when he only spins on his heel it lags behind and wraps around him.
            Vector3 way = root - lastRoot, bob = middle - lastCollar - way;
            Quaternion spin = turn * Mathx.Inverse(lastTurn);
            var part = new Vector3(spin.X, spin.Y, spin.Z);
            float angle = 2f * Mathf.Atan2(part.Length(), spin.W) * Mathx.Deg; // the engine's own gives nonsense for the smallest turns
            Vector3 axis = angle > 0.01f ? part.Normalized() : Vector3.Right;
            float pace = (angle > 180f ? 360f - angle : angle) * Mathx.Rad / dt, share = Mathx.Lerp(0.9f, 0.35f, Mathf.Abs(axis.Y));
            Quaternion along = Mathx.Part(spin, share * Mathx.Smooth(0f, 1f, Mathx.Inverse(3f, 11f, pace)));
            var felt = new Vector3(way.X * Drag, way.Y * Drag * 0.8f, way.Z * Drag);
            // Up and down it goes with him whole: his steps would otherwise throw it up and snap it down like a sheet of rubber.
            cloth.Carry(lastCollar, along, way - felt + new Vector3(bob.X * (1f - Sway), bob.Y, bob.Z * (1f - Sway)));
            wind = Mathx.Lerp(wind, -felt / dt, 1f - Mathf.Exp(-6f * dt));
            feel.Wind = Mathx.Clamp(wind, 4f);
            cloth.Move(feel, dt);
        }
        lastRoot = root;
        lastCollar = middle;
        lastTurn = turn;

        cloth.Draw(middle);
        GlobalTransform = new Transform3D(Basis.Identity, middle);
        Draw();
        fur.Follow(cloth, middle, collarPace, dt, placed);
    }

    void Pin(Vector3 back, Vector3 up)
    {
        var pins = cloth.Pins;
        // As deep a wave as the spare cloth fills. The collar itself lies flat on him, the folds open below it.
        float share = Mathx.Distance(Stitch(0), Stitch(Stitches - 1)) / Folds, deep = share * Mathf.Sqrt(Mathf.Max(Gather - 1f, 0f)) / Mathf.Pi;
        for (int r = 0; r < CapeCloth.Held; r++)
        {
            float open = r / (float)CapeCloth.Held;
            for (int c = 0; c < CapeCloth.Columns; c++)
            {
                float u = c / (CapeCloth.Columns - 1f);
                Vector3 place = Laid(r, c), out_ = (back + up * (r == 0 ? 0.7f : 0.2f)).Normalized();
                pins[r * CapeCloth.Columns + c] = place + back * fit.Lift[r * CapeCloth.Columns + c] + out_ * (CapeCloth.Thickness * 0.6f) + back * (open * open * deep * (1f - Mathf.Cos(u * Folds * Mathf.Pi * 2f)));
            }
        }
        PlaceBarrels();
    }

    void PlaceBarrels()
    {
        var bumps = cloth.Bumps;
        for (int i = 0; i < fit.Barrels.Length; i++)
        {
            CapeFit.Barrel b = fit.Barrels[i];
            Joint on = body.Joints[b.Bone];
            Bump bump = bumps[i];
            bump.Origin = on.TransformPoint(b.Origin);
            bump.Axis = on.TransformDirection(b.Axis);
            bump.Back = on.TransformDirection(b.Back);
            bump.Low = b.Low;
            bump.High = b.High;
            bumps[i] = bump;
        }
    }

    /// Where this point of a held row lay on what he wore when he was measured.
    Vector3 Laid(int row, int column)
    {
        float at = column / (CapeCloth.Columns - 1f) * (Stitches - 1);
        int k = Mathf.Min((int)at, Stitches - 2);
        return Mathx.Lerp(Stitch(row * Stitches + k), Stitch(row * Stitches + k + 1), at - k);
    }

    /// Its middle goes with his chest, its ends also with his shoulders.
    Vector3 Stitch(int i)
    {
        float side = i % Stitches / (Stitches - 1f) * 2f - 1f;
        return Mathx.Lerp(chest.TransformPoint(fit.Yoke[i]), (side < 0f ? shoulderL : shoulderR).TransformPoint(fit.YokeOnShoulder[i]), CapeFit.OnShoulder(side));
    }
}
