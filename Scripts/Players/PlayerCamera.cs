using System.Linq;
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

    /// Metres between the eye and the middle of his body: what it keeps if there is any way to, where he begins to fade, and where he is gone.
    /// Where stone leaves it less than that behind him, it looks for a place above or beside him.
    [ExportGroup("Stone behind him")]
    [Export] public float Least = 1.2f, Fades = 1f, Gone = 0.6f;
    /// Seconds: to come closer before stone gets there, to wait and then to go back again, and to move above or beside him.
    [Export] public float Closes = 0.12f, Waits = 0.25f, Opens = 0.45f, Dodges = 0.22f;

    const float GiantNear = 34f, Over = 0.9f; // metres
    const float FreeAgain = 0.45f; // seconds in which the view finds its full speed after tearing loose, or its hold on an enemy after aiming

    float yaw, pitch = 12f, freedom = 1f, loom, loomPace, near = 1f, nearPace, turning, hold = 1f, aim, aimPace, closer = 1f;
    float lift, liftPace, side, sidePace, liftGoal, sideGoal, calm, open = 1f, openPace, waits, unseen, unseenPace; // lift, side: degrees the eye has moved above and beside him
    float raised, raisedPace; // metres above where it would be, because there is no room behind him
    bool leaps; // on its way past something that stood in between all at once
    float? recentre;
    Elastic band;
    Vector3 shake, shakePace;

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
        float high = PivotHeight * (Player.Local?.Tall ?? 1f) + Loom * GiantUp;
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

        float tilt = pitch - band.Off.Y, turned = yaw + band.Off.X;
        Quaternion view = Mathx.Aim(tilt, turned), level = Mathx.Yaw(turned);
        Vector3 pivot = Clear(player, high), arm = level * (Mathx.Right * (Shoulder.X + OverShoulder.X * aim) + Vector3.Up * (Shoulder.Y + OverShoulder.Y * aim)) + view * (Vector3.Up * ArmHeight);
        // Stone at his shoulder only shortens the arm.
        float free = Room(pivot, arm);
        open = free < open ? free : Mathx.Damp(open, free, ref openPace, Opens, dt);
        Vector3 hand = pivot + arm * open;
        float full = Distance * Mathx.Lerp(1f, closer, aim) + Loom * GiantBack;
        Evade(player, hand, full, tilt, turned, dt);

        Vector3 back = Behind(tilt, turned, lift, side) * full;
        float room = Room(hand, back), soon = room;
        // Stone that will soon be in the way draws it closer beforehand, so that it does not have to leap.
        foreach (float beside in ahead) soon = Mathf.Min(soon, Mathx.Lerp(Room(hand, Behind(tilt, turned, lift, side + beside) * full), 1f, Mathf.Abs(beside) / 30f));
        if (soon < near) { near = Mathx.Damp(near, soon, ref nearPace, leaps ? 0.5f * Closes : Closes, dt); waits = Waits; }
        else if ((waits -= dt) <= 0f) near = Mathx.Damp(near, soon, ref nearPace, Opens, dt);
        else nearPace = 0f;
        // Along a wall it never gets behind stone. If a column passes all at once it takes a moment, or the picture would jump.
        leaps = room < near && (leaps || (near - room) * full > 0.4f) && !Shuts(hand + back * near);
        if (room < near && !leaps) { near = room; nearPace = 0f; }

        // Hardly any room behind him: over his head instead of in it.
        Vector3 at = hand + back * near;
        float beyond = (at - player).Flat().Length(), over = beyond < Over ? player.Y + 1.7f + Mathf.Sqrt(Over * Over - beyond * beyond) - at.Y : 0f;
        over = over > 0f ? over * Room(at, Vector3.Up * over) : 0f;
        raised = Mathx.Damp(raised, over, ref raisedPace, over > raised ? 0.05f : Opens, dt);
        if (raised > over) raised = Mathf.Min(raised, raised * Room(at, Vector3.Up * raised));
        at += Vector3.Up * raised;
        float away = Away(at, player);
        unseen = Mathx.Damp(unseen, 1f - Mathx.Clamp01((away - Gone) / (Fades - Gone)), ref unseenPace, away < Gone ? 0.03f : 0.08f, dt);
        Player.Local?.Fade(unseen);
        // From above it looks down a little, so that he does not drop out of the picture. Not while he aims.
        view = Mathx.Aim(Mathf.Min(tilt + Mathf.Min(lift * 0.3f, 22f) * (1f - aim) * (1f - 0.6f * loom), Mathf.Max(tilt, 80f)), turned);
        Quiver(dt);
        Place(at + view * new Vector3(-shake.X, shake.Y, 0f) * (0.12f * Mathx.Clamp01(away / 2f)), view * Mathx.Turn(shake.Z * 0.9f, Mathx.Ahead) * Mathx.Turn(shake.Y * 0.7f, Mathx.Right));
        return torn;
    }

    // ---------- stone ----------

    static readonly float[] ahead = { -20f, -10f, 10f, 20f };
    /// Degrees above and beside him, the nearest to the usual place first. Up is better: he stays in the middle of the picture.
    static readonly (float lift, float side, float cost)[] places =
        (from up in Enumerable.Range(0, 11) from beside in new[] { 0f, 25f, -25f, 50f, -50f, 75f, -75f, 100f, -100f }
         select (up * 7.5f, beside, up * 7.5f + Mathf.Abs(beside) * 1.3f)).OrderBy(p => p.Item3).ToArray();

    static Vector3 Behind(float down, float turn, float lift, float side) => Mathx.Aim(Mathf.Min(down + lift, Mathf.Max(down, 85f)), turn + side) * -Mathx.Ahead;

    /// Metres to the line from his feet to his head.
    static float Away(Vector3 at, Vector3 player) => at.DistanceTo(player with { Y = Mathf.Clamp(at.Y, player.Y + 0.3f, player.Y + 1.7f) });

    /// Looks for the nearest place around him that is far enough away from him, and moves there.
    void Evade(Vector3 player, Vector3 hand, float full, float down, float turn, float dt)
    {
        float Reached(float up, float beside)
        {
            Vector3 way = Behind(down, turn, up, beside) * full;
            return Away(hand + way * Room(hand, way), player);
        }
        bool moved = liftGoal != 0f || sideGoal != 0f;
        float held = liftGoal + Mathf.Abs(sideGoal) * 1.3f, most = -1f;
        (float up, float beside, float cost) best = default;
        foreach (var place in places)
        {
            // To go back it wants a little more room than to stay, or it would swing to and fro.
            float away = Reached(place.lift, place.side), wants = moved && place.cost < held ? Least + 0.15f : Least;
            if (away >= wants) { best = place; break; }
            if (away > most) (most, best) = (away, place);
        }
        if (best.cost < held && Reached(liftGoal, sideGoal) >= Least) calm += dt; // it could go back: only if that lasts
        else calm = Waits;
        if (calm >= Waits) { (liftGoal, sideGoal) = (best.up, best.beside); calm = 0f; }
        float time = Away(GlobalPosition, player) < Fades ? Dodges * 0.4f : Dodges;
        lift = Mathx.Damp(lift, liftGoal, ref liftPace, time, dt);
        side = Mathx.Damp(side, sideGoal, ref sidePace, time, dt);
    }

    /// The middle of his chest. If he is just pulling himself over an edge and stone is there: the next free place above it.
    Vector3 Clear(Vector3 player, float high)
    {
        for (float more = 0f; more < 1.3f; more += 0.2f)
        {
            Vector3 at = player + Vector3.Up * (high + more);
            if (!Blocked(at)) return at;
        }
        return player + Vector3.Up * high;
    }

    readonly PhysicsShapeQueryParameters3D ask = new() { Shape = new SphereShape3D { Radius = 0.2f }, CollisionMask = Floor.Layer };
    readonly System.Collections.Generic.Dictionary<ulong, bool> small = new();
    readonly Godot.Collections.Array<Rid> passed = new();

    /// Inside a wall that hides what lies behind it: seen from in there everything would be gone.
    bool Shuts(Vector3 at)
    {
        var point = new PhysicsPointQueryParameters3D { Position = at, CollisionMask = Floor.Layer };
        foreach (Godot.Collections.Dictionary hit in GetWorld3D().DirectSpaceState.IntersectPoint(point, 4))
            if (hit["collider"].AsGodotObject() is Node thing && thing.FindChildren("*", "OccluderInstance3D", true, false).Count > 0) return true;
        return false;
    }

    bool Blocked(Vector3 at)
    {
        bool stone;
        while (Passes(at, out stone)) { }
        return stone;
    }

    /// How far a small ball gets on that way, 0 to 1. Small and low things do not stop it.
    float Room(Vector3 from, Vector3 way)
    {
        while (true)
        {
            ask.Transform = new Transform3D(Basis.Identity, from);
            ask.Motion = way;
            ask.Margin = 0f;
            float[] got = GetWorld3D().DirectSpaceState.CastMotion(ask);
            if (got[1] >= 1f || !Passes(from + way * got[1], out _)) return got[0];
        }
    }

    /// True: only small things are in the way there, and from now on the eye goes through them.
    bool Passes(Vector3 at, out bool stone)
    {
        if (passed.Count > 64) passed.Clear();
        if (small.Count > 2000) small.Clear();
        ask.Transform = new Transform3D(Basis.Identity, at);
        ask.Motion = Vector3.Zero;
        ask.Margin = 0.02f;
        bool any = stone = false;
        foreach (Godot.Collections.Dictionary hit in GetWorld3D().DirectSpaceState.IntersectShape(ask, 8))
        {
            ulong id = hit["collider_id"].AsUInt64();
            if (!small.TryGetValue(id, out bool slight)) small[id] = slight = hit["collider"].AsGodotObject() is CollisionObject3D body && Slight(body);
            if (slight) { passed.Add(hit["rid"].AsRid()); any = true; }
            else stone = true;
        }
        if (any) ask.Exclude = passed;
        return any && !stone;
    }

    /// Low like a crate or a rock, or thin like a post: it hides hardly anything of him.
    static bool Slight(CollisionObject3D body)
    {
        const float low = 1.6f, thin = 0.7f; // metres
        float bottom = float.PositiveInfinity, top = float.NegativeInfinity;
        bool slim = true;
        foreach (int owner in body.GetShapeOwners())
            for (int i = 0; i < body.ShapeOwnerGetShapeCount((uint)owner); i++)
            {
                Vector3 half;
                Vector3 middle = Vector3.Zero;
                switch (body.ShapeOwnerGetShape((uint)owner, i))
                {
                    case BoxShape3D box: half = box.Size * 0.5f; break;
                    case CapsuleShape3D capsule: half = new Vector3(capsule.Radius, capsule.Height * 0.5f, capsule.Radius); break;
                    case CylinderShape3D cylinder: half = new Vector3(cylinder.Radius, cylinder.Height * 0.5f, cylinder.Radius); break;
                    case ConvexPolygonShape3D { Points.Length: > 0 } convex:
                        Vector3[] points = convex.Points;
                        Vector3 least = points.Aggregate((a, b) => a.Min(b)), most = points.Aggregate((a, b) => a.Max(b));
                        (middle, half) = ((least + most) * 0.5f, (most - least) * 0.5f);
                        break;
                    default: return false; // the ground, cliffs
                }
                Aabb room = body.GlobalTransform * body.ShapeOwnerGetTransform((uint)owner) * new Aabb(middle - half, half * 2f);
                bottom = Mathf.Min(bottom, room.Position.Y);
                top = Mathf.Max(top, room.End.Y);
                slim &= Mathf.Max(room.Size.X, room.Size.Z) < thin;
            }
        return slim || top - bottom < low;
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
