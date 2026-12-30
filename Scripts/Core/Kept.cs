using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace Unblessed;

/// Holds on to what a fight will need. The engine forgets every file nobody uses, and would read it anew
/// in the very moment a giant steps through the gate or the first blood flows.
public static class Kept
{
    static readonly Dictionary<string, Resource> held = new();

    /// This file, from now on for good. What is written in C# has to be held on to, or it can be cleared away in the moment it is read again.
    public static T File<T>(string path) where T : Resource
    {
        if (!held.TryGetValue(path, out Resource it)) held[path] = it = ResourceLoader.Load(path);
        return (T)it;
    }

    /// Everything in this folder with one of these endings. Step by step, see Loading: other threads read it.
    public static IEnumerable<Task> Folder(string folder, params string[] endings)
    {
        var wanted = new List<string>();
        foreach (string file in ResourceLoader.ListDirectory(folder))
            foreach (string ending in endings)
                if (file.EndsWith(ending) && !held.ContainsKey(folder + file)) wanted.Add(folder + file);
        foreach (string path in wanted) ResourceLoader.LoadThreadedRequest(path);
        foreach (string path in wanted)
        {
            while (Loading.Runs && ResourceLoader.LoadThreadedGetStatus(path) == ResourceLoader.ThreadLoadStatus.InProgress) yield return Loading.Beat;
            held[path] = ResourceLoader.LoadThreadedGet(path);
        }
    }
}
