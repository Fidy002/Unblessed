using Godot;

namespace Unblessed;

/// A piece as he will wear it, slowly turning in a small world of its own, filmed onto a picture.
public sealed partial class PieceFilm : TextureRect
{
    const float Lens = 28f, Turning = 40f; // degrees; degrees per second

    SubViewport film;
    Camera3D eye;
    Node3D stand, model;
    float turn;

    public override void _Ready()
    {
        (ExpandMode, MouseFilter) = (ExpandModeEnum.IgnoreSize, MouseFilterEnum.Ignore);
        film = new SubViewport { OwnWorld3D = true, TransparentBg = true, Msaa3D = Viewport.Msaa.Msaa4X, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled, Size = Vector2I.One * Mathf.CeilToInt(Size.X * 2f) };
        AddChild(film);
        film.AddChild(new DirectionalLight3D { Quaternion = Mathx.Aim(40f, 150f), LightColor = new Color(1f, 0.92f, 0.82f), LightEnergy = 2.2f });
        film.AddChild(new DirectionalLight3D { Quaternion = Mathx.Aim(25f, -20f), LightColor = new Color(0.7f, 0.8f, 1f), LightEnergy = 1.4f });
        film.AddChild(eye = new Camera3D
        {
            Fov = Lens, Near = 0.05f, Far = 30f,
            Environment = new Environment { BackgroundMode = Environment.BGMode.ClearColor, AmbientLightSource = Environment.AmbientSource.Color, AmbientLightColor = new Color(0.8f, 0.8f, 0.86f), AmbientLightEnergy = 0.7f }
        });
        film.AddChild(stand = new Node3D());
        Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://Art/Shaders/picture.gdshader") };
        Texture = film.GetTexture();
    }

    public void Show(Item item)
    {
        model?.QueueFree();
        stand.AddChild(model = Loot.Model(item, out Vector3 size));
        if (item.Slot == Slot.Weapon) model.Quaternion = new Quaternion(Vector3.Back, 0.6f); // aslant, so that it fills the picture
        turn = 0f;
        eye.LookAtFromPosition(new Vector3(0f, 0.2f, 1f).Normalized() * (size.Length() * 0.5f / Mathf.Sin(Lens * 0.5f * Mathx.Rad)), Vector3.Zero, Vector3.Up);
    }

    public override void _Process(double delta)
    {
        // It costs nothing while nobody sees it.
        bool seen = IsVisibleInTree();
        film.RenderTargetUpdateMode = seen ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Disabled;
        if (seen) stand.Quaternion = Mathx.Yaw(turn += Clock.Real * Turning);
    }
}
