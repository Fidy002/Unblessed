using System;
using Godot;

namespace Unblessed;

/// Draws what an attack makes of the ground: where something is going to burst out of it, what that leaves, where a wave has run through
/// and where an attack runs along. All of it together is one draw call. How it looks: Art/Shaders/omen*, the pictures of
/// Tools/build_grounds.py, and Data/Grounds for how it comes and goes. When and where: Hazards and Shock.
public sealed partial class Omens : Node3D
{
    /// At so many places around its edge a mark knows how high the ground is. The shaders know this number as well.
    public const int Around = 32;
    const int Most = 256, Steps = 64, Texels = 4 + Around / 4, Numbers = Texels * 4;

    /// The names of the files in Data/Grounds too.
    public enum Kind { Sign, Burst, Wave, Path }

    /// The same as in omen.gdshaderinc.
    public struct Mark
    {
        internal Vector4 Place, Time, Tint, Size;

        /// reach: metres. now: how far the fuse has burnt, 0 to 1; or seconds since it burst; or metres its front has run, and goes on running
        /// until all of it is gone. seed: 0 to 1, no two should look the same.
        public Mark(Kind kind, Vector3 at, float reach, float now, in ElementLook its, float seed)
        {
            Place = new Vector4(at.X, at.Y, at.Z, reach);
            Time = new Vector4(now, 1f, 0f, (float)kind);
            Tint = new Vector4(its.Rim.R, its.Rim.G, its.Rim.B, seed);
            Size = new Vector4(0f, its.Ground, 1f, 0f);
        }

        /// speed: metres per second.
        public Mark Running(float speed) { Time.Y = speed; return this; }

        /// Along a line that begins there instead of all around. half: metres from its middle to its edge.
        public Mark Along(Vector3 way, float half) { Time.Z = Mathf.Atan2(way.X, way.Z); Size.X = half; return this; }
    }

    static GroundCourse Course(Kind kind) => Kept.File<GroundCourse>($"res://Data/Grounds/{kind}.tres");
    /// Seconds until nothing of it is left at a place it has reached.
    public static float Lasts(Kind kind) => Course(kind).Seconds;

    static Omens shared;
    static Omens Here => IsInstanceValid(shared) ? shared : shared = Stage.Add(new Omens());

    readonly float[] told = new float[Most * Numbers];
    readonly byte[] bytes = new byte[Most * Numbers * sizeof(float)];
    MultiMesh ground;
    Image image;
    ImageTexture marks;
    int count;

    public override void _Ready()
    {
        ProcessPriority = 1100; // after everybody has shown what there is
        image = Image.CreateEmpty(Texels, Most, false, Image.Format.Rgbaf);
        marks = ImageTexture.CreateFromImage(image);
        Image courses = Image.CreateEmpty(Steps, 4, false, Image.Format.Rgbaf);
        var lasts = new Vector4();
        foreach (Kind kind in Enum.GetValues<Kind>())
        {
            GroundCourse course = Course(kind);
            lasts[(int)kind] = course.Seconds;
            for (int i = 0; i < Steps; i++) courses.SetPixel(i, (int)kind, course.At(i / (Steps - 1f)));
        }
        var look = new ShaderMaterial { Shader = GD.Load<Shader>("res://Art/Shaders/omen_ground.gdshader"), RenderPriority = -20 };
        look.SetShaderParameter("marks", marks);
        look.SetShaderParameter("course", ImageTexture.CreateFromImage(courses));
        look.SetShaderParameter("lasts", lasts);
        look.SetShaderParameter("pattern", Stage.Texture<Texture2D>("OmenPattern"));
        look.SetShaderParameter("colours", Stage.Texture<Texture2DArray>("Grounds_Color"));
        look.SetShaderParameter("slopes", Stage.Texture<Texture2DArray>("Grounds_Normal"));
        ground = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = new BoxMesh(), InstanceCount = Most, VisibleInstanceCount = 0 };
        for (int i = 0; i < Most; i++) ground.SetInstanceTransform(i, Transform3D.Identity); // the shader puts them in their places
        AddChild(new MultiMeshInstance3D { Multimesh = ground, MaterialOverride = look, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, CustomAabb = new Aabb(Vector3.One * -2000f, Vector3.One * 4000f) });
    }

    /// For this picture only. rim: how high the ground is around its edge, see Feel.
    public static void Show(in Mark mark, float[] rim)
    {
        Omens me = Here;
        if (me.count == Most) return;
        Span<float> row = me.told.AsSpan(me.count++ * Numbers, Numbers);
        int n = 0;
        foreach (Vector4 v in stackalloc[] { mark.Place, mark.Time, mark.Tint, mark.Size }) { row[n++] = v.X; row[n++] = v.Y; row[n++] = v.Z; row[n++] = v.W; }
        rim.AsSpan(0, Around).CopyTo(row[n..]);
    }

    public override void _Process(double delta)
    {
        ground.VisibleInstanceCount = count;
        if (count == 0) return;
        Buffer.BlockCopy(told, 0, bytes, 0, count * Numbers * sizeof(float));
        image.SetData(Texels, Most, false, Image.Format.Rgbaf, bytes);
        marks.Update(image);
        count = 0;
    }

    /// The height of the ground around a place, or of the snow on it. every: it is measured at every so many places, and guessed in between.
    public static void Feel(Vector3 middle, float radius, float[] into, int every)
    {
        for (int i = 0; i < Around; i += every)
        {
            float angle = i * Mathf.Tau / Around;
            Vector3 at = middle + new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * radius;
            into[i] = Floor.Under(at, 1.5f, 3f, out float high) ? high + Snow.Depth(at with { Y = high }) : middle.Y;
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
            into[i] = last + Snow.Depth(at with { Y = last });
        }
    }
}
