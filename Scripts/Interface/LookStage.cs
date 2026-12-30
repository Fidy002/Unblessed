using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// Where the hero stands while the player changes him: in a small world of his own, in his own light, filmed onto a picture in the menu.
/// He has the body of the player's scene, so he always looks as he will in the game. Turned by the right stick, Q and E, or the mouse.
public sealed partial class LookStage : TextureRect
{
    const float Up = 1000f, Lens = 28f, StickTurn = 200f, MouseTurn = 0.35f; // metres above the ground of the arena, whose stones his feet would look for; degrees; degrees per second, per pixel
    const float Front = 158f, Back = 20f; // where he faces: the camera looks along +z
    const int Side = 160; // of a portrait, in pixels

    static readonly Dictionary<(Slot, string), Texture2D> portraits = new(); // kept until the game is closed
    readonly Queue<(Slot, string)> waiting = new();

    SubViewport film, booth;
    Camera3D eye, lens;
    HeroRig hero, model;
    (Slot, string)? posing;
    float yaw = Front, yawGoal = Front, yawPace, height = 0.95f, heightGoal = 0.95f, heightPace, far = 4.7f, farGoal = 4.7f, farPace;
    bool fromBehind;

    public override void _Ready()
    {
        ExpandMode = ExpandModeEnum.IgnoreSize;
        Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://Art/Shaders/picture.gdshader") };
        (film, eye) = Studio(SubViewport.UpdateMode.Always);
        hero = Hero(film, yaw);
        this.Film(film);
        Follow();
    }

    /// A room with nothing in it but the light.
    (SubViewport, Camera3D) Studio(SubViewport.UpdateMode update)
    {
        var room = new SubViewport { OwnWorld3D = true, TransparentBg = true, Msaa3D = Viewport.Msaa.Msaa4X, RenderTargetUpdateMode = update, Size = Vector2I.One * Side };
        AddChild(room);
        void Lamp(Vector3 at, Color color, float strength) =>
            room.AddChild(new OmniLight3D { Position = Vector3.Up * Up + at, LightColor = color, LightEnergy = strength, OmniRange = 9f, OmniAttenuation = 2f });
        Lamp(new Vector3(1.5f, 2.6f, -2.2f), new Color(1f, 0.86f, 0.7f), 13f);
        Lamp(new Vector3(-2.2f, 1.2f, -2f), new Color(0.6f, 0.72f, 1f), 4f);
        Lamp(new Vector3(-1.3f, 2.3f, 1.9f), new Color(1f, 0.6f, 0.38f), 14f);
        var camera = new Camera3D
        {
            Fov = Lens, Near = 0.1f, Far = 20f,
            Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.ClearColor, AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color(0.42f, 0.4f, 0.44f), AmbientLightEnergy = 0.35f }
        };
        room.AddChild(camera);
        return (room, camera);
    }

    /// His body without the player in it.
    public static HeroRig Hero(Node room, float facing)
    {
        var player = GD.Load<PackedScene>("res://Scenes/Actors/Player.tscn").Instantiate<Player>();
        var rig = player.GetNode<HeroRig>("Rig");
        rig.Owner = null;
        player.RemoveChild(rig);
        room.AddChild(rig);
        rig.Build(player.Class, player.Accent, Vector3.Up * Up, facing);
        player.Free();
        return rig;
    }

    static void Place(Camera3D camera, Vector3 at, Quaternion view) => camera.GlobalTransform = new Transform3D(new Basis((view * new Quaternion(Vector3.Up, Mathf.Pi)).Normalized()), at);

    public void Wear(Look look)
    {
        hero.Wear(look);
        hero.Take(Wardrobe.WeaponOf(look));
    }

    /// Goes closer to what is being changed.
    public void Watch(Slot? slot)
    {
        (heightGoal, farGoal) = slot switch
        {
            Slot.Head or Slot.Hood or Slot.Neck => (1.74f, 1.8f),
            Slot.Chest or Slot.Shoulders => (1.47f, 2.7f),
            Slot.Arms or Slot.Hips => (1.14f, 3f),
            Slot.Legs => (0.54f, 3f),
            _ => (1.02f, 5f)
        };
        bool behind = slot == Slot.Cape;
        if (behind == fromBehind) return; // otherwise he stays as he was turned
        fromBehind = behind;
        yawGoal = yaw + Mathx.DeltaAngle(yaw, behind ? Back : Front);
    }

    public override void _GuiInput(InputEvent now)
    {
        if (now is InputEventMouseMotion moved && moved.ButtonMask.HasFlag(MouseButtonMask.Left)) yawGoal -= moved.Relative.X * MouseTurn;
    }

    public override void _Process(double delta)
    {
        float dt = Clock.Real;
        float turn = Input.GetAxis("look_left", "look_right") + (Input.IsPhysicalKeyPressed(Key.E) ? 1f : 0f) - (Input.IsPhysicalKeyPressed(Key.Q) ? 1f : 0f);
        yawGoal -= Mathf.Clamp(turn, -1f, 1f) * StickTurn * dt;
        yaw = Mathx.Damp(yaw, yawGoal, ref yawPace, 0.22f, dt);
        height = Mathx.Damp(height, heightGoal, ref heightPace, 0.35f, dt);
        far = Mathx.Damp(far, farGoal, ref farPace, 0.35f, dt);
        hero.Step(dt, Vector3.Up * Up, yaw);
        this.Film(film);
        Follow();
        TakePortraits();
    }

    void Follow() => Place(eye, new Vector3(0f, Up + height + 0.05f * far, -far), Mathx.Aim(3f, 0f));

    // ---------- a picture of every part ----------

    /// Null at first, a moment later it is there.
    public Texture2D Portrait(Slot slot, string title)
    {
        if (portraits.TryGetValue((slot, title), out Texture2D known)) return known;
        portraits[(slot, title)] = null;
        waiting.Enqueue((slot, title));
        return null;
    }

    public override void _ExitTree()
    {
        // Whatever has not been taken yet is asked for again next time.
        if (posing is { } last) portraits.Remove(last);
        foreach ((Slot, string) part in waiting) portraits.Remove(part);
    }

    /// A second body holds up one part after the other, one in every picture. Gone when all are taken.
    void TakePortraits()
    {
        if (posing is { } taken)
        {
            Image shot = booth.GetTexture().GetImage();
            if (shot != null && !shot.IsEmpty())
            {
                shot.GenerateMipmaps();
                portraits[taken] = ImageTexture.CreateFromImage(shot);
            }
            posing = null;
        }
        if (waiting.Count == 0)
        {
            booth?.QueueFree();
            booth = null;
            return;
        }
        if (booth == null)
        {
            (booth, lens) = Studio(SubViewport.UpdateMode.Disabled);
            model = Hero(booth, Front);
        }
        (Slot Slot, string Title) next = waiting.Dequeue();
        if (Wardrobe.Parts.FirstOrDefault(p => p.Slot == next.Slot && p.Title == next.Title) is not { } part) return;
        List<Vector3> points = model.Pose(part);
        if (points.Count == 0) return;
        // A face is looked at from where it looks.
        Aim(points, part.Slot is Slot.Head or Slot.Hood ? model.Gaze * Mathx.Yaw(180f) : Mathx.Aim(6f, part.Slot == Slot.Cape ? 180f : 0f));
        booth.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        posing = next;
    }

    /// The part fills the picture.
    void Aim(List<Vector3> points, Quaternion view)
    {
        Vector3 low = points.Aggregate((a, b) => a.Min(b)), high = points.Aggregate((a, b) => a.Max(b)), middle = (low + high) * 0.5f;
        Vector3 ahead = view * Mathx.Ahead, right = view * Mathx.Right, up = view * Vector3.Up;
        Vector3 at = middle - ahead * ((high - low).Length() * 0.5f / Mathf.Sin(Lens * 0.5f * Mathx.Rad) + 0.1f);
        var least = new Vector2(float.MaxValue, float.MaxValue);
        var most = -least;
        foreach (Vector3 p in points)
        {
            Vector3 to = p - at;
            Vector2 seen = new Vector2(to.Dot(right), to.Dot(up)) / to.Dot(ahead);
            (least, most) = (least.Min(seen), most.Max(seen));
        }
        Vector2 heart = (least + most) * 0.5f, half = (most - least) * 0.5f;
        lens.Fov = 2f * Mathf.Atan(Mathf.Max(half.X, half.Y) * 1.15f) * Mathx.Deg;
        Place(lens, at, Mathx.Look((ahead + right * heart.X + up * heart.Y).Normalized(), up));
    }
}
