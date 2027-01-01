using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// A weapon in somebody's hands, with all that belongs to it: the shield, the string and the arrow on it, the ball on its chain.
/// Works on every figure with hands. It never moves by itself: whoever holds it moves the hand, and then calls Show().
public sealed class HeldWeapon
{
    public readonly WeaponType Type;
    /// Where it lies in the hand: ahead is where it points, or shoots.
    public readonly Joint Grip;
    /// The same for the shield. Null: there is none.
    public readonly Joint Guard;
    public readonly Node3D Body, Shield;
    /// Null: nothing hangs on it.
    public readonly Flail Flail;

    /// White stand-ins in place of the real models, for a jointed doll.
    public readonly bool Plain;
    readonly Transform3D gripHome, guardHome;
    readonly Node3D stave, arrow;
    readonly MeshInstance3D[] halves;
    Vector3 stretch = Vector3.One, middle, end;
    Quaternion way = Quaternion.Identity;
    float share = 1f;
    bool laid;

    /// Metres behind the fist: of the string at rest.
    public float Brace => -(Type.Top.Z + Type.Bottom.Z) * 0.5f;
    /// Which way it points, from the fist.
    public Vector3 Along => Type.Hands == Hands.Bow ? Grip.Up : Grip.Forward;
    public Vector3 Latch => Grip.TransformPoint(Type.Latch);
    public Vector3 Fore => Grip.TransformPoint(Type.Fore);
    /// Where the middle of the string is when nobody touches it.
    public Vector3 StringRest => Grip.TransformPoint((Type.Top + Type.Bottom) * 0.5f * stretch);
    /// Whether the shield is on the arm.
    public bool Guards { get; set; } = true;
    /// Everything of it that can be seen, and falls if he does.
    public IEnumerable<Node3D> Pieces => Shield is { Visible: true } ? new[] { Body, Shield } : new[] { Body };

    /// home: whatever these pieces are to be thrown away with.
    /// fist: where a blade would lie, along its Up, for hands without fingers and for jaws.
    public HeldWeapon(WeaponType type, Figure figure, Node3D home, Joint fist = null, bool plain = false)
    {
        Type = type;
        Plain = plain;
        bool lefty = type.Hands == Hands.Bow;
        string side = lefty ? "l" : "r";
        Vector3 Rest(string name) => figure.Rest[figure.Find(name).Index].Origin;
        Joint Held(string hand, Vector3 place, Quaternion turned)
        {
            Joint wrist = figure.Find("hand_" + hand);
            Transform3D rest = figure.Rest[wrist.Index];
            Quaternion from = rest.Basis.GetRotationQuaternion().Inverse();
            return new Joint("held_" + hand, wrist) { LocalPosition = from * (place - rest.Origin), LocalRotation = from * turned };
        }
        Node3D Part(PackedScene scene, Node parent)
        {
            Node3D part = Make(scene);
            parent.AddChild(part);
            return part;
        }

        // The grip runs from the little finger to the index finger, leaning a little towards the fingers, and an edge leads with the knuckles.
        if (fist != null) Grip = new Joint("held", fist.Parent) { LocalPosition = fist.LocalPosition, LocalRotation = fist.LocalRotation * Arming.Seat(type.Hands), LocalScale = fist.LocalScale };
        else Grip = InHand();
        Vector3 Leaning(Vector3 up, Vector3 along) => type.Lean == 0f ? up : new Quaternion(up.Cross(along).Normalized(), type.Lean * Mathx.Rad) * up;
        Joint InHand()
        {
            Vector3 up = (Rest("index_01_" + side) - Rest("pinky_01_" + side)).Normalized(), along = (Rest("middle_01_" + side) - Rest("hand_" + side)).Normalized();
            up = Leaning(up, along);
            return Held(side, Rest("hand_" + side).Lerp(Rest("middle_01_" + side), 0.85f) + Vector3.Down * 0.03f, type.Hands switch
            {
                Hands.Either => Mathx.Look(up, along),
                Hands.Bow => Mathx.Look(along, up),
                // Its stock lies in the hand with the palm half up, as one holds something with a trigger.
                Hands.Crossbow => Mathx.Look(up, Vector3.Down * 0.85f + along * 0.5f),
                _ => Mathx.Look(up, Mathx.Cross(along, up))
            });
        }
        gripHome = new Transform3D(new Basis(Grip.LocalRotation), Grip.LocalPosition);
        home.AddChild(Body = new Node3D { Name = "Weapon", TopLevel = true });
        stave = Part(type.Model, Body);
        if (type.OffHand != null && fist == null)
        {
            Vector3 upL = (Rest("index_01_l") - Rest("pinky_01_l")).Normalized(), alongL = (Rest("middle_01_l") - Rest("hand_l")).Normalized();
            Guard = type.Hands == Hands.Pair ? Held("l", Rest("hand_l").Lerp(Rest("middle_01_l"), 0.85f) + Vector3.Down * 0.03f, Mathx.Look(Leaning(upL, alongL), Mathx.Cross(alongL, upL)))
                : Held("l", Rest("hand_l") + Vector3.Up * 0.07f, Quaternion.Identity); // it lies on the forearm
            guardHome = new Transform3D(new Basis(Guard.LocalRotation), Guard.LocalPosition);
            home.AddChild(Shield = new Node3D { Name = "Shield", TopLevel = true });
            Part(type.OffHand, Shield);
        }
        if (type.Shot != null)
        {
            arrow = Part(type.Shot.Arrow, Body);
            arrow.Visible = false;
        }
        if (type.Shot != null && type.Top != type.Bottom)
        {
            var thread = new CylinderMesh { TopRadius = type.String * 0.5f, BottomRadius = type.String * 0.5f, Height = 1f, RadialSegments = 6, Rings = 1, Material = GD.Load<Material>("res://Art/Weapons/Gut.tres") };
            halves = new[] { new MeshInstance3D { Mesh = thread }, new MeshInstance3D { Mesh = thread } };
            foreach (MeshInstance3D half in halves) Body.AddChild(half);
            middle = (type.Top + type.Bottom) * 0.5f;
        }
        if (type.Ball != null) Flail = new Flail(this);
    }

    /// One piece of it.
    public Node3D Make(PackedScene scene) => Plain ? Dummies.Of(scene) : scene.Instantiate<Node3D>();

    /// Out of the hand and gone.
    public void Free()
    {
        Body.QueueFree();
        Shield?.QueueFree();
    }

    /// Back into the hand, after it has hung somewhere else.
    public void Home()
    {
        (Grip.LocalPosition, Grip.LocalRotation) = (gripHome.Origin, gripHome.Basis.GetRotationQuaternion());
        if (Guard != null) (Guard.LocalPosition, Guard.LocalRotation) = (guardHome.Origin, guardHome.Basis.GetRotationQuaternion());
    }

    /// The string, held back to there. Null: it hangs straight. shiver: metres it still swings after a shot.
    public void Bend(Vector3? held, float pulled, float shiver)
    {
        if (halves == null) return;
        float gives = Type.Gives * pulled;
        stretch = new Vector3(1f, 1f - gives, 1f + 5.5f * gives);
        middle = held.HasValue ? Grip.InverseTransformPoint(held.Value) : (Type.Top + Type.Bottom) * 0.5f * stretch + Mathx.Ahead * shiver;
    }

    /// The arrow in his hand. Its end is here, and it points there. size: 1 as it flies.
    public void Lay(Vector3 at, Vector3 toward, float size = 1f)
    {
        (end, way, share) = (at, Mathx.Look(toward, Grip.Up), size);
        laid = true;
    }

    public void ShowArrow(bool visible) { if (arrow != null) arrow.Visible = visible; }

    /// Once a picture, after the figure has moved for the last time.
    public void Show()
    {
        Body.GlobalTransform = Grip.World;
        if (Shield != null)
        {
            Shield.Visible = Guards;
            Shield.GlobalTransform = Guard.World;
        }
        Flail?.Show(Grip.Scale);
        if (laid) arrow.GlobalTransform = new Transform3D(new Basis(way).Scaled(Vector3.One * (Grip.Scale * share)), end);
        if (halves == null) return;
        stave.Transform = new Transform3D(Basis.FromScale(stretch), Vector3.Zero);
        String(halves[0], Type.Top * stretch, middle);
        String(halves[1], middle, Type.Bottom * stretch);
    }

    static void String(Node3D half, Vector3 from, Vector3 to)
    {
        Vector3 runs = to - from;
        half.Transform = new Transform3D(new Basis(Mathx.FromTo(Vector3.Up, runs)) * Basis.FromScale(new Vector3(1f, Mathf.Max(runs.Length(), 1e-3f), 1f)), (from + to) * 0.5f);
    }
}
