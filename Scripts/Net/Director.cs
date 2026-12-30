using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace Unblessed;

/// The course of a hunt: six arenas, in each of them a guardian that waits before its bell. Once it is slain the bell can be rung, and once
/// all six have rung the way to the seventh is open. Its bell ends the hunt. The one owner of its state: interface, sound
/// and players react to it, nothing else tracks it. Also passes on what happens to the world: bells struck, things broken.
/// The host decides all of it.
public sealed partial class Director : Node
{
    /// How many have to fall until the run is won: one for every arena.
    public const int WarlordsPerRun = WorldPlan.ArenaCount;
    /// What the guardians are grown for. Their numbers follow the hunt, see Warlord.RiseRpc.
    public const int GuardianTier = 1;
    const float LastToll = 2.9f; // seconds from the last bell to the end
    const float SearchTime = 0.3f; // seconds, for a guardian that wears what grows around its arena
    const int MostBlows = 60;

    public static Director Instance { get; private set; }

    [Export] public PackedScene PlayerScene;

    /// No hunt: warlords are called by hand and nobody stays dead. See BossLab and TrainingGround.
    public static bool Practice { get; set; }

    // ---------- the state of the run, the same on every machine ----------

    public RunPhase Phase { get; private set; }
    /// How many warlords lie dead.
    public int Felled { get; private set; }
    readonly Watch[] watches = new Watch[WorldPlan.ArenaCount];
    /// How it stands with the bell of this arena.
    public Watch WatchOf(int arena) => watches[arena];
    /// All bells but the last have rung.
    public bool WayOpen { get; private set; }
    /// A real hunt, not the title and not practice.
    public bool Hunts => Runs && !Practice;

    public event Action<RunPhase> PhaseChanged;
    /// The guardian of this arena has fallen (Freed), or its bell has been rung (Rung).
    public event Action<int, Watch> WatchChanged;

    static bool Runs => Session.Instance.Runs;
    /// The run is over, one way or the other.
    public bool CanRiseAgain => Runs && Phase is RunPhase.Won or RunPhase.Lost && Player.Local != null && Spoils.Instance is not { Wanted: true };

    // ---------- host only ----------

    readonly List<Vector4> dents = new(); // so that latecomers find every bell as battered as it is
    readonly List<int> dented = new();    // the arena of each of them
    readonly List<int> smashed = new();
    readonly List<int> raised = new();    // the arenas whose gate is open
    (Kind kind, Weapon weapon)[] cast;    // who waits in which arena
    int posted = WorldPlan.ArenaCount;    // so many of them stand at their bells
    int tried;       // seed of the next one. 0: none yet
    float searched;  // seconds spent on it
    float ending;    // seconds until the hunt is over. 0: it is not
    float phaseTime;

    MultiplayerSpawner players, foes;

    public override void _EnterTree() => Instance = this;

    public override void _ExitTree()
    {
        if (Instance == this) Instance = null;
        Session.Instance.Changed -= Begin;
        Multiplayer.PeerConnected -= Welcome;
        Multiplayer.PeerDisconnected -= Farewell;
    }

    public override void _Ready()
    {
        AddChild(new Spoils());
        players = GetNode<MultiplayerSpawner>("PlayerSpawner");
        foes = GetNode<MultiplayerSpawner>("FoeSpawner");
        players.SpawnFunction = Callable.From<Variant, Node>(MakePlayer);
        foes.SpawnFunction = Callable.From<Variant, Node>(told => told.VariantType == Variant.Type.Vector4 ? Sandbag.Of(told.AsVector4()) : MakeWarlord(told));
        Session.Instance.Changed += Begin;
        Multiplayer.PeerConnected += Welcome;
        Multiplayer.PeerDisconnected += Farewell;
        if (!Loading.Runs && World.Instance != null) Loading.Now(Rehearse());
        Sfx.Music("Camp");
    }

    /// What giants of these kinds are made of, folder by folder.
    static List<IEnumerable<Task>> Files(params Kind[] kinds)
    {
        var files = new List<IEnumerable<Task>>();
        foreach (Kind kind in kinds) if (System.Enum.IsDefined(kind)) files.Add(Kept.Folder("res://Art/" + kind + "/Models/", ".glb"));
        files.Add(Kept.Folder("res://Art/Arms/Models/", ".glb"));
        files.Add(Kept.Folder("res://Art/Growths/Models/", ".glb"));
        files.Add(Kept.Folder("res://Art/Growths/Materials/", ".tres"));
        files.Add(Kept.Folder("res://Data/Bodies/", ".json"));
        files.Add(Kept.Folder("res://Art/Effects/", ".png", ".tres"));
        files.Add(Kept.Folder("res://Art/Shaders/", ".gdshader"));
        if (Cast.Dolls) { files.Add(Kept.Folder("res://Art/Mannequin/", "Mannequin.glb")); files.Add(Kept.Folder("res://Art/Mannequin/Weapons/", ".glb")); }
        if (Array.IndexOf(kinds, Kind.Koloss) >= 0) files.Add(Kept.Folder("res://Art/Koloss/Materials/", ".tres"));
        return files;
    }

    /// For the training ground: only what this one needs.
    public static IEnumerable<Task> Fetch(Kind kind)
    {
        foreach (IEnumerable<Task> folder in Files(kind)) foreach (Task step in folder) yield return step;
    }

    /// Everything a giant needs is read now and not in the middle of the game. Step by step, see Loading.
    public IEnumerable<Task> Rehearse()
    {
        Hazards.Prepare();
        yield return null;
        List<IEnumerable<Task>> files = Files(Cast.Kinds);
        for (int i = 0; i < files.Count; i++)
        {
            foreach (Task step in files[i]) yield return step;
            Loading.Tell(0.5f * i / files.Count);
        }
        // The hero as well: fitting his movements takes most of a second.
        LookStage.Hero(this, 0f).QueueFree();
        yield return null;
        // Each kind once, for its clips have to be fitted to its bones, and with another weapon each, so that those are there as well.
        int next = (int)Weapon.Maul;
        foreach (Kind kind in Cast.Kinds)
        {
            WarlordBody rig = Breed.Of(kind).Body();
            AddChild(rig);
            rig.Build(WarlordGenome.Create(WarlordGenome.Find(1, 0, kind, (Weapon)(next++ % 7)), 0), Vector3.Down * 60f, 0f);
            rig.QueueFree();
            Loading.Tell(0.5f + 0.02f * next);
            yield return null;
        }
        if (Camps.Instance != null) foreach (Task step in Camps.Instance.Rehearse()) yield return step;
    }

    // ---------- while the land is not there yet ----------

    bool unsettled; // this machine waits for a new land, or builds it
    readonly Queue<Action> later = new(); // what has happened on the new one in the meantime
    Func<IEnumerable<Task>> told; // the land the host has told a guest about

    /// Host: some guardians or coats are still missing.
    public bool Busy => Hunts && Multiplayer.IsServer() && (posted < WorldPlan.ArenaCount || Camps.Instance is { Dresses: true });
    /// 0 to 1, how many of the guardians stand at their bells.
    public float Prepared => Hunts && Multiplayer.IsServer() ? posted / (float)WorldPlan.ArenaCount : 0f;

    /// True: the land this is about is still missing, and it will be done as soon as it is there.
    bool Later(Action what)
    {
        if (unsettled) later.Enqueue(what);
        return unsettled;
    }

    void Settled()
    {
        unsettled = false;
        while (!unsettled && later.TryDequeue(out Action next)) next();
    }

    /// Guest: from now on the host tells what happens. It has to wait until his land is the same as the host's.
    public void Await()
    {
        unsettled = true;
        Loading.Behind(Arrive);
    }

    IEnumerable<Task> Arrive()
    {
        Session.Instance.Enter();
        while (told == null && !Loading.Called) yield return Loading.Beat;
        if (told == null) yield break; // the host is gone
        foreach (Task step in Loading.Part(0f, 0.8f, told())) yield return step;
        while (Player.Local == null && !Loading.Called) yield return Loading.Beat;
    }

    /// Another land, with everything standing still until it is there.
    static IEnumerable<Task> Raise(int seed)
    {
        Loading.Still(true);
        foreach (Task step in World.Instance.Rise(seed)) yield return step;
        Loading.Still(false);
    }

    // ---------- who is there ----------

    void Begin(string why)
    {
        if (!Runs || !Multiplayer.IsServer()) return;
        Forget();
        SetPhase(Practice ? RunPhase.Hunt : RunPhase.Camp);
        Admit(1);
    }

    /// Whoever comes in hears first which land this is and what has happened to it.
    void Welcome(long peer)
    {
        if (!Multiplayer.IsServer() || !Runs || Later(() => Welcome(peer))) return;
        RpcId(peer, MethodName.LandRpc, World.Instance?.Plan.Seed ?? 0, (int)Phase, Felled, Array.ConvertAll(watches, w => (int)w), dented.ToArray(), dents.ToArray(), smashed.ToArray(), raised.ToArray());
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void LandRpc(int seed, int phase, int felled, int[] stand, int[] bells, Vector4[] blows, int[] broken, int[] open) =>
        told = () => Land(seed, phase, felled, stand, bells, blows, broken, open);

    IEnumerable<Task> Land(int seed, int phase, int felled, int[] stand, int[] bells, Vector4[] blows, int[] broken, int[] open)
    {
        // On the training ground there is no land. Foes come there in the middle of the game, so what they all share is read now.
        if (World.Instance != null) foreach (Task step in Raise(seed)) yield return step;
        else foreach (IEnumerable<Task> folder in Files()) foreach (Task step in folder) yield return step;
        foreach (int thing in broken) World.Instance.Thing(thing)?.Break(default, false, false);
        foreach (int arena in open) World.Instance.Arenas[arena].Gate?.Raise(false);
        for (int i = 0; i < bells.Length; i++) World.Instance.Arenas[bells[i]].Bell.Batter(blows[i]);
        for (int i = 0; i < stand.Length; i++) watches[i] = (Watch)stand[i];
        WayOpen = Opened;
        Felled = felled;
        Phase = (RunPhase)phase;
        Sfx.Music(Phase == RunPhase.Hunt ? "Hunt" : "Camp");
        PhaseChanged?.Invoke(Phase);
        Settled();
        RpcId(1, MethodName.HereRpc);
    }

    /// The ground is there, now he may stand on it.
    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void HereRpc()
    {
        Here(Multiplayer.GetRemoteSenderId());
    }

    void Here(long peer)
    {
        if (Later(() => Here(peer))) return;
        if (!System.Array.Exists(Multiplayer.GetPeers(), p => p == peer)) return; // gone again while the host was loading
        if (Multiplayer.IsServer()) foreach (Node foe in GetNode("../Foes").GetChildren()) (foe as Warlord)?.Greet(peer);
        Admit(peer);
    }

    void Admit(long peer)
    {
        if (!Multiplayer.IsServer() || Player.All.Exists(p => p.Peer == peer)) return;
        int number = 0;
        while (Player.All.Exists(p => p.Number == number)) number++;
        (Vector3 at, float yaw) = World.Beginning(number);
        players.Spawn(new Godot.Collections.Array { peer, number, at, yaw });
    }

    void Farewell(long peer)
    {
        if (Multiplayer.IsServer()) Player.All.Find(p => p.Peer == peer)?.QueueFree();
    }

    Node MakePlayer(Variant told)
    {
        Godot.Collections.Array say = told.AsGodotArray();
        var player = PlayerScene.Instantiate<Player>();
        player.Prepare(say[0].AsInt32(), say[1].AsInt32(), say[2].AsVector3(), say[3].AsSingle());
        return player;
    }

    Node MakeWarlord(Variant told)
    {
        Godot.Collections.Array say = told.AsGodotArray();
        var warlord = new Warlord { Name = "Warlord" + say[0].AsInt32() };
        warlord.Prepare(say[0].AsInt32(), say[1].AsInt32(), say[2].AsInt32(), say[3].AsVector3(), say[4].AsSingle(), say[5].AsInt32(), say[6].AsBool(), say.Count > 7 ? say[7].AsInt32() : 0);
        return warlord;
    }

    // ---------- the run ----------

    static int NewSeed() => Chance.Range(1, int.MaxValue / 2);

    /// Host: a world in which nothing has happened.
    void Forget()
    {
        dents.Clear();
        dented.Clear();
        smashed.Clear();
        raised.Clear();
        ending = searched = 0f;
        tried = 0;
        Felled = 0;
        if (Practice) return;
        cast = Cast.Deal(World.Instance.Plan.Seed, WarlordsPerRun);
        Camps.Instance.Lay(World.Instance.Plan);
        posted = 0;
    }

    void SetPhase(RunPhase next)
    {
        phaseTime = 0f;
        Rpc(MethodName.PhaseRpc, (int)next, Felled);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void PhaseRpc(int next, int felled)
    {
        if (Later(() => PhaseRpc(next, felled))) return;
        bool heavier = felled > Felled;
        Phase = (RunPhase)next;
        Felled = felled;
        if (heavier || Phase is RunPhase.Won or RunPhase.Lost) Sfx.PlayFlat(Sound.Toll, 0.16f);
        Sfx.Music(Phase == RunPhase.Hunt ? "Hunt" : "Camp");
        PhaseChanged?.Invoke(Phase);
    }

    /// Anybody may ask for a new run once this one is over.
    public void RiseAgain() => RpcId(1, MethodName.RiseAgainRpc);

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void RiseAgainRpc()
    {
        if (!Multiplayer.IsServer() || Phase is not (RunPhase.Won or RunPhase.Lost) || unsettled) return;
        Rpc(MethodName.BeginRunRpc, NewSeed());
    }

    /// For practice: this one, there, whoever else is about.
    public void Call(int seed, int tier, Vector3 at, float yaw) => Put(seed, tier, at, yaw, Arena.Nearest(at) is Arena near && near.Holds(at) ? near.Number : -1, false);

    /// Host. This one, and what it rides or leads on a chain, if it does.
    void Put(int seed, int tier, Vector3 at, float yaw, int arena, bool waits)
    {
        int mount = 0;
        if (WarlordGenome.Create(seed, tier).Breed.Type is BodyType its && BodyType.Called(its.Mount != "" ? its.Mount : its.Leads) is BodyType beast)
        {
            mount = WarlordGenome.Find(NewSeed(), tier, beast.Kind, null);
            foes.Spawn(new Godot.Collections.Array { mount, tier, 1, its.Mount != "" ? at : at + Mathx.Way(yaw + 90f) * 5f, yaw, arena, waits });
        }
        foes.Spawn(new Godot.Collections.Array { seed, tier, 1, at, yaw, arena, waits, mount });
    }

    /// Host, for the training ground: the sandbag, there.
    public void Hang(Vector3 at, float yaw) => foes.Spawn(new Vector4(at.X, at.Y, at.Z, yaw));

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void BeginRunRpc(int seed)
    {
        if (Later(() => BeginRunRpc(seed))) return;
        unsettled = true;
        Loading.Behind(() => Renew(seed));
    }

    IEnumerable<Task> Renew(int seed)
    {
        if (Multiplayer.IsServer()) Clear();
        Spoils.Instance.Gather();
        Array.Clear(watches);
        WayOpen = false;
        Felled = 0;
        foreach (Task step in Loading.Part(0f, 0.8f, Raise(seed))) yield return step;
        Player.Local?.StartOver();
        unsettled = false;
        if (Multiplayer.IsServer())
        {
            Forget();
            SetPhase(RunPhase.Camp);
        }
        Settled();
    }

    /// Host. Whatever hunts them, alive or dead, is gone. The sandbag hunts nobody.
    public void Clear()
    {
        Camps.Instance?.Clear();
        foreach (Node foe in GetNode("../Foes").GetChildren()) if (foe is not Sandbag) { foe.GetParent().RemoveChild(foe); foe.QueueFree(); }
    }

    public override void _Process(double delta)
    {
        if (CanRiseAgain && !Title.Open && !Loading.Runs && Input.IsActionJustPressed("event")) RiseAgain();
        if (!Runs || !Multiplayer.IsServer()) return;
        phaseTime += Clock.Delta;
        if (!Practice && Phase is not (RunPhase.Won or RunPhase.Lost) && phaseTime > 1f && Player.All.Count > 0 && Player.All.TrueForAll(p => p.IsDown)) SetPhase(RunPhase.Lost);
        if (posted < WorldPlan.ArenaCount && Choose()) Post(World.Instance.Arenas[posted++]);
        if (ending > 0f && (ending -= Clock.Delta) <= 0f && Phase != RunPhase.Lost) SetPhase(RunPhase.Won);
    }

    static int TierOf(int arena) => arena == WorldPlan.Last ? WorldPlan.Last : GuardianTier;

    /// Who is to guard the next arena: one of its kind that wears what grows around there. A little of the search in every picture.
    /// True once it is found, or has taken too long.
    bool Choose()
    {
        int tier = TierOf(posted);
        (Kind kind, Weapon weapon) = cast[posted];
        ulong begun = Time.GetTicksUsec();
        while (Time.GetTicksUsec() < begun + (Loading.Runs ? 9000ul : 2000ul))
        {
            tried = WarlordGenome.Find(tried > 0 ? unchecked(tried + 1) & int.MaxValue : NewSeed(), tier, kind, weapon);
            if (Cast.Dolls || posted == WorldPlan.Last || SkinCoat.Of(WarlordGenome.Create(tried, tier)) == Camps.Instance.Around(posted)) return true;
        }
        searched += (Time.GetTicksUsec() - begun) * 1e-6f;
        return searched > SearchTime;
    }

    /// It waits there from now on, seen by everybody.
    void Post(Arena arena)
    {
        (Vector3 at, float yaw) = arena.Post;
        int tier = TierOf(arena.Number);
        WarlordGenome first = WarlordGenome.Create(tried, tier);
        if (first.Breed.Partner is Kind with)
        {
            int second = WarlordGenome.Find(NewSeed(), tier, with, null);
            Vector3 aside = Mathx.Way(yaw + 90f) * (0.5f * (first.Breed.Radius(first) + Breed.Of(with).Radius(WarlordGenome.Create(second, tier))) + 1.5f);
            Put(second, tier, at - aside, yaw, arena.Number, true);
            at += aside;
        }
        Put(tried, tier, at, yaw, arena.Number, true);
        tried = 0;
        searched = 0f;
    }

    // ---------- bells ----------

    /// Somebody's blade has met bronze.
    public void StrikeBell(Bell bell, Vector3 from, Vector3 at, bool heavy) => RpcId(1, MethodName.StrikeBellRpc, bell.Number, from, bell.Local(at), heavy);

    /// A bell sounds once, and that breaks it; every later blow only rattles. While its guardian lives nobody gets to it.
    /// at: as the bell sees it.
    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void StrikeBellRpc(int arena, Vector3 from, Vector3 at, bool heavy)
    {
        if (Later(() => StrikeBellRpc(arena, from, at, heavy))) return;
        if (!Multiplayer.IsServer() || arena < 0 || arena >= World.Instance.Arenas.Length || Hunts && watches[arena] == Watch.Guarded) return;
        bool sounds = Hunts && watches[arena] == Watch.Freed && Phase is not (RunPhase.Won or RunPhase.Lost);
        bool marks = (sounds || watches[arena] == Watch.Rung) && dents.Count < MostBlows;
        if (marks) { dented.Add(arena); dents.Add(new Vector4(at.X, at.Y, at.Z, heavy ? 1f : 0.55f)); }
        Rpc(MethodName.RingRpc, arena, from, at, heavy, sounds, marks);
        if (!sounds) return;
        Rpc(MethodName.WatchRpc, arena, (int)Watch.Rung);
        if (arena == WorldPlan.Last) ending = LastToll;
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void RingRpc(int arena, Vector3 from, Vector3 at, bool heavy, bool sounds, bool marks)
    {
        if (Later(() => RingRpc(arena, from, at, heavy, sounds, marks))) return;
        if (sounds) Player.Local?.BellCalled();
        Bell bell = World.Instance.Arenas[arena].Bell;
        float force = heavy ? 1f : 0.55f;
        bell.Ring(from, at, force, sounds);
        if (marks) bell.Batter(new Vector4(at.X, at.Y, at.Z, force));
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void WatchRpc(int arena, int next)
    {
        if (Later(() => WatchRpc(arena, next))) return;
        watches[arena] = (Watch)next;
        bool opens = Opened && !WayOpen;
        WayOpen = Opened;
        if (opens) Sfx.PlayFlat(Sound.Toll, 0.5f); // heard wherever they are
        WatchChanged?.Invoke(arena, watches[arena]);
    }

    bool Opened => Array.TrueForAll(watches[..WorldPlan.Last], w => w == Watch.Rung);

    /// For "--hunt": he stands before the first guardian.
    public void HuntAtOnce()
    {
        if (Player.Local == null) return;
        Arena arena = World.Instance.Arenas[0];
        (Vector3 at, float yaw) = arena.Post;
        Player.Local.Place(at + Mathx.Way(yaw) * 30f + Vector3.Up * 0.3f, yaw + 180f);
    }

    // ---------- things ----------

    /// From whoever broke it. On his own machine it falls apart at once.
    public void Smash(Breakable thing, Vector3 from, bool heavy)
    {
        thing.Break(from, heavy);
        RpcId(1, MethodName.SmashRpc, thing.Number, from, heavy);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void SmashRpc(int thing, Vector3 from, bool heavy)
    {
        if (Later(() => SmashRpc(thing, from, heavy))) return;
        if (!Multiplayer.IsServer() || smashed.Contains(thing)) return;
        smashed.Add(thing);
        Rpc(MethodName.SmashedRpc, thing, from, heavy);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void SmashedRpc(int thing, Vector3 from, bool heavy)
    {
        if (!Later(() => SmashedRpc(thing, from, heavy))) World.Instance?.Thing(thing)?.Break(from, heavy);
    }

    // ---------- gates ----------

    /// Somebody has pulled a lever of this one.
    public void Raise(Portcullis gate) => RpcId(1, MethodName.RaiseRpc, gate.Number);

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void RaiseRpc(int arena)
    {
        if (Later(() => RaiseRpc(arena))) return;
        if (!Multiplayer.IsServer() || arena < 0 || arena >= World.Instance.Arenas.Length || World.Instance.Arenas[arena].Gate == null || raised.Contains(arena)) return;
        raised.Add(arena);
        Rpc(MethodName.RaisedRpc, arena);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void RaisedRpc(int arena)
    {
        if (!Later(() => RaisedRpc(arena))) World.Instance.Arenas[arena].Gate?.Raise();
    }

    // ---------- warlords ----------

    /// Host. The last one is out of reach until the way is open.
    public bool MayRise(int arena) => Phase is not (RunPhase.Won or RunPhase.Lost) && (arena != WorldPlan.Last || WayOpen);

    /// Host, from a guardian that somebody has roused.
    public void GuardianRises() { if (Phase != RunPhase.Hunt) SetPhase(RunPhase.Hunt); }

    /// Host, from one that has been left alone, or has fallen.
    public void GuardianRests()
    {
        if (Phase == RunPhase.Hunt && !Foe.All.Exists(f => f is Warlord { Awake: true, IsAlive: true })) SetPhase(RunPhase.Respite);
    }

    /// Host, from the warlord itself. The ban on its bell breaks; the bell is rung by those who have earned it.
    public void WarlordFell(Warlord fallen)
    {
        if (Practice || Phase is RunPhase.Won or RunPhase.Lost) return; // a last blow cannot undo a lost run
        if (fallen.Partner != null) return; // of two the last one frees the bell
        Rpc(MethodName.SpoilsRpc, (int)fallen.Genome.Element, fallen.GlobalPosition, fallen.Radius, Spoils.Instance.Roll(fallen.GlobalPosition));
        Rpc(MethodName.WatchRpc, fallen.Guards, (int)Watch.Freed);
        Felled++;
        Rpc(MethodName.PhaseRpc, (int)Phase, Felled);
        GuardianRests();
    }

    /// What it was made of passes into their blades, and they are whole again. What else it leaves behind they have to pick up.
    /// left: see Spoils.Roll.
    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void SpoilsRpc(int element, Vector3 at, float girth, Godot.Collections.Array left)
    {
        if (Player.Local is not Player me) return;
        me.GainElement((Element)element);
        me.Rest();
        Spoils.Instance.Drop(at, girth, left);
    }

    /// Host, from the last of a pack or a patrol. They leave nothing behind, only the time to breathe.
    public void PackFell() => Rpc(MethodName.RestRpc);

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void RestRpc() => Player.Local?.Rest();
}
