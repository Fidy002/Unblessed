using System.Linq;
using Godot;

namespace Unblessed;

/// A weapon by itself, across the picture from its point at the upper left to its grip at the lower right. In admin mode the white one.
public sealed partial class WeaponPicture : TextureRect
{
    const float Lens = 24f, Tilt = 45f; // degrees

    SubViewport film;
    Camera3D eye;
    Node3D hangs;
    WeaponType shown;

    public override void _Ready()
    {
        ExpandMode = ExpandModeEnum.IgnoreSize;
        MouseFilter = MouseFilterEnum.Ignore;
        Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://Art/Shaders/picture.gdshader") };
        AddChild(film = new SubViewport { OwnWorld3D = true, TransparentBg = true, Msaa3D = Viewport.Msaa.Msaa4X, RenderTargetUpdateMode = SubViewport.UpdateMode.Always });
        film.AddChild(eye = new Camera3D
        {
            Fov = Lens, Near = 0.1f, Far = 30f,
            Environment = new Environment { BackgroundMode = Environment.BGMode.ClearColor, AmbientLightSource = Environment.AmbientSource.Color, AmbientLightColor = new Color(0.72f, 0.72f, 0.8f), AmbientLightEnergy = 0.6f }
        });
        film.AddChild(new DirectionalLight3D { Rotation = new Vector3(-0.8f, 0.7f, 0f), LightEnergy = 1.5f, LightColor = new Color(1f, 0.93f, 0.84f) });
        film.AddChild(new DirectionalLight3D { Rotation = new Vector3(0.3f, -1.1f, 0f), LightEnergy = 0.6f, LightColor = new Color(0.7f, 0.78f, 1f) });
    }

    public void Show(WeaponType type)
    {
        if (type == shown || type == null) return;
        shown = type;
        hangs?.Free();
        film.AddChild(hangs = new Node3D());
        Node3D Part(PackedScene scene, Node3D on)
        {
            Node3D part = Classes.Dolls ? Dummies.Of(scene) : scene.Instantiate<Node3D>();
            on.AddChild(part);
            return part;
        }
        var weapon = new Node3D();
        hangs.AddChild(weapon);
        Node3D body = Part(type.Model, weapon);
        // Along +Z from the grip to the point, or across the hand like a bow. Its broad side towards the eye.
        Vector3 size = Around(body).Size;
        Basis up = size.Y > size.Z ? new Basis(Vector3.Up, -Mathf.Pi * 0.5f) : new Basis(Vector3.Right, -Mathf.Pi * 0.5f);
        weapon.Basis = new Basis(Vector3.Back, Mathf.DegToRad(Tilt)) * up;
        if (type.Top != type.Bottom)
        {
            Vector3 way = type.Top - type.Bottom;
            weapon.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = type.String * 0.5f, BottomRadius = type.String * 0.5f, Height = way.Length(), RadialSegments = 6, Rings = 1, Material = GD.Load<Material>("res://Art/Weapons/Gut.tres") },
                Transform = new Transform3D(new Basis(new Quaternion(Vector3.Up, way.Normalized())), (type.Top + type.Bottom) * 0.5f)
            });
        }
        if (type.Ball != null) Hang(type, weapon.Basis * type.Eye, Part);
        if (type.Hands == Hands.Pair)
        {
            // Both blades, one across the other.
            var second = new Node3D { Basis = new Basis(Vector3.Back, -Mathf.DegToRad(Tilt)) * up };
            hangs.AddChild(second);
            Part(type.OffHand, second);
            Vector3 middle = Vector3.Back * (type.Tip * 0.5f);
            weapon.Position = -(weapon.Basis * middle);
            second.Position = -(second.Basis * middle) + Vector3.Forward * 0.03f;
        }
        else if (type.OffHand != null)
        {
            Node3D shield = Part(type.OffHand, hangs);
            shield.Basis = new Basis(Vector3.Right, Mathf.Pi * 0.5f); // its boss to the eye
            shield.Position = new Vector3(-0.1f, 0.24f, -0.3f);
        }
        Aabb whole = Around(hangs);
        float far = Mathf.Max(whole.Size.Y, whole.Size.X * 0.7f) * 0.54f / Mathf.Tan(Mathf.DegToRad(Lens) * 0.5f);
        eye.Position = whole.GetCenter() + Vector3.Back * (far + whole.Size.Z * 0.5f);
    }

    /// The chain straight down from its eye, and the ball on it.
    void Hang(WeaponType type, Vector3 from, System.Func<PackedScene, Node3D, Node3D> part)
    {
        const int links = 10;
        for (int i = 0; i < links; i++)
        {
            var place = new Node3D { Position = from + Vector3.Down * (type.Chain * (i + 0.5f) / links) };
            hangs.AddChild(place);
            Node3D link = part(type.Link, place);
            Aabb box = Around(link);
            Vector3 size = box.Size;
            Vector3 axis = size.X >= size.Y && size.X >= size.Z ? Vector3.Right : size.Y >= size.Z ? Vector3.Up : Vector3.Back;
            place.Basis = new Basis(Vector3.Up, i % 2 * Mathf.Pi * 0.5f + 0.4f) * new Basis(new Quaternion(axis, Vector3.Down)).Scaled(Vector3.One * (type.Chain / links * 1.35f / size[(int)size.MaxAxisIndex()]));
        }
        var ball = new Node3D { Position = from + Vector3.Down * (type.Chain + type.Drop), Basis = new Basis(Vector3.Right, -Mathf.Pi * 0.5f) };
        hangs.AddChild(ball);
        Node3D look = part(type.Ball, ball);
        look.Position -= Around(look).GetCenter();
    }

    /// The box around all of it, as whatever it hangs on sees it.
    static Aabb Around(Node3D thing)
    {
        Transform3D back = thing.GetParent() is Node3D on ? on.GlobalTransform.AffineInverse() : Transform3D.Identity;
        return thing.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>().Append(thing as MeshInstance3D).Where(m => m?.Mesh != null)
            .Select(m => back * m.GlobalTransform * m.Mesh.GetAabb()).Aggregate((a, b) => a.Merge(b));
    }

    public override void _Process(double delta) => this.Film(film);
}
