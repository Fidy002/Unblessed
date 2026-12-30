using System;
using Godot;

namespace Unblessed;

/// Draws every circle that warns of an attack on an area, what it leaves, and the waves that run over the ground.
/// All of them together are two draw calls. How they look: Art/Shaders/omen*. When and where: Hazards and Shock.
public sealed partial class Omens : Node3D
{
    /// At so many places around its edge a circle knows how high the ground is. The shaders know this number as well.
    public const int Around = 32;
    const int Most = 256, Steps = 64, Texels = 6 + Around / 4, Numbers = Texels * 4;

    public enum Kind { Sign, Scar, Wave, Lane }

    /// The same as in omen.gdshaderinc.
    public struct Mark
    {
        internal Vector4 Place, Time, Core, Rim, Look, Size;

        /// reach: metres. Nothing is drawn beyond it. seed: 0 to 1, no two should look the same.
        public Mark(Kind kind, Vector3 at, float reach, in ElementLook its, float seed, float strength = 1f)
        {
            Place = new Vector4(at.X, at.Y, at.Z, reach);
            Time = new Vector4(0f, 0f, seed * Mathf.Tau, (float)kind);
            Core = new Vector4(its.Core.R, its.Core.G, its.Core.B, strength);
            Rim = new Vector4(its.Rim.R, its.Rim.G, its.Rim.B, seed);
            Look = new Vector4(its.Cracks, its.Veins, its.Runes, its.Flicker);
            Size = new Vector4(reach, 1f, its.Fringe, 0.55f);
        }

        /// How far the fuse has burnt, or how long ago it burst. Both 0 to 1.
        public Mark When(float share, float gone) { Time.X = share; Time.Y = gone; return this; }
        public Mark Fringe(float metres) { Size.Z = metres; return this; }
        public Mark Front(float metres, float behind) { Size.X = metres; Size.Y = behind; return this; }

        /// A way over the ground instead of a circle. half: metres from its middle to its edge. bow: how far what flies there swings out to both sides.
        public Mark Along(Vector3 way, float half, float bow)
        {
            Time.Z = Mathf.Atan2(way.X, way.Z);
            Size.X = half;
            Size.Y = bow;
            return this;
        }
    }

    static Omens shared;
    static Omens Here => IsInstanceValid(shared) ? shared : shared = Stage.Add(new Omens());

    readonly float[] told = new float[Most * Numbers];
    readonly byte[] bytes = new byte[Most * Numbers * sizeof(float)];
    MultiMesh ground, fringe;
    Image image;
    ImageTexture marks;
    int count;

    public override void _Ready()
    {
        ProcessPriority = 1100; // after everybody has shown what there is
        image = Image.CreateEmpty(Texels, Most, false, Image.Format.Rgbaf);
        marks = ImageTexture.CreateFromImage(image);
        ground = Drawn(new BoxMesh(), "omen_ground", -20);
        fringe = Drawn(Tube(), "omen_fringe", -10);
    }

    MultiMesh Drawn(Mesh mesh, string shader, int order)
    {
        var look = new ShaderMaterial { Shader = GD.Load<Shader>("res://Art/Shaders/" + shader + ".gdshader"), RenderPriority = order };
        look.SetShaderParameter("marks", marks);
        look.SetShaderParameter("pattern", Stage.Texture<Texture2D>("OmenPattern"));
        if (order == -20) look.SetShaderParameter("runes", Stage.Texture<Texture2D>("OmenRunes"));
        var all = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh, InstanceCount = Most, VisibleInstanceCount = 0 };
        for (int i = 0; i < Most; i++) all.SetInstanceTransform(i, Transform3D.Identity); // the shaders put them in their places
        AddChild(new MultiMeshInstance3D { Multimesh = all, MaterialOverride = look, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, CustomAabb = new Aabb(Vector3.One * -2000f, Vector3.One * 4000f) });
        return all;
    }

    /// For this picture only. rim: how high the ground is around its edge, see Feel.
    public static void Show(in Mark mark, float[] rim)
    {
        Omens me = Here;
        if (me.count == Most) return;
        Span<float> row = me.told.AsSpan(me.count++ * Numbers, Numbers);
        int n = 0;
        foreach (Vector4 v in stackalloc[] { mark.Place, mark.Time, mark.Core, mark.Rim, mark.Look, mark.Size }) { row[n++] = v.X; row[n++] = v.Y; row[n++] = v.Z; row[n++] = v.W; }
        rim.AsSpan(0, Around).CopyTo(row[n..]);
    }

    public override void _Process(double delta)
    {
        ground.VisibleInstanceCount = fringe.VisibleInstanceCount = count;
        if (count == 0) return;
        Buffer.BlockCopy(told, 0, bytes, 0, count * Numbers * sizeof(float));
        image.SetData(Texels, Most, false, Image.Format.Rgbaf, bytes);
        marks.Update(image);
        count = 0;
    }

    /// The height of the ground around a circle. every: it is measured at every so many places, and guessed in between.
    public static void Feel(Vector3 middle, float radius, float[] into, int every)
    {
        for (int i = 0; i < Around; i += every)
        {
            float angle = i * Mathf.Tau / Around;
            into[i] = Floor.Under(middle + new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * radius, 1.5f, 3f, out float high) ? high : middle.Y;
        }
        for (int i = 0; i < Around; i++)
            if (i % every != 0) into[i] = Mathf.Lerp(into[i - i % every], into[(i - i % every + every) % Around], i % every / (float)every);
    }

    /// The height of the ground along a way, from its beginning to its end.
    public static void Feel(Vector3 from, Vector3 way, float length, float[] into)
    {
        float last = from.Y;
        for (int i = 0; i < Around; i++)
        {
            Vector3 at = from + way * (length * i / (Around - 1f));
            at.Y = last; // it follows a slope
            if (Floor.Under(at, 1.5f, 4f, out float high)) last = high;
            into[i] = last;
        }
    }

    /// x: once around. y: from the ground up.
    static ArrayMesh Tube()
    {
        var at = new Vector3[(Steps + 1) * 2];
        var corners = new int[Steps * 6];
        for (int i = 0; i <= Steps; i++)
        {
            at[i * 2] = new Vector3(i / (float)Steps, 0f, 0f);
            at[i * 2 + 1] = new Vector3(i / (float)Steps, 1f, 0f);
            if (i == Steps) break;
            int a = i * 2, n = i * 6;
            corners[n] = a; corners[n + 1] = a + 1; corners[n + 2] = a + 2;
            corners[n + 3] = a + 2; corners[n + 4] = a + 1; corners[n + 5] = a + 3;
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = at;
        arrays[(int)Mesh.ArrayType.Index] = corners;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }
}
