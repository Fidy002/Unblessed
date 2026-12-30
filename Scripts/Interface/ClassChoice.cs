using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// All seven side by side, Scenes/ClassChoice.tscn. Each stands under Classes as a scene of its own, see ClassFigure. The one looked at stands out
/// from the others, the one he plays has crossed its arms and has embers at its feet. The buttons are up to ClassPage, which shows it in the menus;
/// started with "-- --classes" or by itself from the editor it brings its own.
public sealed partial class ClassChoice : Node3D
{
    const float Haze = 0.6f; // how far those he does not look at step back

    sealed class Place
    {
        public ClassFigure Figure;
        public Node3D Hips;
        public GeometryInstance3D[] Furs;
        public StandardMaterial3D Veil, Embers;
        public float Clear, Burns;
    }

    readonly List<Place> places = new();
    Camera3D eye;
    double now;
    int at;

    /// The one he looks at.
    public ClassFigure Seen => places[at].Figure;

    public override void _Ready()
    {
        eye = GetNode<Camera3D>("Camera");
        Color air = GetNode<WorldEnvironment>("Air").Environment.BackgroundColor;
        foreach (ClassFigure figure in GetNode("Classes").GetChildren().Cast<ClassFigure>())
        {
            var place = new Place
            {
                Figure = figure,
                Veil = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, AlbedoColor = air, CullMode = BaseMaterial3D.CullModeEnum.Disabled },
                Embers = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, AlbedoTexture = Soft, AlbedoColor = Palette.Ember.Dim(0f) }
            };
            MeshInstance3D[] all = figure.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>().ToArray();
            place.Furs = all.Where(m => m is FurCollar).ToArray(); // made of layers, which a veil would cover one by one
            foreach (MeshInstance3D mesh in all.Except(place.Furs)) mesh.MaterialOverlay = place.Veil;
            figure.GetNode<Skeleton3D>("Model/MannequinRig/Skeleton3D").AddChild(place.Hips = new BoneAttachment3D { BoneName = "pelvis" });
            // Where his shadow lies, a little wider.
            Transform3D ground = GetNode<Node3D>("Shadows/" + figure.Name).Transform;
            AddChild(new MeshInstance3D
            {
                Mesh = new PlaneMesh { Size = Vector2.One, Material = place.Embers }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Transform = new Transform3D(ground.Basis.Scaled(new Vector3(1.25f, 1f, 1.25f)), ground.Origin + Vector3.Up * 0.012f)
            });
            figure.Do(figure.Class == Classes.Chosen, 0.0, true);
            places.Add(place);
        }
        at = Mathf.Max(0, places.FindIndex(p => p.Figure.Class == Classes.Chosen));
        foreach (Place p in places) p.Clear = 1f;
        _Process(0);
        if (GetTree().CurrentScene != this && GetViewport() != GetTree().Root) return;
        // The whole window is his picture, and the lower part of it is covered: they stand higher.
        float wide = 2f * eye.Near * Mathf.Tan(Mathf.DegToRad(eye.Fov) * 0.5f);
        eye.SetFrustum(wide, new Vector2(0f, -wide * ClassPage.Low * 0.5f / 1920f), eye.Near, eye.Far);
        var over = new CanvasLayer();
        AddChild(over);
        over.AddChild(new ClassPage(this));
    }

    /// Bright in the middle and gone at the edge.
    static GradientTexture2D Soft => new()
    {
        Width = 128, Height = 128, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(1f, 0.5f),
        Gradient = new Gradient { Offsets = new[] { 0f, 0.5f, 1f }, Colors = new[] { Colors.White, Colors.White.Dim(0.45f), Colors.White.Dim(0f) } }
    };

    /// To the left or right.
    public void Step(int by) => at = (at + by + places.Count) % places.Count;

    /// Whoever is nearest to this point of the picture. True if that is another one than before.
    public bool Point(Vector2 on)
    {
        int before = at;
        at = Enumerable.Range(0, places.Count).MinBy(i => eye.UnprojectPosition(places[i].Hips.GlobalPosition).DistanceSquaredTo(on));
        return at != before;
    }

    /// From now on he plays this one.
    public void Take()
    {
        Classes.Choose(Seen.Class);
        places[at].Burns = 2f; // flares up and settles
    }

    public override void _Process(double delta)
    {
        float dt = Clock.Real;
        now += dt;
        for (int i = 0; i < places.Count; i++)
        {
            Place p = places[i];
            bool his = p.Figure.Class == Classes.Chosen;
            p.Clear = Mathf.MoveToward(p.Clear, i == at ? 1f : 0f, dt * 5f);
            p.Burns = Mathf.MoveToward(p.Burns, his ? 1f : 0f, dt * 2.5f);
            p.Veil.AlbedoColor = p.Veil.AlbedoColor with { A = Haze * (1f - Mathx.Smooth(0f, 1f, p.Clear)) };
            foreach (GeometryInstance3D fur in p.Furs) fur.SetInstanceShaderParameter("veil", p.Veil.AlbedoColor);
            p.Embers.AlbedoColor = Palette.Ember.Dim(Mathf.Min(1f, p.Burns * 0.6f));
            p.Figure.Do(his, now);
            p.Figure.Step(dt, p.Clear > 0f || (Engine.GetProcessFrames() + (ulong)i) % 3 == 0); // behind the haze nobody sees the difference
        }
    }
}
