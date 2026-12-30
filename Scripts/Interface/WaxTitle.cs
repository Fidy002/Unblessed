using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// The name of the game in wax. Every letter is a candle, and each time the game is started three of them burn.
/// Filmed in a small world of its own, so nothing in the arena can get into it.
public sealed partial class WaxTitle : TextureRect
{
    const int Burning = 3;
    const float Distance = 6f, High = 1.1f, FlameHeight = 0.075f, Halo = 2.6f; // high: what the picture shows; the word itself is two wide

    /// On the loading screen: it does not go out with the menu.
    [Export] public bool OnItsOwn;

    static int[] lit; // which letters, until the game is closed

    readonly FastNoiseLite noise = new() { NoiseType = FastNoiseLite.NoiseTypeEnum.Perlin, Frequency = 1f, FractalType = FastNoiseLite.FractalTypeEnum.None };
    readonly Vector4[] fires = new Vector4[Burning];
    readonly MeshInstance3D[] flames = new MeshInstance3D[Burning];
    SubViewport film;
    Node3D word;
    ShaderMaterial wax, wick;
    Vector3[] tips;

    public override void _Ready()
    {
        ExpandMode = ExpandModeEnum.IgnoreSize;
        MouseFilter = MouseFilterEnum.Ignore;
        Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://Art/Shaders/picture.gdshader") };
        AddChild(film = new SubViewport { OwnWorld3D = true, TransparentBg = true, Msaa3D = Viewport.Msaa.Msaa4X, RenderTargetUpdateMode = SubViewport.UpdateMode.WhenParentVisible });
        film.AddChild(new Camera3D { Position = new Vector3(0f, 0f, Distance), Fov = 2f * Mathf.Atan(High * 0.5f / Distance) * Mathx.Deg, Near = 1f, Far = 12f });
        film.AddChild(word = GD.Load<PackedScene>("res://Art/Interface/Title/Title.glb").Instantiate<Node3D>());

        var shader = GD.Load<Shader>("res://Art/Shaders/candle_wax.gdshader");
        wax = new ShaderMaterial { Shader = shader };
        wick = new ShaderMaterial { Shader = shader };
        wick.SetShaderParameter("tone", new Color(0.09f, 0.07f, 0.06f));
        wick.SetShaderParameter("through", new Color(0.5f, 0.12f, 0.02f));
        wick.SetShaderParameter("gloss_share", 0.03f);
        var found = new List<Vector3>();
        foreach (MeshInstance3D part in word.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>().OrderBy(p => p.Name.ToString(), StringComparer.Ordinal))
        {
            bool letters = part.Name == "Title";
            part.MaterialOverride = letters ? wax : wick;
            if (!letters) found.Add(part.Position); // the origin of a wick is its tip
        }
        tips = found.ToArray();
        lit ??= Enumerable.Range(0, tips.Length).OrderBy(_ => Chance.Value).Take(Burning).ToArray();

        var glow = GD.Load<Shader>("res://Art/Shaders/candle_flame.gdshader");
        for (int i = 0; i < Burning; i++)
            film.AddChild(flames[i] = new MeshInstance3D { Mesh = new QuadMesh { Size = Vector2.One * (2f * Halo * FlameHeight) }, MaterialOverride = new ShaderMaterial { Shader = glow, RenderPriority = i } });
        _Process(0);
    }

    float Restless(float x, float y) => 0.5f + 0.5f * noise.GetNoise2D(x, y);

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree()) return;
        if (!OnItsOwn) SelfModulate = new Color(Title.Shown, Title.Shown, Title.Shown);
        this.Film(film);
        // Turns a little, slowly, so that one sees it is round.
        float time = Time.GetTicksMsec() * 0.001f;
        word.Quaternion = Mathx.Aim(1.6f * Mathf.Sin(time * 0.31f + 1f), 6f * Mathf.Sin(time * 0.43f));
        for (int i = 0; i < Burning; i++)
        {
            // Flames stay upright while the letters turn, and each one moves in its own time.
            Vector3 tip = word.Quaternion * tips[lit[i]], fire = tip + new Vector3(0f, FlameHeight * 0.4f, FlameHeight * 0.3f);
            float own = lit[i] * 13.7f;
            fires[i] = new Vector4(fire.X, fire.Y, fire.Z, 0.82f + 0.3f * Restless(time * 2.6f, lit[i] * 7.3f));
            flames[i].Position = tip;
            ((ShaderMaterial)flames[i].MaterialOverride).SetShaderParameter("flame", new Vector4(Mathf.Min(1f, fires[i].W), (Restless(time * 1.1f, own) - 0.5f) * 0.5f, 0.92f + 0.2f * Restless(own, time * 1.9f), Halo));
        }
        wax.SetShaderParameter("flames", fires);
        wick.SetShaderParameter("flames", fires);
    }
}
