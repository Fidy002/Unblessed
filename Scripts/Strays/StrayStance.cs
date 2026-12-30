using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// How the body is held at one moment. Metres at size 1 from the spot it stands on, degrees; positive pitches look down.
/// Hand and foot are right ones and only count while they are loose.
struct Posture
{
    public Vector3 pelvis, hand, foot, apart; // apart: how much further the left hand is than the right one, mirrored
    public float sit, chest, neck, nod, grip, jaw; // grip: how far the hand is bent back. jaw: how far the mouth is open

    public static Posture Mix(in Posture a, in Posture b, float t) => new()
    {
        pelvis = Mathx.Lerp(a.pelvis, b.pelvis, t), hand = Mathx.Lerp(a.hand, b.hand, t), foot = Mathx.Lerp(a.foot, b.foot, t), apart = Mathx.Lerp(a.apart, b.apart, t),
        sit = Mathx.Lerp(a.sit, b.sit, t), chest = Mathx.Lerp(a.chest, b.chest, t), neck = Mathx.Lerp(a.neck, b.neck, t),
        nod = Mathx.Lerp(a.nod, b.nod, t), grip = Mathx.Lerp(a.grip, b.grip, t), jaw = Mathx.Lerp(a.jaw, b.jaw, t)
    };
}

/// One attack as postures: how it gathers itself, what it strikes with, how it ends.
struct StrayMove
{
    public Posture gathers, strikes, ends;
    public float quick, settles; // seconds it takes into the blow, and into its end
    public bool lifts, flies;    // lifts: its hands leave the ground. flies: all of it does
}

/// A line in the flesh with a thickness, seen from its bone.
struct Bulge
{
    public Vector3 a, b;
    public float radius;
    public Bulge(Vector3 a, Vector3 b, float radius) { this.a = a; this.b = b; this.radius = radius; }
}

/// How one kind of stray carries its body: everything about its look that is no mesh. Lengths at size 1.
/// Of hands, feet, elbows and knees x is how far they are from the middle, on either side.
sealed class StrayStance
{
    public Vector3 hand, foot;                       // where they stand, right ones
    public Vector3 trunk = Vector3.One;              // times the size of its chest
    public float arms = 1f, legs = 1f, thin = 1f;    // times the length, times the thickness
    public Vector3 elbow, knee;                      // which way they point
    public float palm = -84f, palmTrails = 38f, footTrails = 24f, splay = 1f; // degrees: a standing hand against the forearm hanging down, how far it trails on its way
    public bool upright;                             // walks on its feet alone, hands hanging
    public Vector2 runs = new(1.8f, 3.8f);           // metres per second: from walking to bounding
    public Vector2 stride = new(0.85f, 1.75f);       // metres in one round of all limbs, walking and bounding
    public Vector2 stands = new(0.64f, 0.45f);       // share of that round for which a limb stands
    public float twist = 1f, height = 0.58f;         // height: from its waist to its top
    public Vector3 middle;                           // from the chest
    public Bulge chest, skull, seat;                 // what can be hit
    public Bulge biteLine;                           // from the head: what hurts when it strikes with its face
    public Posture still, lies;
    public Dictionary<StrayAct, StrayMove> moves;

    public static StrayStance Of(StrayKind kind) => kind switch { StrayKind.Wolf => wolf, StrayKind.Pilgrim => pilgrim, StrayKind.Sexton => sexton, _ => croucher };

    static readonly Bulge Chest = new(new(0f, 0.25f, 0.15f), new(0f, 0.22f, 0.44f), 0.27f), Skull = new(new(0f, 0.08f, 0f), new(0f, 0.08f, 0.12f), 0.15f),
        Seat = new(new(0f, -0.04f, 0f), new(0f, -0.14f, 0f), 0.15f), Face = new(new(-0.09f, 0.08f, 0.16f), new(0.09f, 0.08f, 0.16f), 0.14f);

    static readonly StrayStance croucher = Croucher(), wolf = Wolf(), pilgrim = Pilgrim(), sexton = Sexton();

    static StrayStance Croucher()
    {
        Vector3 hand = new(0.33f, 0f, 0.44f), foot = new(0.30f, 0f, -0.26f);
        var smashes = new Posture { pelvis = new(0f, 0.50f, -0.17f), chest = 13f, neck = -8f, nod = -14f, grip = -84f, hand = new(0.17f, 0.08f, 0.74f), foot = foot };
        return new()
        {
            hand = hand, foot = foot, elbow = new(0.75f, 0.3f, -0.7f), knee = new(0.6f, 0.5f, 1f),
            middle = new(0f, 0.19f, 0.29f), chest = Chest, skull = Skull, seat = Seat, biteLine = Face,
            still = new() { pelvis = new(0f, 0.44f, -0.31f), hand = hand, foot = foot },
            lies = new() { pelvis = new(0f, 0.36f, -0.32f), chest = 7f, neck = 22f, nod = 24f, hand = hand, foot = foot },
            moves = new()
            {
                [StrayAct.Leap] = new()
                {
                    gathers = new() { pelvis = new(0f, 0.37f, -0.45f), chest = -3f, neck = 14f, nod = -12f, hand = hand, foot = foot },
                    strikes = new() { pelvis = new(0f, 0.58f, -0.39f), sit = -22f, chest = -6f, neck = 4f, nod = -10f, grip = -35f, hand = new(0.24f, 0.78f, 0.86f), foot = new(0.24f, 0.34f, -0.86f) },
                    ends = smashes, quick = 0.06f, settles = 0.09f, flies = true
                },
                [StrayAct.Slam] = new()
                {
                    gathers = new() { pelvis = new(0f, 0.44f, -0.35f), sit = -12f, chest = -36f, neck = 14f, nod = 12f, grip = -40f, hand = new(0.24f, 1.34f, 0.38f), foot = foot },
                    strikes = smashes, ends = smashes, quick = 0.045f, settles = 0.045f, lifts = true
                }
            }
        };
    }

    /// On four long legs, the head low between the shoulders when it means it. ArtSource/build_wolf.py brings its body to these measures.
    static StrayStance Wolf()
    {
        Vector3 hand = new(0.13f, 0f, 0.21f), foot = new(0.12f, 0f, -0.39f);
        return new()
        {
            hand = hand, foot = foot, elbow = new(0.12f, 0.1f, -1f), knee = new(0.12f, 0.1f, 1f),
            palm = 0f, palmTrails = 55f, footTrails = 50f, splay = 0.2f, twist = 0.35f, height = 0.22f,
            runs = new(2.4f, 5.4f), stride = new(0.95f, 2.7f), stands = new(0.6f, 0.24f),
            middle = new(0f, -0.03f, 0.3f), chest = new(new(0f, -0.02f, 0.10f), new(0f, -0.03f, 0.44f), 0.17f),
            skull = new(new(0f, -0.02f, 0f), new(0f, -0.07f, 0.21f), 0.11f), seat = new(new(0f, 0f, -0.02f), new(0f, 0f, -0.13f), 0.14f),
            biteLine = new(new(0f, -0.03f, 0.27f), new(0f, -0.18f, 0.24f), 0.14f),
            still = new() { pelvis = new(0f, 0.76f, -0.25f), neck = -26f, nod = 12f, jaw = 5f, hand = hand, foot = foot },
            lies = new() { pelvis = new(0f, 0.58f, -0.26f), sit = 6f, chest = 5f, neck = 16f, nod = 18f, hand = hand, foot = foot },
            moves = new()
            {
                [StrayAct.Charge] = new()
                {
                    gathers = new() { pelvis = new(0f, 0.66f, -0.38f), chest = 7f, neck = -6f, nod = -4f, jaw = 16f, hand = hand, foot = foot },
                    strikes = new() { pelvis = new(0f, 0.71f, -0.21f), chest = 2f, neck = 0f, nod = -5f, jaw = 32f, hand = hand, foot = foot },
                    ends = new() { pelvis = new(0f, 0.70f, -0.25f), chest = -3f, neck = -20f, nod = 8f, hand = hand, foot = foot }, quick = 0.1f, settles = 0.13f
                },
                [StrayAct.Snap] = new()
                {
                    gathers = new() { pelvis = new(0f, 0.73f, -0.34f), chest = -2f, neck = -46f, nod = 30f, jaw = 26f, hand = hand, foot = foot },
                    strikes = new() { pelvis = new(0f, 0.72f, -0.12f), chest = 4f, neck = 2f, nod = -6f, jaw = 34f, hand = hand, foot = foot },
                    ends = new() { pelvis = new(0f, 0.73f, -0.18f), chest = 3f, neck = -8f, nod = 10f, hand = hand, foot = foot }, quick = 0.05f, settles = 0.07f
                }
            }
        };
    }

    /// Flat over the ground like a lizard, elbows and knees above its back.
    static StrayStance Pilgrim()
    {
        Vector3 hand = new(0.62f, 0f, 0.42f), foot = new(0.55f, 0f, -0.55f);
        return new()
        {
            hand = hand, foot = foot, elbow = new(0.35f, 1f, -0.35f), knee = new(0.35f, 1f, 0.3f),
            trunk = new(0.85f, 0.7f, 1.05f), arms = 1.25f, legs = 1.2f, thin = 0.72f, splay = 2.2f, height = 0.35f,
            runs = new(3.2f, 7f), stride = new(1.1f, 1.7f), stands = new(0.62f, 0.5f),
            middle = new(0f, 0.19f, 0.29f), chest = Chest, skull = Skull, seat = Seat, biteLine = Face,
            still = new() { pelvis = new(0f, 0.33f, -0.45f), sit = 38f, chest = 13f, neck = -24f, nod = -6f, hand = hand, foot = foot },
            lies = new() { pelvis = new(0f, 0.27f, -0.45f), sit = 44f, chest = 11f, neck = 4f, nod = 8f, hand = hand, foot = foot },
            moves = new()
            {
                [StrayAct.Dart] = new()
                {
                    gathers = new() { pelvis = new(0f, 0.38f, -0.66f), sit = 30f, chest = 21f, neck = -30f, nod = -14f, hand = hand, foot = foot },
                    strikes = new() { pelvis = new(0f, 0.30f, -0.28f), sit = 55f, chest = 4f, neck = -14f, nod = -8f, grip = -30f, hand = new(0.34f, 0.16f, 0.92f), foot = new(0.3f, 0.2f, -1.02f) },
                    ends = new() { pelvis = new(0f, 0.28f, -0.36f), sit = 40f, chest = 10f, neck = -4f, nod = 6f, hand = hand, foot = foot }, quick = 0.07f, settles = 0.12f, flies = true
                }
            }
        };
    }

    /// Tall on two legs, the head hanging forward under its iron hat, the arms down to its knees. ArtSource/build_sexton.py brings its body to these measures.
    static StrayStance Sexton()
    {
        Vector3 foot = new(0.15f, 0f, 0.02f), hangs = new(0.24f, 0.56f, 0.15f);
        return new()
        {
            hand = hangs, foot = foot, elbow = new(1f, 0.2f, -0.5f), knee = new(0.25f, 0.2f, 1f), upright = true, splay = 0.7f, height = 1.02f,
            runs = new(20f, 30f), stride = new(1.08f, 1.08f), stands = new(0.61f, 0.61f),
            middle = new(0f, 0.22f, 0f), chest = new(new(0f, 0.10f, 0f), new(0f, 0.32f, 0f), 0.16f),
            skull = new(new(0f, 0f, 0f), new(0f, 0.32f, 0f), 0.1f), seat = new(new(0f, -0.08f, 0f), new(0f, -0.2f, 0f), 0.13f),
            still = new() { pelvis = new(0f, 0.98f, 0f), sit = 4f, chest = 10f, neck = 30f, nod = 18f, grip = -12f, hand = hangs, foot = foot },
            lies = new() { pelvis = new(0f, 0.90f, -0.02f), sit = 8f, chest = 28f, neck = 38f, nod = 38f, grip = -12f, hand = new(0.22f, 0.46f, 0.36f), foot = foot },
            moves = new()
            {
                [StrayAct.Stab] = new()
                {
                    gathers = new() { pelvis = new(0f, 0.99f, -0.08f), sit = -4f, chest = -6f, neck = 34f, nod = 24f, grip = -30f, hand = new(0.24f, 2.04f, -0.08f), apart = new(0.02f, -1.4f, 0.4f), foot = foot },
                    strikes = new() { pelvis = new(0f, 0.90f, 0.04f), sit = 14f, chest = 36f, neck = 14f, nod = 4f, grip = -4f, hand = new(0.10f, 0.60f, 0.96f), apart = new(0.18f, 0.08f, -1f), foot = foot },
                    ends = new() { pelvis = new(0f, 0.89f, 0.02f), sit = 14f, chest = 39f, neck = 18f, nod = 8f, grip = -14f, hand = new(0.10f, 0.48f, 0.90f), apart = new(0.18f, 0.12f, -0.95f), foot = foot },
                    quick = 0.055f, settles = 0.1f, lifts = true
                }
            }
        };
    }
}
