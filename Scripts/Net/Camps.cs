using System;
using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// Who sits at the fires in the wild: packs of strays, and at every third fire a patrol of soldiers. The host sends them once
/// somebody comes near, or all of them would cost time from the beginning. What it needs to know about the land it is told in Lay.
public sealed partial class Camps : Node
{
    const float Wakes = 78f; // metres

    /// One fire: where it burns, and how what stands around it is turned.
    public readonly record struct Fire(Vector3 At, float Turn);

    public static Camps Instance { get; private set; }

    /// How many warlords lie dead. The more, the harder those who come from now on.
    public int Tier { get; set; }

    static PackedScene guard;
    static PackedScene Guard => guard ??= GD.Load<PackedScene>("res://Scenes/Actors/Soldier.tscn");
    readonly List<Material> armour = new(); // held, or it would be read anew for every patrol

    MultiplayerSpawner spawner;
    Node packs;
    Fire[] fires = Array.Empty<Fire>();
    Vector3[] arenas = Array.Empty<Vector3>();
    CoatKind[] regions = Array.Empty<CoatKind>(); // what grows on the strays around each arena
    Func<float, float, float> height;
    int land, sent;
    readonly HashSet<int> emptied = new();

    public override void _EnterTree() => Instance = this;
    public override void _ExitTree() { if (Instance == this) Instance = null; }

    public override void _Ready()
    {
        packs = GetNode("Packs");
        spawner = GetNode<MultiplayerSpawner>("Spawner");
        spawner.SpawnFunction = Callable.From<Variant, Node>(Make);
    }

    /// Host. A land in which nobody has been at any fire yet. seed: that of the land. ground: how high it is at x and z.
    public void Lay(int seed, Fire[] places, Vector3[] around, Func<float, float, float> ground)
    {
        Clear();
        (land, fires, arenas, height, Tier) = (seed, places, around, ground, 0);
        var rng = new Rng(land ^ 0x51ab3e7);
        regions = new CoatKind[arenas.Length];
        for (int i = 0; i < regions.Length; i++)
        {
            CoatKind drawn = Coats.Pick(Element.None, ref rng);
            regions[i] = rng.Chance(0.25f) ? CoatKind.None : drawn;
        }
    }

    /// Host. All of them are gone, and nobody comes until the next land is laid.
    public void Clear()
    {
        fires = Array.Empty<Fire>();
        emptied.Clear();
        foreach (Node foe in packs.GetChildren()) { packs.RemoveChild(foe); foe.QueueFree(); }
    }

    public override void _Process(double delta)
    {
        if (fires.Length == 0 || !Session.Instance.Runs || !Multiplayer.IsServer()) return;
        for (int i = 0; i < fires.Length; i++)
        {
            if (emptied.Contains(i)) continue;
            foreach (Player p in Player.All)
            {
                if ((p.GlobalPosition - fires[i].At).LengthSquared() > Wakes * Wakes) continue;
                emptied.Add(i);
                Send(i, fires[i]);
                return; // one fire in one picture is enough
            }
        }
    }

    void Send(int fire, Fire at)
    {
        if (Patrol.At(land, fire) is WeaponKind[] weapons)
        {
            // Soldiers stand around their fire and look outwards.
            for (int i = 0; i < weapons.Length; i++) Place(true, i, fire, (int)weapons[i], 0, at, at.Turn + 60f + i * 360f / weapons.Length, 2.8f);
            return;
        }
        // The strays of a camp belong to the nearest arena.
        int nearest = 0;
        for (int i = 1; i < arenas.Length; i++)
            if ((arenas[i] - at.At).Flat().LengthSquared() < (arenas[nearest] - at.At).Flat().LengthSquared()) nearest = i;
        StrayPack drawn = StrayPack.Draw(land, fire, regions.Length > 0 ? regions[nearest] : CoatKind.None);
        for (int i = 0; i < drawn.Kinds.Length; i++) Place(false, i, fire, (int)drawn.Kinds[i], (int)drawn.Coat, at, at.Turn + 120f + i * 40f, 2.6f);
    }

    void Place(bool soldier, int number, int fire, int what, int coat, Fire around, float turn, float away)
    {
        Vector3 at = around.At + Mathx.Way(turn) * away;
        at.Y = height(at.X, at.Z) + 0.15f;
        spawner.Spawn(new Godot.Collections.Array { sent++, soldier, Chance.Range(1, int.MaxValue / 2), Tier, Mathf.Max(1, Player.All.Count), number, fire, what, coat, at, turn });
    }

    /// The same on every machine.
    Node Make(Variant told)
    {
        Godot.Collections.Array say = told.AsGodotArray();
        int seed = say[2].AsInt32(), tier = say[3].AsInt32(), players = say[4].AsInt32(), number = say[5].AsInt32(), fire = say[6].AsInt32(), what = say[7].AsInt32();
        Vector3 at = say[9].AsVector3();
        float turn = say[10].AsSingle();
        if (say[1].AsBool())
        {
            var soldier = Guard.Instantiate<Soldier>();
            soldier.Name = "Soldier" + say[0].AsInt32();
            soldier.Prepare(seed, tier, players, number, fire, (WeaponKind)what, at, turn);
            return soldier;
        }
        var stray = new Stray { Name = "Stray" + say[0].AsInt32() };
        stray.Prepare(seed, tier, players, number, fire, (StrayKind)what, (CoatKind)say[8].AsInt32(), at, turn);
        return stray;
    }

    /// Host, from the last stray of a pack or the last soldier of a patrol. They leave no power behind, only the time to breathe.
    public void PackFell() => Rpc(MethodName.RestRpc);

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void RestRpc() => Player.Local?.Rest();

    /// Everything they need is read now and not in the moment somebody comes near.
    public void Rehearse()
    {
        CoatKind[] coats = { CoatKind.None, CoatKind.Fur, CoatKind.Char, CoatKind.Wax };
        for (int i = 0; i < coats.Length; i++)
        {
            var rig = new StrayRig();
            AddChild(rig);
            rig.Build(StrayGenome.Create(i + 1, 0, (StrayKind)i), coats[i], Vector3.Down * 60f, 0f);
            rig.QueueFree();
        }
        foreach (string piece in Soldier.Wears) armour.Add(Wardrobe.Cloth(piece));
        foreach (WeaponKind weapon in System.Enum.GetValues<WeaponKind>())
        {
            var soldier = Guard.Instantiate<Soldier>();
            soldier.Prepare(1, 0, 1, 0, -1, weapon, Vector3.Down * 60f, 0f);
            soldier.ProcessMode = ProcessModeEnum.Disabled;
            AddChild(soldier);
            soldier.QueueFree();
        }
    }
}
