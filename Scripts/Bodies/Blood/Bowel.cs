using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// Where a piece of gut can come to hang on somebody. Those on his shoulders come last: they lie on his pelt.
public enum BowelPlace { ArmLeft, ArmRight, LegLeft, LegRight, ShoulderLeft, ShoulderRight, Neck }

/// A piece of gut that has wound itself around an arm or a leg, or hangs over a shoulder or around the neck like a stole.
/// Its middle lies on him and goes along with what is under it, both ends dangle, and after a while it slips off.
public sealed partial class Bowel : MeshInstance3D
{
    const int Count = 40; // as in the shader
    const float Gap = 0.04f; // metres between two points
    const int MostHeld = 28, MostNear = 420;
    const float Weight = 13f, Calm = 1.8f, Along = 0.55f; // Along: share of his way that carries the ends along
    const float Lies = 5f, Shrinks = 1.2f;
    const int Rings = (Count - 1) * 3 + 1, Round = 10;

    /// A point of it that lies on him.
    struct Hold
    {
        public Vector4I Roots; // of the pelt, and how much of each
        public Vector4 Shares;
        public Vector3 Rest; // or a place in the space of his body at rest, and what moves it
        public int Spot;
    }

    readonly Vector3[] at = new Vector3[Count], was = new Vector3[Count], goal = new Vector3[Count], before = new Vector3[Count], sides = new Vector3[Count];
    readonly Vector4[] nodes = new Vector4[Count];
    readonly Vector3[] planes = new Vector3[Count], ups = new Vector3[Count];
    readonly bool[] touches = new bool[Count];
    Hold[] holds;
    int first; // the first held point
    int[] near;
    Vector3[] nearAt, nearUp;
    Vector3 root, firstSide = Vector3.Right;
    ShaderMaterial look;
    bool onPelt, fell;
    float thick, left, age, rested, floor;

    public bool Hangs { get; private set; }

    public override void _Ready()
    {
        TopLevel = true;
        Visible = false;
        Layers = 2;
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
        var tube = new ArrayMesh();
        tube.Fill(arrays);
        tube.CustomAabb = new Aabb(Vector3.One * -3f, Vector3.One * 6f);
        Mesh = tube;
        look = new ShaderMaterial { Shader = GD.Load<Shader>("res://Art/Shaders/bowel.gdshader") };
        look.SetShaderParameter("blood_pattern", GD.Load<Texture3D>("res://Art/Effects/BloodPattern.png"));
        MaterialOverride = look;
    }

    public void Clear() => Hangs = Visible = false;

    // ---------- how it comes to lie ----------

    public void Hang(BowelPlace place, int seed, Figure figure, BloodMap map, Transform3D[] moved, Cape cape)
    {
        onPelt = place >= BowelPlace.ShoulderLeft;
        if (onPelt && cape == null) return;
        var rng = new Rng(seed);
        thick = rng.Range(0.0145f, 0.019f);
        left = rng.Range(14f, 24f);

        // The way it takes on him, much finer than its points, then a point every few centimetres.
        const int fine = 240;
        var way = new Hold[fine];
        var line = new Vector3[fine];
        if (onPelt) OverPelt(place, ref rng, way);
        else Around(place, ref rng, figure, map, way);
        for (int i = 0; i < fine; i++) line[i] = onPelt ? Lying(way[i], map, moved, cape) : way[i].Rest;
        var picked = new List<Hold> { way[0] };
        float gone = 0f;
        for (int i = 1; i < fine && picked.Count < MostHeld; i++)
        {
            gone += line[i].DistanceTo(line[i - 1]);
            if (gone < Gap) continue;
            gone -= Gap;
            picked.Add(way[i]);
        }
        holds = picked.ToArray();
        first = Mathf.RoundToInt((Count - holds.Length) * rng.Range(0.35f, 0.65f));

        for (int i = 0; i < holds.Length; i++)
        {
            Hold h = holds[i];
            if (!onPelt) h.Spot = map.Nearest(h.Rest);
            holds[i] = h;
            at[first + i] = Lying(h, map, moved, cape);
        }
        int last = first + holds.Length - 1;
        for (int i = first - 1; i >= 0; i--) at[i] = at[i + 1] + Vector3.Down * Gap;
        for (int i = last + 1; i < Count; i++) at[i] = at[i - 1] + Vector3.Down * Gap;
        at.CopyTo(was, 0);
        at.CopyTo(goal, 0);

        // What its ends can knock against.
        float reach = Gap * Mathf.Max(first, Count - 1 - last) + 0.15f;
        var close = new List<int>();
        for (int i = 0; i < map.Count; i++)
        {
            Vector3 p = map.Place(i, moved);
            if (p.DistanceTo(at[first]) < reach || p.DistanceTo(at[last]) < reach) close.Add(i);
        }
        int each = Mathf.Max(1, Mathf.CeilToInt(close.Count / (float)MostNear));
        near = close.Where((_, i) => i % each == 0).ToArray();
        nearAt = new Vector3[near.Length];
        nearUp = new Vector3[near.Length];

        root = figure.Root.Position;
        (age, rested, fell, Hangs, Visible) = (0f, 0f, false, true, true);
        Sfx.Play(Sound.Gore, at[first], 0.35f, 1.35f);
    }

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

    /// In a spiral around the arm, or the calf, lying on whatever he wears there. All in the pose at rest.
    void Around(BowelPlace place, ref Rng rng, Figure figure, BloodMap map, Hold[] way)
    {
        bool arm = place <= BowelPlace.ArmRight, isLeft = place is BowelPlace.ArmLeft or BowelPlace.LegLeft;
        Vector3 Rest(Bone bone) => figure.Rest[figure.IndexOf(bone)].Origin;
        Vector3 from = Rest(arm ? isLeft ? Bone.LeftUpperArm : Bone.RightUpperArm : isLeft ? Bone.LeftLowerLeg : Bone.RightLowerLeg);
        Vector3 to = Rest(arm ? isLeft ? Bone.LeftHand : Bone.RightHand : isLeft ? Bone.LeftFoot : Bone.RightFoot);
        float whole = from.DistanceTo(to), low = whole * (arm ? 0.27f : 0.1f), high = whole * (arm ? 0.8f : 0.82f);
        Vector3 axis = (to - from) / whole, x = axis.Cross(Mathf.Abs(axis.Y) < 0.9f ? Vector3.Up : Vector3.Right).Normalized(), y = axis.Cross(x);
        float begins = rng.Range(0f, Mathf.Tau), turns = (arm ? rng.Range(2.1f, 2.7f) : rng.Range(1.7f, 2.2f)) * Mathf.Tau * (rng.Chance(0.5f) ? 1f : -1f);

        // How thick he is there, all around.
        const int rings = 12, sectors = 12;
        var far = new float[rings, sectors];
        for (int i = 0; i < map.Count; i++)
        {
            Vector3 off = map.At[i] - from;
            float along = off.Dot(axis);
            if (along < low - 0.03f || along > high + 0.03f) continue;
            off -= axis * along;
            float r = off.Length();
            if (r > 0.17f) continue; // the other leg, or a skirt
            int ring = Mathf.Clamp((int)((along - low) / (high - low) * rings), 0, rings - 1), s = (int)(Mathf.PosMod(Mathf.Atan2(off.Dot(y), off.Dot(x)), Mathf.Tau) / Mathf.Tau * sectors) % sectors;
            far[ring, s] = Mathf.Max(far[ring, s], r);
        }
        float Thick(float t, float turn)
        {
            // The mean of what is around there: it spans small hollows.
            float sum = 0f, n = 0f, v = t * rings - 0.5f, u = Mathf.PosMod(turn, Mathf.Tau) / Mathf.Tau * sectors - 0.5f;
            for (int i = 0; i < rings; i++)
                for (int k = 0; k < sectors; k++)
                {
                    if (far[i, k] <= 0f) continue;
                    float aside = Mathf.Abs(k - u);
                    aside = Mathf.Min(aside, sectors - aside);
                    float share = Mathf.Exp(-(i - v) * (i - v) - aside * aside);
                    sum += far[i, k] * share;
                    n += share;
                }
            return n > 1e-4f ? sum / n : arm ? 0.06f : 0.075f;
        }
        for (int i = 0; i < way.Length; i++)
        {
            float t = i / (way.Length - 1f), turn = begins + turns * t;
            Vector3 aside = x * Mathf.Cos(turn) + y * Mathf.Sin(turn);
            way[i].Rest = from + axis * Mathf.Lerp(low, high, t + 0.03f * Mathf.Sin(turn * 0.7f)) + aside * (Thick(t, turn) + thick * 0.75f);
        }
    }

    Vector3 Lying(in Hold h, BloodMap map, Transform3D[] moved, Cape cape)
    {
        if (!onPelt) return map.Place(h.Rest, h.Spot, moved);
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

    // ---------- how it moves ----------

    bool Held(int i) => !fell && i >= first && i < first + holds.Length;

    public void Step(float dt, Figure figure, BloodMap map, Transform3D[] moved, Cape cape, float ground)
    {
        if (dt <= 0f) return;
        age += dt;
        Vector3 way = figure.Root.Position - root;
        root = figure.Root.Position;
        if (!fell)
        {
            Vector3 carried = way.LengthSquared() > 4f ? way : way * Along;
            for (int i = 0; i < Count; i++) if (!Held(i)) { at[i] += carried; was[i] += carried; }
            goal.CopyTo(before, 0);
            if (way.LengthSquared() > 4f) for (int i = 0; i < Count; i++) before[i] += way;
            for (int i = 0; i < holds.Length; i++) goal[first + i] = Lying(holds[i], map, moved, cape);
            Feel(map, moved, cape);
            if (age > left)
            {
                fell = true;
                Vector3 middle = at[first + holds.Length / 2];
                floor = Floor.Under(middle, 0.1f, 5f, out float under) ? under : ground;
                Array.Clear(touches);
            }
        }
        float low = (fell ? floor : ground) + thick;

        int steps = Mathf.Clamp(Mathf.CeilToInt(dt * 180f), 1, 10);
        float h = dt / steps, slows = Mathf.Exp(-Calm * h);
        for (int s = 1; s <= steps; s++)
        {
            for (int i = 0; i < Count; i++)
            {
                Vector3 now = at[i];
                if (Held(i)) at[i] = before[i].Lerp(goal[i], s / (float)steps);
                else at[i] += (at[i] - was[i]) * slows + Vector3.Down * (Weight * h * h);
                was[i] = now;
            }
            for (int round = 0; round < 8; round++)
            {
                for (int i = 1; i < Count; i++) Tie(i - 1, i, Gap, false);
                for (int i = 2; i < Count; i++) Tie(i - 2, i, Gap * 1.55f, true); // a full gut does not kink
            }
            for (int i = 0; i < Count; i++)
            {
                if (Held(i)) continue;
                if (touches[i])
                {
                    float inside = (at[i] - planes[i]).Dot(ups[i]) - thick;
                    if (inside < 0f)
                    {
                        at[i] -= ups[i] * Mathf.Max(inside, -0.05f);
                        was[i] = was[i].Lerp(at[i], 0.12f); // it is slimy, but it does rub
                    }
                }
                if (at[i].Y >= low) continue;
                at[i].Y = low;
                was[i] = was[i].Lerp(at[i], 0.4f);
            }
        }

        float grown = Mathx.Smooth(0f, 1f, age / 0.15f);
        if (fell && at[Count / 2].Y < low + 0.05f)
        {
            rested += dt;
            grown = 1f - Mathx.Smooth(0f, 1f, (rested - Lies) / Shrinks);
            if (rested > Lies + Shrinks) { Clear(); return; }
        }
        Draw(grown);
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

    /// What each loose point lies on: him, or the cape on his back.
    void Feel(BloodMap map, Transform3D[] moved, Cape cape)
    {
        for (int k = 0; k < near.Length; k++) (nearAt[k], nearUp[k]) = (map.Place(near[k], moved), map.Turned(near[k], moved));
        bool cloth = cape is { Visible: true };
        Vector3 from = cloth ? cape.GlobalPosition : Vector3.Zero;
        for (int i = 0; i < Count; i++)
        {
            touches[i] = false;
            if (Held(i)) continue;
            float best = 0.13f * 0.13f;
            for (int k = 0; k < near.Length; k++)
                if (nearAt[k].DistanceSquaredTo(at[i]) is var sq && sq < best) (best, planes[i], ups[i], touches[i]) = (sq, nearAt[k], nearUp[k], true);
            if (!cloth) continue;
            // Behind him the cloth is the outermost thing.
            int spot = -1;
            float close = 0.16f * 0.16f;
            for (int k = 0; k < CapeCloth.Sheet.Side; k += 2)
                if ((from + cape.Cloth.Points[k]).DistanceSquaredTo(at[i]) is var sq && sq < close) (close, spot) = (sq, k);
            if (spot >= 0) (planes[i], ups[i], touches[i]) = (from + cape.Cloth.Points[spot], cape.Cloth.Normals[spot], true);
        }
    }

    void Draw(float grown)
    {
        GlobalTransform = new Transform3D(Basis.Identity, root);
        Vector3 side = firstSide;
        for (int i = 0; i < Count; i++)
        {
            Vector3 way = (at[Mathf.Min(i + 1, Count - 1)] - at[Mathf.Max(i - 1, 0)]).Normalized();
            side = Mathx.OnPlane(side, way);
            side = side.LengthSquared() > 1e-6f ? side.Normalized() : way.Cross(Mathf.Abs(way.Y) < 0.9f ? Vector3.Up : Vector3.Right).Normalized();
            if (i == 0) firstSide = side;
            sides[i] = side;
            Vector3 p = at[i] - root;
            nodes[i] = new Vector4(p.X, p.Y, p.Z, thick * grown);
        }
        look.SetShaderParameter("nodes", nodes);
        look.SetShaderParameter("sides", sides);
    }
}
