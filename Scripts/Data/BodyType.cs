using System;
using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// Hand: takes any weapon. Maw: takes any blade between its teeth. Own: it cuts by itself, a claw, a horn, a hoof.
public enum GripKind : byte { Hand, Maw, Own }

/// All there is to know about one sort of body: a file in Data/Bodies and nothing else. Its movements lie in Animations, in a folder of
/// the same name. What it holds, and what it does with that, is up to the weapon.
[Tool, GlobalClass]
public sealed partial class BodyType : Resource
{
    const string Folder = "res://Data/Bodies/";

    [Export] public string Title = "";
    /// Only for trying things out: it can be called in the boss lab, and comes in a hunt only as long as Cast says so.
    [Export] public bool Trial;
    /// Its bones, the first one called pelvis, and what is to be seen of it.
    [Export] public PackedScene Model;

    [ExportGroup("Build")]
    /// So many times as large as its model.
    [Export] public float Size = 3f;
    /// Metres of the model: to the top of its skull, and how much around its middle nothing may enter.
    [Export] public float Tall = 1.8f, Wide = 0.3f;
    /// Times a man: 1 for a slender giant, 1.6 for a mountain.
    [Export] public float Bulk = 1.2f;
    /// Metres a second it walks, and times how fast it turns.
    [Export] public float Pace = 4.5f, Turns = 1f;
    /// Metres of the model to where a blow from above meets the ground, and to the end of its own reach.
    [Export] public float Front = 1f, Reach = 1.2f;

    [ExportGroup("Bones")]
    /// From the hips to the neck: what gives when it is struck.
    [Export] public string[] Spine = Array.Empty<string>();
    [Export] public BodyLeg[] Legs = Array.Empty<BodyLeg>();
    /// From the hips to the tip: what it winds over the ground with instead of legs, see Coils. Blows that cut with something called tail_ move it themselves.
    [Export] public string[] Tail = Array.Empty<string>();
    /// Times as large as itself is what it holds.
    [Export] public float Arms = 1f;
    [Export] public BodyGrip[] Grips = Array.Empty<BodyGrip>();
    [Export] public BodyPart[] Flesh = Array.Empty<BodyPart>();
    /// Where it is open while it is down, seen from this bone.
    [Export] public string WeakBone = "chest";
    [Export] public Vector3 Weak;

    /// What it can do without any weapon.
    [ExportGroup("Fighting")]
    [Export] public Moveset Own;

    [ExportGroup("Flight")]
    [Export] public bool Flies;
    /// Metres above the ground, around the middle of its arena, and a second.
    [Export] public float High = 11f, Circle = 17f, Soars = 12f;

    /// Where somebody sits on it. Empty: nobody can.
    [ExportGroup("Riding")]
    [Export] public string SeatBone = "";
    [Export] public Vector3 Seat;
    /// The body it comes riding on, by the name of its file. Empty: it walks.
    [Export] public string Mount = "";
    /// Metres of its model its hips are above its feet in the saddle.
    [Export] public float Sits = 0.95f;

    /// The body it comes with on a chain, by the name of its file. Empty: it leads nobody. How long the chain is, in metres of its model.
    [ExportGroup("Chain")]
    [Export] public string Leads = "";
    [Export] public float Leash = 4.6f;
    /// It is always on somebody's chain or under somebody's saddle and never comes by itself.
    [Export] public bool Led;
    /// Where the chain is held, or where it hangs from the one that is led.
    [Export] public string ChainBone = "";
    [Export] public Vector3 ChainAt;

    public string Name => ResourcePath.GetFile().GetBaseName();

    static BodyType[] all;
    /// Every one there is, in the same order on every machine.
    public static IReadOnlyList<BodyType> All => all ??= Read();

    static BodyType[] Read()
    {
        var files = new List<string>();
        foreach (string file in DirAccess.GetFilesAt(Folder))
        {
            string name = file.TrimSuffix(".remap");
            if (name.EndsWith(".tres") || name.EndsWith(".res")) files.Add(name);
        }
        files.Sort(string.CompareOrdinal);
        return files.ConvertAll(f => GD.Load<BodyType>(Folder + f)).ToArray();
    }

    /// The first number that is not one of those who have a folder in Art of their own.
    static readonly int first = Enum.GetValues<Kind>().Length;
    /// Null: it is one of the old ones.
    public static BodyType Of(Kind kind) => (int)kind >= first && (int)kind - first < All.Count ? All[(int)kind - first] : null;
    public Kind Kind => (Kind)(first + Array.IndexOf((BodyType[])All, this));
    public static BodyType Called(string name) => Array.Find((BodyType[])All, b => b.Name == name);
}
