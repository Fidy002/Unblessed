using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace Unblessed;

/// The course of a hunt: seven warlords, each called by the bell of its own arena. The one owner of its state: interface, sound
/// and players react to its phase, nothing else tracks it. Also passes on what happens to the world: bells struck, things broken.
/// The host decides all of it.
public sealed partial class Director : Node
{
    /// How many have to fall until the run is won. Up to WorldPlan.ArenaCount.
    public const int WarlordsPerRun = 7;
    const float OmenTime = 2.9f; // seconds from the bell to the warlord
    const float BellRange = 6.5f * Arena.Larger; // metres
    const int MostBlows = 60;

    public static Director Instance { get; private set; }

    [Export] public PackedScene PlayerScene;

    /// No hunt: warlords are called by hand and nobody stays dead. See BossLab.
    public static bool Practice { get; set; }

    // ---------- the state of the run, the same on every machine ----------

    public RunPhase Phase { get; private set; }
    /// How many warlords lie dead.
    public int Felled { get; private set; }
    /// From the stroke of a bell until its warlord stands in the gate.
    public bool Called { get; private set; }

    public event Action<RunPhase> PhaseChanged;
    /// Name of the fallen, power taken.
    public event Action<string, Strength> PowerTaken;
    /// Something new to wear, for the player on this machine.
    public event Action<Item> ItemFound;

    static bool Runs => Session.Instance.Runs;
    /// Nothing is hunted and nothing has been called: a bell that still has its voice would bring the next warlord.
    public bool BellWaits => Runs && !Practice && Phase is RunPhase.Camp or RunPhase.Respite && !Called;
    /// The player on this machine stands before a bell that still has its voice.
    public bool AtBell => Player.Local is Player me && Bell.Nearest(me.GlobalPosition) is { Broken: false } bell && bell.GlobalPosition.DistanceTo(me.GlobalPosition) < BellRange;
    /// The run is over, one way or the other.
    public bool CanRiseAgain => Runs && Phase is RunPhase.Won or RunPhase.Lost && Player.Local != null;

    // ---------- host only ----------

    readonly List<Vector4> dents = new(); // so that latecomers find every bell as battered as it is
    readonly List<int> dented = new();    // the arena of each of them
    readonly List<int> smashed = new();
    readonly HashSet<int> rung = new();
    (Kind kind, Weapon weapon)[] cast;    // who comes in this run, in this order
    int calling = -1; // the arena whose bell has been struck, while its warlord is on the way
    float omen, phaseTime;
    int chosen, tried; // seeds of who is on the way. 0: none yet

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
        players = GetNode<MultiplayerSpawner>("PlayerSpawner");
        foes = GetNode<MultiplayerSpawner>("FoeSpawner");
        players.SpawnFunction = Callable.From<Variant, Node>(MakePlayer);
        foes.SpawnFunction = Callable.From<Variant, Node>(MakeWarlord);
        Session.Instance.Changed += Begin;
        Multiplayer.PeerConnected += Welcome;
        Multiplayer.PeerDisconnected += Farewell;
        Rehearse();
        Sfx.Music("Camp");
    }

    /// Everything a giant needs is read now and not in the moment it steps through the gate.
    void Rehearse()
    {
        Hazards.Prepare();
        foreach (Kind kind in System.Enum.GetValues<Kind>()) Kept.Folder("res://Art/" + kind + "/Models/", ".glb");
        Kept.Folder("res://Art/Arms/Models/", ".glb");
        Kept.Folder("res://Art/Growths/Models/", ".glb");
        Kept.Folder("res://Art/Growths/Materials/", ".tres");
        Kept.Folder("res://Data/Bodies/", ".json");
        Kept.Folder("res://Art/Effects/", ".png", ".tres");
        Kept.Folder("res://Art/Shaders/", ".gdshader");
        Kept.Folder("res://Art/Koloss/Materials/", ".tres");
        // Each kind once, for its clips have to be fitted to its bones.
        foreach (Kind kind in System.Enum.GetValues<Kind>())
        {
            WarlordBody rig = Breed.Of(kind).Body();
            AddChild(rig);
            rig.Build(WarlordGenome.Create(WarlordGenome.Find(1, 0, kind, Weapon.Maul), 0), Vector3.Down * 60f, 0f);
            rig.QueueFree();
        }
        Camps.Instance?.Rehearse();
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
        if (!Multiplayer.IsServer() || !Runs) return;
        RpcId(peer, MethodName.LandRpc, World.Instance.Plan.Seed, (int)Phase, Felled, Called, dented.ToArray(), dents.ToArray(), smashed.ToArray());
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void LandRpc(int seed, int phase, int felled, bool called, int[] bells, Vector4[] blows, int[] broken)
    {
        World.Instance.Raise(seed);
        foreach (int thing in broken) World.Instance.Thing(thing)?.Break(default, false, false);
        for (int i = 0; i < bells.Length; i++) World.Instance.Arenas[bells[i]].Bell.Batter(blows[i]);
        Called = called;
        Felled = felled;
        Phase = (RunPhase)phase;
        Sfx.Music(Phase == RunPhase.Hunt ? "Hunt" : "Camp");
        PhaseChanged?.Invoke(Phase);
        RpcId(1, MethodName.HereRpc);
    }

    /// The ground is there, now he may stand on it.
    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void HereRpc() => Admit(Multiplayer.GetRemoteSenderId());

    void Admit(long peer)
    {
        if (!Multiplayer.IsServer() || Player.All.Exists(p => p.Peer == peer)) return;
        int number = 0;
        while (Player.All.Exists(p => p.Number == number)) number++;
        (Vector3 at, float yaw) = World.Instance.StartOf(number);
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
        warlord.Prepare(say[0].AsInt32(), say[1].AsInt32(), say[2].AsInt32(), say[3].AsVector3(), say[4].AsSingle(), say[5].AsInt32());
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
        rung.Clear();
        calling = -1;
        omen = 0f;
        Felled = 0;
        cast = WarlordGenome.Deal(World.Instance.Plan.Seed, WarlordsPerRun);
        if (!Practice) Camps.Instance.Lay(World.Instance.Plan);
    }

    void SetPhase(RunPhase next)
    {
        phaseTime = 0f;
        Rpc(MethodName.PhaseRpc, (int)next, Felled);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void PhaseRpc(int next, int felled)
    {
        Phase = (RunPhase)next;
        Felled = felled;
        Called = false;
        if (Phase is not (RunPhase.Camp or RunPhase.Hunt)) Sfx.PlayFlat(Sound.Toll, 0.16f);
        Sfx.Music(Phase == RunPhase.Hunt ? "Hunt" : "Camp");
        PhaseChanged?.Invoke(Phase);
    }

    /// Anybody may ask for a new run once this one is over.
    public void RiseAgain() => RpcId(1, MethodName.RiseAgainRpc);

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void RiseAgainRpc()
    {
        if (!Multiplayer.IsServer() || Phase is not (RunPhase.Won or RunPhase.Lost)) return;
        Clear();
        int seed = NewSeed();
        Rpc(MethodName.BeginRunRpc, seed);
        Forget();
        SetPhase(RunPhase.Camp);
    }

    /// For practice: this one, there, whoever else is about.
    public void Call(int seed, int tier, Vector3 at, float yaw) => foes.Spawn(new Godot.Collections.Array { seed, tier, 1, at, yaw, Arena.Nearest(at) is Arena near && near.Holds(at) ? near.Number : -1 });

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void BeginRunRpc(int seed)
    {
        World.Instance.Raise(seed);
        Player.Local?.StartOver();
    }

    /// Host. Whatever hunts them, alive or dead, is gone.
    public void Clear()
    {
        foreach (Node foe in GetNode("../Foes").GetChildren()) { foe.GetParent().RemoveChild(foe); foe.QueueFree(); }
    }

    public override void _Process(double delta)
    {
        if (CanRiseAgain && !Title.Open && Input.IsActionJustPressed("event")) RiseAgain();
        if (!Runs || !Multiplayer.IsServer()) return;
        phaseTime += Clock.Delta;
        if (!Practice && Phase is not (RunPhase.Won or RunPhase.Lost) && phaseTime > 1f && Player.All.Count > 0 && Player.All.TrueForAll(p => p.IsDown)) SetPhase(RunPhase.Lost);
        if (calling >= 0) Choose();
        if (calling >= 0 && (omen -= Clock.Delta) <= 0f) { int arena = calling; calling = -1; Appear(World.Instance.Arenas[arena]); }
    }

    /// While the bell still tolls: one of that kind that wears what grows around its arena. A little of the search in every picture.
    void Choose()
    {
        if (tried > 0 && SkinCoat.Of(WarlordGenome.Create(tried, Felled)) == Camps.Instance.Around(calling)) { chosen = tried; return; }
        (Kind kind, Weapon weapon) = cast[Felled];
        ulong until = Time.GetTicksUsec() + 2000;
        while (Time.GetTicksUsec() < until)
        {
            tried = WarlordGenome.Find(tried > 0 ? unchecked(tried + 1) & int.MaxValue : NewSeed(), Felled, kind, weapon);
            if (SkinCoat.Of(WarlordGenome.Create(tried, Felled)) == Camps.Instance.Around(calling)) return;
        }
    }

    // ---------- bells ----------

    /// Somebody's blade has met bronze.
    public void StrikeBell(Bell bell, Vector3 from, Vector3 at, bool heavy) => RpcId(1, MethodName.StrikeBellRpc, bell.Number, from, bell.Local(at), heavy);

    /// A bell sounds once. That blow calls the warlord of its arena and breaks it; every later one only rattles.
    /// While another warlord lives it keeps its voice. at: as the bell sees it.
    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void StrikeBellRpc(int arena, Vector3 from, Vector3 at, bool heavy)
    {
        if (!Multiplayer.IsServer() || arena < 0 || arena >= World.Instance.Arenas.Length) return;
        bool calls = !Practice && !rung.Contains(arena) && calling < 0 && Phase is RunPhase.Camp or RunPhase.Respite;
        if (calls)
        {
            rung.Add(arena);
            calling = arena;
            omen = OmenTime;
        }
        bool marks = rung.Contains(arena) && dents.Count < MostBlows;
        if (marks) { dented.Add(arena); dents.Add(new Vector4(at.X, at.Y, at.Z, heavy ? 1f : 0.55f)); }
        Rpc(MethodName.RingRpc, arena, from, at, heavy, calls, marks);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void RingRpc(int arena, Vector3 from, Vector3 at, bool heavy, bool calls, bool marks)
    {
        if (calls)
        {
            Called = true;
            Player.Local?.BellCalled();
        }
        Bell bell = World.Instance.Arenas[arena].Bell;
        float force = heavy ? 1f : 0.55f;
        bell.Ring(from, at, force, calls);
        if (marks) bell.Batter(new Vector4(at.X, at.Y, at.Z, force));
    }

    /// For "--hunt": the first bell is struck and he stands right beside it.
    public void HuntAtOnce()
    {
        if (Player.Local == null) return;
        Arena arena = World.Instance.Arenas[0];
        Player.Local.GlobalPosition = arena.GlobalPosition + arena.GlobalBasis * new Vector3(0f, 0.3f, -26f);
        StrikeBell(arena.Bell, Player.Local.GlobalPosition, arena.Bell.Bronze.A, true);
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
        if (!Multiplayer.IsServer() || smashed.Contains(thing)) return;
        smashed.Add(thing);
        Rpc(MethodName.SmashedRpc, thing, from, heavy);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void SmashedRpc(int thing, Vector3 from, bool heavy) => World.Instance.Thing(thing)?.Break(from, heavy);

    // ---------- warlords ----------

    void Appear(Arena arena)
    {
        if (Phase is RunPhase.Won or RunPhase.Lost) return;
        if (Warlord.Current is Warlord last) { last.GetParent().RemoveChild(last); last.QueueFree(); }
        (Kind kind, Weapon weapon) = cast[Felled];
        int seed = chosen > 0 ? chosen : WarlordGenome.Find(NewSeed(), Felled, kind, weapon);
        chosen = tried = 0;
        Vector3 gate = arena.Gate;
        SetPhase(RunPhase.Hunt);
        foes.Spawn(new Godot.Collections.Array { seed, Felled, Mathf.Max(1, Player.All.Count), gate, Mathx.YawOf((arena.GlobalPosition - gate).Flat()), arena.Number });
    }

    /// Host, from the warlord itself.
    public void WarlordFell(Warlord fallen)
    {
        if (Practice || Phase != RunPhase.Hunt) return; // a last blow cannot undo a lost run
        Felled++;
        Rpc(MethodName.TakePowerRpc, fallen.Genome.Seed, fallen.Genome.Tier, Chance.Range(0, fallen.Genome.Strengths.Length));
        SetPhase(Felled >= WarlordsPerRun ? RunPhase.Won : RunPhase.Respite);
    }

    /// One of its strengths passes into them, what it was made of into their blades, and they are whole again.
    /// Everybody finds something of his own.
    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void TakePowerRpc(int seed, int tier, int index)
    {
        WarlordGenome genome = WarlordGenome.Create(seed, tier);
        if (Player.Local is Player me)
        {
            me.TakePower(genome.Strengths[index]);
            me.GainElement(genome.Element);
            me.Rest();
            if (Stash.Mine.Find(!Session.Instance.IsAlone) is Item found) ItemFound?.Invoke(found);
        }
        PowerTaken?.Invoke(genome.FullName, genome.Strengths[index]);
    }

    /// Host, from the last of a pack or a patrol. They leave no power behind, only the time to breathe.
    public void PackFell() => Rpc(MethodName.RestRpc);

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void RestRpc() => Player.Local?.Rest();
}
