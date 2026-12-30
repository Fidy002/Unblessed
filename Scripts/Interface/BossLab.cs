using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Unblessed;

/// Warlords at the press of a button. No run, nobody stays dead. The title menu makes one and it goes when its game ends.
/// Tab, or Y with View, gives the mouse, the cross and A, B, X to this panel or back to the game. Sticks, shoulders and triggers play on all the while.
/// On a controller: the cross moves and changes, A confirms, X calls a warlord to where the view points, B goes back to the game.
/// In the test area there is one boss at a time: whoever is chosen takes the place of the one before, all dolls in Data/Bodies first. It can be told to strike
/// one certain blow, and calls small enemies. View alone, or M, puts everything back. While the game goes on, Y held, or E, makes the cross, or the arrow keys,
/// change the boss (left, right), start the same fight again (up) and make it strike the chosen blow (down).
public sealed partial class BossLab : Control
{
    const float Line = 40f, Soon = 0.35f; // seconds after the last change until the boss that was chosen comes
    const int Always = 3; // so many lines are to be seen in the test area while the game goes on

    /// One line of the panel. Now: what is chosen, left and right change it. Does: that, or with A if there is nothing to choose. Goes: what A does with what is chosen, if anything.
    sealed class Row
    {
        public Func<string> Words, Now;
        public Action<int> Does;
        public Action Goes;
        public float Lit;
    }

    static readonly Color rest = new(0.16f, 0.15f, 0.16f, 0.9f), picked = new(0.42f, 0.2f, 0.1f), pressed = new(0.7f, 0.32f, 0.12f);
    static readonly Kind[] real = Enum.GetValues<Kind>(), kinds = real.Concat(BodyType.All.Select(b => b.Kind)).ToArray();

    /// All small enemies there are: the strays, and soldiers by what they hold.
    static readonly (bool soldier, int what)[] small = Enum.GetValues<StrayKind>().Select(k => (false, (int)k)).Concat(Enum.GetValues<WeaponKind>().Select(w => (true, (int)w))).ToArray();
    /// Those that make a boss in the test area. What only comes on somebody's chain comes with him.
    static readonly Kind[] bosses = BodyType.All.Where(b => !b.Led).Select(b => b.Kind).Concat(real).ToArray();
    static readonly HashSet<string> met = new(); // what has been read already
    /// Called one after the other by themselves: "-- --test --foe=TrialGiant,TrialBeast", files in Data/Bodies.
    static readonly Queue<string> asked = new(OS.GetCmdlineUserArgs().Where(a => a.StartsWith("--foe=")).SelectMany(a => a["--foe=".Length..].Split(',')));

    readonly List<Row> rows = new();
    Control panel;
    HeldStep steps;
    Kind? kind;
    Weapon? weapon;
    int focus, tier = 1, seed, arena, minor, blow;
    int minors = -1; // the line about small enemies. -1: there is none
    float comes; // seconds until the chosen boss does. 0: it is there, or nobody is wanted
    float open; // 0 to 1: how much of the panel is to be seen
    bool free = true, placed;
    float fallen, here;

    static Warlord Last => Foe.All.OfType<Warlord>().LastOrDefault();

    public override void _EnterTree() => Director.Practice = true;

    /// Left: the next hunt is a real one.
    public override void _ExitTree()
    {
        SkinCoat.Wanted = null;
        Director.Practice = Player.Unhurt = PlayerInputs.Lent = PlayerInputs.CrossLent = Warlord.Obeys = false;
    }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        void Add(string words, Action does) => rows.Add(new Row { Words = () => words.Told(), Does = _ => does() });
        void Pick(string words, Func<string> now, Action<int> does, Action goes = null) => rows.Add(new Row { Words = () => words.Told(), Now = now, Does = does, Goes = goes });
        if (Tests)
        {
            free = false; // first of all he looks around
            kind ??= bosses[0];
            weapon ??= default(Weapon);
            Pick("Boss", () => Called(kind.Value), by => Change(by), () => Stand(true));
            Pick("Weapon", () => Breed.Of(kind.Value).Armed ? weapon.ToString().Told() : "its own body".Told(), by => { weapon = Around(Enum.GetValues<Weapon>(), weapon.Value, by); Wanted(); }, () => Stand(true));
            Pick("Attack", () => Blow() is { who: not null } it ? it.name : "nobody there".Told(), by => blow += by, Strike);
            Pick("The boss", () => (Warlord.Obeys ? "waits for orders" : "fights by itself").Told(), _ => Warlord.Obeys = !Warlord.Obeys);
            Add("Start the same fight again", Again);
        }
        else
        {
            Add("Random warlord", () => CallAhead(Next()));
            Add("The same once more", () => CallAhead(seed == 0 ? Next() : seed));
            Pick("Kind", () => (kind is Kind some ? Breed.Of(some).Title(some) : "any").Told(), by => kind = Step(kinds, kind, by));
            Pick("Weapon", () => (weapon?.ToString() ?? "any").Told() + (kind == Kind.Koloss && weapon == Weapon.TwinBlades ? "  " + "(no Koloss)".Told() : ""), by => weapon = Step(Enum.GetValues<Weapon>(), weapon, by));
        }
        Pick("Skin", () => (SkinCoat.Wanted is CoatKind worn ? worn == CoatKind.None ? "bare" : worn.ToString() : "any").Told(), by => { SkinCoat.Wanted = Step(Enum.GetValues<CoatKind>(), SkinCoat.Wanted, by); Wanted(); });
        Pick("Place in the run", () => (tier + 1).ToString(), by => { tier = (tier + by + Director.WarlordsPerRun) % Director.WarlordsPerRun; Wanted(); });
        Pick("Nothing hurts me", () => (Player.Unhurt ? "yes" : "no").Told(), _ => Player.Unhurt = !Player.Unhurt);
        if (Tests)
        {
            minors = rows.Count;
            Pick("Small enemy", () => Called(small[minor]), by => minor = (minor + by + small.Length) % small.Length, () => CallSmall(Before()));
        }
        else Add("Rite, now", () => Last?.CallRite());
        Add("Heal me", () => Player.Local.Rest());
        Add("Send them all away", () => { comes = 0f; Director.Instance.Clear(); });
        if (Tests) Add("Put everything back", PutBack);
        else Add("Next arena", () => { Director.Instance.Clear(); Enter(arena + 1); });

        AddChild(panel = new Control { Visible = false, ClipContents = true });
        panel.SetAnchorsAndOffsetsPreset(LayoutPreset.CenterRight);
        panel.OffsetLeft = -20f - Wide;
        panel.OffsetRight = -20f;
        Unfold(0f);
        panel.Draw += Lay;
        panel.GuiInput += Point;
    }

    static bool Tests => TestArea.Instance != null;
    static string Called((bool soldier, int what) one) => one.soldier ? "Soldier".Told() + ", " + ((WeaponKind)one.what).ToString().Told() : ((StrayKind)one.what).ToString().Told();
    /// Without the word that all dolls have before their names.
    static string Called(Kind one) => Breed.Of(one).Title(one).Told() is var title && title.IndexOf(": ") is > 0 and var cut ? char.ToUpper(title[cut + 2]) + title[(cut + 3)..] : title;

    /// Where in a line that begins what is chosen.
    static float Named => Tests ? 190f : 170f;
    static float Wide => Tests ? 480f : 400f;
    /// Where the lines begin.
    static float Head => Tests ? 118f : 86f;

    /// In the test area only the head and the first lines are there while he plays, or it would lie over the fight.
    void Unfold(float dt)
    {
        open = Mathf.MoveToward(open, free || !Tests ? 1f : 0f, dt * 5f);
        float whole = Head + 10f + rows.Count * Line + 150f, little = Head + Always * Line + 6f;
        panel.OffsetTop = 90f - whole * 0.5f;
        panel.OffsetBottom = panel.OffsetTop + Mathx.Lerp(little, whole, Mathx.Smooth(0f, 1f, open));
    }

    static T Around<T>(T[] all, T now, int by) => all[(Array.IndexOf(all, now) + by + all.Length) % all.Length];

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
            Kind? next = BodyType.Called(asked.Dequeue())?.Kind;
            GD.Print("called ", next is Kind some ? Breed.Of(some).Title(some) : "nobody", ", there are ", Foe.All.Count, " already");
            if (next != null) { kind = next; Stand(true); }
        }
        bool menu = Title.Open || Loading.Runs;
        if (!menu && (Input.IsActionJustPressed("lab") || Input.IsActionPressed("event") && Input.IsActionJustPressed("map"))) free = !free;
        else if (!menu && Tests && Input.IsActionJustPressed("map")) PutBack();
        else if (!menu && free) Steer();
        else if (!menu && Tests && Input.IsActionPressed("event")) Quick();
        else steps = default;
        PlayerInputs.CrossLent = Tests && !menu && Input.IsActionPressed("event");
        if (comes > 0f && !menu && (comes -= Clock.Real) <= 0f) Stand(true);
        // Given back once they are let go, or the press that closed the panel would also be a roll.
        PlayerInputs.Lent = free || PlayerInputs.Lent && (Cross != Vector2.Zero || Pads.Down(JoyButton.A) || Pads.Down(JoyButton.B) || Pads.Down(JoyButton.X));
        if (!menu) Trial.Mouse(free ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured);
        fallen = me.IsDown ? fallen + Clock.Delta : 0f;
        if (fallen > 2f) me.Raise();

        // The chosen line glows as long as the panel has the controls; without them all of it steps back.
        float pace = Clock.Real * 7f;
        panel.Visible = !menu;
        Unfold(Clock.Real);
        panel.MouseFilter = free ? MouseFilterEnum.Stop : MouseFilterEnum.Ignore;
        panel.Modulate = panel.Modulate with { A = Mathf.MoveToward(panel.Modulate.A, free ? 1f : Tests ? 0.8f : 0.45f, pace) };
        for (int i = 0; i < rows.Count; i++) rows[i].Lit = Mathf.MoveToward(rows[i].Lit, free && i == focus ? 1f : 0f, pace * (rows[i].Lit > 1f ? 0.4f : 1f));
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

    // ---------- the test area: one boss at a time ----------

    void Change(int by)
    {
        // The first press only brings the one that is named there.
        if (Last != null || comes > 0f) { kind = Around(bosses, kind.Value, by); blow = 0; }
        Wanted();
    }

    /// Something about the boss has been changed. It comes as soon as nothing changes any more, so that one can run through all of them.
    void Wanted() { if (Tests) comes = Soon; }

    /// The chosen boss, in place of whoever was there. fresh: another one of its kind, not the very same.
    void Stand(bool fresh)
    {
        comes = 0f;
        if (kind == Kind.Koloss && weapon == Weapon.TwinBlades) weapon = Weapon.Cleaver; // no hands for two of them
        if (fresh || seed == 0) Next();
        int which = seed, place = tier;
        Bring("warlord " + kind, Director.Fetch(kind.Value), () =>
        {
            Director.Instance.Clear();
            Stage.Clear();
            Vector3 at = Across();
            Director.Instance.Call(which, place, at + Vector3.Up * 0.1f, Facing(at));
            Dust.Burst(at, 1.4f);
        });
    }

    /// The very same one, and he at the start, whole and clean.
    void Again()
    {
        TestArea.Reset();
        Stand(false);
    }

    void PutBack()
    {
        comes = 0f;
        TestArea.Reset();
    }

    /// In the middle, or if he stands there himself, a good way before him.
    static Vector3 Across()
    {
        const float Room = 15f;
        Player me = Player.Local;
        Vector3 middle = TestArea.Instance.Middle, to = (middle - me.GlobalPosition).Flat();
        if (to.Length() >= Room) return middle;
        return middle + (to.Length() > 1f ? to.Normalized() : me.Ahead) * (Room - to.Length());
    }

    /// Of all that those who are there can do, the chosen one. Who: null if nobody is.
    (Warlord who, int move, string name) Blow()
    {
        var all = new List<(Warlord who, int move, string name)>();
        Warlord boss = Last;
        foreach (Warlord w in Foe.All.OfType<Warlord>().Reverse())
        {
            if (!w.IsAlive || w.Rig == null) continue;
            foreach ((int move, string name) in w.Orders())
            {
                string[] parts = name.Split(' '); // the number of the arm, if there is more than one
                string words = ("Blow: " + parts[0]).ToldOr(parts[0]) + (parts.Length > 1 ? " " + parts[1] : "");
                all.Add((w, move, w == boss ? words : Called(w.Genome.Kind) + ", " + words));
            }
        }
        return all.Count == 0 ? default : all[blow = (blow % all.Count + all.Count) % all.Count];
    }

    void Strike()
    {
        if (Blow() is { who: not null } it) it.who.Order(it.move);
    }

    /// While he plays, with event held.
    void Quick()
    {
        Vector2I step = steps.Tick(Cross, Clock.Real);
        if (step.X != 0) Use(0, step.X, false);
        else if (steps.Again) { }
        else if (step.Y < 0) Use(4, 1, false);
        else if (step.Y > 0) Use(2, 0, false);
    }

    void Click(Vector2 screen)
    {
        if (Player.Local == null || !Ground(screen, out Vector3 at)) return;
        // Whichever the chosen line is about.
        if (minors >= 0 && focus == minors) CallSmall(at); else Call(Next(), at);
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

    /// Of the controller, or in the test area the arrow keys as well. y is down.
    static Vector2 Cross
    {
        get
        {
            Vector2 way = Pads.Cross(false);
            float Held(Key one) => Tests && Input.IsPhysicalKeyPressed(one) ? 1f : 0f;
            return way + new Vector2(Held(Key.Right) - Held(Key.Left), Held(Key.Down) - Held(Key.Up));
        }
    }

    void Steer()
    {
        Vector2I step = steps.Tick(Cross, Clock.Real);
        if (step.Y != 0) Focus((focus + step.Y + rows.Count) % rows.Count);
        else if (step.X != 0 && rows[focus].Now != null) Use(focus, step.X);
    }

    public override void _UnhandledInput(InputEvent now)
    {
        if (!free || !panel.Visible || Title.Open) return;
        if (now is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click) Click(click.Position);
        else if (Tests && now is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.Enter or Key.KpEnter }) Use(focus, 0);
        else if (now is InputEventJoypadButton { Pressed: true } pad)
        {
            if (pad.ButtonIndex == JoyButton.A) Use(focus, 0);
            else if (pad.ButtonIndex == JoyButton.X) Click(Size * 0.5f);
            else if (pad.ButtonIndex == JoyButton.B) free = false;
        }
    }

    void Point(InputEvent now)
    {
        if (now is not InputEventMouse mouse) return;
        int row = Mathf.FloorToInt((mouse.Position.Y - Head) / Line);
        if (row < 0 || row >= rows.Count) return;
        if (now is InputEventMouseMotion) Focus(row);
        else if (now is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            Use(row, rows[row].Now == null || mouse.Position.X < Named ? 0 : mouse.Position.X < Named + 50f ? -1 : mouse.Position.X > Wide - 60f ? 1 : 0);
    }

    void Focus(int row)
    {
        if (focus == row) return;
        focus = row;
        Sfx.PlayFlat(Sound.Move, 0.5f);
    }

    /// by: -1 and 1 change it, 0 is A or a click.
    void Use(int row, int by, bool turns = true)
    {
        Row it = rows[row];
        if (turns) focus = row;
        it.Lit = 2f;
        bool goes = by == 0 && it.Goes != null;
        Sfx.PlayFlat(it.Now != null && !goes ? Sound.Move : Sound.Confirm, 0.7f);
        if (Player.Local == null) return;
        if (goes) it.Goes(); else it.Does(by == 0 ? 1 : by);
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
        if (Tests) panel.Words((free ? Glyphs.Now switch
        {
            Glyphs.Device.PlayStation => "Cross  Choose     \u2715  Do it",
            Glyphs.Device.Keyboard => "Arrows  Choose     Enter  Do it",
            _ => "Cross  Choose     A  Do it"
        } : Glyphs.Now switch
        {
            Glyphs.Device.PlayStation => "\u25B3 + cross:  \u2190 \u2192 Boss    \u2191 Again    \u2193 Attack",
            Glyphs.Device.Keyboard => "E + arrows:  \u2190 \u2192 Boss    \u2191 Again    \u2193 Attack",
            _ => "Y + cross:  \u2190 \u2192 Boss    \u2191 Again    \u2193 Attack"
        }).Told(), new Rect2(16f, 80f, Wide - 32f, 26f), 19, Palette.Bone);
        for (int i = 0; i < rows.Count; i++)
        {
            Row row = rows[i];
            float there = Tests && i >= Always ? open : 1f;
            if (there <= 0f) break;
            var area = new Rect2(10f, Head + i * Line, Wide - 20f, Line - 5f);
            Color bone = Palette.Bone.Dim(there);
            panel.DrawRect(area, (row.Lit > 1f ? Mathx.Lerp(picked, pressed, row.Lit - 1f) : Mathx.Lerp(rest, picked, Mathx.Smooth(0f, 1f, row.Lit))).Dim(there));
            Rect2 Part(float from, float to) => new(from, area.Position.Y, to - from, area.Size.Y);
            panel.Words(row.Words(), Part(26f, row.Now == null ? Wide - 26f : Named - 6f), 21, bone);
            if (row.Now == null) continue;
            panel.Words("<", Part(Named, Named + 30f), 21, bone, HorizontalAlignment.Center);
            panel.Words(row.Now(), Part(Named + 34f, Wide - 54f), 21, bone, HorizontalAlignment.Center);
            panel.Words(">", Part(Wide - 50f, Wide - 20f), 21, bone, HorizontalAlignment.Center);
        }
        if (Tests && open < 1f) return;
        if (Last is not { } last) return;
        WarlordGenome g = last.Genome;
        panel.Words("{0}\n{1} with {2}, skin: {3}, seed {4}\nRite: {5}\n{6} of {7}".Told(g.FullName, g.Breed.Title(g.Kind).Told(), g.Weapon.ToString().Told(), (last.Rig?.Coat?.Kind.ToString() ?? "bare").Told(), g.Seed, g.Rite.Name,
            string.Join(", ", g.Rite.Verses.Select(v => v.Figure.ToString().Told())), g.Element.ToString().Told()), new Rect2(16f, Head + 10f + rows.Count * Line, Wide - 32f, 140f), 18, Palette.Bone, HorizontalAlignment.Left, VerticalAlignment.Top);
    }
}
