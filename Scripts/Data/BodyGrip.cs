using System;
using System.Collections.Generic;
using Godot;

namespace Unblessed;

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
