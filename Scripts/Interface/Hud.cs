using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// Everything on the screen during a hunt. Reads the game and never changes it, but for one thing: it is the one place that stops time.
/// What he carries and what is upon him stands in HudIcons.
public sealed partial class Hud : Control
{
    const float FoundTime = 6f, WideOpen = 26f, Narrow = 9f;
    const float BossSeen = 130f; // metres

    public static Hud Instance { get; private set; }

    float dying, dyingPace, dark, rite;
    readonly LossTrail health = new(), mana = new(), breath = new();
    Warlord boss;
    readonly List<(Warlord who, LossTrail lost)> bars = new(); // his bar, and those of whoever fights beside him
    Foe marked;
    Spot markedSpot;
    float markAge;
    Vector2 mark;
    bool markSeen, counts; // counts: pictures per second, with F3
    Minimap map;
    WorldMap land;
    Entrance entrance;
    LootCard card;
    ChoiceCard choice;
    Texture2D rim;

    static Player Me => Player.Local;
    static bool Clear => !Title.Open && !Entrance.Runs;

    public override void _EnterTree() => Instance = this;

    public override void _Ready()
    {
        TextureFilter = TextureFilterEnum.LinearWithMipmaps;
        rim = GD.Load<Texture2D>("res://Art/Interface/BloodRim.png");
        AddChild(map = new Minimap { MouseFilter = MouseFilterEnum.Ignore, Visible = false });
        map.SetAnchorsAndOffsetsPreset(LayoutPreset.TopRight);
        (map.OffsetLeft, map.OffsetTop, map.OffsetRight, map.OffsetBottom) = (-290f, 40f, -40f, 290f);
        AddChild(land = new WorldMap { MouseFilter = MouseFilterEnum.Ignore, ShowBehindParent = true }); // the bars stay in sight
        land.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var numbers = new DamageNumbers { MouseFilter = MouseFilterEnum.Ignore, ShowBehindParent = true };
        AddChild(numbers);
        numbers.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(card = new LootCard { MouseFilter = MouseFilterEnum.Ignore });
        AddChild(choice = new ChoiceCard { MouseFilter = MouseFilterEnum.Ignore });
        AddChild(entrance = new Entrance { MouseFilter = MouseFilterEnum.Ignore });
        entrance.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Director.Instance.PhaseChanged += Turned;
        MakeIcons();
    }

    public override void _ExitTree()
    {
        if (Instance == this) Instance = null;
        Hold(false);
    }

    public override void _Input(InputEvent now) => Glyphs.Heard(now);

    public override void _UnhandledKeyInput(InputEvent now)
    {
        if (now is InputEventKey { Pressed: true, Echo: false, Keycode: Key.F3 }) counts = !counts;
    }

    /// A menu while playing alone, or the still picture of a warlord.
    void Hold(bool still)
    {
        if (GetTree().Paused == still) return;
        GetTree().Paused = still;
        Engine.TimeScale = still ? 0f : 1f;
    }

    public override void _Process(double delta)
    {
        float dt = Clock.Delta, real = Clock.Real;
        // Whoever is far away has nothing to do with a warlord that the others have roused.
        Warlord now = Warlord.Current is { IsAlive: true } w && (Me == null || Me.GlobalPosition.DistanceTo(w.GlobalPosition) < BossSeen) ? w : null;
        if (now != boss)
        {
            bool known = bars.Exists(b => b.who == now);
            boss = now;
            if (boss != null && boss.JustRoused && !known) entrance.Of(boss);
        }
        entrance.Play();
        Hold(Title.Open && Session.Instance.IsAlone || Entrance.Still);

        LandPicture.Tick();
        land.Follow(Me != null && Clear);
        map.Visible = World.Instance != null && Me != null && Clear && !WorldMap.Open;
        if (map.Visible) map.Follow();
        if (Me != null)
        {
            health.Follow(Me.Health / Me.MostHealth, dt);
            mana.Follow(Me.Mana / Me.MostMana, dt);
            breath.Follow(Me.Breath.Left / Me.Breath.Max, dt);
            TickIcons(Me);
        }
        TickBars(dt);
        foreach ((Warlord who, _) in bars) if (who.Chants) Chants(who.Genome.Rite.Name);
        dying = Mathx.Damp(dying, Me != null && Clear ? Rim(Me.Health / Me.MostHealth) : 0f, ref dyingPace, 0.25f, real);
        dark = Mathf.MoveToward(dark, Me is { IsDown: true } ? 0.45f : 0f, real * 0.6f);
        Loot near = Clear && !WorldMap.Open && Me is { IsDown: false } ? Spoils.Instance?.Near : null;
        card.Follow(near is { IsChoice: false } ? near : null, real);
        choice.Follow(near is { IsChoice: true } ? near : null, Spoils.Instance?.Holding ?? 0f, real);
        TickMark(dt);
        TickSight(real);
        TickBanner(dt);
        QueueRedraw();
    }

    /// How much blood is on the edge of the view at this share of health: none above a third, all of it shortly before the end.
    static float Rim(float share) => Mathx.Smooth(0f, 1f, Mathx.Inverse(0.36f, 0.1f, share));

    public override void _Draw()
    {
        if (dark > 0f) DrawRect(new Rect2(Vector2.Zero, Size), new Color(0f, 0f, 0f, dark));
        // It beats like a heart, a little.
        if (dying > 0.004f) DrawTextureRect(rim, new Rect2(Vector2.Zero, Size), false, new Color(1f, 1f, 1f, dying * (0.88f + 0.12f * Mathf.Pow(0.5f + 0.5f * Mathf.Sin(Clock.Now * 6.5f), 3f))));
        if (Clear)
        {
            if (Me != null) DrawPlayer(Me);
            if (markSeen) DrawMark();
            DrawSight();
            DrawBosses();
            // The only hint: without it nobody would know how to go on.
            if (Director.Instance.CanRiseAgain) Hint("Rise again");
            DrawBanner();
            DrawFound();
            if (Me?.Handy != null) Hint("Open"); else DrawLoot();
        }
        if (counts) this.Words(Engine.GetFramesPerSecond().ToString("0"), new Rect2(Size.X - 150f, 4f, 110f, 34f), 28, Colors.White.Dim(0.8f), HorizontalAlignment.Right);
    }

    // ---------- the player ----------

    void DrawPlayer(Player me)
    {
        float now = Clock.Now;
        static float Flash(float since) => Mathx.Clamp01(1f - (Clock.Now - since) / 0.3f);
        Bar(new Vector2(40f, 40f), 420f, 20f, me.Health / me.MostHealth, Palette.Blood, health.Share);
        Bar(new Vector2(40f, 68f), 340f, 12f, me.Mana / me.MostMana, Mathx.Lerp(Palette.Mana, Colors.White, Flash(me.DryAt)), mana.Share);
        // Red and restless while he is out of breath, white for a moment when he wants what he has no breath for.
        Color green = me.Breath.Spent ? Mathx.Lerp(Palette.Blood, Palette.Breath, 0.25f + 0.25f * Mathf.Sin(now * 14f)) : Palette.Breath;
        Bar(new Vector2(40f, 88f), 340f, 12f, me.Breath.Left / me.Breath.Max, Mathx.Lerp(green, Colors.White, Flash(me.RefusedAt)), breath.Share);
        Bar(new Vector2(40f, 108f), 240f, 6f, me.UltimateCharge, Palette.Ember);
        Stun(new Vector2(40f, 122f), 240f, me.Dazed, me.Action == PlayerAction.Stunned);
        DrawIcons();

        string allies = string.Join('\n', Player.All.Where(p => p != me).Select(p => "Unblessed {0}".Told(p.Number + 1) + "   " + (p.IsDown ? "FALLEN".Told() + $"  {Mathf.CeilToInt(p.NearDeath)}" : Mathf.CeilToInt(p.Health).ToString())));
        this.Words(allies, new Rect2(40f, 210f, 400f, 120f), 20, Palette.Bone, HorizontalAlignment.Left, VerticalAlignment.Top);
    }

    /// Only there while it says something. Full and flashing on whoever is stunned right now.
    void Stun(Vector2 at, float wide, float share, bool stunned)
    {
        if (!stunned && share <= 0.01f) return;
        Bar(at, wide, 6f, stunned ? 1f : share, stunned ? Mathx.Lerp(Palette.Daze, Colors.White, 0.5f + 0.5f * Mathf.Sin(Clock.Now * 12f)) : Palette.Daze);
    }

    /// at: the corner of its frame. behind: how far it reached before the last loss.
    void Bar(Vector2 at, float wide, float high, float share, Color color, float behind = 0f)
    {
        DrawRect(new Rect2(at, wide + 6f, high + 6f), Palette.Shadow.Dim(0.85f));
        at += Vector2.One * 3f;
        share = Mathx.Clamp01(share);
        if (behind > share) DrawRect(new Rect2(at, wide * Mathx.Clamp01(behind), high), Palette.Lost);
        DrawRect(new Rect2(at, wide * share, high), color);
    }

    // ---------- what he looks at ----------

    /// The ember in whoever he is locked on to, where his blow goes. Snaps shut when a new target or part is taken.
    void TickMark(float dt)
    {
        Foe target = Me?.Target;
        if (target != null && !IsInstanceValid(target)) target = null;
        Spot spot = target != null ? Me.Aimed : Spot.Body;
        if (target != marked || spot != markedSpot) (marked, markedSpot, markAge) = (target, spot, 0f);
        markSeen = target != null && !Me.Sighting && GetViewport().GetCamera3D() is Camera3D eye && !eye.IsPositionBehind(target.Aim(spot));
        if (!markSeen) return;
        markAge += dt;
        float edge = Size.Y * 0.05f; // up close a head leaves the screen, the mark does not
        mark = GetViewport().GetCamera3D().UnprojectPosition(target.Aim(spot)).Clamp(Vector2.One * edge, Size - Vector2.One * edge);
    }

    void DrawMark()
    {
        DrawSetTransform(mark, 0f, Vector2.One * (1f + 1.8f * Mathf.Exp(-12f * markAge) + 0.06f * Mathf.Sin(Clock.Now * 5f)));
        this.Diamond(Vector2.Zero, 22f, Palette.Ember.Dim(0.25f));
        this.Diamond(Vector2.Zero, 15f, Palette.Shadow);
        this.Diamond(Vector2.Zero, 11f, Palette.Ember);
        this.Diamond(Vector2.Zero, 5f, Colors.White);
        // There is a head above, or feet below, to go for.
        if (IsInstanceValid(marked))
        {
            if (markedSpot == Spot.Feet || markedSpot == Spot.Body && marked.Exposes(Spot.Head)) this.Diamond(Vector2.Up * 20f, 5f, Palette.Ember);
            if (markedSpot == Spot.Head || markedSpot == Spot.Body && marked.Exposes(Spot.Feet)) this.Diamond(Vector2.Down * 20f, 5f, Palette.Ember);
        }
        DrawSetTransform(Vector2.Zero);
    }

    float spread = WideOpen, spreadPace, sight;

    void TickSight(float dt)
    {
        bool aims = Me is { Sighting: true };
        sight = Mathf.MoveToward(sight, aims ? 1f : 0f, dt * 8f);
        if (aims) spread = Mathx.Damp(spread, Mathx.Lerp(WideOpen, Narrow, Me.Drawn), ref spreadPace, 0.05f, dt);
    }

    /// Four strokes around the middle of the picture. They close as he draws, and glow over a foe.
    void DrawSight()
    {
        if (sight <= 0f) return;
        Color color = (Me is { SightOn: true } ? Palette.Ember : Palette.Bone).Dim(0.9f * sight);
        foreach (Vector2 way in new[] { Vector2.Right, Vector2.Left, Vector2.Up, Vector2.Down })
        {
            Vector2 at = Size * 0.5f + way * spread;
            DrawLine(at - way * 5f, at + way * 5f, color, 2.5f);
        }
        DrawRect(new Rect2(Size * 0.5f - Vector2.One * 1.75f, 3.5f, 3.5f), color);
    }

    // ---------- the warlord ----------

    string riteName = "";

    /// It calls something out of the ground: its name stands over its bar for as long as this is called.
    void Chants(string name) => (riteName, rite) = (name, Mathf.Min(1f, rite + Clock.Delta * 5f));

    /// Everyone keeps his place for as long as he lives.
    void TickBars(float dt)
    {
        bars.RemoveAll(b => boss == null || !IsInstanceValid(b.who) || !b.who.IsAlive || b.who != boss && !b.who.With(boss));
        if (boss != null)
            foreach (Foe foe in Foe.All)
                if (foe is Warlord { IsAlive: true, Awake: true } w && (w == boss || w.With(boss)) && bars.Count < 3 && !bars.Exists(b => b.who == w)) bars.Add((w, new LossTrail()));
        foreach ((Warlord who, LossTrail lost) in bars) lost.Follow(who.Health / who.MaxHealth, dt);
    }

    void DrawBosses()
    {
        if (bars.Count == 0) return;
        const float wide = 980f, each = 74f;
        float left = (Size.X - wide) * 0.5f;
        for (int i = 0; i < bars.Count; i++)
        {
            (Warlord who, LossTrail lost) = bars[i];
            float low = Size.Y - i * each;
            this.Words(who.Genome.FullName, new Rect2(left, low - 162f, wide, 40f), 30, Palette.Bone, HorizontalAlignment.Left, VerticalAlignment.Bottom);
            Bar(new Vector2(left - 3f, low - 122f), wide, 16f, who.Health / who.MaxHealth, Palette.Blood, lost.Share);
            Stun(new Vector2(left - 3f, low - 96f), wide, who.Dazed, who.IsStunned);
        }
        rite = Mathf.MoveToward(rite, 0f, Clock.Delta * 2.5f);
        this.Words(riteName, new Rect2(left, Size.Y - 212f - each * Mathf.Max(0, bars.Count - 1), wide, 44f), 34, Palette.Ember.Dim(rite), HorizontalAlignment.Center, VerticalAlignment.Bottom, Paint.Italic);
    }

    // ---------- words across the screen ----------

    string banner = "", under = "";
    Color bannerColor;
    float bannerLeft, bannerSeen;

    /// In English, see Tongue.
    public void Banner(string title, string sub, Color color, float seconds) => (banner, under, bannerColor, bannerLeft) = (title, sub, color, seconds);

    void Turned(RunPhase phase)
    {
        if (Director.Practice) return;
        if (phase == RunPhase.Camp) Banner("THE UNBLESSED", "", Palette.Bone, 5f);
        else if (phase == RunPhase.Lost) Banner("FORSAKEN", "No one is coming for you.", Palette.Blood, 9999f);
        else if (phase == RunPhase.Won) Banner("STILL UNBLESSED", "Seven crowns broken. The gods look away.", Palette.Ember, 9999f);
        else if (phase == RunPhase.Hunt) bannerLeft = Mathf.Min(bannerLeft, 0.5f);
    }

    void TickBanner(float dt)
    {
        bannerLeft -= dt;
        bannerSeen = Clear ? Mathf.MoveToward(bannerSeen, bannerLeft > 0f ? 1f : 0f, dt * 1.6f) : 0f;
    }

    void DrawBanner()
    {
        if (bannerSeen <= 0f) return;
        bool lone = under == "";
        float grow = 1f + 0.04f * bannerSeen, high = lone ? 130f : 190f;
        DrawSetTransform(Size * 0.5f, 0f, Vector2.One * grow);
        DrawRect(new Rect2(-Size.X * 0.5f, (lone ? -285f : -250f) - high * 0.5f, Size.X, high), new Color(0f, 0f, 0f, 0.55f * bannerSeen));
        this.Words(banner.Told(), new Rect2(-850f, -340f, 1700f, 110f), 84, bannerColor.Dim(bannerSeen), HorizontalAlignment.Center);
        this.Words(under.Told(), new Rect2(-850f, -210f, 1700f, 40f), 28, Palette.Bone.Dim(bannerSeen), HorizontalAlignment.Center);
        DrawSetTransform(Vector2.Zero);
    }

    /// What the event button does now. In English, see Tongue.
    void Hint(string does) => this.Words($"[{Glyphs.Event}]  " + does.Told(), new Rect2(0f, Size.Y - 241f, Size.X, 50f), 26, Palette.Bone, HorizontalAlignment.Center);

    /// What the event button does with what he has just taken. What still lies before him has a card of its own, see LootCard and ChoiceCard.
    void DrawLoot()
    {
        if (Spoils.Instance is not { Wanted: true } spoils || spoils.Near != null || Me is not { IsDown: false }) return;
        Hint("Wear");
    }

    /// Comes out of the dark glowing, settles, and cools down to bone.
    void DrawFound()
    {
        if (Spoils.Instance is not { Taken: Item found, TakenFor: < FoundTime and > 0f and var foundAge }) return;
        float land = Mathf.Exp(-foundAge * 5f), alpha = Mathx.Smooth(0f, 1f, foundAge / 0.35f) * Mathx.Smooth(0f, 1f, (FoundTime - foundAge) / 1.2f);
        Color color = Mathx.Lerp(Palette.Bone, Mathx.Lerp(Palette.Ember, Colors.White, land), Mathf.Exp(-foundAge * 0.9f));
        DrawSetTransform(Size * 0.5f + Vector2.Up * 92f, 0f, Vector2.One * (1f + 0.45f * land + 0.01f * foundAge));
        this.Words(found.Title.Told(), new Rect2(-850f, -45f, 1700f, 90f), 66, color.Dim(alpha), HorizontalAlignment.Center, VerticalAlignment.Center, Paint.Italic);
        DrawSetTransform(Vector2.Zero);
        this.Words(string.Join('\n', found.Lines), new Rect2(Size.X * 0.5f - 600f, Size.Y * 0.5f - 40f, 1200f, 200f), 30, Palette.Bone.Dim(alpha * Mathx.Smooth(0f, 1f, (foundAge - 0.5f) / 0.6f)), HorizontalAlignment.Center, VerticalAlignment.Top);
    }
}
