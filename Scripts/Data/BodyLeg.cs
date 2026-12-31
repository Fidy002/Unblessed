using System;
using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// A leg: two bones and what stands on the ground, and the way its knee goes if it is stretched so far that nobody can tell.
[Tool, GlobalClass]
public sealed partial class BodyLeg : Resource
{
    [Export] public string Upper = "", Lower = "", Foot = "";
    [Export] public Vector3 Knee = new(0f, 0f, 1f);
    /// Metres of the model around it that nobody walks through.
    [Export] public float Thick = 0.15f;
}
