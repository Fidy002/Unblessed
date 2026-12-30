using System;
using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// Hand: takes any weapon. Maw: takes any blade between its teeth. Own: it cuts by itself, a claw, a horn, a hoof.
public enum GripKind : byte { Hand, Maw, Own }

/// All there is to know about one sort of body: a file in Data/Bodies and nothing else. Its movements lie in Animations, in a folder of
/// the same name. What it holds, and what it does with that, is up to the weapon.
[GlobalClass]
public sealed partial class BodyType : Resource
{
    const string Folder = "res://Data/Bodies/";

    [Export] public string Title = "";
    /// Only for trying things out: it can be called in the boss lab and comes nowhere else.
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

/// A leg: two bones and what stands on the ground, and the way its knee goes if it is stretched so far that nobody can tell.
[GlobalClass]
public sealed partial class BodyLeg : Resource
{
    [Export] public string Upper = "", Lower = "", Foot = "";
    [Export] public Vector3 Knee = new(0f, 0f, 1f);
    /// Metres of the model around it that nobody walks through.
    [Export] public float Thick = 0.15f;
}

/// Something it can strike with, or hold what it strikes with.
[GlobalClass]
public sealed partial class BodyGrip : Resource
{
    [Export] public string Name = "", Bone = "";
    [Export] public GripKind Kind;
    /// Of the bone: where it begins to cut, and where it ends. In metres of the model, as is how thick it is.
    [Export] public Vector3 Heel, Tip;
    [Export] public float Thick = 0.1f;
}

/// Where it can be hit: from one bone to another, and so much beyond it.
[GlobalClass]
public sealed partial class BodyPart : Resource
{
    [Export] public string From = "", To = "";
    [Export] public float Radius = 0.15f, Beyond = 1f;
    /// Whether that counts as its head or its feet.
    [Export] public Spot Spot;
    /// Its middle is where a blow goes that is aimed at nothing else.
    [Export] public bool Core;
}
