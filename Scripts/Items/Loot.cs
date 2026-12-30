using System.Linq;
using Godot;

namespace Unblessed;

/// One piece a warlord has left behind. It flies out of the body, and then hangs in its own light above the ground, slowly turning.
public sealed partial class Loot : Node3D
{
    const float FlyTime = 0.95f, Clear = 0.3f; // seconds; metres between it and the ground

    public Item Item { get; init; }
    public Vector3 From { get; init; }
    public Vector3 To { get; init; }
    /// Lies there and can be taken.
    public bool Rests => age >= FlyTime;

    readonly Node3D piece = new();
    OmniLight3D lamp;
    StandardMaterial3D shine;
    float age, tall = 0.5f, embers;

    public override void _Ready()
    {
        AddChild(piece);
        GlobalPosition = From;
        Show(Wardrobe.Parts.FirstOrDefault(p => p.Slot == Item.Slot && p.Title == Item.Title));
        AddChild(lamp = new OmniLight3D { LightColor = Palette.Ember, OmniRange = 6f, OmniAttenuation = 2f, LightEnergy = 0f });
        shine = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.FixedY, CullMode = BaseMaterial3D.CullModeEnum.Disabled, DisableFog = true, AlbedoTexture = Pillar, AlbedoColor = Colors.Black
        };
        AddChild(new MeshInstance3D { Mesh = new QuadMesh { Size = new Vector2(0.9f, 5f) }, MaterialOverride = shine, Position = Vector3.Up * 2.4f, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        _Process(0);
    }

    /// What it looks like: the very piece he will wear.
    void Show(Wardrobe.Part part)
    {
        if (part == null) return;
        if (part.Weapon is { } weapon)
        {
            Node3D body = weapon.Model.Instantiate<Node3D>();
            piece.AddChild(body);
            if (weapon.Hands is not (Hands.Bow or Hands.Crossbow)) body.Quaternion = Mathx.Look(Vector3.Up, Mathx.Ahead); // the point up
        }
        else
        {
            // The cloak is cut by the game itself and has no model, so a piece of cloth stands for it.
            string mesh = part.Mesh != "" ? part.Mesh : "Neck01", cloth = part.Cloth != "" ? part.Cloth : "Neck01";
            Node3D hero = GD.Load<PackedScene>("res://Art/Hero/Models/Hero.glb").Instantiate<Node3D>();
            foreach (MeshInstance3D worn in hero.FindChildren(mesh + "*", "MeshInstance3D", true, false).Cast<MeshInstance3D>())
                if (part.Slot != Slot.Arms || !worn.Name.ToString().EndsWith("_L")) // the arms are stretched out in the model, both would be as wide as he is tall
                    piece.AddChild(new MeshInstance3D { Mesh = worn.Mesh, MaterialOverride = Wardrobe.Cloth(cloth) });
            hero.Free();
        }
        // It turns around its own middle.
        Aabb? all = null;
        foreach (MeshInstance3D mesh in piece.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>())
        {
            Aabb box = Within(mesh) * mesh.GetAabb();
            all = all?.Merge(box) ?? box;
        }
        if (all is not { } whole) return;
        foreach (Node3D child in piece.GetChildren().Cast<Node3D>()) child.Position -= whole.GetCenter();
        tall = whole.Size.Y * 0.5f;
    }

    /// Where it lies in the piece.
    Transform3D Within(Node3D part)
    {
        Transform3D at = part.Transform;
        for (Node up = part.GetParent(); up is Node3D body && body != piece; up = up.GetParent()) at = body.Transform * at;
        return at;
    }

    public override void _Process(double delta)
    {
        float dt = Clock.Delta, before = age;
        age += dt;
        float share = Mathx.Clamp01(age / FlyTime), there = Mathx.Smooth(0f, 1f, (age - FlyTime) / 0.7f);
        GlobalPosition = From.Lerp(To, share) + Vector3.Up * (4f * 2.2f * share * (1f - share));
        piece.Position = Vector3.Up * (there * (Mathf.Max(0.55f, tall + Clear) + 0.06f * Mathf.Sin(Clock.Now * 1.7f + To.X)));
        piece.Quaternion = Mathx.Yaw(age * 40f + To.Z * 60f) * Mathx.Aim(720f * (1f - share) * (1f - share), 0f);
        lamp.Position = piece.Position + Vector3.Up * 0.3f;
        lamp.LightEnergy = Mathx.Lerp(0.8f, 2.6f, there) * (0.93f + 0.07f * Mathf.Sin(Clock.Now * 5.3f + To.X * 9f));
        shine.AlbedoColor = Palette.Ember * (0.5f * there);
        if (before < FlyTime && age >= FlyTime)
        {
            Dust.Burst(To, 0.35f);
            Sfx.Play(Sound.Magic, To, 0.5f);
        }
        if (there <= 0f || (embers -= dt) > 0f) return;
        embers = Chance.Range(0.12f, 0.35f);
        Sparks.Rise(To + new Vector3(Chance.Range(-0.35f, 0.35f), 0.1f, Chance.Range(-0.35f, 0.35f)));
    }

    static Texture2D pillar;
    /// Brightest at the foot, gone at the top and to both sides.
    static Texture2D Pillar
    {
        get
        {
            if (pillar != null) return pillar;
            Image image = Image.CreateEmpty(32, 64, false, Image.Format.Rgba8);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 32; x++)
                {
                    float side = (x - 15.5f) / 15.5f, up = 1f - y / 63f, across = 1f - side * side;
                    image.SetPixel(x, y, new Color(1f, 1f, 1f, across * across * across * (1f - up) * (1f - up) * Mathx.Smooth(0f, 1f, up / 0.08f)));
                }
            return pillar = ImageTexture.CreateFromImage(image);
        }
    }
}
