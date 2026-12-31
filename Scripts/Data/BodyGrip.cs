using System;
using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// Something it can strike with, or hold what it strikes with.
[Tool, GlobalClass]
public sealed partial class BodyGrip : Resource
{
    [Export] public string Name = "", Bone = "";
    /// Which weapon this hand holds: 0 for the one it is drawn with, 1 for the next in the list of them, and so on.
    [Export] public int Next;
    /// It is empty unless what it fights with comes in pairs.
    [Export] public bool Pair;
    [Export] public GripKind Kind;
    /// Of the bone: where it begins to cut, and where it ends. In metres of the model, as is how thick it is.
    [Export] public Vector3 Heel, Tip;
    [Export] public float Thick = 0.1f;
    /// Metres of chain that hang from it and are swung. 0: it is stiff.
    [Export] public float Loose;
}
