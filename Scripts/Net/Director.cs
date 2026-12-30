using Godot;

namespace Unblessed;

/// The course of a hunt: whoever strikes the bell calls the warlord, and when it lies there the bell waits again.
/// The host decides all of it.
public sealed partial class Director : Node
{
    const float OmenTime = 2.9f; // seconds from the bell to the warlord
    const float Mourning = 5f; // seconds until everybody stands at the start again, once nobody stands at all

    public static Director Instance { get; private set; }

    [Export] public PackedScene PlayerScene;

    /// No hunt: warlords are called by hand and nobody stays dead. See BossLab.
    public static bool Practice { get; set; }

    /// The bell has been struck, and its answer is on the way.
    public bool Called { get; private set; }
    /// A blow would call something.
    public bool BellWaits => !Practice && !Called && Warlord.Current is not { IsAlive: true };

    MultiplayerSpawner players, foes;
    float omen, mourning;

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
        var rig = new FiendRig();
        AddChild(rig);
        rig.Build(WarlordGenome.Create(WarlordGenome.Find(1, 0, Kind.Koloss, Weapon.Maul), 0), Vector3.Down * 60f, 0f);
        rig.QueueFree();
    }

    // ---------- who is there ----------

    void Begin(string why)
    {
        if (!Session.Instance.Runs) return;
        Sfx.Music(null);
        if (Multiplayer.IsServer()) Welcome(1);
    }

    void Welcome(long peer)
    {
        if (!Multiplayer.IsServer() || !Session.Instance.Runs) return;
        int number = 0;
        while (Player.All.Exists(p => p.Number == number)) number++;
        (Vector3 at, float yaw) = Arena.Current.StartOf(number);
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
        warlord.Prepare(say[0].AsInt32(), say[1].AsInt32(), say[2].AsInt32(), say[3].AsVector3(), say[4].AsSingle());
        Called = false;
        Sfx.Music("Hunt");
        return warlord;
    }

    // ---------- the bell ----------

    /// Somebody's blade has met bronze.
    public void StrikeBell(Vector3 from, Vector3 at, bool heavy) => RpcId(1, MethodName.StrikeBellRpc, from, at, heavy);

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void StrikeBellRpc(Vector3 from, Vector3 at, bool heavy)
    {
        if (!Multiplayer.IsServer()) return;
        bool calls = BellWaits;
        Rpc(MethodName.RingRpc, from, at, heavy ? 1f : 0.6f, calls);
        if (calls) omen = OmenTime;
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void RingRpc(Vector3 from, Vector3 at, float force, bool calls)
    {
        if (calls)
        {
            Called = true;
            Player.Local?.BellCalled();
        }
        Arena.Current.Bell.Ring(from, at, force, calls);
    }

    void Appear()
    {
        Clear();
        int seed = WarlordGenome.Find(Chance.Range(1, int.MaxValue / 2), 0, Kind.Koloss, null);
        Vector3 gate = Arena.Current.Gate;
        foes.Spawn(new Godot.Collections.Array { seed, 0, Mathf.Max(1, Player.All.Count), gate, Mathx.YawOf((Arena.Current.GlobalPosition - gate).Flat()) });
    }

    /// For practice: this one, there, whoever else is about.
    public void Call(int seed, int tier, Vector3 at, float yaw) => foes.Spawn(new Godot.Collections.Array { seed, tier, 1, at, yaw });

    /// Host. All of them are carried away.
    public void Clear()
    {
        foreach (Node foe in GetNode("../Foes").GetChildren()) { foe.GetParent().RemoveChild(foe); foe.QueueFree(); }
    }

    public void WarlordFell(Warlord warlord)
    {
        Rpc(MethodName.QuietRpc);
        if (Practice) return;
        Strength[] strengths = warlord.Genome.Strengths;
        Rpc(MethodName.InheritRpc, warlord.Genome.Seed, warlord.Genome.Tier, Chance.Range(0, strengths.Length));
    }

    /// Name of the fallen, power taken.
    public event System.Action<string, Strength> PowerTaken;
    /// Something new to wear, for the player on this machine.
    public event System.Action<Item> ItemFound;

    /// One of its strengths passes into them, what it was made of into their blades, and they are whole again.
    /// Everybody finds something of his own.
    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void InheritRpc(int seed, int tier, int which)
    {
        WarlordGenome fallen = WarlordGenome.Create(seed, tier);
        Strength power = fallen.Strengths[which];
        if (Player.Local is Player me)
        {
            me.TakePower(power);
            me.GainElement(fallen.Element);
            me.Rest();
            if (Stash.Mine.Find(!Session.Instance.IsAlone) is Item found) ItemFound?.Invoke(found);
        }
        PowerTaken?.Invoke(fallen.FullName, power);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void QuietRpc()
    {
        Called = false;
        Sfx.Music(null);
    }

    public override void _Process(double delta)
    {
        if (!Session.Instance.Runs || !Multiplayer.IsServer()) return;
        float dt = Clock.Delta;
        if (omen > 0f && (omen -= dt) <= 0f) Appear();
        if (Practice) return;
        bool lost = Player.All.Count > 0 && Player.All.TrueForAll(p => p.IsDown);
        mourning = lost ? mourning + dt : 0f;
        if (mourning < Mourning) return;
        mourning = omen = 0f;
        Clear();
        Rpc(MethodName.QuietRpc);
        foreach (Player player in Player.All) player.RpcId(player.Peer, Player.MethodName.StartOverRpc);
    }
}
