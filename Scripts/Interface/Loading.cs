using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace Unblessed;

/// The screen in front of everything that takes long. First it covers the whole picture, only then the work begins, and it goes once the
/// game behind it runs smoothly. Its look is Scenes/Loading.tscn: the node Picture takes a background. How it comes and goes are the
/// movements In and Out in Animations/Loading.
///
/// Work is a list of steps, and between two of them a picture may be drawn. A step that hands over a task waits for it: null only says that here is
/// a good place to pause.
public sealed partial class Loading : CanvasLayer
{
    const string Game = "res://Scenes/Main.tscn", Small = "res://Scenes/TestArea.tscn", Seven = "res://Scenes/ClassChoice.tscn";
    const ulong Most = 24000;    // microseconds of work in one picture. A single step may take longer
    const int Calm = 20;         // pictures in a row without anything new, until it goes
    const float Quick = 0.045f;  // seconds a picture may take for that
    const float Patience = 15f;  // seconds after which it goes all the same
    const float MusicLeft = 0.45f; // of the music, while it covers everything

    static Loading here;
    static readonly Queue<Func<IEnumerable<Task>>> jobs = new();
    static readonly Dictionary<string, PackedScene> scenes = new(); // held, so that the way back is short
    static float low, high = 1f, goal; // the part of the bar that belongs to this piece of work, and how far it shall be

    /// From the moment something is to be loaded until all of the game can be seen again. Until then nobody can do or suffer anything.
    public static bool Runs { get; private set; }
    /// More is to be done after this. Whoever waits for others stops waiting.
    public static bool Called => jobs.Count > 0;
    /// To wait for the next picture.
    public static Task Beat => Task.Delay(4);

    /// 0 to 1: how much of the sound is gone. The movements set it.
    [Export] public float Hush
    {
        get => hush;
        set
        {
            hush = value;
            if (!IsInsideTree() || Engine.IsEditorHint()) return;
            Volume("Sounds", sounds * (1f - hush));
            Volume("Music", music * Mathx.Lerp(1f, MusicLeft, hush));
        }
    }

    Control screen, fill;
    AnimationPlayer moves;
    float hush, sounds, music, shown, pace;

    static void Volume(string bus, float loud) => AudioServer.SetBusVolumeLinear(AudioServer.GetBusIndex(bus), loud);

    public override void _Ready()
    {
        here = this;
        ProcessMode = ProcessModeEnum.Always;
        sounds = AudioServer.GetBusVolumeLinear(AudioServer.GetBusIndex("Sounds"));
        music = AudioServer.GetBusVolumeLinear(AudioServer.GetBusIndex("Music"));
        screen = GetNode<Control>("Screen");
        fill = GetNode<Control>("Screen/Bar/Fill");
        moves = GetNode<AnimationPlayer>("Animations");
        moves.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual; // a menu may have stopped the time
        Visible = false;
    }

    /// Whatever is pressed now is not meant for what lies behind.
    public override void _Input(InputEvent now) { if (Runs) GetViewport().SetInputAsHandled(); }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        shown = Mathx.Damp(shown, goal, ref pace, 0.18f, Clock.Real);
        fill.Scale = new Vector2(Mathx.Clamp01(shown), 1f);
    }

    // ---------- for others ----------

    /// Does this behind the screen, after everything that waits already.
    public static void Behind(Func<IEnumerable<Task>> work)
    {
        jobs.Enqueue(work);
        if (Runs) return;
        Runs = true;
        here.Play();
    }
    public static void Behind(Action work) => Behind(() => { work(); return Array.Empty<Task>(); });

    /// The title, over the training ground. The island is only raised once there is a hunt.
    public static void Title() => Behind(OpenTitle);

    /// The island, and then this. seed: which one, 0 is any. draft: what the host has, see Draft.
    public static void Hunt(Action then, int seed = 0, bool? draft = null) => Behind(() => Then(OpenLand(seed, draft), then));

    /// The training ground, without the island, and then this.
    public static void Training(Action then, bool? draft = null) => Behind(() => Then(OpenSmall(draft), then));

    /// The seven classes side by side, without the land and without the title.
    public static void Classes() => Behind(OpenClasses);

    /// This work is so much of the bar.
    public static IEnumerable<Task> Part(float from, float to, IEnumerable<Task> work)
    {
        (low, high) = (from, to);
        foreach (Task step in work) yield return step;
        Tell(1f);
    }

    /// How much of the present part is done, 0 to 1.
    public static void Tell(float share) => goal = Mathf.Max(goal, Mathx.Lerp(low, high, Mathx.Clamp01(share)));

    /// All of it at once, without a screen: for a scene started by itself from the editor.
    public static void Now(IEnumerable<Task> work) { foreach (Task step in work) step?.GetAwaiter().GetResult(); }

    /// The game stands still, and nothing in it bumps into anything. For as long as its land is only half there.
    public static void Still(bool still) => Still(here.GetTree().CurrentScene, still);
    static void Still(Node all, bool still)
    {
        if (all == null) return;
        all.ProcessMode = still ? ProcessModeEnum.Disabled : ProcessModeEnum.Inherit;
        if (all.GetNodeOrNull("Interface") is Node face) face.ProcessMode = still ? ProcessModeEnum.Disabled : ProcessModeEnum.Always;
    }

    // ---------- the course of it ----------

    SignalAwaiter Picture() => ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

    async void Play()
    {
        while (Called)
        {
            (low, high, goal, shown, pace) = (0f, 1f, 0f, 0f, 0f);
            fill.Scale = new Vector2(0f, 1f);
            await Move("In");
            // It has to have been drawn like this before anything holds up the next picture.
            for (int i = 0; i < 2; i++) await Picture();
            while (Called)
            {
                while (jobs.TryDequeue(out Func<IEnumerable<Task>> job))
                {
                    try { await Work(job()); }
                    catch (Exception e) { GD.PushError(e.ToString()); }
                }
                await Settle();
            }
            goal = 1f;
            for (float waited = 0f; shown < 0.99f && waited < 1f; waited += Clock.Real) await Picture();
            await Move("Out");
            Visible = false;
        }
        Runs = false;
        if (Trial.Runs) GD.Print($"to be played after {Time.GetTicksMsec() * 0.001f:0.0} s");
    }

    async Task Move(string movement)
    {
        moves.Play(movement);
        moves.Seek(0f, true);
        Visible = true;
        while (moves.IsPlaying())
        {
            await Picture();
            moves.Advance(Clock.Real);
        }
    }

    async Task Work(IEnumerable<Task> steps)
    {
        ulong begun = Time.GetTicksUsec();
        foreach (Task step in steps)
        {
            bool waits = step is { IsCompleted: false };
            while (step is { IsCompleted: false }) await Picture();
            step?.GetAwaiter().GetResult(); // what went wrong in it goes wrong here
            if (!waits && Time.GetTicksUsec() - begun < Most) continue;
            if (!waits) await Picture();
            begun = Time.GetTicksUsec();
        }
    }

    /// Until everybody stands at their place, the grass has grown, the graphics card knows all it needs for this view, and the pictures come evenly.
    async Task Settle()
    {
        (low, high) = (goal, 0.97f);
        int calm = 0;
        double before = Compiled;
        for (float waited = 0f; !Called && calm < Calm && waited < Patience; waited += Clock.Real)
        {
            await Picture();
            double now = Compiled;
            Director director = Director.Instance;
            bool busy = director is { Busy: true };
            if (director != null) Tell(director.Prepared);
            calm = busy || Meadow.Sows || now != before || Clock.Real > Quick ? 0 : calm + 1;
            before = now;
        }
    }

    /// Everything the graphics card has had to learn so far.
    static double Compiled => Performance.GetMonitor(Performance.Monitor.PipelineCompilationsCanvas) + Performance.GetMonitor(Performance.Monitor.PipelineCompilationsMesh)
        + Performance.GetMonitor(Performance.Monitor.PipelineCompilationsSurface) + Performance.GetMonitor(Performance.Monitor.PipelineCompilationsDraw)
        + Performance.GetMonitor(Performance.Monitor.PipelineCompilationsSpecialization);

    /// Another scene in place of this one, standing still. share: of the bar.
    static IEnumerable<Task> Swap(string path, float share)
    {
        SceneTree tree = here.GetTree();
        if (tree.CurrentScene is Node old)
        {
            tree.Root.RemoveChild(old);
            old.QueueFree();
            yield return Beat;
        }
        if (!scenes.TryGetValue(path, out PackedScene scene))
        {
            ResourceLoader.LoadThreadedRequest(path);
            var done = new Godot.Collections.Array();
            while (ResourceLoader.LoadThreadedGetStatus(path, done) == ResourceLoader.ThreadLoadStatus.InProgress)
            {
                Tell(share * done[0].AsSingle());
                yield return Beat;
            }
            scenes[path] = scene = (PackedScene)ResourceLoader.LoadThreadedGet(path);
        }
        Tell(share);
        yield return Beat;
        Node made = scene.Instantiate();
        Still(made, true);
        tree.Root.AddChild(made);
        tree.CurrentScene = made;
        yield return Beat;
    }

    static IEnumerable<Task> Then(IEnumerable<Task> work, Action then)
    {
        foreach (Task step in work) yield return step;
        then();
    }

    static IEnumerable<Task> OpenTitle()
    {
        Draft.Settle();
        foreach (Task step in Swap(Small, 0.9f)) yield return step;
        Still(false);
    }

    static IEnumerable<Task> OpenLand(int seed, bool? draft)
    {
        if (World.Instance != null) yield break; // started by itself from the editor
        Draft.Settle(draft);
        if (Blocks.Differs) scenes.Remove(Game);
        foreach (Task step in Blocks.Lay()) yield return step;
        foreach (Task step in Swap(Game, 0.25f)) yield return step;
        foreach (Task step in Part(0.25f, 0.65f, World.Instance.Rise(seed != 0 ? seed : Chance.Range(1, int.MaxValue)))) yield return step;
        foreach (Task step in Part(0.65f, 0.92f, Director.Instance.Rehearse())) yield return step;
        Still(false);
    }

    /// Foes are only read once they are called, see BossLab.
    static IEnumerable<Task> OpenSmall(bool? draft)
    {
        Draft.Settle(draft);
        if (TestArea.Instance?.Drafted != Draft.On) foreach (Task step in Swap(Small, 0.8f)) yield return step; // else the title lies over it
        Hazards.Prepare();
        yield return null;
        Still(false);
    }

    static IEnumerable<Task> OpenClasses()
    {
        foreach (Task step in Swap(Seven, 0.9f)) yield return step;
        Still(false);
    }
}
