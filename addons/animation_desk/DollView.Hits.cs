#if TOOLS
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// When and where the blow that is open hurts: all that its HitShape passes through between its markers, as thick as it counts, and
/// somebody to be hit. It is worked out as the game does it, picture by picture with the same BladeTrace, and with the step the blow carries him.
/// He stays where he is on the desk, so whoever stands before him comes closer by that step instead.
public sealed partial class DollView
{
    const string Nobody = "No target", Man = "Man";
    const float Picture = 1f / 60f, Settles = 0.4f; // seconds a chain has to come to rest before
    static readonly Color cuts = new(1f, 0.12f, 0.08f), calm = new(0.8f, 0.9f, 1f);

    /// One picture of the blow. Edges: the lines of its HitShape, as if he had not stepped.
    readonly record struct Look(float Time, float Moment, float Step, Edge[] Edges, bool Live);

    sealed class Blow
    {
        public WeaponMove Move;
        public AttackDef Def;
        public Strike Show;
        public float Stepped; // metres
        public List<Look> Looks = new();
        public (float when, Vector3 at)? Hit; // on the target, seen from where it stood at the beginning
        public float Nearest = float.MaxValue;
        public HashSet<int> Parts = new();
        public Spot Spot;
    }

    bool hits = true, stale = true;
    readonly List<Blow> blows = new();
    Animation reads;
    Transform3D stood;

    Figure ghost; // goes through the blow without being seen
    Fitting ghostFitting;
    HeldWeapon ghostHeld;
    Node3D hidden, seen;
    MeshInstance3D swept, lines;
    readonly MeshInstance3D[] blade = new MeshInstance3D[HitShape.Most];
    readonly StandardMaterial3D glass = Glass(0.26f), wire = Glass(0.95f);

    static StandardMaterial3D Glass(float alpha) => new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        VertexColorUseAsAlbedo = true, AlbedoColor = new Color(1f, 1f, 1f, alpha)
    };

    public void ShowHits(bool yes)
    {
        hits = yes;
        stale = true;
    }

    /// The same in words and numbers, for the tooltip of the button. "" if there is nothing to tell.
    public string Told { get; private set; } = "";

    void Renew() => stale = true;

    /// The moments in the clip that is open at which it hurts, in pairs. For those that are cut out of a longer clip they cannot be pulled there.
    public Godot.Collections.Array<Vector2> Fixed()
    {
        var all = new Godot.Collections.Array<Vector2>();
        foreach (Blow blow in blows) if (blow.Move.To > 0f) all.Add(new Vector2(blow.Show.Hit, blow.Show.HitEnd));
        return all;
    }

    /// As Player has it: of the weapon, or of a class, or of a sword.
    static WeaponMove MoveOf(WeaponType type, PlayerAction action) => type.Of(action) ?? type.Planned(action) ?? GD.Load<PlayerClass>("res://Data/Classes/Wanderer.tres").Of(action)?.Move ?? type.Show(action);

    /// Every blow that is seen in this clip and cuts with what is in his hands.
    void Collect(Animation clip, string open)
    {
        blows.Clear();
        if (!hero || held == null || !WeaponType.All.Contains(held.Type)) return;
        string own = open.StartsWith(Own.Set + "/") ? Own.Read(open)?.Movement : null;
        foreach (PlayerAction action in Enum.GetValues<PlayerAction>())
        {
            if (action == PlayerAction.Finisher || MoveOf(held.Type, action) is not { Arrows: 0 } move || move.Swing == Swing.Cast) continue;
            if (own == action.ToString()) move = Own.Shown(move, open);
            else if (move.Clip == open && clip.HasMeta(ClipLibrary.Replaces)) move = Own.Shown(move, open); // empty as well: here it is what counts
            else if (WeaponNeeds.Before(move.Clip) == open) move = held.Type.Planned(action) ?? move;
            else if (move.Clip != open) continue;
            (AttackDef def, Strike show) = move.Times(clip);
            if (blows.Any(b => Mathf.Abs(b.Show.Hit - show.Hit) < 0.02f && Mathf.Abs(b.Show.HitEnd - show.HitEnd) < 0.02f)) continue;
            blows.Add(new Blow { Move = move, Def = def, Show = show });
        }
    }

    void Hits()
    {
        if (seen == null)
        {
            AddChild(seen = new Node3D { TopLevel = true }, false, InternalMode.Back);
            seen.AddChild(swept = new MeshInstance3D { MaterialOverride = glass });
            seen.AddChild(lines = new MeshInstance3D { MaterialOverride = wire });
            for (int i = 0; i < blade.Length; i++) seen.AddChild(blade[i] = new MeshInstance3D { Mesh = new CapsuleMesh(), MaterialOverride = Glass(0.45f) });
        }
        string open = player.AssignedAnimation;
        Animation clip = player.HasAnimation(open) ? player.GetAnimation(open) : null;
        if (clip != reads)
        {
            if (reads != null) reads.Changed -= Renew;
            reads = clip;
            if (reads != null) reads.Changed += Renew;
            stale = true;
        }
        if (!stood.IsEqualApprox(follows.GlobalTransform)) (stood, stale) = (follows.GlobalTransform, true);
        if (stale)
        {
            stale = false;
            blows.Clear();
            if (clip != null) Collect(clip, open);
            Aim();
            Animation played = clip == null ? null : ClipLibrary.AsPlayed(clip, follows);
            foreach (Blow blow in blows) Run(blow, played);
            Draw();
        }
        seen.Visible = hits;
        float now = (float)player.CurrentAnimationPosition;
        Blow at = blows.OrderBy(b => Mathf.Max(b.Show.From - now, now - b.Show.To)).FirstOrDefault();
        Look? look = at == null || at.Looks.Count == 0 ? null : at.Looks.MinBy(l => Mathf.Abs(l.Moment - now));
        Stand(look?.Step ?? 0f, at);
        foreach (MeshInstance3D one in blade) one.Visible = false;
        if (look == null || held == null) return;
        Look l = look.Value;
        bool live = now >= at.Show.Hit - 0.0005f && now <= at.Show.HitEnd + 0.0005f;
        // A ball only flies while the blow is running, on the desk it hangs.
        var edges = new Edge[HitShape.Most];
        int count = HitShape.Of(held, figure[Bone.UpperChest].Position, 0f, edges);
        if (held.Flail != null) (edges, count) = (l.Edges, l.Edges.Length);
        for (int i = 0; i < count; i++)
        {
            blade[i].Visible = true;
            Put(blade[i], new Capsule(edges[i].Heel, edges[i].Tip, held.Type.HitThick), live ? cuts : calm with { A = 0.35f });
        }
    }

    static void Put(MeshInstance3D what, in Capsule c, Color colour)
    {
        Vector3 along = c.B - c.A;
        var shape = (CapsuleMesh)what.Mesh;
        (shape.Radius, shape.Height) = (c.Radius, along.Length() + 2f * c.Radius);
        what.GlobalTransform = new Transform3D(new Basis(along.LengthSquared() < 1e-6f ? Quaternion.Identity : Mathx.FromTo(Vector3.Up, along)), c.Middle);
        ((StandardMaterial3D)what.MaterialOverride).AlbedoColor = colour with { A = colour.A * 0.45f };
    }

    // ---------- the blow ----------

    void Ghost()
    {
        if (ghost != null && ghostHeld?.Type == held.Type) return;
        ForgetGhost();
        AddChild(hidden = new Node3D { Visible = false }, false, InternalMode.Back);
        Skeleton3D own = Copy(follows);
        hidden.AddChild(own);
        ghost = new Figure(own);
        ghostFitting = ghost.Shape(Differs ? Stature.Called(doll) : null);
        ghostHeld = new HeldWeapon(held.Type, ghost, hidden, plain: true);
    }

    void ForgetGhost()
    {
        hidden?.QueueFree();
        (hidden, ghost, ghostFitting, ghostHeld, stale) = (null, null, null, null, true);
    }

    static Skeleton3D Copy(Skeleton3D of)
    {
        var made = new Skeleton3D();
        for (int i = 0; i < of.GetBoneCount(); i++) made.AddBone(of.GetBoneName(i));
        for (int i = 0; i < of.GetBoneCount(); i++)
        {
            made.SetBoneParent(i, of.GetBoneParent(i));
            made.SetBoneRest(i, of.GetBoneRest(i));
        }
        return made;
    }

    /// From the beginning, as the game would show it to somebody with sixty pictures a second.
    void Run(Blow blow, Animation clip)
    {
        Ghost();
        AttackDef def = blow.Def;
        Animation rest = blow.Show.Recovery == null ? null : ClipLibrary.AsPlayed(GD.Load<Animation>(ClipLibrary.FileOf("Hero", blow.Show.Recovery)), follows);
        (int turn, int place)[] first = Tracks(clip), second = rest == null ? null : Tracks(rest);
        Transform3D stands = follows.GlobalTransform;
        Quaternion facing = stands.Basis.GetRotationQuaternion();
        Vector3 ahead = facing * Mathx.Ahead;
        blow.Stepped = def.Lunge <= 0f ? 0f : StepFor(def.Lunge);
        float begins = def.Windup * 0.35f, lasts = def.Windup * 0.65f + def.Active, size = stands.Basis.Scale.X;
        var trace = new BladeTrace(true, HitShape.Most - 1);
        var shape = new Edge[HitShape.Most];
        float before = -Settles;
        for (float time = -Settles; time <= def.Duration + Picture; time += Picture)
        {
            float moment = blow.Show.At(time, def), step = blow.Stepped * Mathx.Smooth(0f, 1f, (time - begins) / lasts), end = (float)clip.Length;
            ghost.Stand(stands.Origin + ahead * step, facing, size);
            if (rest != null && moment > end) Pose(rest, second, moment - end);
            else Pose(clip, first, moment);
            ghostFitting?.Feet();
            ghostFitting?.Hands(ghostHeld);
            ghostHeld.Flail?.Swing(Picture, Drag(def, time), false, stands.Origin + ahead * step, facing);
            int count = HitShape.Of(ghostHeld, ghost[Bone.UpperChest].Position, def.Longer, shape);
            for (int i = 0; i < HitShape.Most; i++) (i == 0 ? trace : trace.With[i - 1]).Push(shape[Mathf.Min(i, count - 1)], Picture);
            if (time >= 0f)
            {
                bool live = def.WasLive(before, time);
                Vector3 back = ahead * -step;
                blow.Looks.Add(new Look(time, moment, step, shape.Take(count).Select(e => new Edge(e.Heel + back, e.Tip + back)).ToArray(), live));
                if (live && target != null) Judge(blow, trace, moment);
            }
            before = time;
        }
    }

    /// The same as in HeroRig.
    static float Drag(in AttackDef def, float time)
    {
        float end = def.Windup + def.Active;
        if (time < 0f) return 0f;
        return time < end ? Mathx.Lerp(0.42f, 1f, Mathx.Smooth(0f, 1f, Mathx.Inverse(def.Windup * 0.5f, def.Windup, time))) : Mathx.Smooth(1f, 0f, (time - end) / 0.3f);
    }

    (int turn, int place)[] Tracks(Animation clip)
    {
        var all = new (int, int)[follows.GetBoneCount()];
        string there = player.GetNode(player.RootNode).GetPathTo(follows);
        for (int i = 0; i < all.Length; i++)
        {
            var path = new NodePath($"{there}:{follows.GetBoneName(i)}");
            all[i] = (clip.FindTrack(path, Animation.TrackType.Rotation3D), clip.FindTrack(path, Animation.TrackType.Position3D));
        }
        return all;
    }

    void Pose(Animation clip, (int turn, int place)[] tracks, float at)
    {
        int hips = ghost.IndexOf(Bone.Hips);
        for (int i = 0; i < tracks.Length; i++)
        {
            Transform3D rest = follows.GetBoneRest(i);
            (int turn, int place) = tracks[i];
            ghost.Joints[i].LocalRotation = turn >= 0 && clip.TrackGetKeyCount(turn) > 0 ? clip.RotationTrackInterpolate(turn, at) : rest.Basis.GetRotationQuaternion();
            Vector3 where = place >= 0 && clip.TrackGetKeyCount(place) > 0 ? clip.PositionTrackInterpolate(place, at) : rest.Origin;
            if (ghostFitting == null) ghost.Joints[i].LocalPosition = where;
            else if (i == hips) ghost.Joints[i].LocalPosition = ghostFitting.Seat(where);
        }
    }

    // ---------- what is seen of it ----------

    void Draw()
    {
        var skin = new ImmediateMesh();
        var strokes = new ImmediateMesh();
        swept.Mesh = lines.Mesh = null;
        Told = "";
        Transform3D stands = follows.GlobalTransform;
        Vector3 ahead = stands.Basis.GetRotationQuaternion() * Mathx.Ahead;
        var says = new List<string>();
        float furthest = 0f;
        foreach (Blow blow in blows)
        {
            // In between the pictures as well, on the arcs the game itself looks at.
            float far = 0f, low = float.MaxValue, high = 0f, thick = held.Type.HitThick;
            for (int line = 0; line < (blow.Looks.Count > 0 ? blow.Looks[0].Edges.Length : 0); line++)
            {
                var edges = new List<(Edge edge, Color colour)>();
                for (int i = 1; i < blow.Looks.Count; i++)
                {
                    if (!blow.Looks[i].Live) continue;
                    Edge a = blow.Looks[i - 1].Edges[line], b = blow.Looks[i].Edges[line];
                    int parts = Mathf.Clamp(Mathf.CeilToInt((b.Tip - a.Tip).Length() / 0.08f), 1, 10);
                    for (int p = edges.Count == 0 ? 0 : 1; p <= parts; p++) edges.Add((Edge.Between(a, b, p / (float)parts), cuts));
                }
                if (edges.Count < 2) continue;
                Sweep(skin, strokes, edges, thick);
                foreach (Vector3 end in edges.SelectMany(e => new[] { e.edge.Heel, e.edge.Tip }))
                {
                    Vector3 off = end - stands.Origin;
                    far = Mathf.Max(far, Mathx.Dot(off, ahead) + thick);
                    low = Mathf.Min(low, off.Y - thick);
                    high = Mathf.Max(high, off.Y + thick);
                }
            }
            if (low > high) continue;
            furthest = Mathf.Max(furthest, far);
            string text = FormattableString.Invariant($"{blow.Move.Action}: {blow.Show.Hit:0.00} to {blow.Show.HitEnd:0.00} s");
            text += FormattableString.Invariant($", {far:0.0} m ahead, {Mathf.Max(low, 0f):0.0} to {high:0.0} m high");
            if (blow.Stepped > 0f) text += FormattableString.Invariant($", and a step of {blow.Stepped:0.0} m");
            if (target != null) text += blow.Hit is { } hit ? FormattableString.Invariant($"\nhits {targetName} at {hit.when:0.00} s, {blow.Spot switch { Spot.Head => "head", Spot.Feet => "feet", _ => "body" }}") : FormattableString.Invariant($"\nmisses {targetName} by {blow.Nearest:0.00} m");
            says.Add(text);
        }
        if (says.Count == 0) return;
        // What the step adds, on the ground.
        float stepped = blows.Max(b => b.Stepped);
        if (furthest > 0f)
        {
            Vector3 up = Vector3.Up * 0.01f, side = ahead.Cross(Vector3.Up) * 0.2f, from = stands.Origin + up, to = from + ahead * furthest, then = to + ahead * stepped;
            strokes.SurfaceBegin(Mesh.PrimitiveType.Lines);
            void Line(Vector3 a, Vector3 b, Color c) { strokes.SurfaceSetColor(c); strokes.SurfaceAddVertex(a); strokes.SurfaceSetColor(c); strokes.SurfaceAddVertex(b); }
            Line(from, to, cuts);
            Line(to - side, to + side, cuts);
            Line(to, then, calm);
            Line(then - side, then + side, calm);
            strokes.SurfaceEnd();
        }
        swept.GlobalTransform = lines.GlobalTransform = Transform3D.Identity;
        (swept.Mesh, lines.Mesh) = (skin, strokes);
        Told = string.Join("\n", says);
    }

    /// The outline of a blade as thick as it counts, drawn along its way.
    static void Sweep(ImmediateMesh skin, ImmediateMesh strokes, List<(Edge edge, Color colour)> edges, float thick)
    {
        const int Round = 6; // corners at each end
        var rings = new List<Vector3[]>();
        Vector3 before = Vector3.Zero;
        for (int i = 0; i < edges.Count; i++)
        {
            Edge edge = edges[i].edge, a = edges[Mathf.Max(i - 1, 0)].edge, b = edges[Mathf.Min(i + 1, edges.Count - 1)].edge;
            Vector3 along = (edge.Tip - edge.Heel).Normalized(), across = Mathx.Cross(along, b.Tip - a.Tip);
            // Straight ahead, as a thrust goes, it has no broad side.
            if (across.LengthSquared() < 1e-6f) across = before != Vector3.Zero ? before : Mathx.Cross(along, Mathf.Abs(along.Y) < 0.9f ? Vector3.Up : Vector3.Right);
            across = across.Normalized();
            if (across.Dot(before) < 0f) across = -across;
            before = across;
            var ring = new Vector3[Round * 2];
            for (int k = 0; k < Round; k++)
            {
                float turn = Mathf.Pi * k / (Round - 1) - Mathf.Pi * 0.5f;
                Vector3 off = (along * Mathf.Cos(turn) + across * Mathf.Sin(turn)) * thick;
                ring[k] = edge.Tip + off;
                ring[Round + k] = edge.Heel - off;
            }
            rings.Add(ring);
        }
        skin.SurfaceBegin(Mesh.PrimitiveType.Triangles);
        void Corner(int i, int k) { skin.SurfaceSetColor(edges[i].colour); skin.SurfaceAddVertex(rings[i][k % (Round * 2)]); }
        for (int i = 1; i < rings.Count; i++)
            for (int k = 0; k < Round * 2; k++)
            {
                Corner(i - 1, k); Corner(i, k); Corner(i, k + 1);
                Corner(i - 1, k); Corner(i, k + 1); Corner(i - 1, k + 1);
            }
        foreach (int i in new[] { 0, rings.Count - 1 })
            for (int k = 1; k < Round * 2 - 1; k++) { Corner(i, 0); Corner(i, k); Corner(i, k + 1); }
        skin.SurfaceEnd();
        foreach (int i in new[] { 0, rings.Count - 1 })
        {
            strokes.SurfaceBegin(Mesh.PrimitiveType.LineStrip);
            for (int k = 0; k <= Round * 2; k++) { strokes.SurfaceSetColor(edges[i].colour); strokes.SurfaceAddVertex(rings[i][k % (Round * 2)]); }
            strokes.SurfaceEnd();
        }
        strokes.SurfaceBegin(Mesh.PrimitiveType.LineStrip);
        foreach ((Edge edge, Color colour) in edges) { strokes.SurfaceSetColor(colour); strokes.SurfaceAddVertex(edge.Tip); }
        strokes.SurfaceEnd();
    }
}
#endif
