using System;
using Godot;

namespace Unblessed;

/// The pelt over his cape: a closed ring around the neck, over both shoulders, chest and back. FurFit has measured how it lies on
/// what he wears. With every picture it goes along with his bones, is lifted wherever the cloth would come through, and
/// its hairs lag behind him a little. The fur shader draws them.
public sealed partial class FurCollar : MeshInstance3D
{
    [ExportGroup("Cut, in metres")]
    /// Length of the hairs.
    [Export] public float Hair = 0.06f;
    /// More are finer and cost more.
    [Export(PropertyHint.Range, "8,48")] public int Shells = 32;

    [ExportGroup("Feel")]
    /// How far his way blows the hairs back, as a share of their length at one metre per second.
    [Export] public float Blown = 0.05f;
    /// How quickly they swing, per second.
    [Export] public float Quick = 11f;
    /// 1: they come back without swinging on.
    [Export(PropertyHint.Range, "0,1")] public float Calm = 0.65f;

    const int Around = FurFit.Around, Along = FurFit.Along, Count = FurFit.Count;
    const float Clear = 0.007f, Reach = 0.04f, Most = 0.06f; // metres: above the cloth, how far one place of it lifts it, and how high at the most

    struct Root { public Vector3 At, Normal, Comb; public float Hair; }

    readonly Root[] roots = new Root[Count];
    readonly Vector3[] skin = new Vector3[Count], even = new Vector3[Count], normals = new Vector3[Count];
    readonly float[] lift = new float[Count], spread = new float[Count];
    readonly float[] told = new float[Count * 3 * 4];
    readonly byte[] bytes = new byte[Count * 3 * 16];
    Figure body;
    FurFit fit;
    Transform3D[] moved;
    Image picture;
    ImageTexture table;
    Vector3 bend, bending;
    readonly int[] clothHome = new int[CapeCloth.Sheet.Side];

    /// Where its skin is right now, as the cape sees it.
    public Vector3[] Places => skin;
    public Vector3[] Normals => normals;
    /// Blood in its hairs. Null: it never gets any.
    public BloodCoat Soaked { get; set; }
    /// Its own material.
    public ShaderMaterial Look { get { if (!owned) (owned, MaterialOverride) = (true, (Material)MaterialOverride.Duplicate()); return (ShaderMaterial)MaterialOverride; } }
    bool owned;

    /// He has something else on.
    public void Grow(Figure on, FurFit measured)
    {
        body = on;
        fit = measured;
        moved = new Transform3D[fit.Bones.Length];
        Weave();
    }

    /// The cloth has just been drawn. from: what its places are counted from. pace: of his shoulders, in metres per second. fresh: he was put here.
    public void Follow(CapeCloth cloth, Vector3 from, Vector3 pace, float dt, bool fresh)
    {
        Lay(cloth, from, fresh);
        Vector3 wanted = Mathx.Clamp(pace * -Blown, 0.55f);
        if (fresh) (bend, bending) = (Vector3.Zero, Vector3.Zero);
        for (float left = Mathf.Min(dt, 0.05f); left > 0f; left -= 1f / 120f)
        {
            float step = Mathf.Min(left, 1f / 120f);
            bending += ((wanted - bend) * (Quick * Quick) - bending * (2f * Calm * Quick)) * step;
            bend += bending * step;
        }
        bend = Mathx.Clamp(bend, 0.7f);

        // Three rows of a picture: where every root is, which way its skin looks and how much blood is there, which way it is combed.
        bool wet = Soaked is { Wet: true };
        for (int i = 0; i < Count; i++)
        {
            Put(i, roots[i].At, roots[i].Hair);
            Put(Count + i, roots[i].Normal, wet ? Soaked.Left(i) : 0f);
            Put(2 * Count + i, roots[i].Comb, 0f);
        }
        Buffer.BlockCopy(told, 0, bytes, 0, bytes.Length);
        if (picture == null)
        {
            picture = Image.CreateFromData(Count, 3, false, Image.Format.Rgbaf, bytes);
            table = ImageTexture.CreateFromImage(picture);
            Look.SetShaderParameter("roots", table);
        }
        else
        {
            picture.SetData(Count, 3, false, Image.Format.Rgbaf, bytes);
            table.Update(picture);
        }
        Look.SetShaderParameter("bend", bend);
    }

    static int Beside(int i, int by) => i / Around * Around + (i % Around + by + Around) % Around;

    void Lay(CapeCloth cloth, Vector3 from, bool fresh)
    {
        for (int b = 0; b < moved.Length; b++)
        {
            moved[b] = body.Joints[fit.Bones[b]].World * fit.Back[b];
            moved[b].Origin -= from;
        }
        for (int i = 0; i < Count; i++) skin[i] = Taken(fit.Places[i], fit.Shares, i);
        // Thick hide does not follow every small fold.
        for (int i = Around; i < Count - Around; i++)
            even[i] = skin[i] * 0.5f + (skin[Beside(i, -1)] + skin[Beside(i, 1)] + skin[i - Around] + skin[i + Around]) * 0.125f;
        Array.Copy(even, Around, skin, Around, Count - 2 * Around);

        // Where the cloth is above it, or almost, it lifts the pelt, and what is next to that place a little too.
        Face();
        if (fresh) Find(cloth.Points);
        Array.Clear(lift);
        for (int k = 0; k < clothHome.Length; k++) if (clothHome[k] > 0) Lift(cloth.Points[k], clothHome[k]);
        for (int round = 0; round < 3; round++)
        {
            for (int i = 0; i < Count; i++)
            {
                float around = (lift[Beside(i, -1)] + lift[Beside(i, 1)] + lift[i < Around ? i : i - Around] + lift[i >= Count - Around ? i : i + Around]) * 0.25f;
                spread[i] = Mathf.Max(lift[i], around);
            }
            Array.Copy(spread, lift, Count);
        }
        for (int i = 0; i < Count; i++) skin[i] += normals[i] * lift[i];
        Face();

        for (int i = 0; i < Count; i++)
        {
            int a = i / Around;
            Vector3 comb = (skin[a < Along - 1 ? i + Around : i] - skin[a > 0 ? i - Around : i]).Normalized();
            // Short where it touches neck and hood.
            roots[i] = new Root { At = skin[i], Normal = normals[i], Comb = comb, Hair = Hair * Mathx.Lerp(0.3f, 1f, a / 5f) };
        }
    }

    Vector3 Taken(Vector3 p, float[] shares, int i)
    {
        Vector3 sum = Vector3.Zero;
        for (int b = 0; b < moved.Length; b++)
        {
            float share = shares[i * moved.Length + b];
            if (share > 0.001f) sum += moved[b] * p * share;
        }
        return sum;
    }

    void Face()
    {
        for (int i = 0; i < Count; i++)
        {
            Vector3 across = skin[Beside(i, 1)] - skin[Beside(i, -1)], down = skin[i >= Count - Around ? i : i + Around] - skin[i < Around ? i : i - Around];
            normals[i] = Mathx.Cross(down, across).Normalized();
        }
    }

    void Lift(Vector3 p, int home)
    {
        for (int r = -1; r <= 1; r++)
            for (int c = -1; c <= 1; c++)
            {
                int i = Beside(home, c) + r * Around;
                if (i < 0 || i >= Count) continue;
                Vector3 off = p - skin[i];
                float high = off.Dot(normals[i]), need = high + Clear;
                if (need <= lift[i] || need > Most) continue;
                float share = 1f - (off.LengthSquared() - high * high) / (Reach * Reach);
                if (share > 0f) lift[i] = Mathf.Max(lift[i], need * Mathf.Min(1f, share * 1.6f));
            }
    }

    /// Next to which place of the pelt the cloth lies.
    void Find(Vector3[] points)
    {
        for (int k = 0; k < clothHome.Length; k++)
        {
            float near = 0.06f * 0.06f;
            clothHome[k] = 0;
            for (int i = Around; i < Count - Around; i++)
            {
                float sq = skin[i].DistanceSquaredTo(points[k]);
                if (sq < near) { near = sq; clothHome[k] = i; }
            }
        }
    }

    void Put(int pixel, Vector3 v, float w)
    {
        told[pixel * 4] = v.X; told[pixel * 4 + 1] = v.Y; told[pixel * 4 + 2] = v.Z; told[pixel * 4 + 3] = w;
    }

    /// The same net many times over, the highest first: what it hides need not be drawn. Where a point lies the shader looks up.
    void Weave()
    {
        const int wide = Around + 1, count = wide * Along; // the last column is the first one again, one round of hair further on
        const float tile = 0.2f; // as in the shader
        var uv = new Vector2[count * Shells];
        var layer = new Vector2[count * Shells];
        var corners = new int[Around * (Along - 1) * 6 * Shells];
        int k = 0;
        for (int l = 0; l < Shells; l++)
        {
            float high = 1f - l / (Shells - 1f);
            int from = l * count;
            for (int a = 0; a < Along; a++)
                for (int c = 0; c < wide; c++)
                {
                    int i = from + a * wide + c;
                    uv[i] = new Vector2(c * FurFit.Turns / (float)Around, fit.Tiles[a]) * tile;
                    layer[i] = new Vector2(a * Around + c % Around, high);
                }
            for (int a = 0; a < Along - 1; a++)
                for (int c = 0; c < Around; c++)
                {
                    int i = from + a * wide + c;
                    corners[k++] = i; corners[k++] = i + wide; corners[k++] = i + 1;
                    corners[k++] = i + 1; corners[k++] = i + wide; corners[k++] = i + wide + 1;
                }
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = new Vector3[count * Shells];
        arrays[(int)Mesh.ArrayType.TexUV] = uv;
        arrays[(int)Mesh.ArrayType.TexUV2] = layer;
        arrays[(int)Mesh.ArrayType.Index] = corners;
        var mesh = new ArrayMesh();
        mesh.Fill(arrays);
        mesh.CustomAabb = new Aabb(Vector3.One * -0.9f, Vector3.One * 1.8f);
        Mesh = mesh;
    }
}
