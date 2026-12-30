using System;
using Godot;

namespace Unblessed;

/// Who plays with whom. Alone the engine pretends to be a host without guests, so nothing in the game needs to ask.
/// It also winds the clock of the game, before anything else moves in a picture.
public sealed partial class Session : Node
{
    public const int Port = 7777;
    const int MostGuests = 3;

    public static Session Instance { get; private set; }

    /// A game is being played on this machine.
    public bool Runs { get; private set; }
    /// Nobody else can join, so a menu may stop the world.
    public bool IsAlone => Runs && Multiplayer.MultiplayerPeer is OfflineMultiplayerPeer;
    /// Runs begins, or ends by itself. The word is for the title: why.
    public event Action<string> Changed;

    public override void _EnterTree()
    {
        Instance = this;
        ProcessPriority = int.MinValue;
        ProcessMode = ProcessModeEnum.Always;
        Multiplayer.ConnectedToServer += () => Set(true, "");
        Multiplayer.ConnectionFailed += () => Leave("Nobody answered.");
        Multiplayer.ServerDisconnected += () => Leave("The host has left.");
    }

    public override void _Process(double delta) => Clock.Tick(delta);

    public void Alone()
    {
        Multiplayer.MultiplayerPeer = new OfflineMultiplayerPeer();
        Set(true, "");
    }

    public bool Host()
    {
        var peer = new ENetMultiplayerPeer();
        if (peer.CreateServer(Port, MostGuests) != Error.Ok) { Set(false, "Port 7777 is taken."); return false; }
        Multiplayer.MultiplayerPeer = peer;
        Set(true, "");
        return true;
    }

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
        Multiplayer.MultiplayerPeer?.Close();
        Multiplayer.MultiplayerPeer = new OfflineMultiplayerPeer();
        Runs = false;
        Title.Why = why;
        foreach (Node child in GetChildren()) child.QueueFree(); // the effects, see Stage
        GetTree().CallDeferred(SceneTree.MethodName.ReloadCurrentScene);
    }

    void Set(bool runs, string why)
    {
        Runs = runs;
        Changed?.Invoke(why);
    }
}
