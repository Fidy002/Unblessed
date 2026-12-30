using System;
using Godot;

namespace Unblessed;

/// The feet of whatever walks, on however many legs. The animation says how it steps; a foot that has come down stays exactly where it is
/// until the animation lifts it again. If the body has turned or been carried away from it meanwhile, it steps after it by itself,
/// never with two feet next to each other at once. Every foot stands as high as the ground below it, and the trunk follows.
public sealed class Treads
{
    // Metres of the model.
    const float Off = 0.035f, On = 0.02f; // above where it stands: from here on it is lifted, and below that it is down
    const float Stray = 0.3f, Arc = 0.16f; // how far a foot may be left behind, and how high it goes when it steps after
    const float Takes = 0.34f; // seconds such a step takes

    sealed class Leg
    {
        public Joint Upper, Lower, Foot;
        public Vector3 Knee, Home;   // Home: where it stands when nothing moves, seen from its feet
        public float Long;
        public Vector3 Spot, From, Left, LeftPace, At; // Spot: where it stands. Left: how far it still is from where the animation has it
        public float Ground, GroundPace, Turn, Step = -1f;
        public bool Stands, Known;
        public Quaternion Sole = Quaternion.Identity;
    }

    readonly Leg[] legs;
    readonly Joint root, hips;
    readonly float middle, fore; // metres of the model between its front and its hind legs. 0: it has only two
    float pitch, pitchPace, lift, liftPace, sink, sinkPace;

    /// A foot has come down: where, and how fast the body goes.
    public Action<Vector3> Landed { get; set; }
    public int Count => legs.Length;
    public Vector3 At(int leg) => legs[leg].At;

    public Treads(Figure body, BodyLeg[] all)
    {
        root = body.Root;
        hips = body[Bone.Hips];
        legs = Array.ConvertAll(all, l =>
        {
            var leg = new Leg { Upper = body.Find(l.Upper), Lower = body.Find(l.Lower), Foot = body.Find(l.Foot), Knee = l.Knee };
            Vector3 a = body.Rest[leg.Upper.Index].Origin, b = body.Rest[leg.Lower.Index].Origin, c = body.Rest[leg.Foot.Index].Origin;
            leg.Home = c;
            leg.Long = a.DistanceTo(b) + b.DistanceTo(c);
            return leg;
        });
        float most = float.MinValue, least = float.MaxValue;
        foreach (Leg l in legs) { most = Mathf.Max(most, l.Home.Z); least = Mathf.Min(least, l.Home.Z); }
        fore = most - least > 0.5f ? most - least : 0f;
        middle = (most + least) * 0.5f;
    }

    /// Right after the animation has posed the body. way: turns its steps to where it goes. reach: how long they are compared to those
    /// in the animation. walks: how much of a step there is to be seen at all. air: 1 once it has left the ground.
    public void Apply(float dt, Vector3 pace, Quaternion way, float reach, float walks, float air)
    {
        float size = root.Scale, d = Mathf.Max(dt, 1e-5f);
        Vector3 at = root.Position;
        Quaternion facing = root.Rotation;
        if (air > 0.98f)
        {
            foreach (Leg l in legs) { l.Stands = l.Known = false; l.Step = -1f; l.At = l.Foot.Position; }
            Trunk(0f, 0f, d, size);
            return;
        }

        if (legs.Length == 0)
        {
            Trunk(0f, (Under(at, at.Y) - at.Y) / size * (1f - air), d, size);
            return;
        }
        float yaw = Mathx.YawOf(facing * Mathx.Ahead), front = 0f, back = 0f, sum = 0f;
        int fronts = 0, backs = 0;
        for (int i = 0; i < legs.Length; i++)
        {
            Leg l = legs[i];
            Vector3 seen = root.InverseTransformPoint(l.Foot.Position), away = (seen - l.Home).Flat();
            l.Sole = l.Foot.Rotation;
            Vector3 goal = at + facing * ((l.Home.Flat() + Mathx.Lerp(away, way * away * reach, walks)) * size);
            float high = Mathf.Max(0f, seen.Y - l.Home.Y);
            if (!l.Known)
            {
                l.Known = l.Stands = true;
                l.Spot = goal;
                l.Turn = yaw;
                l.Ground = Under(goal, at.Y);
                l.GroundPace = 0f;
                l.Left = l.LeftPace = Vector3.Zero;
            }

            Vector3 place;
            float up = 0f;
            if (l.Step >= 0f)
            {
                // After its body by itself, to where that will be by then.
                l.Step = Mathf.Min(1f, l.Step + d / Takes);
                float t = Mathx.Smooth(0f, 1f, l.Step);
                place = l.From.Lerp(goal + pace.Flat() * ((1f - l.Step) * Takes), t);
                up = Mathf.Sin(l.Step * Mathf.Pi) * Arc;
                l.Turn = Mathx.LerpAngle(l.Turn, yaw, t);
                if (l.Step >= 1f) { l.Step = -1f; Down(l, place); }
            }
            else if (l.Stands && high < Off)
            {
                place = l.Spot;
                bool lost = (l.Spot - goal).Flat().Length() > Stray * size || Mathf.Abs(Mathx.DeltaAngle(yaw, l.Turn)) > 32f;
                if (lost && May(i)) { l.Step = 0f; l.From = l.Spot; l.Stands = false; }
            }
            else
            {
                if (l.Stands) { l.Stands = false; l.Left = (l.Spot - goal).Flat(); l.LeftPace = Vector3.Zero; }
                l.Left = Mathx.Damp(l.Left, Vector3.Zero, ref l.LeftPace, 0.09f, d);
                l.Turn = Mathx.LerpAngle(l.Turn, yaw, Mathx.Fade(10f, d));
                place = goal + l.Left;
                up = high;
                if (high < On) Down(l, place);
            }
            l.Ground = Mathx.Damp(l.Ground, Under(place, at.Y), ref l.GroundPace, 0.05f, d);
            l.At = new Vector3(place.X, l.Ground + (l.Home.Y + up) * size, place.Z);
            sum += l.Ground;
            if (fore == 0f) continue;
            if (l.Home.Z > middle + 0.2f * fore) { front += l.Ground; fronts++; } else if (l.Home.Z < middle - 0.2f * fore) { back += l.Ground; backs++; }
        }

        float still = 1f - air;
        Trunk(fronts > 0 && backs > 0 ? Mathf.Atan2(front / fronts - back / backs, fore * size) * Mathx.Deg * still : 0f, (sum / legs.Length - at.Y) / size * still, d, size);

        // Where a leg would have to be longer than it is, the body comes down to it.
        float lacks = 0f;
        foreach (Leg l in legs)
            if (l.Stands || l.Step >= 0f)
            {
                Vector3 line = l.At - l.Upper.Position;
                float most = 0.985f * l.Long * size, flat = line.Flat().Length();
                if (line.Length() > most && flat < most) lacks = Mathf.Max(lacks, -line.Y - Mathf.Sqrt(most * most - flat * flat));
            }
        sink = Mathx.Damp(sink, Mathf.Min(lacks / size, 0.25f) * still, ref sinkPace, 0.07f, d);
        hips.Position += Vector3.Down * (sink * size);

        foreach (Leg l in legs)
        {
            Vector3 hip = l.Upper.Position, line = l.Foot.Position - hip;
            Vector3 knee = Mathx.OnPlane(l.Lower.Position - hip, line.Normalized()) + facing * l.Knee * (0.06f * size);
            Vector3 end = l.Foot.Position.Lerp(l.At, still);
            // The bend turns with the leg, or a knee that goes ahead would fold sideways on a leg that goes back.
            TwoBone.Bend(l.Upper, l.Lower, l.Foot, end, Mathx.FromTo(line.Normalized(), (end - hip).Normalized()).Normalized() * knee, 1f);
            l.Foot.Rotation = Mathx.Yaw(Mathx.DeltaAngle(yaw, l.Turn) * still) * l.Sole;
            l.At = l.Foot.Position;
        }
    }

    /// As high as the ground below its feet, and as steep.
    void Trunk(float steep, float high, float d, float size)
    {
        pitch = Mathx.Damp(pitch, Mathf.Clamp(steep, -25f, 25f), ref pitchPace, 0.16f, d);
        lift = Mathx.Damp(lift, Mathf.Clamp(high, -0.4f, 0.4f), ref liftPace, 0.12f, d);
        hips.Position += Vector3.Up * (lift * size);
        if (Mathf.Abs(pitch) < 0.05f) return;
        // Around the middle between all its feet, not around its hips.
        Vector3 middle = root.Position + Vector3.Up * (hips.Position.Y - root.Position.Y);
        Quaternion turn = Mathx.Turn(-pitch, root.Right);
        hips.Position = middle + turn * (hips.Position - middle);
        hips.Rotation = turn * hips.Rotation;
    }

    void Down(Leg l, Vector3 place)
    {
        l.Stands = true;
        l.Spot = place;
        l.Left = l.LeftPace = Vector3.Zero;
        Landed?.Invoke(place with { Y = l.Ground });
    }

    /// The others have to carry it meanwhile: on two legs the other one, on four all but the one across,
    /// and on more every other one goes with it: in the list of legs each stands between two that go at another time.
    bool May(int which)
    {
        for (int i = 0; i < legs.Length; i++)
        {
            if (i == which || legs[i].Stands) continue;
            bool across = legs.Length > 2 && legs[i].Home.X * legs[which].Home.X < 0f && legs[i].Home.Z * legs[which].Home.Z < 0f;
            if (legs.Length > 4 ? (i - which) % 2 != 0 : !across) return false;
        }
        return true;
    }

    static float Under(Vector3 at, float otherwise) => Floor.Under(at with { Y = otherwise }, 1.6f, 2f, out float ground) ? ground : otherwise;
}
