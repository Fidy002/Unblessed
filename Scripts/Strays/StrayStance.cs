using Godot;

namespace Unblessed;

/// A line in the flesh with a thickness, seen from its bone.
struct Bulge
{
    public Vector3 a, b;
    public float radius;
    public Bulge(Vector3 a, Vector3 b, float radius) { this.a = a; this.b = b; this.radius = radius; }
}

/// What is peculiar to the body of one kind of stray and neither in its mesh nor in its movements. Lengths at size 1.
sealed class StrayStance
{
    public Vector3 trunk = Vector3.One;              // times the size of its chest
    public float arms = 1f, legs = 1f, thin = 1f;    // times the length, times the thickness
    public Vector3 elbow, knee;                      // which way they point, where its clip leaves that open. x: away from the middle
    public bool upright;                             // walks on its feet alone, hands hanging
    public Vector2 runs = new(1.8f, 3.8f);           // metres per second: from walking to bounding
    public Vector3 middle;                           // from the chest
    public Bulge chest, skull, seat;                 // what can be hit
    public Bulge biteLine;                           // from the head: what hurts when it strikes with its face

    public static StrayStance Of(StrayKind kind) => kind switch { StrayKind.Wolf => wolf, StrayKind.Pilgrim => pilgrim, StrayKind.Sexton => sexton, _ => croucher };

    static readonly Bulge Chest = new(new(0f, 0.25f, 0.15f), new(0f, 0.22f, 0.44f), 0.27f), Skull = new(new(0f, 0.08f, 0f), new(0f, 0.08f, 0.12f), 0.15f),
        Seat = new(new(0f, -0.04f, 0f), new(0f, -0.14f, 0f), 0.15f), Face = new(new(-0.09f, 0.08f, 0.16f), new(0.09f, 0.08f, 0.16f), 0.14f);

    static readonly StrayStance croucher = new()
    {
        elbow = new(0.75f, 0.3f, -0.7f), knee = new(0.6f, 0.5f, 1f),
        middle = new(0f, 0.19f, 0.29f), chest = Chest, skull = Skull, seat = Seat, biteLine = Face
    };

    /// On four long legs. ArtSource/build_wolf.py brings its body to these measures.
    static readonly StrayStance wolf = new()
    {
        elbow = new(0.12f, 0.1f, -1f), knee = new(0.12f, 0.1f, 1f), runs = new(2.4f, 5.4f),
        middle = new(0f, -0.03f, 0.3f), chest = new(new(0f, -0.02f, 0.10f), new(0f, -0.03f, 0.44f), 0.17f),
        skull = new(new(0f, -0.02f, 0f), new(0f, -0.07f, 0.21f), 0.11f), seat = new(new(0f, 0f, -0.02f), new(0f, 0f, -0.13f), 0.14f),
        biteLine = new(new(0f, -0.03f, 0.27f), new(0f, -0.18f, 0.24f), 0.14f)
    };

    /// Flat over the ground like a lizard, elbows and knees above its back.
    static readonly StrayStance pilgrim = new()
    {
        elbow = new(0.35f, 1f, -0.35f), knee = new(0.35f, 1f, 0.3f), trunk = new(0.85f, 0.7f, 1.05f), arms = 1.25f, legs = 1.2f, thin = 0.72f, runs = new(3.2f, 7f),
        middle = new(0f, 0.19f, 0.29f), chest = Chest, skull = Skull, seat = Seat, biteLine = Face
    };

    /// Tall on two legs, the arms down to its knees. ArtSource/build_sexton.py brings its body to these measures.
    static readonly StrayStance sexton = new()
    {
        elbow = new(1f, 0.2f, -0.5f), knee = new(0.25f, 0.2f, 1f), upright = true, runs = new(20f, 30f),
        middle = new(0f, 0.22f, 0f), chest = new(new(0f, 0.10f, 0f), new(0f, 0.32f, 0f), 0.16f),
        skull = new(new(0f, 0f, 0f), new(0f, 0.32f, 0f), 0.1f), seat = new(new(0f, -0.08f, 0f), new(0f, -0.2f, 0f), 0.13f)
    };
}
