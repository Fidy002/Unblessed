using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace Unblessed;

/// What the places of the island are built of. For now plain white building blocks, so that ways, heights and fights can be made right on them first.
/// Everything finished stays where it is: whatever has a scene of the same name under Scenes/Blocks is replaced by that while the game runs.
/// To give a single thing its final looks, take its scene away from there. The blocks come from Tools/build_island_blocks.py.
public static class Blocks
{
    /// The one switch. False: walls, ruins, props and rocks are the finished ones again, just as they were.
    public static readonly bool On = true;

    const string Finished = "res://Scenes/", Plain = "res://Scenes/Blocks/";
    static readonly string[] folders = { "Modules/", "Modules/Chapel/", "Modules/Foundry/", "Land/", "Biomes/", "Fort/" };

    static readonly Dictionary<string, PackedScene> laid = new(), before = new(); // held, or the engine would read the finished ones after all

    /// Has to be done before anything of the island is loaded. Step by step, see Loading.
    public static IEnumerable<Task> Lay()
    {
        if (!On || laid.Count > 0) yield break;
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
