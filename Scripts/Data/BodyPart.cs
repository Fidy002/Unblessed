using System;
using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// Where it can be hit: from one bone to another, and so much beyond it.
[Tool, GlobalClass]
public sealed partial class BodyPart : Resource
{
    [Export] public string From = "", To = "";
    [Export] public float Radius = 0.15f, Beyond = 1f;
    /// Whether that counts as its head or its feet.
    [Export] public Spot Spot;
    /// Its middle is where a blow goes that is aimed at nothing else.
    [Export] public bool Core;
}
