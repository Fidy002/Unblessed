using Godot;

namespace Unblessed;

/// The entrance of a warlord: the camera flies up to it, it threatens, and the picture stands still
/// while its name, which never quite rests, is hammered across the screen.
public sealed partial class Entrance : Control
{
    /// Seconds: flying there, standing still, flying back. The first and the last together must stay under Warlord.IntroTime,
    /// or it would fight before the players can.
    const float FlyIn = 1.2f, StandStill = 3f, FlyOut = 0.85f;
    public const float Far = 90f; // metres: somebody else has roused it

    static Warlord entering;
    static float time;

    public static bool Runs => entering != null;
    public static bool Still => Runs && time >= FlyIn && time < FlyIn + StandStill;

    Control words;
    RestlessWord name, epithet;
    Vector3 spot, before;
    Quaternion facing, viewBefore;
    float side, fov, bars;
    bool roared, struck, flies;
    string taunt = "";

    public override void _Ready()
    {
        ProcessPriority = 1000; // after the camera
        AddChild(words = new Control { MouseFilter = MouseFilterEnum.Ignore, Visible = false });
        words.Draw += Plain;
        words.AddChild(name = new RestlessWord(190, 0.06f, new Vector4(0.07f, -0.05f, 0.05f, 1f)) { Position = new Vector2(0f, -60f) });
        words.AddChild(epithet = new RestlessWord(84, 0.03f, Vector4.Zero) { Position = new Vector2(8f, 76f) });
    }

    public override void _ExitTree() => entering = null;

    /// Whoever has just joined sees a warlord that has long been here: no entrance then.
    public void Of(Warlord warlord)
    {
        if (Player.Local is not Player me || PlayerCamera.Instance is not PlayerCamera view || Director.Practice || me.GlobalPosition.DistanceTo(warlord.GlobalPosition) > Far)
        {
            Sfx.Play(Sound.Roar, warlord.GlobalPosition + Vector3.Up * 4f, 0.9f, 0.85f);
            return;
        }
        entering = warlord;
        time = side = 0f;
        roared = struck = false;
        flies = true;
        fov = view.Fov;
        before = view.GlobalPosition;
        viewBefore = view.View;
        spot = warlord.GlobalPosition;
        facing = Mathx.Yaw(warlord.Yaw);
        name.Write(warlord.Genome.Name.ToUpperInvariant(), 700f);
        epithet.Write(warlord.Genome.Epithet.Told().ToUpperInvariant(), 640f);
        taunt = Tongue.Quoted(warlord.Genome.Taunt);
        warlord.Rig.Threaten(FlyIn + FlyOut * 0.6f);
    }

    /// With every picture, before it is decided whether time stands. It runs on the time of the game while the camera moves,
    /// and on that of the world while the picture stands.
    public void Play()
    {
        bool paused = Title.Open && Session.Instance.IsAlone;
        if (entering != null && (!IsInstanceValid(entering) || !entering.IsAlive || Player.Local == null)) entering = null;
        if (entering != null && !paused)
        {
            time += Still ? Clock.Real : Clock.Delta;
            if (Session.Instance.IsAlone && time > 0.3f && time < FlyIn + StandStill && Input.IsActionJustPressed("jump")) time = FlyIn + StandStill;
            if (!roared && time > 0.45f) { roared = true; Sfx.Play(Sound.Roar, spot + Vector3.Up * 4f, 1f, 0.85f); }
            if (!struck && Still) { struck = true; Sfx.PlayFlat(Sound.Slam, 1f); }
            if (time > FlyIn + StandStill + FlyOut) entering = null;
        }

        float still = time - FlyIn, gone = still - StandStill;
        words.Visible = entering != null && still >= 0f && gone < 0.25f && !paused;
        bars = entering != null && !Title.Open ? Mathx.Smooth(0f, 1f, time / 0.5f) * (1f - Mathx.Smooth(0f, 1f, gone / 0.5f)) : 0f;
        QueueRedraw();
        if (!words.Visible) return;

        // It lands hard and then drifts, never still while everything else is.
        words.Modulate = Colors.White.Dim(Mathx.Clamp01(1f - gone / 0.25f));
        words.Position = new Vector2(110f + still * 16f, Size.Y * 0.5f + 40f - Mathf.Sin(still * 1.3f) * 5f);
        words.Scale = Vector2.One * (1f + 0.9f * Mathf.Exp(-still * 15f) + still * 0.012f);
        words.RotationDegrees = -3.5f - Mathf.Sin(still * 0.9f) * 0.35f;
        name.Show(1f);
        epithet.Show(Mathx.Clamp01((still - 0.25f) * 3.5f));
        words.QueueRedraw();
    }

    public override void _Draw()
    {
        if (words.Visible) DrawTextureRect(Paint.Fading, new Rect2(0f, 0f, 1240f, Size.Y), false, Palette.Shadow.Dark(0.25f, 0.9f * words.Modulate.A));
        if (bars <= 0f) return;
        DrawRect(new Rect2(0f, 0f, Size.X, 96f * bars), Colors.Black);
        DrawRect(new Rect2(0f, Size.Y - 96f * bars, Size.X, 96f * bars), Colors.Black);
    }

    /// What stands below the name.
    void Plain()
    {
        float still = time - FlyIn;
        words.Rule(new Vector2(8f, 140f), 760f * Mathx.Smooth(0f, 1f, (still - 0.3f) * 2.5f), 3f);
        words.Words(taunt, new Rect2(8f, 157f, 900f, 50f), 32, Palette.Bone.Dim(Mathx.Clamp01((still - 0.7f) * 2f)), HorizontalAlignment.Left, VerticalAlignment.Top, Paint.Italic);
    }

    // ---------- the camera ----------

    /// Carries the camera over to the warlord, and back again.
    public override void _Process(double delta)
    {
        if (!flies || PlayerCamera.Instance is not PlayerCamera view) return;
        // As long as the game runs the player has just set it to its own place. While it stands, it stays where it was.
        if (!GetTree().Paused) (before, viewBefore) = (view.GlobalPosition, view.View);
        float there = entering != null ? Mathx.Smooth(0f, 1f, time / (FlyIn * 0.92f)) * (1f - Mathx.Smooth(0f, 1f, (time - FlyIn - StandStill) / FlyOut)) : 0f;
        foreach (Player p in Player.All) p.ShowBody(there < 0.6f || !InTheWay(p.GlobalPosition));
        view.Fov = Mathx.Lerp(fov, 46f, there);
        if (entering == null) { flies = false; return; }

        float height = entering.Tall;
        Vector3 front = facing * Mathx.Ahead, right = facing * Mathx.Right;
        Vector3 eye = spot + front * (height * 1.95f) + right * (height * 0.35f) + Vector3.Up * (height * 0.12f); // from far below: it towers
        Vector3 chest = spot + Vector3.Up * (height * 0.62f);
        Vector3 across = Mathx.Cross(Vector3.Up, (chest - eye).Normalized()); // the way to the right of the picture
        Quaternion look = Mathx.Look(chest - across * (height * 0.5f) - eye, Vector3.Up); // it stands on the right, its name on the left
        Vector3 at = Bell.Nearest(spot) is Bell bell ? Around(bell.GlobalPosition, before, eye, there, ref side) : before.Lerp(eye, there);
        view.Place(at, viewBefore.Slerp(look, there));
    }

    /// Around the bell and its piers instead of through them: glowing bronze right before the lens fills the whole picture with red.
    /// side: which way around, kept for the whole flight; 0 while that is still open.
    static Vector3 Around(Vector3 bell, Vector3 from, Vector3 to, float there, ref float side)
    {
        const float clear = 6.8f;
        Vector3 a = (from - bell).Flat(), b = (to - bell).Flat();
        float turn = Mathx.SignedAngle(a, b, Vector3.Up);
        if (side == 0f) side = turn < 0f ? -1f : 1f;
        // Half a turn away the shorter side may change under way. Then it goes on as it began.
        if (turn * side < 0f && Mathf.Abs(turn) > 90f) turn += 360f * side;
        float open = Mathx.Smooth(0f, 1f, Mathf.Min(there, 1f - there) * 10f) * Mathx.Clamp01(Mathf.Abs(turn) / 30f);
        float reach = Mathx.Lerp(a.Length(), b.Length(), there);
        reach = Mathx.Lerp(reach, Mathf.Max(reach, clear), open);
        return bell.Flat() + Mathx.Yaw(turn * there) * a.Normalized() * reach + Vector3.Up * Mathx.Lerp(from.Y, to.Y, there);
    }

    bool InTheWay(Vector3 at)
    {
        Vector3 from = facing.Inverse() * (at - spot);
        float height = entering?.Tall ?? 0f;
        return from.Z > -1f && from.Z < 2f * height + 1f && Mathf.Abs(from.X) < 0.7f * height;
    }
}

/// Letters that breathe: each one sways, turns and swells a little on its own, in the time of the world.
public sealed partial class RestlessWord : Control
{
    readonly int size;
    readonly float unrest;
    readonly ShaderMaterial iron;
    string word = "";
    float age;

    public RestlessWord() { } // the engine asks for one
    public RestlessWord(int size, float unrest, Vector4 cut)
    {
        (this.size, this.unrest) = (size, unrest);
        MouseFilter = MouseFilterEnum.Ignore;
        Material = iron = new ShaderMaterial { Shader = GD.Load<Shader>("res://Art/Shaders/carved.gdshader") };
        iron.SetShaderParameter("size", (float)size);
        iron.SetShaderParameter("cut", cut);
        iron.SetShaderParameter("low", Palette.Ember);
        iron.SetShaderParameter("high", Palette.Bone);
    }

    /// Long words shrink to fit.
    public void Write(string text, float width)
    {
        word = text;
        Scale = Vector2.One * Mathf.Min(1f, width / Mathf.Max(1f, Paint.Regular.GetStringSize(word, HorizontalAlignment.Left, -1f, size).X));
        Show(0f);
    }

    public void Show(float amount)
    {
        iron.SetShaderParameter("reveal", amount);
        age += Clock.Real;
        QueueRedraw();
    }

    public override void _Draw()
    {
        Font font = Paint.Regular;
        float down = (font.GetAscent(size) - font.GetDescent(size)) * 0.5f, height = size * 1.3f * unrest;
        for (int i = 0; i < word.Length; i++)
        {
            string letter = word[i].ToString();
            float at = font.GetStringSize(word[..i], HorizontalAlignment.Left, -1f, size).X, own = i * 6.8f;
            var middle = new Vector2(at + font.GetStringSize(letter, HorizontalAlignment.Left, -1f, size).X * 0.5f, 0f);
            var sway = new Vector2(Mathf.Sin(age * 1.1f + own) * 0.6f, -Mathf.Sin(age * 1.7f + own * 0.6f)) * height;
            float turn = -Mathf.Sin(age * 1.3f + own * 0.8f) * 38f * unrest * Mathx.Rad, swell = 1f + Mathf.Sin(age * 0.9f + own) * 0.5f * unrest;
            Transform2D moved = Transform2D.Identity.Translated(-middle).Scaled(Vector2.One * swell).Rotated(turn).Translated(middle + sway);
            DrawSetTransformMatrix(moved);
            DrawString(font, new Vector2(at, down), letter, HorizontalAlignment.Left, -1f, size, Colors.White);
        }
    }
}
