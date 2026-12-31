using Godot;

namespace Unblessed;

/// How something shoots.
[Tool, GlobalClass]
public sealed partial class Shot : Resource
{
    /// What it shoots, and how long that is.
    [Export] public PackedScene Arrow;
    [Export] public float Length = 0.8f;
    /// What it shoots is made of light, of this colour: it goes out where it hits. Black: it is a thing, and sticks there.
    [Export] public Color Light = Colors.Black;
    public bool Magic => Light != Colors.Black;

    [ExportGroup("Blow")]
    /// Fully drawn, and the share of it left when it is hardly drawn.
    [Export] public float Damage = 27f, Weakest = 0.4f;
    /// See Force.
    [Export] public float Jolt = 0.8f, Bleed;
    [Export] public bool Blunt = true;

    /// Seconds until the arrow lies on the string, until it is drawn, until he is free again.
    [ExportGroup("Drawing")]
    [Export] public float Nock = 0.28f, Draw = 0.6f, After = 0.34f;
    /// How far it is drawn at least, and for a quick shot.
    [Export] public float Least = 0.25f, Quick = 0.45f;
    /// Seconds. 0: every shot starts with a new arrow anyway.
    [Export] public float Reload;
    /// Times the seconds it takes to draw, right after a roll.
    [Export] public float Nimble = 0.7f;
    /// Metres per second while he draws or aims.
    [Export] public float Walk = 2.7f;

    /// Metres per second, and per second squared.
    [ExportGroup("Flight")]
    [Export] public float Speed = 48f, Gravity = 7f;

    /// Arrows he carries, 0: he never runs out; seconds until one more is there, and how many he gets back for striking somebody with it.
    [ExportGroup("Quiver")]
    [Export] public int Most = 16;
    [Export] public float Back = 4f;
    [Export] public int PerBash = 3;

    public Force Force => new(Jolt, Bleed, Blunt);
    /// 0 to 1, this many seconds after he reached for the arrow.
    public float Pulled(float seconds) => Mathx.Clamp01((seconds - Nock) / Draw);
    public float Share(float pulled) => Mathx.Lerp(Weakest, 1f, pulled);
}
