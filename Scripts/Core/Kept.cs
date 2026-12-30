using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// Holds on to what a fight will need. The engine forgets every file nobody uses, and would read it anew
/// in the very moment a giant steps through the gate or the first blood flows.
public static class Kept
{
    static readonly Dictionary<string, Resource> held = new();

    /// Everything in this folder with one of these endings.
    public static void Folder(string folder, params string[] endings)
    {
        foreach (string file in ResourceLoader.ListDirectory(folder))
            foreach (string ending in endings)
                if (file.EndsWith(ending) && !held.ContainsKey(folder + file)) held[folder + file] = ResourceLoader.Load(folder + file);
    }
}
