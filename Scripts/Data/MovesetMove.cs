using System;
using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// One blow. How long it is drawn and how long it cuts is not said here: that is what the markers in its animation are for.
///   raised: drawn back as far as it goes (jump: its feet leave the ground). hit_from, hit_to: from here to there it can hurt.
///   hit_from 2, hit_to 2 and so on: the next cut of the same blow, with something else it strikes with.
[Tool, GlobalClass]
public sealed partial class MovesetMove : Resource
{
    /// Also that of its animation.
    [Export] public string Name = "";
    [Export] public Swing Swing;
    /// Seconds until it can do something else, for somebody as large as a man.
    [Export] public float Recovery = 0.8f;
    [Export] public float Damage = 25f;
    /// Metres it carries it.
    [Export] public float Lunge = 1f;
    [Export] public bool Heavy;
    /// Metres its wave runs over the ground. 0: none.
    [Export] public float Shock;
    [Export] public Art Art;
    /// Which way it goes, in degrees: 180 for a kick at whoever stands behind.
    [Export] public float Bearing;
    /// What strikes, one entry for each cut, by the names of the grips. Several at once: with a + between them. None: all of them.
    [Export] public string[] Cuts = Array.Empty<string>();

    public static readonly string Raised = "raised", HitFrom = "hit_from", HitTo = "hit_to";

    /// The moments of its animation. Without markers: about where they would be.
    public static (float drawn, (float from, float to)[] cuts, float end) Marks(Animation clip)
    {
        float length = (float)clip.Length;
        float At(string name, float otherwise) => clip.HasMarker(name) ? (float)clip.GetMarkerTime(name) : otherwise * length;
        var cuts = new List<(float, float)> { (At(HitFrom, 0.4f), At(HitTo, 0.55f)) };
        for (int i = 2; clip.HasMarker($"{HitFrom} {i}") && clip.HasMarker($"{HitTo} {i}"); i++) cuts.Add((At($"{HitFrom} {i}", 0f), At($"{HitTo} {i}", 0f)));
        return (At(clip.HasMarker("jump") ? "jump" : Raised, 0.25f), cuts.ToArray(), length);
    }
}
