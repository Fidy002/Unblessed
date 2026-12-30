#if TOOLS
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;

namespace Unblessed;

/// Makes a first version of a movement out of a few poses in words, for a body that has none yet. From then on the file is what counts,
/// and is changed by hand in the editor.
/// A pose is a list of parts with a ; between them. Metres and degrees, x to its right, y up, z ahead; pitch is down with the nose, yaw to
/// the right, roll over to its left.
///   chest 10 0 0           this bone, turned from how it was made: pitch, yaw, roll
///   pelvis @ 0 -.1 0       moved from where it was made
///   foot_r @ 0 .3 .4       the end of a leg, moved from where it stands
///   hand_r = .3 1 .5 > 0 0 1    the end of an arm: where, and where what it holds points
///   tail ~ 0 .2 -.5 / .3 .1 -1    the long body of a snake, laid along a smooth line through these places
///   arms 90    all ends of arms, carried around it by so many degrees to the right
/// With a * for the side it means both, mirrored. What is not named is as in Base.
sealed class PoseWriter
{
    /// upper, lower and end of everything that is moved by its end, and which way it bends.
    public sealed record Limb(string Upper, string Lower, string End, Vector3 Bend);

    readonly Figure body;
    readonly Dictionary<string, Limb> limbs = new();
    readonly string path;
    public string Base = "";

    readonly string[] tail;

    public PoseWriter(Figure body, string path, IEnumerable<Limb> limbs, string[] tail = null)
    {
        this.tail = tail ?? Array.Empty<string>();
        this.body = body;
        this.path = path;
        foreach (Limb l in limbs) this.limbs[l.End] = l;
    }

    internal static float Number(string word) => float.Parse(word, CultureInfo.InvariantCulture);
    /// To its right is -X.
    static Vector3 Place(string[] words, int at) => new(-Number(words[at]), Number(words[at + 1]), Number(words[at + 2]));
    internal static Quaternion Turned(float pitch, float yaw, float roll) => (Mathx.Yaw(yaw) * Mathx.Turn(pitch, Mathx.Right) * Mathx.Turn(roll, Mathx.Ahead)).Normalized();

    void Take(string words)
    {
        body.Spread();
        var turns = new Dictionary<string, (float p, float y, float r)>();
        var ends = new Dictionary<string, (Vector3 at, Vector3? points)>();
        Vector3 moved = Vector3.Zero;
        Quaternion around = Quaternion.Identity;
        Vector3[] line = null;
        foreach (string part in (Base + ";" + words).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] w = part.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (w[0] == "arms") { around = Mathx.Yaw(Number(w[1])); continue; }
            if (w[0] == "tail") { line = Array.ConvertAll(part[(part.IndexOf('~') + 1)..].Split('/', StringSplitOptions.TrimEntries), p => Place(p.Split(' ', StringSplitOptions.RemoveEmptyEntries), 0)); continue; }
            foreach (string side in w[0].Contains('*') ? new[] { "r", "l" } : new[] { "" })
            {
                string bone = w[0].Replace("*", side);
                float m = side == "l" ? -1f : 1f;
                Joint it = body.Find(bone) ?? throw new ArgumentException("There is no bone " + bone);
                if (w[1] is not ("@" or "=")) { turns[bone] = (Number(w[1]), Number(w[2]) * m, Number(w[3]) * m); continue; }
                Vector3 at = Place(w, 2) * new Vector3(m, 1f, 1f);
                if (bone == "pelvis") { moved = at; continue; }
                Vector3? points = w.Length > 5 ? Place(w, 6) * new Vector3(m, 1f, 1f) : null;
                ends[bone] = (w[1] == "@" ? body.Rest[it.Index].Origin + at : at, points);
            }
        }
        foreach (Joint j in body.Joints) if (turns.TryGetValue(j.Name, out var t) && !limbs.ContainsKey(j.Name)) j.LocalRotation = Turned(t.p, t.y, t.r);
        body[Bone.Hips].LocalPosition += moved;
        foreach (Limb l in limbs.Values)
        {
            Joint end = body.Find(l.End);
            if (!ends.TryGetValue(l.End, out var goal)) continue;
            if (l.End.Contains("hand")) goal = (around * goal.at, goal.points is Vector3 at ? around * at : null);
            float m = body.Rest[body.Find(l.Upper).Index].Origin.X > 0f ? -1f : 1f; // of the left, mirrored
            TwoBone.Bend(body.Find(l.Upper), body.Find(l.Lower), end, goal.at, (l.End.Contains("hand") ? around : Quaternion.Identity) * (l.Bend * new Vector3(-m, 1f, 1f)), 1f);
            // A fist goes on where the forearm ends, and turns around that until what it holds points there. Feet stay level.
            Quaternion fore = body.Find(l.Lower).Rotation;
            end.Rotation = !l.End.Contains("hand") ? Quaternion.Identity : goal.points is Vector3 way ? Fist(way.Normalized(), fore) : fore;
            if (turns.TryGetValue(l.End, out var t)) end.Rotation = Turned(t.p, t.y, t.r) * end.Rotation;
        }
        if (line != null) Lay(line);
    }

    /// Bone by bone along the line, so that each begins and ends on it.
    void Lay(Vector3[] through)
    {
        var p = new List<Vector3> { body.Find(tail[0]).Position };
        p.AddRange(through);
        var line = new List<Vector3>();
        for (int i = 0; i + 1 < p.Count; i++)
        {
            Vector3 a = i > 0 ? p[i - 1] : p[0] * 2f - p[1], d = i + 2 < p.Count ? p[i + 2] : p[^1] * 2f - p[^2];
            for (int k = 0; k < 60; k++) line.Add(p[i].CubicInterpolate(p[i + 1], a, d, k / 60f));
        }
        for (int k = 0; k <= 300; k++) line.Add(p[^1] + (p[^1] - p[^2]).Normalized() * (k * 0.02f));
        int at = 0;
        Vector3 up = Vector3.Up;
        for (int i = 0; i < tail.Length; i++)
        {
            Joint j = body.Find(tail[i]);
            float far = i + 1 < tail.Length ? body.Rest[body.Find(tail[i + 1]).Index].Origin.DistanceTo(body.Rest[j.Index].Origin) : 0.4f;
            Vector3 from = j.Position;
            while (at < line.Count - 1 && line[at].DistanceTo(from) < far) at++;
            Vector3 back = (from - line[at]).Normalized();
            // As it was made, each lies straight behind the one before. The first two do not: they come down from the hips.
            Vector3 made = i + 1 < tail.Length ? (body.Rest[j.Index].Origin - body.Rest[body.Find(tail[i + 1]).Index].Origin).Normalized() : Mathx.Ahead;
            up = Mathx.OnPlane(up, back);
            up = up.LengthSquared() > 1e-4f ? up.Normalized() : Mathx.Ahead;
            Vector3 over = Mathx.OnPlane(Vector3.Up, made);
            j.Rotation = Mathx.Look(back, up) * Mathx.Look(made, over.Normalized()).Inverse();
        }
    }

    static Quaternion Fist(Vector3 way, Quaternion fore)
    {
        Vector3 back = Mathx.OnPlane(fore * Vector3.Up, way);
        return back.Length() < 0.1f ? fore : Mathx.Look(way, back.Normalized());
    }

    /// poses: at which second, and what. marks: the moments that count.
    public Animation Write(string name, float length, bool loops, IReadOnlyList<(float at, string pose)> poses, params (string name, float at)[] marks)
    {
        var made = new Animation { ResourceName = name, Length = length, Step = 1f / 60f, LoopMode = loops ? Animation.LoopModeEnum.Linear : Animation.LoopModeEnum.None };
        int bones = body.Joints.Length;
        var turns = new Quaternion[poses.Count, bones];
        var places = new Vector3[poses.Count];
        for (int p = 0; p < poses.Count; p++)
        {
            Take(poses[p].pose);
            for (int i = 0; i < bones; i++) turns[p, i] = body.Joints[i].LocalRotation;
            places[p] = body[Bone.Hips].LocalPosition;
        }
        int Track(Animation.TrackType type, string bone)
        {
            int t = made.AddTrack(type);
            made.TrackSetPath(t, $"{path}:{bone}");
            made.TrackSetInterpolationType(t, Animation.InterpolationType.Cubic);
            made.TrackSetInterpolationLoopWrap(t, loops);
            return t;
        }
        int place = Track(Animation.TrackType.Position3D, body[Bone.Hips].Name);
        for (int p = 0; p < poses.Count; p++) made.PositionTrackInsertKey(place, poses[p].at, places[p]);
        for (int i = 0; i < bones; i++)
        {
            Quaternion before = turns[0, i], rest = body.Skeleton.GetBoneRest(i).Basis.GetRotationQuaternion();
            bool still = Enumerable.Range(0, poses.Count).All(p => turns[p, i].AngleTo(before) < 0.004f);
            if (still && before.AngleTo(rest) < 0.004f) continue;
            int track = Track(Animation.TrackType.Rotation3D, body.Joints[i].Name);
            for (int p = 0; p < (still ? 1 : poses.Count); p++)
            {
                Quaternion turn = turns[p, i];
                if (turn.Dot(before) < 0f) turn = -turn;
                made.RotationTrackInsertKey(track, poses[p].at, before = turn);
            }
        }
        foreach ((string mark, float at) in marks) made.AddMarker(mark, at);
        body.Spread();
        return made;
    }
}
#endif
