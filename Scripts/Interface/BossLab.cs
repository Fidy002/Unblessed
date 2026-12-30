using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Unblessed;

/// Warlords at the press of a button. No run, nobody stays dead. The title menu makes one and it goes when its game ends.
/// Tab, or Y with View, gives the mouse, the cross and A, B, X to this panel or back to the game. Sticks, shoulders and triggers play on all the while.
/// In the test area it also calls small enemies, and View alone, or M, puts everything back.
/// On a controller: the cross moves and changes, A confirms, X calls a warlord to where the view points, B goes back to the game.
public sealed partial class BossLab : Control
{
    const float Wide = 400f, Line = 40f;

    /// One line of the panel. choice: left and right change it.
    sealed class Row
    {
        public Func<string> Words;
        public bool Choice;
        public Action<int> Does;
        public float Lit;
    }

    static readonly Color rest = new(0.16f, 0.15f, 0.16f, 0.9f), picked = new(0.42f, 0.2f, 0.1f), pressed = new(0.7f, 0.32f, 0.12f);
    static readonly Kind[] real = Enum.GetValues<Kind>(), kinds = real.Concat(BodyType.All.Select(b => b.Kind)).ToArray();

    /// All small enemies there are: the strays, and soldiers by what they hold.
    static readonly (bool soldier, int what)[] small = Enum.GetValues<StrayKind>().Select(k => (false, (int)k)).Concat(Enum.GetValues<WeaponKind>().Select(w => (true, (int)w))).ToArray();
    static readonly HashSet<string> met = new(); // what has been read already
    /// Called one after the other by themselves: "-- --test --foe=TrialGiant,TrialBeast", files in Data/Bodies.
    static readonly Queue<string> asked = new(OS.GetCmdlineUserArgs().Where(a => a.StartsWith("--foe=")).SelectMany(a => a["--foe=".Length..].Split(',')));

    readonly List<Row> rows = new();
    Control panel;
    HeldStep steps;
    Kind? kind;
    Weapon? weapon;
    int focus, tier = 1, seed, arena, minor;
    int minors = -1; // the first of the lines about small enemies. -1: there are none
    bool free = true, placed;
    float fallen, here;

    static Warlord Last => Foe.All.OfType<Warlord>().LastOrDefault();

    public override void _EnterTree() => Director.Practice = true;

    /// Left: the next hunt is a real one.
    public override void _ExitTree()
    {
        SkinCoat.Wanted = null;
        Director.Practice = Player.Unhurt = PlayerInputs.Lent = false;
    }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        void Add(Func<string> words, Action<int> does, bool choice = false) => rows.Add(new Row { Words = words, Does = does, Choice = choice });
        Add(() => "Random warlord".Told(), _ => CallAhead(Next()));
        Add(() => "The same once more".Told(), _ => CallAhead(seed == 0 ? Next() : seed));
        Add(() => Choice("Kind", kind is Kind some ? Breed.Of(some).Title(some) : "any"), by => kind = Step(kinds, kind, by), true);
        Add(() => Choice("Weapon", weapon?.ToString() ?? "any") + (kind == Kind.Koloss && weapon == Weapon.TwinBlades ? "  " + "(no Koloss)".Told() : ""), by => weapon = Step(Enum.GetValues<Weapon>(), weapon, by), true);
        Add(() => Choice("Skin", SkinCoat.Wanted is CoatKind worn ? worn == CoatKind.None ? "bare" : worn.ToString() : "any"), by => SkinCoat.Wanted = Step(Enum.GetValues<CoatKind>(), SkinCoat.Wanted, by), true);
        Add(() => Choice("Place in the run", (tier + 1).ToString()), by => tier = (tier + by + Director.WarlordsPerRun) % Director.WarlordsPerRun, true);
        Add(() => Choice("Nothing hurts me", Player.Unhurt ? "yes" : "no"), _ => Player.Unhurt = !Player.Unhurt, true);
        if (Tests)
        {
            free = false; // first of all he looks around
            minors = rows.Count;
            Add(() => $"{"Small enemy".Told()}   <  {Called(small[minor])}  >", by => minor = (minor + by + small.Length) % small.Length, true);
            Add(() => "Call the small enemy".Told(), _ => { Vector3 at = Before(); CallSmall(at); });
        }
        Add(() => "Rite, now".Told(), _ => Last?.CallRite());
        Add(() => "Heal me".Told(), _ => Player.Local.Rest());
        Add(() => "Send them all away".Told(), _ => Director.Instance.Clear());
        if (Tests) Add(() => "Put everything back".Told(), _ => TestArea.Reset());
        else Add(() => "Next arena".Told(), _ => { Director.Instance.Clear(); Enter(arena + 1); });

        float high = 96f + rows.Count * Line + 150f;
        AddChild(panel = new Control { Visible = false });
        panel.SetAnchorsAndOffsetsPreset(LayoutPreset.CenterRight);
        panel.OffsetLeft = -20f - Wide;
        panel.OffsetRight = -20f;
        panel.OffsetTop = 90f - high * 0.5f;
        panel.OffsetBottom = 90f + high * 0.5f;
        panel.Draw += Lay;
        panel.GuiInput += Point;
    }

    static bool Tests => TestArea.Instance != null;
    static string Called((bool soldier, int what) one) => one.soldier ? "Soldier".Told() + ", " + ((WeaponKind)one.what).ToString().Told() : ((StrayKind)one.what).ToString().Told();
    static string Choice(string what, string now) => $"{what.Told()}   <  {now.Told()}  >";

    /// The next or the last of these, and between the two ends: any.
    static T? Step<T>(T[] all, T? now, int by) where T : struct
    {
        int count = all.Length + 1, next = ((now is T it ? Array.IndexOf(all, it) + 1 : 0) + by + count) % count;
        return next == 0 ? null : all[next - 1];
    }

    public override void _Process(double delta)
    {
        Player me = Player.Local;
        if (me == null || !Session.Instance.Runs) { panel.Visible = false; return; }
        here += Clock.Delta;
        if (!placed && here > 0.1f)
        {
            placed = true;
            if (!Tests) Enter(0);
        }
        if (asked.Count > 0 && Tests && !Loading.Runs && here > 1f)
        {
            here = -5f;
            kind = BodyType.Called(asked.Dequeue())?.Kind;
            GD.Print("called ", kind is Kind some ? Breed.Of(some).Title(some) : "nobody", ", there are ", Foe.All.Count, " already");
            if (kind != null) CallAhead(Next());
        }
        bool menu = Title.Open || Loading.Runs;
        if (!menu && (Input.IsActionJustPressed("lab") || Input.IsActionPressed("event") && Input.IsActionJustPressed("map"))) free = !free;
        else if (!menu && Tests && Input.IsActionJustPressed("map")) TestArea.Reset();
        else if (!menu && free) Steer();
        else steps = default;
        // Given back once they are let go, or the press that closed the panel would also be a roll.
        PlayerInputs.Lent = free || PlayerInputs.Lent && (Pads.Cross(false) != Vector2.Zero || Pads.Down(JoyButton.A) || Pads.Down(JoyButton.B) || Pads.Down(JoyButton.X));
        if (!menu) Trial.Mouse(free ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured);
        fallen = me.IsDown ? fallen + Clock.Delta : 0f;
        if (fallen > 2f) me.Raise();

        // The chosen line glows as long as the panel has the controls; without them all of it steps back.
        float pace = Clock.Real * 7f;
        panel.Visible = !menu;
        panel.MouseFilter = free ? MouseFilterEnum.Stop : MouseFilterEnum.Ignore;
        panel.Modulate = panel.Modulate with { A = Mathf.MoveToward(panel.Modulate.A, free ? 1f : 0.45f, pace) };
        for (int i = 0; i < rows.Count; i++) rows[i].Lit = Mathf.MoveToward(rows[i].Lit, free && i == focus ? 1f : 0f, pace);
        panel.QueueRedraw();
        QueueRedraw();
    }

    /// On the way in, looking at its middle.
    void Enter(int which)
    {
        arena = which % World.Instance.Arenas.Length;
        Arena there = World.Instance.Arenas[arena];
        Vector3 ahead = (there.GlobalBasis * Mathx.Ahead).Flat().Normalized(), at = there.GlobalPosition - ahead * (14f * Arena.Larger);
        if (Floor.Under(at, 3f, 10f, out float ground)) at.Y = ground + 0.1f;
        Player.Local.Place(at, Mathx.YawOf(ahead));
    }

    // ---------- warlords ----------

    int Next()
    {
        Kind some = kind ?? Cast.Kinds[Chance.Range(0, Cast.Kinds.Length)];
        return seed = WarlordGenome.Find(Chance.Range(1, int.MaxValue / 2), tier, some, weapon);
    }

    /// Where the view meets the ground at this point of the screen.
    bool Ground(Vector2 screen, out Vector3 at)
    {
        at = default;
        if (GetViewport().GetCamera3D() is not { } view) return false;
        Vector3 from = view.ProjectRayOrigin(screen);
        if (!Floor.Ray(from, from + view.ProjectRayNormal(screen) * 200f, out Vector3 hit, out Vector3 normal, out _)) return false;
        at = hit + normal * 1.2f; // beside a wall, not in it
        if (Floor.Under(at, 0.5f, 30f, out float ground)) at.Y = ground;
        return true;
    }

    void Click(Vector2 screen)
    {
        if (Player.Local == null || !Ground(screen, out Vector3 at)) return;
        // Whichever the chosen line is about.
        if (minors >= 0 && (focus == minors || focus == minors + 1)) CallSmall(at); else Call(Next(), at);
    }

    void CallAhead(int which) => Call(which, Before());

    /// Where there is room: a few steps before the player, towards the middle of the arena.
    Vector3 Before()
    {
        Player me = Player.Local;
        Vector3 from = me.GlobalPosition, to = ((TestArea.Instance?.Middle ?? World.Instance.Arenas[arena].GlobalPosition) - from).Flat();
        Vector3 at = from + (to.Length() > 6f ? to.Normalized() : me.Ahead) * 8f;
        if (Floor.Under(at, 3f, 10f, out float ground)) at.Y = ground;
        return at;
    }

    /// The way from there to the player.
    static float Facing(Vector3 at) => (Player.Local.GlobalPosition - at).Flat() is var to && to.LengthSquared() > 0.1f ? Mathx.YawOf(to) : 0f;

    void Call(int which, Vector3 at)
    {
        Kind its = WarlordGenome.Create(which, tier).Kind;
        int place = tier;
        Bring("warlord " + its, Director.Fetch(its), () =>
        {
            Director.Instance.Call(which, place, at + Vector3.Up * 0.1f, Facing(at));
            Dust.Burst(at, 1.4f);
        });
    }

    void CallSmall(Vector3 at)
    {
        (bool soldier, int what) = small[minor];
        int place = tier;
        Bring(soldier + " " + what, soldier ? Camps.Instance.Armour() : Array.Empty<Task>(), () =>
        {
            Camps.Instance.Call(soldier, what, place, SkinCoat.Wanted ?? CoatKind.None, at + Vector3.Up * 0.15f, Facing(at));
            Dust.Burst(at, 0.7f);
        });
    }

    /// On the island everything has been read long ago. In the test area the first of each kind comes from behind the loading screen.
    static void Bring(string what, IEnumerable<Task> files, Action comes)
    {
        if (Tests && met.Add(what)) Loading.Behind(() => First(files, comes)); else comes();
    }

    static IEnumerable<Task> First(IEnumerable<Task> files, Action comes)
    {
        foreach (Task step in files) yield return step;
        comes();
    }

    // ---------- the panel ----------

    void Steer()
    {
        Vector2I step = steps.Tick(Pads.Cross(false), Clock.Real);
        if (step.Y != 0) Focus((focus + step.Y + rows.Count) % rows.Count);
        else if (step.X != 0 && rows[focus].Choice) Use(focus, step.X);
    }

    public override void _UnhandledInput(InputEvent now)
    {
        if (!free || !panel.Visible || Title.Open) return;
        if (now is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click) Click(click.Position);
        else if (now is InputEventJoypadButton { Pressed: true } pad)
        {
            if (pad.ButtonIndex == JoyButton.A) Use(focus, 1);
            else if (pad.ButtonIndex == JoyButton.X) Click(Size * 0.5f);
            else if (pad.ButtonIndex == JoyButton.B) free = false;
        }
    }

    void Point(InputEvent now)
    {
        if (now is not InputEventMouse mouse) return;
        int row = Mathf.FloorToInt((mouse.Position.Y - 86f) / Line);
        if (row < 0 || row >= rows.Count) return;
        if (now is InputEventMouseMotion) Focus(row);
        else if (now is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) Use(row, 1);
    }

    void Focus(int row)
    {
        if (focus == row) return;
        focus = row;
        Sfx.PlayFlat(Sound.Move, 0.5f);
    }

    void Use(int row, int by)
    {
        focus = row;
        rows[row].Lit = 2f;
        Sfx.PlayFlat(rows[row].Choice ? Sound.Move : Sound.Confirm, 0.7f);
        if (Player.Local != null) rows[row].Does(by);
    }

    /// Where X would put one.
    public override void _Draw()
    {
        if (!panel.Visible || !free || Glyphs.Now == Glyphs.Device.Keyboard || !Ground(Size * 0.5f, out _)) return;
        this.Diamond(Size * 0.5f, 13f, Palette.Shadow);
        this.Diamond(Size * 0.5f, 8f, Palette.Bone);
    }

    void Lay()
    {
        panel.DrawRect(new Rect2(Vector2.Zero, panel.Size), new Color(0.03f, 0.03f, 0.04f, 0.82f));
        panel.Words((Tests ? "TEST AREA" : "BOSS LAB").Told(), new Rect2(16f, 12f, Wide - 32f, 36f), 30, Palette.Ember);
        panel.Words((Glyphs.Now switch
        {
            Glyphs.Device.PlayStation when Tests && !free => "\u25B3 + Share  Lab     Share  Put back",
            Glyphs.Device.Keyboard when Tests && !free => "Tab  Lab     M  Put back",
            Glyphs.Device.Xbox when Tests && !free => "Y + View  Lab     View  Put back",
            Glyphs.Device.PlayStation => free ? "\u25A1  Place     \u25CB  Play" : "\u25B3 + Share  Lab",
            Glyphs.Device.Keyboard => free ? "Click  Place     Tab  Play" : "Tab  Lab",
            _ => free ? "X  Place     B  Play" : "Y + View  Lab"
        }).Told(), new Rect2(16f, 50f, Wide - 32f, 26f), 19, Palette.Bone);
        for (int i = 0; i < rows.Count; i++)
        {
            Row row = rows[i];
            var area = new Rect2(10f, 86f + i * Line, Wide - 20f, Line - 5f);
            panel.DrawRect(area, row.Lit > 1f ? Mathx.Lerp(picked, pressed, row.Lit - 1f) : Mathx.Lerp(rest, picked, Mathx.Smooth(0f, 1f, row.Lit)));
            panel.Words(row.Words(), new Rect2(area.Position + new Vector2(16f, 0f), Wide - 52f, area.Size.Y), 21, Palette.Bone);
        }
        if (Last is not { } last) return;
        WarlordGenome g = last.Genome;
        panel.Words("{0}\n{1} with {2}, skin: {3}, seed {4}\nRite: {5}\n{6} of {7}".Told(g.FullName, g.Breed.Title(g.Kind).Told(), g.Weapon.ToString().Told(), (last.Rig?.Coat?.Kind.ToString() ?? "bare").Told(), g.Seed, g.Rite.Name,
            string.Join(", ", g.Rite.Verses.Select(v => v.Figure.ToString().Told())), g.Element.ToString().Told()), new Rect2(16f, 96f + rows.Count * Line, Wide - 32f, 140f), 18, Palette.Bone, HorizontalAlignment.Left, VerticalAlignment.Top);
    }
}
