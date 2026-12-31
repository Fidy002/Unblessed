using System;
using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// Everything that can be done with one sort of weapon, or with a body alone, and in which order. A file in Data/Movesets, and the
/// movements that go with it: see ClipLibrary.Path. Whoever has the hands for it can fight with it.
/// A row is one word for each blow: the name of the move, and behind a colon q for Quick, h for Held, l for Late.
[Tool, GlobalClass]
public sealed partial class Moveset : Resource
{
    public static Moveset Called(string name) => Kept.File<Moveset>($"res://Data/Movesets/{name}.tres");
    public static Moveset Of(Weapon weapon) => Called(weapon.ToString());

    [Export] public MovesetMove[] Moves = Array.Empty<MovesetMove>();
    /// On its feet. Furious: only once it is badly wounded.
    [ExportGroup("Rows")]
    [Export] public string[] Calm = Array.Empty<string>(), Furious = Array.Empty<string>();
    /// Out of the saddle, and in the air.
    [Export] public string[] Saddle = Array.Empty<string>(), Air = Array.Empty<string>();
}
