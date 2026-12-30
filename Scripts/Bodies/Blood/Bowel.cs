using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// Where a piece of gut can come to hang on somebody. Those on his shoulders come last: they lie on his pelt.
public enum BowelPlace { ArmLeft, ArmRight, LegLeft, LegRight, ShoulderLeft, ShoulderRight, Neck }

/// A piece of gut out of somebody large that was torn apart. It flies out of him. Either it lands on somebody, lays itself around an arm
/// or a leg like a U, or over a shoulder or around the neck like a stole: there its middle sits as if it had grown on, both ends dangle, and
/// after a while all of it falls off. Or it misses everybody and drops to the ground (Throw).
public sealed partial class Bowel : MeshInstance3D
{
    const int Count = 40; // as in the shader
    const float Weight = 9.81f, Calm = 1.8f, Along = 0.55f; // Along: share of his way that carries the ends along
    const float Tick = 1f / 240f, Shrinks = 1.2f, Wraps = 0.16f; // Wraps: seconds it takes to lay itself around him
    const float Reach = 0.12f; // how far from a loose point his surface is felt
    const float Slack = 0.004f; // metres a loose point may move without being shown: nothing trembles
    const float Twist = 0.9f; // how far one point may be turned against the next
    const int MostNear = 420;
    const int Rings = (Count - 1) * 7 + 1, Round = 14;

    /// A point of it that lies on him.
    struct Hold
    {
        public Vector4I Roots; // of the pelt, and how much of each
        public Vector4 Shares;
        public Vector3 Rest, Up; // or a place, and which way is outwards there, in the space of his body at rest, that goes along with one bone
    }

    enum State { Gone, Flies, Hangs, Falls }

    readonly Vector3[] at = new Vector3[Count], was = new Vector3[Count], goal = new Vector3[Count], before = new Vector3[Count], sides = new Vector3[Count];
    readonly Vector3[] left = new Vector3[Count], shown = new Vector3[Count]; // left: where it was when it touched him
    readonly Vector4[] nodes = new Vector4[Count];
    readonly Vector3[] planes = new Vector3[Count], ups = new Vector3[Count];
    readonly float[] touches = new float[Count], floors = new float[Count]; // touches: 0 is free, 1 lies on him
    Hold[] holds;
    int first, bone, nextFloor; // first: the first held point
    int[] near;
    Vector3[] nearAt, nearUp;
    Vector3 root, from;
    float lean; // how it is turned around its own axis where it lies on him
    ShaderMaterial look;
    State state;
    bool onPelt, alone;
    float thick, gap, stays, age, rested, owed, flight, landed, swirl;

    /// It is on its way to him, hangs on him or lies where it fell.
    public bool Any => state != State.Gone;

    public override void _Ready()
    {
        TopLevel = true;
        Visible = state != State.Gone;
        Layers = 2;
        Mesh = tube ??= Tube();
        look = new ShaderMaterial { Shader = GD.Load<Shader>("res://Art/Shaders/bowel.gdshader") };
        look.SetShaderParameter("blood_pattern", GD.Load<Texture3D>("res://Art/Effects/BloodPattern.png"));
        BloodLook.Now.On(look);
        MaterialOverride = look;
    }

    static ArrayMesh tube;

    static ArrayMesh Tube()
    {
        const int wide = Round + 1;
        var uv = new Vector2[Rings * wide];
        var corners = new List<int>();
        for (int r = 0; r < Rings; r++)
            for (int c = 0; c < wide; c++)
            {
                int i = r * wide + c;
                uv[i] = new Vector2(c / (float)Round, r / (Rings - 1f));
                if (r < Rings - 1 && c < Round) corners.AddRange(new[] { i, i + wide, i + 1, i + 1, i + wide, i + wide + 1 });
            }
        var normals = new Vector3[uv.Length];
        Array.Fill(normals, Vector3.Up);
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = new Vector3[uv.Length];
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.TexUV] = uv;
        arrays[(int)Mesh.ArrayType.Index] = corners.ToArray();
        var made = new ArrayMesh();
        made.Fill(arrays);
        made.CustomAabb = new Aabb(Vector3.One * -3f, Vector3.One * 6f);
        return made;
    }

    public void Clear()
    {
        state = State.Gone;
        Visible = false;
        if (alone) QueueFree();
    }

    // ---------- how it flies ----------

    /// Pieces that hit nobody. Each machine throws its own.
    public static void Throw(Vector3 from, Vector3 push, float size, int count)
    {
        for (; count > 0; count--)
        {
            var one = new Bowel { alone = true, state = State.Falls, thick = Chance.Range(0.02f, 0.03f), root = from, floor = from.Y - 1.2f * size };
            one.gap = one.thick * Chance.Range(1.5f, 2f);
            Vector3 speed = push * Chance.Range(0.3f, 0.7f) + Chance.OnSphere().Flat() * Chance.Range(1.5f, 3.5f) + Vector3.Up * Chance.Range(2.5f, 4.5f), way = Chance.OnSphere().Normalized();
            // It comes out in one go: the one end drags the other behind it.
            for (int i = 0; i < Count; i++)
            {
                float t = i / (Count - 1f);
                one.at[i] = from + way * (0.25f * one.gap * i) + new Vector3(Mathf.Sin(i * 0.9f), Mathf.Cos(i * 0.7f), Mathf.Sin(i * 0.6f + 1f)) * 0.05f;
                one.was[i] = one.at[i] - (speed * Mathx.Lerp(1.15f, 0.65f, t) + Chance.OnSphere() * 0.4f) * Tick;
                one.floors[i] = one.floor;
            }
            one.at.CopyTo(one.shown, 0);
            Array.Fill(one.sides, Vector3.Right);
            Stage.Add(one);
        }
    }

    float floor;

    public override void _Process(double delta)
    {
        if (!alone) return;
        float dt = Clock.Delta;
        if (dt <= 0f) return;
        root = at[Count / 2];
        Drop(dt);
    }

    /// It comes flying from there and will hang on him in the end. seed: the same on every machine.
    public void Hang(BowelPlace place, int seed, Vector3 out_, Figure figure, BloodMap map, Transform3D[] moved, Cape cape)
    {
        onPelt = place >= BowelPlace.ShoulderLeft;
        if (onPelt && cape == null) return;
        var rng = new Rng(seed);
        Vector2 seconds = BloodLook.Now.GutStays;
        stays = rng.Range(seconds.X, seconds.Y);
        thick = onPelt ? rng.Range(0.023f, 0.028f) : rng.Range(0.019f, 0.023f);

        // The way it takes on him, much finer than its points, then a point every few centimetres.
        const int fine = 240;
        var way = new Hold[fine];
        var line = new Vector3[fine];
        float ends;
        if (onPelt)
        {
            OverPelt(place, ref rng, way);
            ends = place == BowelPlace.Neck ? rng.Range(0.45f, 0.7f) : rng.Range(0.7f, 1f);
        }
        else
        {
            Around(place, ref rng, figure, map, way);
            ends = place <= BowelPlace.ArmRight ? rng.Range(0.5f, 0.75f) : rng.Range(0.3f, 0.42f);
        }
        float whole = 0f;
        for (int i = 0; i < fine; i++)
        {
            line[i] = onPelt ? Lying(way[i], moved, cape) : way[i].Rest;
            if (i > 0) whole += line[i].DistanceTo(line[i - 1]);
        }
        gap = (whole + ends) / (Count - 1);
        var picked = new List<Hold> { way[0] };
        float gone = 0f;
        for (int i = 1; i < fine; i++)
        {
            gone += line[i].DistanceTo(line[i - 1]);
            if (gone < gap) continue;
            gone -= gap;
            picked.Add(way[i]);
        }
        holds = picked.ToArray();
        first = Mathf.RoundToInt((Count - holds.Length) * rng.Range(0.38f, 0.62f));

        // What its ends can knock against: only what is outermost there.
        Vector3 one = Lying(holds[0], moved, cape), other = Lying(holds[^1], moved, cape);
        float reach = gap * Mathf.Max(first, Count - first - holds.Length) + 0.2f;
        var close = new List<int>();
        for (int i = 0; i < map.Count; i++)
        {
            Vector3 p = map.Place(i, moved);
            if (p.DistanceTo(one) < reach || p.DistanceTo(other) < reach) close.Add(i);
        }
        int each = Mathf.Max(1, Mathf.CeilToInt(close.Count / (float)MostNear));
        near = close.Where((_, i) => i % each == 0).Select(map.Outer).Distinct().ToArray();
        nearAt = new Vector3[near.Length];
        nearUp = new Vector3[near.Length];

        root = figure.Root.Position;
        from = out_;
        Array.Fill(at, from);
        Array.Fill(was, from);
        Array.Fill(shown, from);
        Array.Clear(touches);
        Array.Fill(sides, Vector3.Right);
        lean = float.NaN;
        flight = Mathf.Clamp(from.DistanceTo(Lying(holds[holds.Length / 2], moved, cape)) / 6.5f, 0.35f, 0.9f);
        swirl = rng.Range(0f, Mathf.Tau);
        (age, rested, landed, owed, state, Visible) = (0f, 0f, 0f, 0f, State.Flies, true);
    }

    /// Its middle flies ahead in an arc, the ends trail behind it and flap.
    void Fly(float dt, Transform3D[] moved, Cape cape)
    {
        age += dt;
        Vector3 to = Lying(holds[holds.Length / 2], moved, cape), way = to - from;
        float far = way.Length() + 0.05f, high = 0.25f + 0.12f * far;
        Vector3 side = way.Cross(Vector3.Up).LengthSquared() > 1e-4f ? way.Cross(Vector3.Up).Normalized() : Vector3.Right;
        float middle = first + holds.Length * 0.5f, ahead = Mathf.Min(age / flight, 1f);
        for (int i = 0; i < Count; i++)
        {
            float off = i - middle, t = Mathf.Max(ahead - Mathf.Abs(off) * gap * 0.7f / far, 0f), loose = Mathf.Min(t * 6f, 1f);
            Vector3 p = from + way * t + Vector3.Up * (high * 4f * t * (1f - t));
            p += side * (off * gap * 0.45f * loose) + (side * Mathf.Sin(i * 0.42f + age * 11f + swirl) + Vector3.Up * Mathf.Cos(i * 0.35f + age * 9f + swirl)) * (0.045f * loose * Mathf.Min(Mathf.Abs(off) * 0.12f, 1f));
            was[i] = at[i];
            at[i] = p;
        }
        at.CopyTo(shown, 0);
        if (ahead < 1f) return;
        // was: as far back as it came in one tick, but gently, or the ends would whip around him.
        for (int i = 0; i < Count; i++) was[i] = at[i] - Mathx.Clamp((at[i] - was[i]) / dt, 2.5f) * Tick;
        at.CopyTo(left, 0);
        at.CopyTo(goal, 0);
        (state, age, landed) = (State.Hangs, 0f, 0f);
        Sfx.Play(Sound.Gore, to, 0.35f, 1.35f);
    }

    // ---------- how it comes to lie ----------

    /// The pelt is a net around his neck: 72 places, beginning in front and going to his right, and 16 from the neck to the edge.
    static void OverPelt(BowelPlace place, ref Rng rng, Hold[] way)
    {
        Vector2[] turns = place == BowelPlace.Neck
            ? new Vector2[] { new(64f, 14.3f), new(62.5f, 9f), new(55f, 5.2f), new(36f, 3.6f), new(17f, 5.2f), new(9.5f, 9f), new(8f, 14.3f) }
            : new Vector2[] { new(8f, 14.3f), new(12.5f, 9.6f), new(18f, 6.6f), new(23f, 9.2f), new(28f, 14.3f) };
        float aside = rng.Range(-1.5f, 1.5f), lower = rng.Range(-0.8f, 0.8f);
        for (int i = 0; i < way.Length; i++)
        {
            float t = i / (way.Length - 1f) * (turns.Length - 1f);
            int k = Mathf.Min((int)t, turns.Length - 2);
            Vector2 p = turns[k].CubicInterpolate(turns[k + 1], turns[Mathf.Max(k - 1, 0)], turns[Mathf.Min(k + 2, turns.Length - 1)], t - k);
            p += new Vector2(aside, lower * Mathf.Sin(Mathf.Pi * i / (way.Length - 1f)));
            if (place == BowelPlace.ShoulderLeft) p.X = FurFit.Around - p.X;
            p.X = Mathf.PosMod(p.X, FurFit.Around);
            p.Y = Mathf.Clamp(p.Y, 0f, FurFit.Along - 1.001f);
            int c = (int)p.X % FurFit.Around, d = (c + 1) % FurFit.Around, a = (int)p.Y * FurFit.Around;
            float u = p.X - (int)p.X, v = p.Y - (int)p.Y;
            way[i].Roots = new Vector4I(a + c, a + d, a + FurFit.Around + c, a + FurFit.Around + d);
            way[i].Shares = new Vector4((1f - u) * (1f - v), u * (1f - v), (1f - u) * v, u * v);
        }
    }

    /// Half around the arm, or the calf, like a U, at most like a C. In the pose at rest, on one bone only, so it is as fixed as if it were part of him.
    void Around(BowelPlace place, ref Rng rng, Figure figure, BloodMap map, Hold[] way)
    {
        bool arm = place <= BowelPlace.ArmRight, isLeft = place is BowelPlace.ArmLeft or BowelPlace.LegLeft;
        Vector3 Rest(Bone of) => figure.Rest[figure.IndexOf(of)].Origin;
        Bone upper = arm ? isLeft ? Bone.LeftLowerArm : Bone.RightLowerArm : isLeft ? Bone.LeftLowerLeg : Bone.RightLowerLeg;
        Vector3 begin = Rest(upper), end = Rest(arm ? isLeft ? Bone.LeftHand : Bone.RightHand : isLeft ? Bone.LeftFoot : Bone.RightFoot);
        bone = figure.IndexOf(upper);
        float whole = begin.DistanceTo(end), centre = whole * (arm ? rng.Range(0.3f, 0.5f) : rng.Range(0.3f, 0.45f)), slope = whole * rng.Range(-0.12f, 0.12f);
        Vector3 axis = (end - begin) / whole, x = Mathx.OnPlane(arm ? Vector3.Up : Mathx.Ahead, axis).Normalized(), y = axis.Cross(x);
        // Over the arm from above, around the calf from the front or the side.
        float turns = rng.Range(0.5f, 0.68f) * Mathf.Tau, begins = (arm ? rng.Range(-0.3f, 0.3f) : rng.Range(-0.9f, 0.9f)) - turns * 0.5f;

        // How thick he is there, all around.
        const int sectors = 16;
        var far = new float[sectors];
        int[] own = { bone };
        for (int i = 0; i < map.Count; i++)
        {
            Vector3 off = map.At[i] - begin;
            float along = off.Dot(axis);
            if (Mathf.Abs(along - centre) > 0.07f) continue;
            off -= axis * along;
            float r = off.Length();
            if (r > 0.14f || map.With(i, own) < 0.6f) continue; // the other leg, or a skirt
            int s = (int)(Mathf.PosMod(Mathf.Atan2(off.Dot(y), off.Dot(x)), Mathf.Tau) / Mathf.Tau * sectors) % sectors;
            far[s] = Mathf.Max(far[s], r);
        }
        float Thick(float turn)
        {
            // The mean of what is around there: it spans small hollows.
            float sum = 0f, n = 0f, u = Mathf.PosMod(turn, Mathf.Tau) / Mathf.Tau * sectors - 0.5f;
            for (int k = 0; k < sectors; k++)
            {
                if (far[k] <= 0f) continue;
                float aside = Mathf.Abs(k - u);
                aside = Mathf.Min(aside, sectors - aside);
                float share = Mathf.Exp(-aside * aside * 0.4f);
                sum += far[k] * share;
                n += share;
            }
            return n > 1e-3f ? sum / n : arm ? 0.06f : 0.075f;
        }
        for (int i = 0; i < way.Length; i++)
        {
            float t = i / (way.Length - 1f), turn = begins + turns * t;
            Vector3 aside = x * Mathf.Cos(turn) + y * Mathf.Sin(turn);
            way[i].Up = aside;
            way[i].Rest = begin + axis * (centre + slope * (t - 0.5f) + 0.006f * Mathf.Sin(t * 9f)) + aside * (Thick(turn) + thick * 0.95f);
        }
    }

    Vector3 Lying(in Hold h, Transform3D[] moved, Cape cape)
    {
        if (!onPelt) return moved[bone] * h.Rest;
        Vector3[] skin = cape.Fur.Places, normals = cape.Fur.Normals;
        Vector3 p = Vector3.Zero, n = Vector3.Zero;
        for (int k = 0; k < 4; k++)
        {
            p += skin[h.Roots[k]] * h.Shares[k];
            n += normals[h.Roots[k]] * h.Shares[k];
        }
        // It presses the hairs down.
        return cape.GlobalPosition + p + n.Normalized() * (thick * 0.8f + (cape.Visible ? cape.Fur.Hair * 0.4f : 0f));
    }

    Vector3 Outwards(in Hold h, Transform3D[] moved, Cape cape)
    {
        if (!onPelt) return (moved[bone].Basis * h.Up).Normalized();
        Vector3 n = Vector3.Zero;
        for (int k = 0; k < 4; k++) n += cape.Fur.Normals[h.Roots[k]] * h.Shares[k];
        return n.Normalized();
    }

    // ---------- how it moves ----------

    bool Held(int i) => state == State.Hangs && i >= first && i < first + holds.Length;

    public void Step(float dt, Figure figure, BloodMap map, Transform3D[] moved, Cape cape, float ground)
    {
        if (dt <= 0f) return;
        Vector3 way = figure.Root.Position - root;
        root = state == State.Falls ? at[Count / 2] : figure.Root.Position;
        if (state == State.Flies) { Fly(dt, moved, cape); Draw(1f, dt); return; }
        if (state == State.Falls) { Drop(dt); return; }

        age += dt;
        landed += dt;
        bool leapt = way.LengthSquared() > 4f;
        Vector3 carried = leapt ? way : way * Along;
        for (int i = 0; i < Count; i++)
        {
            left[i] += way;
            if (Held(i)) continue;
            at[i] += carried;
            was[i] += carried;
        }
        goal.CopyTo(before, 0);
        if (leapt) for (int i = 0; i < Count; i++) before[i] += way;
        Vector3 one = goal[first], other = goal[first + holds.Length - 1];
        for (int i = 0; i < holds.Length; i++)
        {
            Vector3 lies = Lying(holds[i], moved, cape);
            // The middle touches him first, then the rest closes around him.
            float late = Mathf.Abs(i - holds.Length * 0.5f) / holds.Length * Wraps;
            goal[first + i] = landed < 2f * Wraps ? left[first + i].Lerp(lies, Mathx.Smooth(0f, 1f, (landed - late) / Wraps)) : lies;
        }
        Feel(dt, map, moved, cape);
        Swing(dt, ground);
        one = goal[first] - one;
        other = goal[first + holds.Length - 1] - other;
        for (int i = 0; i < Count; i++)
        {
            if (Held(i)) { shown[i] = at[i]; continue; }
            Follow(i, i < first ? one : other);
        }
        Draw(1f, dt, Outwards(holds[holds.Length / 2], moved, cape));
        if (age < stays) return;

        // All of it slips off him.
        state = State.Falls;
        age = 0f;
        Vector3 middle = figure.Root.Position + Vector3.Up * (at[Count / 2].Y - figure.Root.Position.Y);
        for (int i = 0; i < Count; i++)
        {
            Vector3 aside = (at[i] - middle).Flat();
            was[i] = at[i] - (aside.LengthSquared() > 1e-4f ? aside.Normalized() * 0.9f : Vector3.Zero) * Tick;
            floors[i] = ground;
        }
    }

    /// Nothing holds it any more: it falls, lies there for a while and shrinks away.
    void Drop(float dt)
    {
        age += dt;
        // Where the ground is below its points, a few of them with every picture.
        if (rested < 1f)
            for (int n = 0; n < 4; n++)
            {
                nextFloor = (nextFloor + 4) % Count;
                float found = Floor.Under(at[nextFloor], 0.4f, 6f, out float under) ? under + 0.5f * Snow.Depth(new Vector3(at[nextFloor].X, under, at[nextFloor].Z)) : floors[nextFloor];
                for (int i = nextFloor; i < Mathf.Min(nextFloor + 4, Count); i++) floors[i] = found;
            }
        if (rested < 1f)
        {
            Swing(dt, 0f);
            for (int i = 0; i < Count; i++) Follow(i, Vector3.Zero);
        }
        if (at[Count / 2].Y < floors[Count / 2] + thick + 0.05f || age > 6f) rested += dt;
        float lies = BloodLook.Now.GutLies;
        if (rested > lies + Shrinks) { Clear(); return; }
        Draw(1f - Mathx.Smooth(0f, 1f, (rested - lies) / Shrinks), dt);
    }

    /// What is seen lags behind by a hair, so that nothing trembles. along: how far what it hangs on has gone.
    void Follow(int i, Vector3 along)
    {
        shown[i] += along;
        Vector3 off = at[i] - shown[i];
        float far = off.Length();
        if (far > Slack) shown[i] += off * ((far - Slack) / far);
    }

    /// In ticks of the same length: with uneven ones a chain never comes to rest.
    void Swing(float dt, float ground)
    {
        owed = Mathf.Min(owed + dt, 0.05f);
        int steps = (int)(owed / Tick);
        owed -= steps * Tick;
        float slows = Mathf.Exp(-Calm * Tick);
        for (int s = 1; s <= steps; s++)
        {
            for (int i = 0; i < Count; i++)
            {
                Vector3 now = at[i];
                if (Held(i)) at[i] = before[i].Lerp(goal[i], s / (float)steps);
                else at[i] += (at[i] - was[i]) * slows + Vector3.Down * (Weight * Tick * Tick);
                was[i] = now;
            }
            for (int round = 0; round < 8; round++)
            {
                for (int i = 1; i < Count; i++) Tie(i - 1, i, gap, false);
                for (int i = 2; i < Count; i++) Tie(i - 2, i, gap * 1.55f, true); // a full gut does not kink
            }
            for (int i = 0; i < Count; i++)
            {
                if (Held(i)) continue;
                if (state == State.Hangs && touches[i] > 0f)
                {
                    float inside = (at[i] - planes[i]).Dot(ups[i]) - thick;
                    if (inside < 0f)
                    {
                        // It is pushed out without being thrown, and it rubs.
                        Vector3 push = ups[i] * (Mathf.Max(inside, -0.03f) * -0.35f * touches[i]);
                        at[i] += push;
                        was[i] = (was[i] + push).Lerp(at[i], 0.12f * touches[i]);
                    }
                }
                float low = (state == State.Falls ? floors[i] : ground) + thick * 0.85f;
                if (at[i].Y >= low) continue;
                at[i].Y = low;
                was[i] = was[i].Lerp(at[i], 0.4f);
            }
        }
        // Between two ticks what it hangs on goes on all the same.
        if (state == State.Hangs) for (int i = first; i < first + holds.Length; i++) at[i] = was[i] = goal[i];
    }

    /// least: they only must not come closer than that.
    void Tie(int a, int b, float length, bool least)
    {
        bool holdsA = Held(a), holdsB = Held(b);
        if (holdsA && holdsB) return;
        Vector3 off = at[b] - at[a];
        float far = off.Length();
        if (far < 1e-5f || least && far >= length) return;
        off *= (far - length) / far * (least ? 0.4f : 1f);
        if (holdsA) at[b] -= off;
        else if (holdsB) at[a] += off;
        else { at[a] += off * 0.5f; at[b] -= off * 0.5f; }
    }

    /// What each loose point lies on: him, or the cape on his back. It is the mean of all places around it, the nearer the more, and
    /// follows gently: with only the nearest one it would leap from one place to the next and tremble.
    void Feel(float dt, BloodMap map, Transform3D[] moved, Cape cape)
    {
        for (int k = 0; k < near.Length; k++) (nearAt[k], nearUp[k]) = (map.Place(near[k], moved), map.Turned(near[k], moved));
        bool cloth = cape is { Visible: true };
        Vector3 back = cloth ? cape.GlobalPosition : Vector3.Zero;
        float gently = 1f - Mathf.Exp(-14f * dt);
        for (int i = 0; i < Count; i++)
        {
            if (Held(i)) continue;
            Vector3 p = Vector3.Zero, up = Vector3.Zero;
            float sum = 0f;
            void Add(Vector3 place, Vector3 way, float wide)
            {
                float share = 1f - place.DistanceSquaredTo(at[i]) / (wide * wide);
                if (share <= 0f) return;
                share *= share * share;
                p += place * share;
                up += way * share;
                sum += share;
            }
            // Behind him the cloth is the outermost thing.
            if (cloth) for (int k = 0; k < CapeCloth.Sheet.Side; k += 2) Add(back + cape.Cloth.Points[k], cape.Cloth.Normals[k], 0.15f);
            if (sum < 0.05f) for (int k = 0; k < near.Length; k++) Add(nearAt[k], nearUp[k], Reach);
            if (sum < 1e-4f || up.LengthSquared() < 0.05f * sum * sum) { touches[i] *= 1f - gently; continue; }
            p /= sum;
            up = up.Normalized();
            bool fresh = touches[i] < 0.02f;
            planes[i] = fresh ? p : planes[i].Lerp(p, Mathf.Max(gently, 0.25f));
            ups[i] = fresh ? up : ups[i].Lerp(up, gently).Normalized();
            touches[i] = Mathf.Lerp(touches[i], Mathf.Min(sum * 3f, 1f), gently);
        }
    }

    /// grown: 1 is as thick as it is. dt: since the last picture. up: where the surface it lies on looks, at its middle. Zero: it lies on nothing.
    void Draw(float grown, float dt, Vector3 up = default)
    {
        GlobalTransform = new Transform3D(Basis.Identity, root);
        Vector3 Way(int i) => (shown[Mathf.Min(i + 1, Count - 1)] - shown[Mathf.Max(i - 1, 0)]).Normalized();
        // Which way round it lies is settled in the middle and handed on to both ends. Handed on from a loose end, every swing of that
        // end would turn all of it around its own axis.
        int middle = state == State.Hangs ? first + holds.Length / 2 : Count / 2;
        Vector3 along = Way(middle), side = Across(sides[middle], along);
        if (up != default)
        {
            Vector3 out_ = Across(up, along);
            if (float.IsNaN(lean)) lean = out_.SignedAngleTo(side, along); // as it came in, so it stays
            side = along.LengthSquared() > 0.5f ? out_.Rotated(along, lean) : side;
        }
        sides[middle] = side;
        float gently = 1f - Mathf.Exp(-5f * dt);
        for (int step = -1; step <= 1; step += 2)
        {
            Vector3 way = along;
            side = sides[middle];
            for (int i = middle + step; i >= 0 && i < Count; i += step)
            {
                Vector3 next = Way(i);
                if (way.LengthSquared() > 0.5f && next.LengthSquared() > 0.5f && way.Dot(next) > -0.99f) side = new Quaternion(way, next) * side;
                side = Across(side, next);
                if (!Held(i))
                {
                    // A loose end keeps to itself how it is turned. Only if it is twisted too far against its neighbour does it give way, lazily.
                    Vector3 own = Across(sides[i], next, side);
                    float twisted = own.SignedAngleTo(side, next), much = Mathf.Max(Mathf.Abs(twisted) - Twist, 0f) * Mathf.Sign(twisted);
                    side = much != 0f && next.LengthSquared() > 0.5f ? own.Rotated(next, much * gently) : own;
                }
                sides[i] = side;
                way = next;
            }
        }
        for (int i = 0; i < Count; i++)
        {
            Vector3 p = shown[i] - root;
            nodes[i] = new Vector4(p.X, p.Y, p.Z, thick * grown);
        }
        look.SetShaderParameter("nodes", nodes);
        look.SetShaderParameter("sides", sides);
        look.SetShaderParameter("beat", gap / 0.04f * 0.02f / thick);
    }

    /// The part of it that stands square on that way, one metre long. or: if there is none.
    static Vector3 Across(Vector3 side, Vector3 way, Vector3 or = default)
    {
        side = Mathx.OnPlane(side, way);
        if (side.LengthSquared() > 1e-6f) return side.Normalized();
        return or != default ? or : way.Cross(Mathf.Abs(way.Y) < 0.9f ? Vector3.Up : Vector3.Right) is var any && any.LengthSquared() > 1e-6f ? any.Normalized() : Vector3.Right;
    }
}
