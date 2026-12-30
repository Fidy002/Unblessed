using Godot;

namespace Unblessed;

/// The eye behind the player's shoulder. A lock-on holds it, a giant makes it step back, and stone never comes in between.
public sealed partial class PlayerCamera : Camera3D
{
    public static PlayerCamera Instance { get; private set; }

    [ExportGroup("Place, in metres")]
    [Export] public float Distance = 4.6f, PivotHeight = 1.58f, ArmHeight = 0.35f;
    [Export] public Vector2 Shoulder = new(0.35f, 0.15f);

    [ExportGroup("Lock-on")]
    /// Seconds he has to keep pushing the view against its end until it lets go of the enemy.
    [Export] public float TearsAfter = 1f;

    /// While he aims: share of the usual distance, with something to strike with and with something to shoot with,
    /// metres the view moves over his shoulder, so that he does not stand in it, and seconds it takes to get there and back.
    [ExportGroup("Aiming")]
    [Export] public float NearMelee = 0.72f, NearRanged = 0.5f, ZoomTime = 0.16f;
    [Export] public Vector2 OverShoulder = new(0.38f, 0.12f);

    /// With a warlord about: metres the view moves back and up, and seconds it takes for that.
    [ExportGroup("Giants")]
    [Export] public float GiantBack = 4.6f, GiantUp = 0.9f, GiantTime = 0.8f;

    const float GiantNear = 34f; // metres
    const float FreeAgain = 0.45f; // seconds in which the view finds its full speed after tearing loose, or its hold on an enemy after aiming

    float yaw, pitch = 12f, freedom = 1f, loom, loomPace, near = 1f, nearPace, turning, hold = 1f, aim, aimPace, closer = 1f;
    float? recentre;
    Elastic band;
    Vector3 shake, shakePace;
    readonly SphereShape3D ball = new() { Radius = 0.2f };

    public Quaternion Heading => Mathx.Yaw(yaw);

    public override void _EnterTree() { Instance = this; Current = true; }
    public override void _ExitTree() { if (Instance == this) Instance = null; }

    /// Nobody in the game yet: a slow turn around the bell, which hangs to the right of the title.
    public override void _Process(double delta)
    {
        if (Player.Local != null) return;
        turning += (float)delta * 2.5f;
        Quaternion view = Mathx.Aim(3f, 150f + turning);
        Vector3 pivot = TitleView + Vector3.Up * (4f * Arena.Larger);
        Place(pivot + view * (Mathx.Right * (-5f * Arena.Larger) - Mathx.Ahead * (15.5f * Arena.Larger)), view);
    }

    /// An arena that has room around its bell, so that no wall gets in the way of the turn.
    static Vector3 TitleView
    {
        get
        {
            if (World.Instance is not { Arenas.Length: > 0 } world) return Vector3.Zero;
            for (int i = world.Arenas.Length - 1; i >= 0; i--)
                if (world.Arenas[i].Bell.GlobalPosition.DistanceTo(world.Arenas[i].GlobalPosition) < 25f) return world.Arenas[i].Bell.GlobalPosition;
            return world.Arenas[0].GlobalPosition;
        }
    }

    public void Face(float newYaw) { yaw = newYaw; pitch = 12f; }
    /// Lock-on with nothing to lock onto swings the view behind the player.
    public void Recentre(float newYaw) => recentre = newYaw;

    static Warlord Giant(Vector3 player, Foe target)
    {
        if (target is Warlord held) return held;
        Warlord w = Warlord.Current;
        return w is { IsAlive: true } && w.GlobalPosition.DistanceTo(player) < GiantNear ? w : null;
    }

    /// How far the view has made room for a giant. While he aims he needs less of it.
    float Loom => loom * (1f - 0.65f * aim);

    /// Once a picture, after he has moved. aiming: closer, over his shoulder, and nobody holds the view. True: he has torn the view loose from the target.
    public bool Track(Vector3 player, Vector2 look, Foe target, bool aiming = false, bool ranged = false)
    {
        float dt = Clock.Delta;
        if (dt <= 0f) return false;
        if (aiming) closer = ranged ? NearRanged : NearMelee;
        aim = Mathx.Damp(aim, aiming ? 1f : 0f, ref aimPace, ZoomTime, dt);
        freedom = Mathf.MoveToward(freedom, 1f, dt / FreeAgain);
        hold = aiming ? 0f : Mathf.MoveToward(hold, 1f, dt / FreeAgain);
        loom = Mathx.Damp(loom, Giant(player, target) != null ? 1f : 0f, ref loomPace, GiantTime, dt);
        float high = PivotHeight + Loom * GiantUp;
        bool torn = false;
        if (target != null && !aiming)
        {
            recentre = null;
            band.Tick(look, dt);
            torn = band.Strained >= TearsAfter;
            if (torn) freedom = 0f; // it gathers speed instead of leaping away
            Vector3 to = target.GlobalPosition - player;
            float ease = Mathx.Fade(16f * hold * hold, dt), far = to.Length();
            yaw = Mathx.LerpAngle(yaw, Mathx.YawOf(to.Flat()), ease);
            float down = Mathx.Lerp(20f, 9f, far / 9f);
            // Up at a giant, so that all of him is in the picture, but never from below the ground.
            if (target is Warlord tall) down = Mathx.Lerp(down, -Mathf.Clamp(Mathf.Atan2(0.5f * tall.Tall + to.Y - high, far + Distance + GiantBack) * Mathx.Deg, 0f, 10f), loom);
            pitch = Mathx.Lerp(pitch, down, ease);
        }
        else
        {
            // Let go: the view stays where it was pulled to.
            yaw += band.Off.X;
            pitch -= band.Off.Y;
            band.Release();
            look *= freedom * freedom;
            if (look.LengthSquared() > 0.01f) recentre = null;
            if (recentre is float goal)
            {
                float left = Mathx.DeltaAngle(yaw, goal);
                yaw += Mathf.Clamp(left, -1080f * dt, 1080f * dt);
                pitch = Mathf.MoveToward(pitch, 12f, 240f * dt);
                if (Mathf.Abs(left) < 0.5f) recentre = null;
            }
            yaw += look.X;
            pitch = Mathf.Clamp(pitch - look.Y, Mathx.Lerp(-25f, -45f, loom), 60f);
        }

        Quaternion view = Mathx.Aim(pitch - band.Off.Y, yaw + band.Off.X), level = Mathx.Yaw(yaw + band.Off.X);
        Vector3 pivot = player + Vector3.Up * high, hand = pivot + level * (Mathx.Right * (Shoulder.X + OverShoulder.X * aim) + Vector3.Up * (Shoulder.Y + OverShoulder.Y * aim)) + view * (Vector3.Up * ArmHeight);
        Vector3 back = view * -Mathx.Ahead * (Distance * Mathx.Lerp(1f, closer, aim) + Loom * GiantBack);
        // In front of stone it is at once, and it takes its time to go back again.
        float room = Room(pivot, hand - pivot) < 1f ? 0f : Room(hand, back);
        if (room < near) { near = room; nearPace = 0f; }
        else near = Mathx.Damp(near, room, ref nearPace, 0.25f, dt);
        Quiver(dt);
        Place((near <= 0f ? pivot : hand) + back * near + view * new Vector3(-shake.X, shake.Y, 0f) * 0.12f, view * Mathx.Turn(shake.Z * 0.9f, Mathx.Ahead) * Mathx.Turn(shake.Y * 0.7f, Mathx.Right));
        return torn;
    }

    /// How far a small ball gets on that way, 0 to 1.
    float Room(Vector3 from, Vector3 way)
    {
        var ask = new PhysicsShapeQueryParameters3D { Shape = ball, Transform = new Transform3D(Basis.Identity, from), Motion = way, CollisionMask = Floor.Layer };
        return GetWorld3D().DirectSpaceState.CastMotion(ask)[0];
    }

    /// The way it looks, as everything else in the game counts it.
    public Quaternion View => GlobalBasis.GetRotationQuaternion() * new Quaternion(Vector3.Up, Mathf.Pi);

    /// The engine's cameras look along -z.
    public void Place(Vector3 at, Quaternion view) => GlobalTransform = new Transform3D(new Basis(view * new Quaternion(Vector3.Up, Mathf.Pi)), at);

    /// A blow goes through the picture: a push that swings out, not a rattle.
    public void Kick(float force) => shakePace += Chance.OnSphere() * (force * 26f);

    void Quiver(float dt)
    {
        const float pace = 24f, damping = 0.42f;
        for (float left = Mathf.Min(dt, 0.05f); left > 0f; left -= 1f / 240f)
        {
            float step = Mathf.Min(left, 1f / 240f);
            shakePace -= (shake * (pace * pace) + shakePace * (2f * damping * pace)) * step;
            shake += shakePace * step;
        }
        shake = Mathx.Clamp(shake, 1.6f);
    }
}
