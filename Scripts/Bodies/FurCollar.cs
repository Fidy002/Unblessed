using System;
using Godot;

namespace Unblessed;

/// The pelt over the upper edge of the cape, from shoulder to shoulder. It is laid on the cloth anew with every picture, so it
/// sits wherever the cape sits and moves with it; its hairs lag behind him a little. The fur shader draws them.
public sealed partial class FurCollar : MeshInstance3D
{
    [ExportGroup("Cut, in metres")]
    /// How far it reaches down his back.
    [Export] public float Wide = 0.17f;
    /// How thick it is rolled over the edge.
    [Export] public float Roll = 0.026f;
    /// How far it hangs over at the shoulders.
    [Export] public float Over = 0.035f;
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

    const int Ends = 3, Across = CapeCloth.Sheet.Wide + 2 * Ends, Round = 5, Down = 9, Along = Round + Down, Count = Across * Along;

    struct Root { public Vector3 At, Normal, Comb; public float Hair; }

    readonly Root[] roots = new Root[Count];
    readonly Vector3[] skin = new Vector3[Count], even = new Vector3[Count];
    readonly float[] told = new float[Count * 3 * 4];
    readonly byte[] bytes = new byte[Count * 3 * 16];
    Image picture;
    ImageTexture table;
    Vector3 bend, bending;
    float rowsPerMetre;
    bool woven;

    /// length: of the cape, from collar to hem.
    public void Grow(float length) => rowsPerMetre = (CapeCloth.Sheet.High - 1) / length;

    /// The cloth has just been drawn. pace: of his shoulders, in metres per second. fresh: he was put here.
    public void Follow(CapeCloth cloth, Vector3 pace, float dt, bool fresh)
    {
        new Pelt { Sheet = cloth.Points, Normals = cloth.Normals, Skin = skin, Even = even, Roots = roots, Rows = Wide * rowsPerMetre, Roll = Roll, Over = Over, Hair = Hair }.Execute();
        Vector3 wanted = Mathx.Clamp(pace * -Blown, 0.55f);
        if (fresh) (bend, bending) = (Vector3.Zero, Vector3.Zero);
        for (float left = Mathf.Min(dt, 0.05f); left > 0f; left -= 1f / 120f)
        {
            float step = Mathf.Min(left, 1f / 120f);
            bending += ((wanted - bend) * (Quick * Quick) - bending * (2f * Calm * Quick)) * step;
            bend += bending * step;
        }
        bend = Mathx.Clamp(bend, 0.7f);

        // Three rows of a picture: where every root is, which way its skin looks, which way it is combed.
        for (int i = 0; i < Count; i++)
        {
            Put(i, roots[i].At, roots[i].Hair);
            Put(Count + i, roots[i].Normal, 0f);
            Put(2 * Count + i, roots[i].Comb, 0f);
        }
        Buffer.BlockCopy(told, 0, bytes, 0, bytes.Length);
        if (picture == null)
        {
            picture = Image.CreateFromData(Count, 3, false, Image.Format.Rgbaf, bytes);
            table = ImageTexture.CreateFromImage(picture);
        }
        else
        {
            picture.SetData(Count, 3, false, Image.Format.Rgbaf, bytes);
            table.Update(picture);
        }
        if (!woven) Weave();
        ((ShaderMaterial)MaterialOverride).SetShaderParameter("bend", bend);
    }

    void Put(int pixel, Vector3 v, float w)
    {
        told[pixel * 4] = v.X; told[pixel * 4 + 1] = v.Y; told[pixel * 4 + 2] = v.Z; told[pixel * 4 + 3] = w;
    }

    /// The same net many times over, the highest first: what it hides need not be drawn. Where a point lies the shader looks up.
    void Weave()
    {
        woven = true;
        var uv = new Vector2[Count * Shells];
        var layer = new Vector2[Count * Shells];
        for (int a = 0; a < Along; a++)
            for (int c = 0; c < Across; c++)
            {
                int i = a * Across + c;
                uv[i].X = c == 0 ? 0f : uv[i - 1].X + skin[Mid(c - 1)].DistanceTo(skin[Mid(c)]);
                uv[i].Y = a == 0 ? 0f : uv[i - Across].Y + skin[(a - 1) * Across + Across / 2].DistanceTo(skin[a * Across + Across / 2]);
            }
        var corners = new int[(Across - 1) * (Along - 1) * 6 * Shells];
        int k = 0;
        for (int l = 0; l < Shells; l++)
        {
            float high = 1f - l / (Shells - 1f);
            int from = l * Count;
            for (int i = 0; i < Count; i++)
            {
                uv[from + i] = uv[i];
                layer[from + i] = new Vector2(i, high);
            }
            for (int a = 0; a < Along - 1; a++)
                for (int c = 0; c < Across - 1; c++)
                {
                    int i = from + a * Across + c;
                    corners[k++] = i; corners[k++] = i + 1; corners[k++] = i + Across;
                    corners[k++] = i + 1; corners[k++] = i + Across + 1; corners[k++] = i + Across;
                }
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = new Vector3[Count * Shells];
        arrays[(int)Mesh.ArrayType.TexUV] = uv;
        arrays[(int)Mesh.ArrayType.TexUV2] = layer;
        arrays[(int)Mesh.ArrayType.Index] = corners;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        mesh.CustomAabb = new Aabb(Vector3.One * -0.8f, Vector3.One * 1.6f);
        Mesh = mesh;
        MaterialOverride = (Material)MaterialOverride.Duplicate();
        ((ShaderMaterial)MaterialOverride).SetShaderParameter("roots", table);

        static int Mid(int c) => (Round + 2) * Across + c;
    }

    /// From the inner side over the edge of the collar and down the back, at both ends rounded off over the shoulders.
    struct Pelt
    {
        const int Wide = CapeCloth.Sheet.Wide;
        public Vector3[] Sheet, Normals;
        public Vector3[] Skin, Even;
        public Root[] Roots;
        public float Rows, Roll, Over, Hair;

        public void Execute()
        {
            for (int c = 0; c < Wide; c++)
            {
                float side = Mathf.Abs(c / (Wide - 1f) * 2f - 1f);
                // Its lower edge is not cut straight, and it gets narrower towards the shoulders.
                float rows = Rows * (1f - 0.22f * side * side + 0.07f * Mathf.Sin(c * 0.55f) + 0.05f * Mathf.Sin(c * 1.27f + 1f));
                Vector3 top = Sheet[c], n = Normals[c], up = (Sheet[c] - Sheet[2 * Wide + c]).Normalized();
                Vector3 middle = top - n * (Roll * 0.45f);
                for (int a = 0; a < Round; a++)
                {
                    float turn = Mathx.Lerp(2.7f, 0.35f, a / (Round - 1f));
                    Skin[a * Across + Ends + c] = middle + (n * Mathf.Cos(turn) + up * Mathf.Sin(turn)) * Roll;
                }
                for (int d = 0; d < Down; d++)
                {
                    float t = (d + 0.4f) / (Down - 0.6f), at = t * rows;
                    int r = (int)at;
                    Vector3 place = Mathx.Lerp(Sheet[r * Wide + c], Sheet[(r + 1) * Wide + c], at - r), out_ = Mathx.Lerp(Normals[r * Wide + c], Normals[(r + 1) * Wide + c], at - r).Normalized();
                    Skin[(Round + d) * Across + Ends + c] = place + out_ * (Mathx.Lerp(Roll * 0.55f, 0.004f, t * t) + 0.3f * Roll * Mathf.Sin(t * Mathf.Pi));
                }
            }
            // Thick hide does not follow every small fold of the cloth.
            for (int round = 0; round < 3; round++)
            {
                for (int a = 0; a < Along; a++)
                    for (int c = Ends; c < Across - Ends; c++)
                    {
                        int i = a * Across + c;
                        Even[i] = c == Ends || c == Across - Ends - 1 ? Skin[i] : (Skin[i - 1] + Skin[i] * 2f + Skin[i + 1]) * 0.25f;
                    }
                for (int a = 0; a < Along; a++)
                    for (int c = Ends; c < Across - Ends; c++) Skin[a * Across + c] = Even[a * Across + c];
            }
            for (int a = 0; a < Along; a++) { End(a, Ends, -1); End(a, Across - Ends - 1, 1); }

            for (int a = 0; a < Along; a++)
                for (int c = 0; c < Across; c++)
                {
                    int i = a * Across + c;
                    Vector3 across = Skin[c < Across - 1 ? i + 1 : i] - Skin[c > 0 ? i - 1 : i], down = Skin[a < Along - 1 ? i + Across : i] - Skin[a > 0 ? i - Across : i];
                    Vector3 n = Mathx.Cross(across, down).Normalized();
                    float side = c / (Across - 1f) * 2f - 1f;
                    // Combed down his back and, further out, over his shoulders. Short where it touches neck and hood.
                    Vector3 comb = (down.Normalized() + across.Normalized() * (0.55f * side * side * side)).Normalized();
                    float inner = Mathx.Clamp01(a / (Round - 1f)), edge = Mathx.Clamp01((Along - 1 - a) / 2f);
                    Roots[i] = new Root { At = Skin[i], Normal = n, Comb = comb, Hair = Hair * Mathx.Lerp(0.45f, 1f, inner) * Mathx.Lerp(0.8f, 1f, edge) };
                }
        }

        void End(int a, int from, int way)
        {
            int i = a * Across + from;
            Vector3 last = Skin[i], out_ = (last - Skin[i - 2 * way]).Normalized(), down = Skin[(a < Along - 1 ? a + 1 : a) * Across + from] - Skin[(a > 0 ? a - 1 : a) * Across + from];
            Vector3 n = way * Mathx.Cross(out_, down).Normalized();
            for (int k = 1; k <= Ends; k++)
            {
                float turn = k * 0.5f * Mathf.Pi / Ends;
                Skin[i + k * way] = last + out_ * (Over * Mathf.Sin(turn)) - n * (Over * 0.8f * (1f - Mathf.Cos(turn)));
            }
        }
    }
}
