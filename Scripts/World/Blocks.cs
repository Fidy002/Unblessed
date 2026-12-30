using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace Unblessed;

/// What the places of the island are built of. In admin mode plain white building blocks, so that ways, heights and fights can be made right on them first.
/// Everything finished stays where it is: whatever has a scene of the same name under Scenes/Blocks is replaced by that while the game runs.
/// To give a single thing its final looks, take its scene away from there. The blocks come from Tools/build_island_blocks.py.
public static class Blocks
{
    /// False: walls, ruins, props and rocks are the finished ones.
    public static bool On => Draft.On;

    const string Finished = "res://Scenes/", Plain = "res://Scenes/Blocks/";
    static readonly string[] folders = { "Modules/", "Modules/Chapel/", "Modules/Foundry/", "Land/", "Biomes/", "Fort/" };

    /// What is put together from those. They hold on to whatever was there when they were read, so they are read anew after every change.
    static readonly string[] wholes = { "Arenas/Chapel", "Arenas/FortressRuin", "Arenas/Foundry", "Fort/SnowFort", "World", "Main" };

    static readonly Dictionary<string, PackedScene> laid = new(), before = new(); // held, or the engine would read the finished ones after all

    /// The island as it was read last is not built of what is wanted now.
    public static bool Differs => On != laid.Count > 0;

    /// Lays them, or takes them away again. Has to be done before anything of the island is loaded. Step by step, see Loading.
    public static IEnumerable<Task> Lay()
    {
        if (!Differs) yield break;
        foreach (string whole in wholes)
        {
            string path = Finished + whole + ".tscn";
            if (ResourceLoader.HasCached(path)) ResourceLoader.GetCachedRef(path).ResourcePath = ""; // forgotten
        }
        if (!On)
        {
            // Without them in its place the finished one is read again.
            foreach ((string path, PackedScene block) in laid) block.TakeOverPath(Plain + path);
            laid.Clear();
            before.Clear();
            yield break;
        }
        foreach (string folder in folders)
        {
            // Started at the snow fort, that one is shown as it is meant to become.
            if (folder == "Fort/" && Array.IndexOf(OS.GetCmdlineUserArgs(), "--fort") >= 0) continue;
            foreach (string file in ResourceLoader.ListDirectory(Plain + folder))
            {
                if (!file.EndsWith(".tscn")) continue;
                string path = folder + file;
                if (file.StartsWith("Rock")) before[path] = GD.Load<PackedScene>(Finished + path);
                var block = GD.Load<PackedScene>(Plain + path);
                block.TakeOverPath(Finished + path);
                laid[path] = block;
                yield return null;
            }
        }
    }

    /// What lies about in the snow keeps its looks: snow lies on it, and its tracks run around it.
    public static PackedScene InSnow(PackedScene thing) => On && before.TryGetValue(thing.ResourcePath[Finished.Length..], out PackedScene old) ? old : thing;
}
