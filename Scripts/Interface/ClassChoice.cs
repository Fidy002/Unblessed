using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// All seven side by side, Scenes/ClassChoice.tscn. Each stands under Classes as a scene of its own, see ClassFigure. The one looked at stands
/// in a light from above that lies on the ground around it, the one he plays has crossed its arms. The buttons are up to ClassPage, which shows it in the menus;
/// started with "-- --classes" or by itself from the editor it brings its own.
public sealed partial class ClassChoice : Node3D
{
    const float High = 4f, Shines = 5.5f, Glows = 1.6f; // metres up to where the light comes from; how strong it is, and that from the ground

    sealed class Place
    {
        public ClassFigure Figure;
        public Node3D Hips;
        public ShaderMaterial Pool, Shaft;
        public SpotLight3D Lamp;
        public OmniLight3D Ground;
        public float Lit, Flares; // 0 to 1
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
        foreach (ClassFigure figure in GetNode("Classes").GetChildren().Cast<ClassFigure>())
        {
            var place = new Place { Figure = figure, Pool = Light("pool"), Shaft = Light("shaft") };
            figure.GetNode<Skeleton3D>("Model/MannequinRig/Skeleton3D").AddChild(place.Hips = new BoneAttachment3D { BoneName = "pelvis" });
            // Where his shadow lies, and wider.
            Transform3D ground = GetNode<Node3D>("Shadows/" + figure.Name).Transform;
            AddChild(new MeshInstance3D
            {
                Mesh = new PlaneMesh { Size = Vector2.One, Material = place.Pool }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Transform = new Transform3D(ground.Basis.Scaled(new Vector3(1.7f, 1f, 2.8f)), ground.Origin + Vector3.Up * 0.012f)
            });
            AddChild(new MeshInstance3D
            {
                Mesh = new QuadMesh { Size = new Vector2(2.1f, High), Material = place.Shaft }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Position = new Vector3(ground.Origin.X, High * 0.5f, ground.Origin.Z - 0.9f)
            });
            // The lamp itself shines on nobody else.
            uint his = 1u << (10 + places.Count);
            foreach (VisualInstance3D part in figure.FindChildren("*", "VisualInstance3D", true, false).Cast<VisualInstance3D>()) part.Layers |= his;
            AddChild(place.Lamp = new SpotLight3D { SpotRange = 7f, SpotAngle = 32f, SpotAngleAttenuation = 0.6f, LightColor = new Color(1f, 0.9f, 0.74f), LightCullMask = his, ShadowEnabled = true });
            AddChild(place.Ground = new OmniLight3D { Position = new Vector3(ground.Origin.X, 0.2f, ground.Origin.Z + 0.9f), OmniRange = 1.7f, LightColor = new Color(1f, 0.55f, 0.25f), LightCullMask = his });
            place.Lamp.LookAtFromPosition(new Vector3(ground.Origin.X, 4.3f, ground.Origin.Z + 1.7f), new Vector3(ground.Origin.X, 0.9f, ground.Origin.Z), Vector3.Up);
            figure.Do(figure.Class == Classes.Chosen, 0.0, true);
            places.Add(place);
        }
        at = Mathf.Max(0, places.FindIndex(p => p.Figure.Class == Classes.Chosen));
        places[at].Lit = 1f;
        _Process(0);
        if (GetTree().CurrentScene != this && GetViewport() != GetTree().Root) return;
        // The whole window is his picture, and the lower part of it is covered: they stand higher.
        float wide = 2f * eye.Near * Mathf.Tan(Mathf.DegToRad(eye.Fov) * 0.5f);
        eye.SetFrustum(wide, new Vector2(0f, -wide * ClassPage.Low * 0.5f / 1920f), eye.Near, eye.Far);
        var over = new CanvasLayer();
        AddChild(over);
        over.AddChild(new ClassPage(this));
    }

    static ShaderMaterial Light(string which) => new() { Shader = GD.Load<Shader>($"res://Art/Shaders/{which}.gdshader") };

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
        places[at].Flares = 1f;
    }

    public override void _Process(double delta)
    {
        float dt = Clock.Real;
        now += dt;
        for (int i = 0; i < places.Count; i++)
        {
            Place p = places[i];
            p.Lit = Mathf.MoveToward(p.Lit, i == at ? 1f : 0f, dt * 5f);
            p.Flares = Mathf.MoveToward(p.Flares, 0f, dt * 1.6f);
            float lit = Mathx.Smooth(0f, 1f, p.Lit), more = p.Flares * p.Flares;
            p.Pool.SetShaderParameter("share", Mathf.Min(1f, lit * (0.85f + 0.15f * more)));
            p.Shaft.SetShaderParameter("share", lit * (0.85f + 0.15f * more));
            p.Lamp.LightEnergy = (Classes.Dolls ? 0.4f : 1f) * Shines * lit * (1f + 0.5f * more); // white takes less of it
            p.Ground.LightEnergy = (Classes.Dolls ? 0.2f : 1f) * Glows * lit * (1f + 0.5f * more);
            p.Lamp.Visible = p.Ground.Visible = lit > 0f;
            p.Figure.Do(p.Figure.Class == Classes.Chosen, now);
            p.Figure.Step(dt, i == at || (Engine.GetProcessFrames() + (ulong)i) % 2 == 0); // the cloaks of the others move in every second picture
        }
        bool back = places.Exists(p => p.Figure.Gave);
        foreach (Place p in places) p.Figure.Has(back);
    }
}
