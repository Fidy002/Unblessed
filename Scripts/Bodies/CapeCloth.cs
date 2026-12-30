using System;
using Godot;

namespace Unblessed;

/// A part of the body the cloth lies on: a barrel around a bone, as thick in every direction as what he wears there.
public struct Bump
{
    public Vector3 Origin, Axis, Back;
    public float Low, High; // metres along the axis, where it begins and ends
    public float Most;      // its thickest place
}

/// How a heavy cloth hangs and swings: a net of points that keep their distances, under gravity and in the wind.
/// Its upper rows are held and lie on him. More cloth is held there than his back is wide, and that lays it in folds further down.
/// Knows nothing of what it looks like; Cape draws it and tells it where the body is.
public sealed class CapeCloth
{
    public const int Columns = 25, Rows = 18, Held = 3;
    /// How finely a barrel is measured: rings along it, and directions around it, the first one to his back.
    public const int Rings = 16, Ways = 32;
    const float Beat = 1f / 240f; // seconds: the longest step it is reckoned in
    public const float Thickness = 0.018f;
    const float Loose = Thickness * 0.5f + 0.01f; // from its middle to his skin

    /// Everything that may change from picture to picture. Places in the world, speeds in metres per second.
    public struct Feel
    {
        public float Weight;      // metres per second, per second
        public float Catch;       // how hard the air takes hold of the flat of it, per second
        public float Rub;         // how soon the threads stop moving against each other, per second
        public float Calm;        // how soon it stops swinging, per second
        public float Bend;        // how much it straightens itself from top to bottom, 0 to 1
        public float Fall;        // how much the air under it slows it when it sinks back onto him, per second
        public float Gust;        // how unevenly the wind blows, 0 to 1
        public Vector3 Wind;      // the headwind he feels
        public Vector3 Chest, ChestBack, ChestUp, Hip, HipBack, HipUp;
        public Vector3 Away;      // from a wall he clings to
        public float Outside;     // no further than this from the chest along Away, under what hangs on his back
        public float Ground, Time;
    }

    Vector3[] at, was, speed, pushed, dragged, pins, pinsWas, points, normals, pushes;
    Vector4[] tangents;
    Vector2[] cut; // the cloth laid out flat
    Bump[] bumps, bumpsWas;
    Bump[] bumpsHere;
    int[] close;
    float[] radii;

    public Vector3[] At => at;
    public Vector3[] Points => points;
    public Vector3[] Normals => normals;
    public Vector4[] Tangents => tangents;
    /// Where the held rows are. Fill it before every Move.
    public Vector3[] Pins => pins;
    public Bump[] Bumps => bumps;
    /// How thick the barrels are, in metres: barrel by barrel, ring by ring, way by way.
    public float[] Radii => radii;
    /// How deep this place is in his body, in metres. Below zero: outside.
    public float Inside(Vector3 place)
    {
        float most = -1f;
        for (int k = 0; k < bumps.Length; k++) if (Body.Surface(bumps[k], radii, k, place, out float far, out _) is var r && r > 0f) most = Mathf.Max(most, r - far);
        return most;
    }
    public Vector2[] Cut => cut;

    /// top, hem: metres of cloth from side to side.
    public CapeCloth(float length, float top, float hem, int parts)
    {
        const int all = Columns * Rows;
        T[] New<T>(int size) => new T[size];
        at = New<Vector3>(all);
        was = New<Vector3>(all);
        speed = New<Vector3>(all);
        pushed = New<Vector3>(all);
        dragged = New<Vector3>(all);
        cut = New<Vector2>(all);
        pins = New<Vector3>(Columns * Held);
        pinsWas = New<Vector3>(Columns * Held);
        points = New<Vector3>(Sheet.Points);
        normals = New<Vector3>(Sheet.Points);
        tangents = New<Vector4>(Sheet.Points);
        bumps = New<Bump>(parts);
        bumpsWas = New<Bump>(parts);
        bumpsHere = New<Bump>(parts);
        close = New<int>(At.Length);
        radii = New<float>(parts * Rings * Ways);
        pushes = New<Vector3>(Sheet.Side * 2);
        var chance = new System.Random(7);
        for (int c = 0; c < Columns; c++)
        {
            // The hem is worn, and torn in places.
            float whole = 1f - 0.06f * (float)chance.NextDouble() - (chance.NextDouble() < 0.2 ? 0.06f + 0.09f * (float)chance.NextDouble() : 0f);
            for (int r = 0; r < Rows; r++)
            {
                float t = r / (Rows - 1f), u = c / (Columns - 1f) * 2f - 1f, low = Mathx.Inverse(0.6f, 1f, t);
                cut[r * Columns + c] = new Vector2(u * 0.5f * Mathx.Lerp(top, hem, t), -length * t * Mathx.Lerp(1f, whole, low));
            }
        }
    }

    /// Hangs it straight down from where it is held, and lets it come to rest there.
    public void Lay(Feel feel)
    {
        for (int r = 0; r < Rows; r++)
            for (int c = 0; c < Columns; c++)
            {
                int i = r * Columns + c, pin = Mathf.Min(r, Held - 1) * Columns + c;
                Vector3 side = (pins[Columns - 1] - pins[0]).Normalized();
                at[i] = pins[pin] + Vector3.Up * (cut[i].Y - cut[pin].Y) + side * ((cut[i].X - cut[pin].X) * 0.5f);
                speed[i] = Vector3.Zero;
            }
        pins.CopyTo(pinsWas, 0);
        bumps.CopyTo(bumpsWas, 0);
        feel.Wind = Vector3.Zero;
        for (int i = 0; i < 20; i++) Move(feel, 1f / 30f);
    }

    /// Takes the cloth along as if it were painted on, together with all it remembers. What is left for the next Move
    /// is what the cloth feels of the way the body went.
    public void Carry(Vector3 around, Quaternion turn, Vector3 by)
    {
        Vector3 Taken(Vector3 p) => around + turn * (p - around) + by;
        for (int i = 0; i < at.Length; i++) { at[i] = Taken(at[i]); speed[i] = turn * speed[i]; }
        for (int i = 0; i < pinsWas.Length; i++) pinsWas[i] = Taken(pinsWas[i]);
        for (int i = 0; i < bumpsWas.Length; i++)
        {
            Bump b = bumpsWas[i];
            b.Origin = Taken(b.Origin);
            b.Axis = turn * b.Axis;
            b.Back = turn * b.Back;
            bumpsWas[i] = b;
        }
    }

    public void Move(in Feel feel, float dt)
    {
        if (dt <= 0f) return;
        int steps = Mathf.CeilToInt(dt / Beat);
        new Swing { At = at, Was = was, Speed = speed, Pushed = pushed, Dragged = dragged, Cut = cut, Pins = pins, PinsWas = pinsWas, Bumps = bumps, BumpsWas = bumpsWas, Radii = radii, Here = bumpsHere, Close = close, Feel = feel, Steps = steps, H = dt / steps }.Execute();
        pins.CopyTo(pinsWas, 0);
        bumps.CopyTo(bumpsWas, 0);
    }

    /// The finer sheet that is drawn, seen from this place.
    public void Draw(Vector3 from) => new Sheet { At = at, Out = points, Normals = normals, Tangents = tangents, Pushes = pushes, Bumps = bumps, Radii = radii, Close = close, From = from }.Execute();

    public static class Body
    {
        /// Which way around the barrel this is, from 0 to 1: a cheap angle. x is to his back.
        public static float Way(float x, float y)
        {
            float share = y / Mathf.Max(Mathf.Abs(x) + Mathf.Abs(y), 1e-6f);
            return 0.25f * (x < 0f ? 2f - share : y < 0f ? 4f + share : share);
        }

        /// How thick the barrel is in the direction of this place, and how far from its axis the place is. Zero: it is beside the barrel.
        public static float Surface(in Bump b, in float[] radii, int barrel, Vector3 place, out float far, out Vector3 way)
        {
            const float rim = 0.05f;
            Vector3 off = place - b.Origin;
            float along = Mathx.Dot(off, b.Axis);
            way = off - b.Axis * along;
            far = way.LengthSquared();
            if (far > (b.Most + 0.05f) * (b.Most + 0.05f) || along < b.Low - rim || along > b.High + rim) return 0f;
            far = Mathf.Sqrt(far);
            way = far > 1e-5f ? way / far : b.Back;
            float a = Way(Mathx.Dot(way, b.Back), Mathx.Dot(way, Mathx.Cross(b.Axis, b.Back))) * Ways, h = Mathx.Clamp01((along - b.Low) / Mathf.Max(b.High - b.Low, 1e-4f)) * (Rings - 1);
            int a0 = (int)a % Ways, a1 = (a0 + 1) % Ways, h0 = Mathf.Min((int)h, Rings - 2), at = (barrel * Rings + h0) * Ways;
            float sa = a - (int)a, thick = Mathx.Lerp(Mathx.Lerp(radii[at + a0], radii[at + a1], sa), Mathx.Lerp(radii[at + Ways + a0], radii[at + Ways + a1], sa), h - h0);
            float beyond = Mathf.Max(b.Low - along, along - b.High); // round at its ends
            return beyond > 0f ? thick * Mathf.Sqrt(Mathf.Max(1f - beyond / rim, 0f)) : thick;
        }
    }

    struct Swing
    {
        public Vector3[] At, Was, Speed, Pushed, Dragged;
        public Vector2[] Cut;
        public Vector3[] Pins, PinsWas;
        public Bump[] Bumps, BumpsWas;
        public float[] Radii;
        public Bump[] Here; // the barrels in this step
        public int[] Close; // which barrels each point could reach
        public Feel Feel;
        public int Steps;
        public float H;

        const float Fastest = 7f, Shoves = 4f; // metres per second. The clips kick faster than cloth can follow.
        const int First = Columns * Held, Rounds = 4;

        public void Execute()
        {
            float rub = 1f - Mathf.Exp(-Feel.Rub * H), calm = 1f - Mathf.Exp(-Feel.Calm * H), fall = 1f - Mathf.Exp(-Feel.Fall * H);
            for (int i = First; i < At.Length; i++)
            {
                int close = 0;
                for (int k = 0; k < Bumps.Length; k++) if (Near(Bumps[k], At[i]) || Near(BumpsWas[k], At[i])) close |= 1 << k;
                Close[i] = close;
            }
            for (int s = 1; s <= Steps; s++)
            {
                float t = (float)s / Steps;
                for (int k = 0; k < Bumps.Length; k++)
                {
                    Bump now = Bumps[k], old = BumpsWas[k];
                    now.Origin = Mathx.Lerp(old.Origin, now.Origin, t);
                    now.Axis = Mathx.Lerp(old.Axis, now.Axis, t).Normalized();
                    now.Back = Mathx.Lerp(old.Back, now.Back, t).Normalized();
                    Here[k] = now;
                }
                Blow(Feel.Time - (Steps - s) * H);
                for (int i = 0; i < First; i++) { Was[i] = At[i]; At[i] = Mathx.Lerp(PinsWas[i], Pins[i], t); }
                for (int i = First; i < At.Length; i++) { Was[i] = At[i]; At[i] += Speed[i] * H; }
                for (int i = First; i < At.Length; i++) Pushed[i] = Dragged[i] = Vector3.Zero;
                for (int round = 0; round < Rounds; round++)
                {
                    Hold(s + round);
                    for (int i = First; i < At.Length; i++) Touch(i);
                }
                for (int i = 0; i < First; i++) Speed[i] = (At[i] - Was[i]) / H;
                for (int i = First; i < At.Length; i++) Settle(i);
                // Neighbours drag each other along: a thick cloth swings as a whole and does not flutter.
                for (int i = First; i < At.Length; i++)
                {
                    int c = i % Columns;
                    Vector3 around = Speed[i - Columns];
                    float count = 1f;
                    if (i + Columns < At.Length) { around += Speed[i + Columns]; count++; }
                    if (c > 0) { around += Speed[i - 1]; count++; }
                    if (c < Columns - 1) { around += Speed[i + 1]; count++; }
                    Vector3 speed = Speed[i] + (around / count - Speed[i]) * rub;
                    speed += (-Feel.Wind - speed) * calm; // calm is what goes with him
                    float home = Mathx.Dot(speed + Feel.Wind, Feel.HipBack);
                    if (home < 0f) speed -= Feel.HipBack * (home * fall);
                    Speed[i] = Mathx.Clamp(speed, Fastest);
                }
            }
        }

        static bool Near(in Bump b, Vector3 place)
        {
            Vector3 off = place - b.Origin;
            float reach = b.Most + 0.3f;
            return (off - b.Axis * Mathf.Clamp(Mathx.Dot(off, b.Axis), b.Low, b.High)).LengthSquared() < reach * reach;
        }

        /// Weight and wind.
        void Blow(float time)
        {
            float wind = Feel.Wind.Length();
            for (int r = Held; r < Rows; r++)
                for (int c = 0; c < Columns; c++)
                {
                    int i = r * Columns + c;
                    Vector3 across = At[c < Columns - 1 ? i + 1 : i] - At[c > 0 ? i - 1 : i], down = At[r < Rows - 1 ? i + Columns : i] - At[i - Columns];
                    Vector3 n = Mathx.Cross(across, down).Normalized();
                    float t = r / (Rows - 1f), u = c / (Columns - 1f);
                    // Waves that run down the cloth, never the same twice, and stronger the faster he goes.
                    float wave = 0.6f * Mathf.Sin(time * 3.7f - t * 4f + u * 2.6f) + 0.4f * Mathf.Sin(time * 2.3f - t * 2.5f - u * 4.7f + 1.3f);
                    Vector3 air = Feel.Wind * (Feel.Gust * wave) - Speed[i];
                    air += n * (0.12f * wind * Mathf.Sin(time * 1.9f + u * 5f - t * 3f));
                    Vector3 flat = n * Mathx.Dot(air, n), push = flat * Feel.Catch + (air - flat) * (Feel.Catch * 0.12f);
                    push.Y = Mathf.Min(push.Y, Feel.Weight * 0.45f); // nothing lifts it like a flag
                    Speed[i] += (push + Vector3.Down * Feel.Weight) * H;
                }
        }

        /// Every thread keeps its length, and no fold is sharper than so thick a cloth can be laid.
        void Hold(int turn)
        {
            bool left = (turn & 1) == 0;
            Vector3 side = Mathx.Cross(Feel.HipUp, Feel.HipBack);
            for (int r = Held; r < Rows; r++)
            {
                int row = r * Columns;
                for (int c = 0; c < Columns; c++) Tie(row + c - Columns, row + c, 1f, 1f);
                for (int k = 0; k < Columns - 1; k++) { int c = left ? k : Columns - 2 - k; Tie(row + c, row + c + 1, 1f, 1f); }
                for (int c = 0; c < Columns - 1; c++) { Tie(row + c - Columns, row + c + 1, 0.15f, 0.15f); Tie(row + c - Columns + 1, row + c, 0.15f, 0.15f); }
                for (int c = 0; c < Columns - 2; c++) Bend(row + c, row + c + 2, 0.72f, 0.001f);
                // A fold may stand up, but it never topples over the next one.
                side = Mathx.Lerp(side, (At[row + Columns - 1] - At[row]).Normalized(), 0.5f).Normalized();
                for (int c = 0; c < Columns - 1; c++)
                {
                    float least = 0.3f * (Cut[row + c + 1].X - Cut[row + c].X) - Mathx.Dot(At[row + c + 1] - At[row + c], side);
                    if (least > 0f) Shift(row + c, row + c + 1, side * (-0.5f * least));
                }
                if (r >= 2) for (int c = 0; c < Columns; c++) Bend(row + c - 2 * Columns, row + c, 0.94f, Feel.Bend);
            }
            // No point hangs lower than its whole thread is long.
            for (int i = First; i < At.Length; i++)
            {
                int pin = First - Columns + i % Columns;
                float most = (Cut[i] - Cut[pin]).Length();
                Vector3 way = At[i] - At[pin];
                float far = way.Length();
                if (far > most) At[i] = At[pin] + way * (most / far);
            }
        }

        void Tie(int a, int b, float pull, float push)
        {
            float length = (Cut[a] - Cut[b]).Length();
            Vector3 way = At[b] - At[a];
            float far = way.Length();
            if (far > 1e-6f) Shift(a, b, way * ((far - length) / far * (far > length ? pull : push)));
        }

        void Bend(int a, int b, float least, float soft)
        {
            float length = (Cut[a] - Cut[b]).Length();
            Vector3 way = At[b] - At[a];
            float far = way.Length();
            if (far < 1e-6f || far >= length) return;
            float off = (far - length) * soft + Mathf.Min(0f, far - length * least) * 0.5f;
            Shift(a, b, way * (off / far));
        }

        void Shift(int a, int b, Vector3 by)
        {
            if (a < First && b < First) return;
            if (a < First) At[b] -= by;
            else if (b < First) At[a] += by;
            else { At[a] += by * 0.5f; At[b] -= by * 0.5f; }
        }

        /// Out of the body, off the ground, never over his head and never round to his front.
        void Touch(int i)
        {
            Vector3 free = At[i], p = free;

            float below = Mathx.Dot(p - Feel.Hip, Feel.HipUp);
            Vector3 back = below > 0f ? Feel.ChestBack : Feel.HipBack, middle = below > 0f ? Feel.Chest : Feel.Hip;
            float front = Mathx.Dot(p - middle, back) + Mathf.Clamp(-below * 0.3f, 0f, 0.22f);
            if (front < 0f) p += back * Mathf.Min(-front, Shoves * H / Rounds);
            float over = Mathx.Dot(p - At[Columns / 2], Feel.ChestUp) - 0.02f;
            if (over > 0f) p -= Feel.ChestUp * Mathf.Min(over, Shoves * H / Rounds);

            for (int k = 0; k < Bumps.Length; k++)
            {
                if ((Close[i] & 1 << k) == 0) continue;
                Bump bump = Here[k];
                float thick = Body.Surface(bump, Radii, k, p, out float far, out Vector3 way);
                if (thick <= 0f || far >= thick + Loose) continue;
                p += way * Mathf.Min(thick + Loose - far, Shoves * H / Rounds);
                Bump now = Bumps[k], old = BumpsWas[k];
                float along = Mathx.Dot(p - bump.Origin, bump.Axis);
                Dragged[i] = (now.Origin + now.Axis * along + now.Back * 0.1f - old.Origin - old.Axis * along - old.Back * 0.1f) / (Steps * H);
            }

            Vector3 out_ = p - Feel.Chest;
            float beyond = Mathx.Dot(out_, Feel.Away) - Feel.Outside;
            if (beyond > 0f && out_.Y > -0.75f) p -= Feel.Away * (beyond * Mathx.Clamp01((out_.Y + 0.75f) * 5f));
            if (p.Y < Feel.Ground) p.Y = Feel.Ground;

            At[i] = p;
            Pushed[i] += p - free;
        }

        /// What it is pushed out of stops it and drags it along, but does not fling it away.
        void Settle(int i)
        {
            Vector3 moved = (At[i] - Pushed[i] - Was[i]) / H;
            float much = Pushed[i].Length();
            if (much > 1e-6f)
            {
                Vector3 n = Pushed[i] / much;
                float into = Mathx.Dot(moved, n), least = Mathf.Max(0f, 0.15f * Mathx.Dot(Dragged[i], n));
                if (into < least) moved += n * (least - into);
                Vector3 slide = moved - Dragged[i];
                slide -= n * Mathx.Dot(slide, n);
                moved -= slide * (1f - Mathf.Exp(-6f * H));
            }
            Speed[i] = moved;
        }
    }

    /// Twice as fine as the net, rounded between its points, with an outer and an inner side. What it still would cut off
    /// of his body it is laid over.
    public struct Sheet
    {
        public const int Wide = Columns * 2 - 1, High = Rows * 2 - 1, Side = Wide * High, Points = Side * 2;

        public Vector3[] At;
        public Bump[] Bumps;
        public float[] Radii;
        public int[] Close;
        public Vector3[] Out, Normals, Pushes;
        public Vector4[] Tangents;
        public Vector3 From;

        public void Execute()
        {
            for (int r = 0; r < High; r += 2)
                for (int c = 0; c < Wide; c++)
                {
                    int row = r / 2 * Columns, k = c / 2;
                    Out[r * Wide + c] = (c & 1) == 0 ? At[row + k] : Between(At[row + Mathf.Max(k - 1, 0)], At[row + k], At[row + k + 1], At[row + Mathf.Min(k + 2, Columns - 1)]);
                }
            for (int r = 1; r < High; r += 2)
                for (int c = 0; c < Wide; c++)
                    Out[r * Wide + c] = Between(Out[Mathf.Max(r - 3, 0) * Wide + c], Out[(r - 1) * Wide + c], Out[(r + 1) * Wide + c], Out[Mathf.Min(r + 3, High - 1) * Wide + c]);

            Lay();
            Lay();

            for (int r = 0; r < High; r++)
                for (int c = 0; c < Wide; c++)
                {
                    int i = r * Wide + c;
                    Vector3 across = Out[c < Wide - 1 ? i + 1 : i] - Out[c > 0 ? i - 1 : i], down = Out[r < High - 1 ? i + Wide : i] - Out[r > 0 ? i - Wide : i];
                    Vector3 n = Mathx.Cross(across, down).Normalized(), t = (across - n * Mathx.Dot(across, n)).Normalized();
                    Normals[i] = n;
                    Tangents[i] = new Vector4(t.X, t.Y, t.Z, -1f);
                    Tangents[Side + i] = new Vector4(t.X, t.Y, t.Z, 1f);
                }
            for (int i = 0; i < Side; i++)
            {
                int r = i / Wide, c = i % Wide;
                // The collar is rolled over, the other edges have a seam.
                float roll = r < 4 ? Mathf.Sin((r + 1) * 0.2f * Mathf.Pi) * 0.016f : 0f, seam = c < 2 || c > Wide - 3 ? 0.003f : 0f;
                float half = Thickness * 0.5f * Mathf.Clamp((High - 1 - r) * 0.25f, 0.45f, 1f); // worn thinner where it is frayed
                Vector3 n = Normals[i], p = Out[i] - From;
                Out[i] = p + n * (half + roll + seam);
                Out[Side + i] = p - n * half;
                Normals[Side + i] = -n;
            }
        }

        /// Lifts it off his body, and what is next to it a little too, so that he shows as a soft shape under the cloth.
        void Lay()
        {
            bool any = false;
            for (int i = 0; i < Side; i++)
            {
                Vector3 p = Out[i], start = p;
                int r = i / Wide, c = i % Wide, a = r / 2 * Columns, b = (r + 1) / 2 * Columns, close = Close[a + c / 2] | Close[a + (c + 1) / 2] | Close[b + c / 2] | Close[b + (c + 1) / 2];
                for (int k = 0; k < Bumps.Length; k++)
                {
                    if ((close & 1 << k) == 0) continue;
                    float thick = Body.Surface(Bumps[k], Radii, k, p, out float far, out Vector3 way);
                    if (thick > 0f && far < thick + Loose) p += way * (thick + Loose - far);
                }
                Pushes[i] = (p - start) * Mathx.Clamp01((r - 3) * 0.25f); // the collar has been laid on him already
                p = start + Pushes[i];
                any |= (p - start).LengthSquared() > 1e-8f;
            }
            if (!any) return;
            for (int round = 0; round < 4; round++)
            {
                int from = (round & 1) * Side, to = Side - from;
                for (int i = 0; i < Side; i++)
                {
                    int r = i / Wide, c = i % Wide;
                    Vector3 around = (Pushes[from + (c > 0 ? i - 1 : i)] + Pushes[from + (c < Wide - 1 ? i + 1 : i)] + Pushes[from + (r > 0 ? i - Wide : i)] + Pushes[from + (r < High - 1 ? i + Wide : i)]) * 0.25f;
                    Vector3 own = Pushes[from + i];
                    Pushes[to + i] = around.LengthSquared() > own.LengthSquared() ? around : own;
                }
            }
            for (int i = 0; i < Side; i++) Out[i] += Pushes[i];
        }

        static Vector3 Between(Vector3 a, Vector3 b, Vector3 c, Vector3 d) => (b + c) * 0.5625f - (a + d) * 0.0625f;

        /// Outer side, inner side, and the edge between them all the way round.
        public static int[] Triangles()
        {
            var list = new System.Collections.Generic.List<int>();
            void Quad(int a, int b, int c, int d) => list.AddRange(new[] { a, b, c, b, d, c });
            for (int r = 0; r < High - 1; r++)
                for (int c = 0; c < Wide - 1; c++)
                {
                    int i = r * Wide + c;
                    Quad(i, i + 1, i + Wide, i + Wide + 1);
                    Quad(Side + i + 1, Side + i, Side + i + Wide + 1, Side + i + Wide);
                }
            for (int c = 0; c < Wide - 1; c++)
            {
                int low = (High - 1) * Wide + c;
                Quad(c + 1, c, Side + c + 1, Side + c);
                Quad(low, low + 1, Side + low, Side + low + 1);
            }
            for (int r = 0; r < High - 1; r++)
            {
                int left = r * Wide, right = left + Wide - 1;
                Quad(Side + left, left, Side + left + Wide, left + Wide);
                Quad(right, Side + right, right + Wide, Side + right + Wide);
            }
            return list.ToArray();
        }
    }
}
