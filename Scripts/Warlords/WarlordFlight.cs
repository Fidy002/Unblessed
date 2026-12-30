using Godot;

namespace Unblessed;

/// Those that fly: up with a bound, around the arena out of reach of steel, down upon somebody and up again, something out of the air,
/// and back to the ground, where it stays long enough to be fought. Whoever brings one down up there has it lying at his feet.
/// All of this is the host's; where it is everybody is told, and its blows are announced like any other.
public sealed partial class Warlord
{
    enum Wing : byte { Rise, Wheel, Swoop, Hover }

    const float Climbs = 1.7f, Shy = 1.15f; // seconds it takes to get up there; times its circle that it may be away from the middle

    BodyType Type => Genome.Breed.Type;
    School School => WarlordMoves.Of(Genome);
    bool Flier => Type is { Flies: true };

    Wing wing;
    bool plunges;             // its leap comes out of the sky
    float grounded = 7f;      // seconds until it wants to fly again
    float wheels, wheelSide = 1f, skyFrom, deepest, lowest;
    int passes;               // how often it still strikes from up there
    Vector3 skyPace, skyPush, swoopFrom, swoopTo;

    Vector3 Middle => home >= 0 ? World.Instance.Arenas[home].GlobalPosition : post;
    float Sky => Middle.Y + Type.High;

    /// One of its own blows, by its name.
    void Announce(string name)
    {
        int move = School.Named(name);
        row = new[] { new Beat(move, Timing.Straight) };
        beat = 0;
        mindTime = 0f;
        loosed = aimed = false;
        current = BlowOf(move, Enraged, Timing.Straight, false, Chilled);
        Rpc(MethodName.AttackRpc, move, (int)Timing.Straight, false, Enraged, Chilled, 0f);
    }

    void TakeOff()
    {
        Enter(Mind.Aloft);
        wing = Wing.Rise;
        skyFrom = GlobalPosition.Y;
        skyPace = skyPush = Vector3.Zero;
        passes = Enraged ? 4 : Chance.Range(2, 4);
        Announce("TakeOff");
    }

    void Wheel()
    {
        wing = Wing.Wheel;
        mindTime = 0f;
        wheels = Chance.Range(2.6f, 4.6f) * (Enraged ? 0.7f : 1f);
        // On in the way it already goes.
        Vector3 outward = (GlobalPosition - Middle).Flat();
        wheelSide = Mathx.Cross(Vector3.Up, outward).Dot(skyPace) >= 0f ? 1f : -1f;
    }

    /// Down to earth, onto somebody or back to its post.
    void Plunge()
    {
        plunges = true;
        grounded = Chance.Range(15f, 21f) * (Enraged ? 0.75f : 1f);
        StartLeap(prey != null ? prey.GlobalPosition : post);
    }

    void Fly(float dt)
    {
        Vector3 toward = prey != null ? (prey.GlobalPosition - GlobalPosition).Flat().Normalized() : Ahead;
        switch (wing)
        {
            case Wing.Rise:
                if (mindTime < current.Windup) { Turn(toward, 90f, dt); return; }
                float up = (mindTime - current.Windup) / Climbs;
                skyPace = Mathx.Damp(skyPace, Ahead * (Type.Soars * 0.7f * Mathx.Clamp01(up)), ref skyPush, 0.4f, dt);
                Vector3 next = GlobalPosition + Inside(skyPace) * dt;
                GlobalPosition = next with { Y = Mathx.Smooth(skyFrom, Sky, up) };
                if (up >= 1f) Wheel();
                return;

            case Wing.Wheel:
                Circle(dt);
                if (mindTime < wheels) return;
                if (prey == null) { if (mindTime > wheels + 4f) Plunge(); return; }
                if (Yields) return;
                if (passes-- <= 0) { Plunge(); return; }
                if (School.Air.Length > 0 && (Chance.Value < 0.4f || !Clear())) { wing = Wing.Hover; Announce(School.Names[School.Air[Chance.Range(0, School.Air.Length)][0].Move]); }
                else if (Clear()) { wing = Wing.Swoop; Announce("Swoop"); }
                else Wheel();
                return;

            case Wing.Swoop:
                if (mindTime < current.Windup)
                {
                    Hang(dt);
                    if (prey != null && !aimed) Turn(toward, 200f, dt);
                    if (!aimed && mindTime > current.Windup - Mathf.Min(0.95f, current.Windup * 0.7f)) Settle();
                    if (aimed) Turn((swoopTo - GlobalPosition).Flat().Normalized(), 200f, dt);
                    swoopFrom = GlobalPosition;
                    return;
                }
                float share = Mathx.Clamp01((mindTime - current.Windup) / current.Active);
                // It gathers speed, and keeps it.
                share = Mathx.Lerp(share * share, share, share);
                Vector3 before = GlobalPosition, at = swoopFrom.Lerp(swoopTo, share);
                float off = share < deepest ? 1f - share / deepest : (share - deepest) / (1f - deepest);
                at.Y = lowest + (Mathx.Lerp(swoopFrom.Y, Sky, share) - lowest) * off * off;
                GlobalPosition = at;
                Turn((swoopTo - swoopFrom).Flat().Normalized(), 200f, dt);
                skyPace = Mathx.Clamp((at - before) / Mathf.Max(dt, 1e-4f), 26f);
                skyPush = Vector3.Zero;
                if (share >= 1f) Wheel();
                return;

            default:
                Hang(dt);
                if (prey == null) { Wheel(); return; }
                if (!aimed) Turn(toward, 150f, dt);
                Aim();
                if (!loosed && mindTime >= WarlordMoves.Release(current)) Loose();
                if (mindTime >= current.Duration) Wheel();
                return;
        }
    }

    /// Around the middle of its arena.
    void Circle(float dt)
    {
        Vector3 away = (GlobalPosition - Middle).Flat();
        float far = away.Length();
        Vector3 outward = far > 0.5f ? away / far : Ahead, wanted = Mathx.Cross(Vector3.Up, outward) * wheelSide;
        wanted = (wanted + outward * Mathf.Clamp((Type.Circle - far) / 6f, -1f, 1f)).Normalized() * (Type.Soars * (Chilled ? Elements.Slow : 1f));
        wanted.Y = Mathf.Clamp((Sky + 0.8f * Mathf.Sin(Clock.Now * 0.9f) - GlobalPosition.Y) * 1.2f, -5f, 5f);
        skyPace = Mathx.Damp(skyPace, wanted, ref skyPush, 0.55f, dt);
        GlobalPosition += skyPace * dt;
        Turn(skyPace.Flat().Normalized(), 140f, dt);
    }

    /// On the spot, or nearly.
    void Hang(float dt)
    {
        var wanted = new Vector3(0f, Mathf.Clamp((Sky - GlobalPosition.Y) * 1.2f, -4f, 4f), 0f);
        skyPace = Mathx.Damp(skyPace, wanted, ref skyPush, 0.45f, dt);
        GlobalPosition += Inside(skyPace) * dt;
    }

    /// It does not leave its place.
    Vector3 Inside(Vector3 speed)
    {
        Vector3 away = (GlobalPosition - Middle).Flat();
        float far = away.Length();
        if (far < Type.Circle * Shy) return speed;
        Vector3 outward = away / far;
        return speed - outward * Mathf.Max(0f, speed.Dot(outward));
    }

    /// From here on it is decided where it comes down, and the ground shows it.
    void Settle()
    {
        aimed = true;
        Path(out swoopTo, out deepest, out lowest);
        Rpc(MethodName.WarnRpc, (int)Art.Charge, swoopTo with { Y = lowest }, current.Windup - mindTime);
    }

    /// Down to its prey and as far beyond.
    void Path(out Vector3 to, out float deep, out float low)
    {
        Vector3 there = prey != null ? prey.GlobalPosition + preyPace * 0.6f : Middle, way = (there - GlobalPosition).Flat();
        float distance = Mathf.Max(way.Length(), 6f), whole = Mathf.Clamp(2f * distance, 28f, 46f);
        to = (GlobalPosition + way.Normalized() * whole) with { Y = Sky };
        deep = Mathf.Clamp(distance / whole, 0.2f, 0.8f);
        low = there.Y + 0.08f * Rig.Size;
    }

    /// Nothing stands in the way of it down there.
    bool Clear()
    {
        Path(out Vector3 to, out float deep, out float low);
        Vector3 way = (to - GlobalPosition).Flat().Normalized(), there = GlobalPosition.Lerp(to, deep) with { Y = low + 0.35f * Rig.Size };
        Vector3 side = Mathx.Cross(Vector3.Up, way) * Radius;
        foreach (float s in stackalloc float[] { -1f, 0f, 1f })
            if (Floor.Ray(there + side * s - way * 9f + Vector3.Up * 3f, there + side * s, out _) || Floor.Ray(there + side * s, there + side * s + way * 9f + Vector3.Up * 3f, out _)) return false;
        return true;
    }
}
