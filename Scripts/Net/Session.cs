using System;
using Godot;

namespace Unblessed;

/// Who plays with whom. Alone the engine pretends to be a host without guests, so nothing in the game needs to ask.
/// It also winds the clock of the game, before anything else moves in a picture.
public sealed partial class Session : Node
{
    public const int Port = 7777;
    const int MostGuests = 3;
    const int Silent = 15000, Gone = 30000; // milliseconds without a word from somebody who may only be loading

    public static Session Instance { get; private set; }

    /// A game is being played on this machine.
    public bool Runs { get; private set; }
    /// Nobody else can join, so a menu may stop the world.
    public bool IsAlone => Runs && Multiplayer.MultiplayerPeer is OfflineMultiplayerPeer;
    /// Runs begins, or ends by itself. The word is for the title: why.
    public event Action<string> Changed;
    ENetMultiplayerPeer door; // open, but nobody is let in before the land is ready for them
    bool leaving;

    public override void _EnterTree()
    {
        Instance = this;
        ProcessPriority = int.MinValue;
        ProcessMode = ProcessModeEnum.Always;
        Multiplayer.ConnectedToServer += () => Director.Instance?.Await();
        Multiplayer.ConnectionFailed += () => { Multiplayer.MultiplayerPeer = new OfflineMultiplayerPeer(); Set(false, "Nobody answered."); };
        Multiplayer.PeerConnected += BearWith;
        var net = (SceneMultiplayer)Multiplayer;
        net.AuthTimeout = 0; // he may have to raise the island first. Whoever is gone is noticed all the same, see BearWith
        net.AuthCallback = Callable.From<long, byte[]>(Told);
        net.PeerAuthenticating += Tell;
        Multiplayer.ServerDisconnected += () => Leave("The host has left.");
    }

    /// Usually five seconds are enough to be given up.
    void BearWith(long peer)
    {
        if ((Multiplayer.IsServer() || peer == 1) && Multiplayer.MultiplayerPeer is ENetMultiplayerPeer net) net.GetPeer((int)peer)?.SetTimeout(0, Silent, Gone);
    }

    // Before a guest is let in he has to stand in the same scene as the host, or nothing of what he is told arrives.

    /// Host, to whoever knocks: training ground or hunt, which land, and whether it is all dolls and blocks.
    void Tell(long peer)
    {
        BearWith(peer);
        if (!Multiplayer.IsServer()) return;
        var net = (SceneMultiplayer)Multiplayer;
        net.SendAuth((int)peer, [.. BitConverter.GetBytes(World.Instance?.Plan.Seed ?? 0), (byte)(Draft.On ? 1 : 0)]);
        net.CompleteAuth((int)peer);
    }

    /// Guest: goes there, and then in. 0: the training ground.
    void Told(long peer, byte[] what)
    {
        if (Multiplayer.IsServer() || what.Length != 5) return;
        int seed = BitConverter.ToInt32(what);
        bool draft = what[4] != 0;
        if (seed == 0) Loading.Training(Knock, draft); else Loading.Hunt(Knock, seed, draft);
    }

    void Knock()
    {
        var net = (SceneMultiplayer)Multiplayer;
        if (Array.IndexOf(net.GetAuthenticatingPeers(), 1) >= 0) net.CompleteAuth(1); // else the host is gone
    }

    public override void _Process(double delta) => Clock.Tick(delta);

    public void Alone()
    {
        Multiplayer.MultiplayerPeer = new OfflineMultiplayerPeer();
        Set(true, "");
    }

    /// Whether others can come to this machine. Host lets them in.
    public bool Open()
    {
        var peer = new ENetMultiplayerPeer();
        if (peer.CreateServer(Port, MostGuests) != Error.Ok) { Set(false, "Port 7777 is taken."); return false; }
        door = peer;
        return true;
    }

    public void Host()
    {
        Multiplayer.MultiplayerPeer = door;
        door = null;
        Set(true, "");
    }

    /// Guest: the host has answered.
    public void Enter() => Set(true, "");

    public bool Join(string address)
    {
        var peer = new ENetMultiplayerPeer();
        if (peer.CreateClient(address.Trim(), Port) != Error.Ok) { Set(false, "No such address."); return false; }
        Multiplayer.MultiplayerPeer = peer;
        return true;
    }

    /// Back to the title. Everything that has happened in the arena is forgotten.
    public void Leave(string why = "")
    {
        if (leaving) return;
        leaving = true;
        Loading.Still(true); // the picture that fades away
        Loading.Behind(() => End(why));
        Loading.Title();
    }

    void End(string why)
    {
        leaving = false;
        Multiplayer.MultiplayerPeer?.Close();
        Multiplayer.MultiplayerPeer = new OfflineMultiplayerPeer();
        Runs = false;
        Title.Why = why;
        foreach (Node child in GetChildren()) child.QueueFree(); // the effects, see Stage
    }

    void Set(bool runs, string why)
    {
        Runs = runs;
        Changed?.Invoke(why);
    }
}
