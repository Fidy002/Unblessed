using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// What has been left behind: one piece, or a sign for several of which he may take one. It flies out of the body, and then hangs in its own light above the ground, slowly turning.
/// As long as it lies there all of it glows in the colour of its rarity, a sign in that of the rarest in it; worn it looks as it always does.
public sealed partial class Loot : Node3D
{
    const float FlyTime = 0.95f, Clear = 0.3f; // seconds; metres between it and the ground

    /// The rarest first.
    public IReadOnlyList<Item> Items { get; init; }
    public bool IsChoice => Items.Count > 1;
    /// Which of them he has chosen.
    public int Pick { get; set; }
    public Item Item => Items[Pick];
    public Rarity Rarity => Items[0].Rarity;
    public Vector3 From { get; init; }
    public Vector3 To { get; init; }
    /// Lies there and can be taken.
    public bool Rests => age >= FlyTime;
    /// Its middle.
    public Vector3 Heart => piece.GlobalPosition;

    readonly List<StandardMaterial3D> glowing = new();
    Node3D piece;
    OmniLight3D lamp;
    StandardMaterial3D shine;
    Color color;
    float age, tall = 0.5f, embers;

    public override void _Ready()
    {
        color = Palette.Of(Rarity);
        if (IsChoice)
        {
            AddChild(piece = new Node3D());
            piece.AddChild(new MeshInstance3D { Mesh = LootSign.Mesh });
            tall = LootSign.Mesh.GetAabb().Size.Y * 0.5f;
        }
        else
        {
            AddChild(piece = Model(Item, out Vector3 size));
            tall = size.Y * 0.5f;
        }
        foreach (MeshInstance3D mesh in Meshes(piece)) mesh.MaterialOverride = Glow(mesh);
        GlobalPosition = From;
        AddChild(lamp = new OmniLight3D { LightColor = color, OmniRange = 6f, OmniAttenuation = 2f, LightEnergy = 0f });
        shine = new StandardMaterial3D
        {
            // Laid over what is behind it and not added to it: on snow and before a bright sky nothing would be left of its colour.
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.FixedY, CullMode = BaseMaterial3D.CullModeEnum.Disabled, DisableFog = true, AlbedoTexture = Pillar, AlbedoColor = color.Dim(0f)
        };
        AddChild(new MeshInstance3D { Mesh = new QuadMesh { Size = new Vector2(0.9f, 5f) }, MaterialOverride = shine, Position = Vector3.Up * 2.4f, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        _Process(0);
    }

    static IEnumerable<MeshInstance3D> Meshes(Node of) => of.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>();

    /// All of it in one colour, only its folds and dents are left.
    StandardMaterial3D Glow(MeshInstance3D mesh)
    {
        var own = (mesh.MaterialOverride ?? mesh.GetActiveMaterial(0)) as BaseMaterial3D;
        var glow = new StandardMaterial3D
        {
            AlbedoColor = color, Roughness = 0.6f, MetallicSpecular = 0.2f, EmissionEnabled = true, Emission = color, DisableFog = true,
            NormalEnabled = own is { NormalEnabled: true }, NormalTexture = own?.NormalTexture, NormalScale = own?.NormalScale ?? 1f, CullMode = own?.CullMode ?? BaseMaterial3D.CullModeEnum.Disabled
        };
        glowing.Add(glow);
        return glow;
    }

    /// The very piece he will wear, around its own middle. Empty if there is no such part.
    public static Node3D Model(Item item, out Vector3 size)
    {
        var piece = new Node3D();
        size = Vector3.One;
        if (Wardrobe.Parts.FirstOrDefault(p => p.Slot == item.Slot && p.Title == item.Title) is not { } part) return piece;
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
        Aabb? all = null;
        foreach (MeshInstance3D mesh in Meshes(piece))
        {
            Aabb box = Within(piece, mesh) * mesh.GetAabb();
            all = all?.Merge(box) ?? box;
        }
        if (all is not { } whole) return piece;
        foreach (Node3D child in piece.GetChildren().Cast<Node3D>()) child.Position -= whole.GetCenter();
        size = whole.Size;
        return piece;
    }

    /// Where it lies in the piece.
    static Transform3D Within(Node3D piece, Node3D part)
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
        foreach (StandardMaterial3D glow in glowing) glow.EmissionEnergyMultiplier = 1.5f + 0.35f * Mathf.Sin(Clock.Now * 2.6f + To.X);
        shine.AlbedoColor = (color * 1.5f) with { A = 0.6f * there };
        if (before < FlyTime && age >= FlyTime)
        {
            Dust.Burst(To, 0.35f);
            Sfx.Play(Sound.Magic, To, 0.5f);
        }
        if (there <= 0f || (embers -= dt) > 0f) return;
        embers = Chance.Range(0.12f, 0.35f);
        Sparks.Rise(To + new Vector3(Chance.Range(-0.35f, 0.35f), 0.1f, Chance.Range(-0.35f, 0.35f)), color);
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
