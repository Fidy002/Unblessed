using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// Hangs on the training ground and takes whatever it gets: it swings, it burns and freezes like any other foe, and never falls.
/// It reckons a blow as a warlord does that is made of nothing and stands with open guard, so its numbers hold in a hunt.
public sealed partial class Sandbag : Foe, IFlesh, IHitStop
{
    const float High = 2.62f, Tied = 0.84f, Long = 1.2f, Wide = 0.27f, Post = 1.3f; // metres, as in Tools/build_training.py
    const float Pace = 2.6f, Damping = 0.13f, Most = 24f; // of its swing, and the degrees from which the rope holds it back
    const float TwistPace = 2.1f, TwistDamping = 0.16f;
    const float Forgets = 8f; // seconds without a blow, then an element takes hold as quickly as the first time

    readonly List<Capsule> parts = new(1);
    readonly (Vector3, float)[] posts = new (Vector3, float)[2];
    Node3D stand, bag;
    Aura aura;
    Vector3 lean, speed; // an axis in the world, as long as the angle in degrees
    float twist, twistSpeed, still, quiet;
    int told;

    /// The same on every machine. told: where it hangs, and which way it looks.
    public static Sandbag Of(Vector4 told) => new() { Name = "Sandbag", Position = new Vector3(told.X, told.Y, told.Z), Yaw = told.W };

    public override void _Ready()
    {
        CollisionLayer = CollisionMask = 0; // men are pushed out of its way by hand, see Posts
        ails.Limit = Elements.WarlordHolds;
        AddChild(stand = GD.Load<PackedScene>("res://Art/Training/Gallows.glb").Instantiate<Node3D>());
        stand.Basis = new Basis(Mathx.Yaw(Yaw));
        Dress(stand, "Gallows", GD.Load<Material>("res://Art/Props/Wood.tres"));
        AddChild(bag = new Node3D { Position = Vector3.Up * High });
        var sack = GD.Load<PackedScene>("res://Art/Training/Sandbag.glb").Instantiate<Node3D>();
        sack.Position = Vector3.Down * Tied;
        bag.AddChild(sack);
        Dress(sack, "Sack", GD.Load<Material>("res://Art/Training/Sack.tres"));
        Dress(sack, "Rope", GD.Load<Material>("res://Art/Training/Rope.tres"));
        AddChild(aura = new Aura());
        Swing(0f);
    }

    static void Dress(Node model, string part, Material look) => ((MeshInstance3D)model.FindChild(part, true, false)).MaterialOverride = look;

    public override void _Process(double delta)
    {
        float dt = Clock.Delta;
        if (dt <= 0f) return;
        if (Multiplayer.IsServer())
        {
            Ail(dt);
            if ((quiet += dt) > Forgets) ails.Limit = Elements.WarlordHolds;
            if (Ailing != told) Rpc(MethodName.AilRpc, told = Ailing);
        }
        if (still > 0f) still -= dt; else Swing(dt);
        aura.Ailing = Ailing;
        aura.Step(dt, this, new Edge(Middle, Middle), 1f, true);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void AilRpc(int mask) => Ailing = mask;

    // ---------- how it hangs ----------

    void Swing(float dt)
    {
        for (float left = dt; left > 0f; left -= 0.008f)
        {
            float step = Mathf.Min(left, 0.008f), far = lean.Length();
            speed -= (lean * (Pace * Pace) + speed * (2f * Damping * Pace)) * step;
            if (far > Most) speed -= lean / far * ((far - Most) * 90f * step);
            lean += speed * step;
            twistSpeed -= (twist * (TwistPace * TwistPace) + twistSpeed * (2f * TwistDamping * TwistPace)) * step;
            twist += twistSpeed * step;
        }
        bag.Basis = new Basis((Mathx.Turn(lean.Length(), lean) * Mathx.Yaw(Yaw + twist)).Normalized());
    }

    Vector3 Along(float metres) => bag.GlobalPosition - bag.GlobalBasis.Y * metres;
    Vector3 Middle => Along(Tied + Long * 0.5f);

    public void Freeze(float seconds) => still = Mathf.Max(still, seconds);

    /// Sand trickles instead of blood, and it swings the way it was struck. Off its middle it also turns.
    public override void Flinch(Vector3 from, Vector3 at, bool heavy, Vector3 way)
    {
        Vector3 away = way.Flat();
        if (away.LengthSquared() < 0.01f) away = (GlobalPosition - from).Flat();
        away = away.Normalized();
        speed = Mathx.Clamp(speed + Mathx.Cross(away, Vector3.Up) * (heavy ? 62f : 30f), 95f); // it hangs, so its foot goes that way and not its head
        twistSpeed = Mathf.Clamp(twistSpeed + Mathx.Dot(Vector3.Up, Mathx.Cross(at - Middle, away)) * (heavy ? 700f : 380f), -260f, 260f);
        for (int i = heavy ? 9 : 5; i > 0; i--) Dust.Puff(at, away * Chance.Range(-0.9f, 0.3f) + Chance.OnSphere() * 0.6f, Chance.Range(0.18f, 0.4f));
        Sfx.Play(Sound.ClothLand, at, heavy ? 0.8f : 0.55f, 0.75f);
    }

    // ---------- what the others need of it ----------

    public override bool IsAlive => true;
    /// Nobody turns to it by himself, only when he wants to: it may hang near a boss.
    public override bool Hunts => false;
    public override float Radius => Wide;
    public override IHitStop Struck => this;
    public override Vector3 Aim(Spot spot) => Middle;
    public override System.Func<Transform3D> Grip(Vector3 at) => () => bag.GlobalTransform;
    public override IReadOnlyList<Capsule> Flesh => Parts;
    public IReadOnlyList<Capsule> Of(Spot spot) => Parts;
    public IReadOnlyList<Capsule> Parts
    {
        get
        {
            parts.Clear();
            parts.Add(new Capsule(Along(Tied + 0.08f + Wide), Along(Tied + Long - Wide), Wide));
            return parts;
        }
    }

    public override IReadOnlyList<(Vector3 at, float radius)> Posts
    {
        get
        {
            Vector3 middle = Middle;
            posts[0] = (middle with { Y = GlobalPosition.Y }, Wide);
            posts[1] = (GlobalPosition + stand.GlobalBasis.X * Post, 0.12f);
            return posts;
        }
    }

    // ---------- host ----------

    /// As much as a guardian has: blood takes a share of it.
    protected override float Whole => 600f;
    protected override float Vigour { get => Whole; set { } }

    protected override void Suffer(float damage, bool heavy, Spot spot, Vector3 from, Vector3 at, int by)
    {
        quiet = 0f;
        ShowHit(from, at, heavy, by);
        Lose(damage, at, by);
    }
}
