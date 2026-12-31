#if TOOLS
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// First versions of the blows with a morning star, a bow and a crossbow, made for everybody on the mannequin, and of those with a weapon
/// between the teeth, made on the wolf. A handful of poses each. What is there already is never touched.
///   godot --headless --path . res://addons/animation_desk/Bake.tscn -- Arsenal
static partial class TrialBodies
{
    const string Mannequin = "res://Animations/UAL1_Standard.glb", BonesOf = "Model/Skeleton3D";

    sealed record Blow(string Name, float Raised, float From, float To, float Length, params (float at, string pose)[] Poses);

    public static void Arsenal(Node on)
    {
        // The leap, the rite and the threat are those of the cleaver, to begin with.
        foreach (string set in new[] { "Morningstar", "Bow", "Crossbow", "MawCut", "MawThrust", "MawBlow" })
        {
            DirAccess.MakeDirRecursiveAbsolute("res://Animations/Movesets/" + set);
            if (set.StartsWith("Maw")) continue;
            foreach (string name in new[] { "Leap", "Rite", "Threaten" })
                if (!FileAccess.FileExists(ClipLibrary.Shared(set + "/" + name))) DirAccess.CopyAbsolute(ClipLibrary.Shared("Cleaver/" + name), ClipLibrary.Shared(set + "/" + name));
        }
        ByHand(on);
        Shots(on);
        Jaws(on);
        Sets();
    }

    static bool Missing(string clip) => !FileAccess.FileExists(ClipLibrary.Shared(clip));

    static void Keep(string clip, Animation made, float raised, float from, float to)
    {
        made.ResourceName = clip.GetFile();
        made.Step = 1f / 60f;
        foreach ((string mark, float at) in new[] { (MovesetMove.Raised, raised), (MovesetMove.HitFrom, from), (MovesetMove.HitTo, to) }) { made.AddMarker(mark, at); made.SetMarkerColor(mark, new Color(0.95f, 0.75f, 0.2f)); }
        GD.Print("wrote  ", clip, " ", ResourceSaver.Save(made, ClipLibrary.Shared(clip)));
    }

    /// From another body onto the mannequin, with the same poses at the same moments and its fists closed.
    static void Hand(Node on, string clip, Animation movement, Skeleton3D made, float[] at, float raised, float from, float to)
    {
        Node model = GD.Load<PackedScene>(Mannequin).Instantiate();
        on.AddChild(model);
        var skeleton = (Skeleton3D)model.FindChildren("*", "Skeleton3D", true, false)[0];
        string path = "Model/" + model.GetPathTo(skeleton);
        var body = new Figure(skeleton);
        Clip fit = ClipLibrary.Fit(clip, movement, made, body, 4f), fist = ClipLibrary.Read("fist", GD.Load<Animation>(ClipLibrary.Shared("Cleaver/Side")), body);
        foreach (Joint j in body.Joints)
            if (new[] { "index", "middle", "ring", "pinky", "thumb" }.Any(j.Name.StartsWith))
                for (int p = 0; p < fit.Pictures; p++) fit.Turns[p * fit.Bones + j.Index] = fist.Turns[j.Index];
        Keep(clip, ClipBaker.Write(fit, body, path, Array.ConvertAll(at, t => t / fit.Length), false, fit.Length), raised, from, to);
        model.Free();
    }

    // ---------- in the hand ----------

    static void ByHand(Node on)
    {
        const string low = "foot_r @ .06 0 -.2; foot_l @ -.06 0 .22; ";
        var blows = new[]
        {
            // Tons on a chain: he turns away as far as he can, throws his whole body into it, and is dragged along behind the ball.
            new Blow("Morningstar/Side", 0.68f, 0.95f, 1.22f, 2.5f, (0f, ""), (0.68f, "pelvis @ 0 -.12 -.12; pelvis 0 28 0; spine_01 -4 0 0; spine_02 -4 32 0; Head 2 -46 0; hand_r = .66 1.4 -.32 > .5 .3 -.9; hand_l = -.35 1.2 .42 > 0 .3 1; foot_r @ .08 0 -.28"),
                (0.95f, low + "pelvis @ 0 -.24 .02; pelvis 0 6 0; spine_01 14 0 0; spine_02 4 8 0; Head -8 -10 0; hand_r = .64 1.08 .28 > .95 0 .45"), (1.22f, low + "pelvis @ 0 -.26 .1; pelvis 0 -24 0; spine_01 16 0 0; spine_02 4 -30 0; Head -8 42 0; hand_r = -.2 .92 .56 > -.9 -.1 .7"),
                (1.62f, low + "pelvis @ 0 -.2 .13; pelvis 0 -32 0; spine_01 12 0 0; spine_02 6 -36 0; Head -4 50 0; hand_r = -.42 .98 .22 > -.95 .1 -.2"), (2.5f, "")),
            new Blow("Morningstar/Back", 0.6f, 0.86f, 1.12f, 2.3f, (0f, ""), (0.6f, "pelvis @ 0 -.16 -.08; pelvis 0 -28 0; spine_02 0 -34 0; Head 0 48 0; hand_r = -.42 1.25 .22 > -.8 .4 -.4; foot_l @ -.08 0 -.2; foot_r @ .06 0 .16"),
                (0.86f, "pelvis @ 0 -.24 .03; pelvis 0 -10 0; spine_01 12 0 0; spine_02 4 -12 0; Head -6 18 0; hand_r = -.2 1.05 .56 > -.75 0 .8; foot_l @ -.08 0 -.2; foot_r @ .06 0 .2"), (1.12f, "pelvis @ 0 -.24 .08; pelvis 0 20 0; spine_01 12 0 0; spine_02 2 28 0; Head -6 -36 0; hand_r = .62 1.1 .38 > .95 .05 .4; foot_l @ -.08 0 -.2; foot_r @ .06 0 .2"),
                (1.5f, "pelvis @ 0 -.18 .06; pelvis 0 28 0; spine_01 8 0 0; spine_02 -2 34 0; Head 0 -46 0; hand_r = .72 1.22 -.08 > .8 .25 -.6; foot_l @ -.08 0 -.2; foot_r @ .06 0 .2"), (2.3f, "")),
            // It comes down in front of him and stays there until he has pulled it out.
            new Blow("Morningstar/Overhead", 0.78f, 1.12f, 1.28f, 2.7f, (0f, ""), (0.78f, "pelvis @ 0 -.04 -.12; spine_01 -14 0 0; spine_02 -12 18 0; Head 16 -14 0; hand_r = .4 1.82 -.16 > .15 .6 -.9; hand_l = -.4 1.4 .4 > 0 .4 1; foot_r @ .06 0 -.22"),
                (1.12f, low + "pelvis @ 0 -.14 .05; spine_01 16 0 0; spine_02 6 0 0; Head -12 0 0; hand_r = .3 1.62 .44 > .05 .7 1"), (1.28f, low + "pelvis @ 0 -.4 .13; spine_01 42 0 0; spine_02 16 -8 0; Head -34 8 0; hand_r = .1 .66 .68 > -.05 -.45 1"),
                (1.8f, low + "pelvis @ 0 -.38 .1; spine_01 38 0 0; spine_02 14 -6 0; Head -32 6 0; hand_r = .12 .7 .62 > -.05 -.35 1"), (2.7f, "")),
            // Slowly round over his head, once and a little more, and then the ground gives.
            new Blow("Morningstar/Whirl", 1.36f, 1.95f, 2.1f, 3.4f, (0f, ""), (0.5f, "pelvis @ 0 -.1 -.03; pelvis 0 8 0; spine_02 -6 12 0; Head 8 -18 0; hand_r = .38 1.8 .06 > .1 1 .1; hand_l = -.48 1.2 .28 > 0 .2 1; foot_r @ .06 0 -.16; foot_l @ -.06 0 .14"),
                (1.36f, "pelvis @ 0 -.06 -.12; spine_01 -14 0 0; spine_02 -12 18 0; Head 16 -14 0; hand_r = .38 1.86 -.14 > .1 .8 -.7; hand_l = -.44 1.4 .38 > 0 .4 1; foot_r @ .06 0 -.24; foot_l @ -.06 0 .14"),
                (1.95f, low + "pelvis @ 0 -.16 .05; spine_01 18 0 0; spine_02 6 0 0; Head -14 0 0; hand_r = .28 1.62 .46 > 0 .7 1"), (2.1f, low + "pelvis @ 0 -.46 .14; spine_01 46 0 0; spine_02 18 0 0; Head -38 0 0; hand_r = .08 .58 .68 > 0 -.45 1"), (3.4f, "")),
            // It drags behind him over the ground and is torn up out of his run.
            new Blow("Morningstar/Lunge", 0.7f, 1.05f, 1.3f, 2.5f, (0f, ""), (0.7f, "pelvis @ 0 -.3 -.14; pelvis 0 30 0; spine_01 16 0 0; spine_02 0 28 0; Head -8 -48 0; hand_r = .6 .82 -.4 > .5 -.4 -.8; foot_r @ .06 0 -.28"),
                (1.05f, "pelvis @ 0 -.24 .14; pelvis 0 6 0; spine_01 16 0 0; Head -10 -6 0; hand_r = .6 .88 .34 > .7 -.05 .8; foot_l @ -.06 0 .44; foot_r @ .06 0 -.34"), (1.3f, "pelvis @ 0 -.16 .2; pelvis 0 -20 0; spine_01 4 0 0; spine_02 -4 -24 0; Head 2 36 0; hand_r = -.06 1.4 .56 > -.6 .5 .7; foot_l @ -.06 0 .44; foot_r @ .06 0 -.36"),
                (1.7f, "pelvis @ 0 -.14 .18; pelvis 0 -28 0; spine_02 -6 -32 0; Head 2 48 0; hand_r = -.4 1.5 .24 > -.85 .5 -.2; foot_l @ -.06 0 .44; foot_r @ .06 0 -.3"), (2.5f, "")),
            // Whoever comes too close to an archer gets the wood.
            new Blow("Bow/Bash", 0.42f, 0.62f, 0.82f, 1.45f, (0f, bow), (0.42f, bow + "; pelvis @ 0 -.12 -.05; pelvis 0 -20 0; spine_02 0 -26 0; Head 0 34 0; hand_l = -.6 1.35 -.15 > -.7 .5 -.6"),
                (0.62f, bow + "; " + low + "pelvis @ 0 -.2 .04; pelvis 0 -4 0; spine_01 10 0 0; Head -8 4 0; hand_l = -.6 1.05 .34 > -.8 0 .7"), (0.82f, bow + "; " + low + "pelvis @ 0 -.2 .08; pelvis 0 18 0; spine_01 10 0 0; spine_02 0 22 0; Head -6 -30 0; hand_l = .1 1 .58 > .8 -.1 .8"), (1.45f, bow)),
            new Blow("Bow/BashBack", 0.4f, 0.6f, 0.8f, 1.4f, (0f, bow), (0.4f, bow + "; pelvis @ 0 -.14 -.04; pelvis 0 18 0; spine_02 0 24 0; Head 0 -32 0; hand_l = .3 1.2 .34 > .8 .5 0"),
                (0.6f, bow + "; " + low + "pelvis @ 0 -.2 .04; pelvis 0 6 0; spine_01 10 0 0; Head -6 -8 0; hand_l = .1 1.05 .58 > .7 .1 .9"), (0.8f, bow + "; " + low + "pelvis @ 0 -.18 .07; pelvis 0 -16 0; spine_01 8 0 0; spine_02 0 -24 0; Head -4 32 0; hand_l = -.62 1.15 .34 > -.9 .1 .5"), (1.4f, bow)),
            new Blow("Crossbow/Butt", 0.42f, 0.6f, 0.76f, 1.4f, (0f, ""), (0.42f, "pelvis @ 0 -.2 -.12; pelvis 0 18 0; spine_02 0 18 0; Head 0 -30 0; hand_r = .42 1.05 -.15 > .2 .1 1; hand_l = -.05 1.1 .25 > .2 .1 1; foot_r @ .06 0 -.2"),
                (0.6f, low + "pelvis @ 0 -.2 .06; pelvis 0 0 0; spine_01 14 0 0; Head -10 0 0; hand_r = .34 1.15 .3 > .05 .1 1; hand_l = -.08 1.15 .5 > .05 .1 1"), (0.76f, low + "pelvis @ 0 -.24 .14; pelvis 0 -10 0; spine_01 20 0 0; Head -14 8 0; hand_r = .2 1.18 .56 > 0 .05 1; hand_l = -.12 1.18 .68 > 0 .05 1"), (1.4f, "")),
            new Blow("Crossbow/Bash", 0.45f, 0.66f, 0.86f, 1.55f, (0f, ""), (0.45f, "pelvis @ 0 -.12 -.05; pelvis 0 20 0; spine_02 0 26 0; Head 0 -34 0; hand_r = .62 1.35 -.12 > .8 .4 -.4"),
                (0.66f, low + "pelvis @ 0 -.2 .04; pelvis 0 4 0; spine_01 12 0 0; Head -8 -6 0; hand_r = .6 1.05 .34 > .8 0 .7"), (0.86f, low + "pelvis @ 0 -.22 .08; pelvis 0 -18 0; spine_01 12 0 0; spine_02 0 -24 0; Head -8 32 0; hand_r = -.1 .95 .58 > -.8 -.1 .8"), (1.55f, ""))
        };
        if (!blows.Any(b => Missing(b.Name))) return;
        Plan man = Human("Arsenal");
        Node3D model = Built(man);
        on.AddChild(model);
        var skeleton = model.GetNode<Skeleton3D>("Skeleton3D");
        var writer = new PoseWriter(new Figure(skeleton), BonesOf, man.Limbs) { Base = Stance };
        foreach (Blow b in blows)
            if (Missing(b.Name)) Hand(on, b.Name, writer.Write(b.Name.GetFile(), b.Length, false, b.Poses), skeleton, Array.ConvertAll(b.Poses, p => p.at), b.Raised, b.From, b.To);
        model.Free();
    }

    const string bow = "hand_l = -.42 1.05 .25 > -.2 .5 1";

    // ---------- shots ----------

    /// Put together from how the players shoot: the arrow onto the string, back to the cheek, held, away.
    static void Shots(Node on)
    {
        string[] names = { "Bow/Shot", "Bow/Fan", "Bow/Rain", "Crossbow/Shot", "Crossbow/Fan", "Crossbow/Rain" };
        if (!names.Any(Missing)) return;
        Node model = GD.Load<PackedScene>("res://Art/Hero/Models/Hero.glb").Instantiate();
        on.AddChild(model);
        var skeleton = (Skeleton3D)model.FindChildren("*", "Skeleton3D", true, false)[0];
        string path = "Model/" + model.GetPathTo(skeleton);
        var body = new Figure(skeleton);
        Clip Of(string name) => ClipLibrary.Read(name, GD.Load<Animation>(ClipLibrary.FileOf("Hero", name)), body);
        Clip stands = Of("Sword/Idle");
        var upper = body.Joints.Where(j => { for (Joint a = j; a != null; a = a.Parent) if (a == body[Bone.Spine]) return true; return false; }).ToArray();

        // deep: how far he goes down with it, in metres. up: degrees he aims higher.
        void Make(string name, float raised, float hit, float length, params (float at, string from, float share, float up, float deep)[] poses)
        {
            if (!Missing(name)) return;
            var clip = new Clip(name, length, body.Joints.Length, poses.Length);
            for (int p = 0; p < poses.Length; p++)
            {
                (_, string from, float share, float up, float deep) = poses[p];
                Clip shows = Of(from);
                int picture = Mathf.RoundToInt(share * (shows.Pictures - 1));
                body.Spread();
                void Take(Clip c, int at, IEnumerable<Joint> which) { foreach (Joint j in which) j.LocalRotation = c.Turns[at * c.Bones + j.Index]; }
                // How the chest is turned in the world is what counts, whatever the hips do below it.
                Take(shows, picture, body.Joints);
                body[Bone.Hips].LocalPosition = shows.Hips[picture];
                Quaternion chest = body[Bone.Spine].Rotation;
                Take(stands, 0, body.Joints.Where(j => !upper.Contains(j)));
                Vector3[] feet = { default, default };
                Joint[] soles = { body[Bone.LeftFoot], body[Bone.RightFoot] };
                body[Bone.Hips].LocalPosition = stands.Hips[0];
                for (int f = 0; f < 2; f++) feet[f] = soles[f].Position;
                body[Bone.Hips].Position += Vector3.Down * deep;
                for (int f = 0; f < 2; f++)
                {
                    Quaternion sole = soles[f].Rotation;
                    Joint calf = soles[f].Parent, thigh = calf.Parent;
                    TwoBone.Bend(thigh, calf, soles[f], feet[f], Mathx.Ahead, 1f);
                    soles[f].Rotation = sole;
                }
                body[Bone.Spine].Rotation = Mathx.Turn(-up, Mathx.Right) * chest;
                for (int i = 0; i < body.Joints.Length; i++) clip.Turns[p * clip.Bones + i] = body.Joints[i].LocalRotation;
                clip.Hips[p] = body[Bone.Hips].LocalPosition;
            }
            Animation made = Poses(clip, body, path, Array.ConvertAll(poses, p => p.at));
            Hand(on, name, made, skeleton, Array.ConvertAll(poses, p => p.at), raised, hit, hit + 0.1f);
        }

        Make("Bow/Shot", 0.8f, 1.05f, 2f, (0f, "Bow/Nock", 0f, 0f, 0f), (0.38f, "Bow/Nock", 1f, 0f, 0.04f), (0.8f, "Bow/Draw", 1f, 0f, 0.08f), (1.05f, "Bow/Hold", 0f, 0f, 0.08f), (1.2f, "Bow/Loose", 0.3f, 0f, 0.05f), (2f, "Bow/Nock", 0f, 0f, 0f));
        Make("Bow/Fan", 1f, 1.35f, 2.4f, (0f, "Bow/Nock", 0f, 0f, 0f), (0.48f, "Bow/Nock", 1f, -8f, 0.12f), (1f, "Bow/Draw", 1f, 0f, 0.22f), (1.35f, "Bow/Hold", 0f, 0f, 0.22f), (1.52f, "Bow/Loose", 0.3f, 4f, 0.14f), (2.4f, "Bow/Nock", 0f, 0f, 0f));
        Make("Bow/Rain", 0.95f, 1.25f, 2.3f, (0f, "Bow/Nock", 0f, 0f, 0f), (0.45f, "Bow/Nock", 1f, 15f, 0.02f), (0.95f, "Bow/Draw", 1f, 48f, 0.08f), (1.25f, "Bow/Hold", 0f, 52f, 0.08f), (1.42f, "Bow/Loose", 0.3f, 46f, 0.04f), (2.3f, "Bow/Nock", 0f, 0f, 0f));
        Make("Crossbow/Shot", 0.5f, 0.85f, 1.7f, (0f, "Crossbow/Aim", 0f, -28f, 0f), (0.5f, "Crossbow/Aim", 0f, 0f, 0.08f), (0.85f, "Crossbow/Aim", 0.5f, 0f, 0.1f), (0.95f, "Crossbow/Loose", 0.3f, 6f, 0.07f), (1.7f, "Crossbow/Aim", 0f, -28f, 0f));
        Make("Crossbow/Fan", 0.8f, 1.25f, 2.3f, (0f, "Crossbow/Aim", 0f, -28f, 0f), (0.4f, "Crossbow/Aim", 0f, -36f, 0.1f), (0.8f, "Crossbow/Aim", 0f, 0f, 0.24f), (1.25f, "Crossbow/Aim", 0.5f, 0f, 0.26f), (1.37f, "Crossbow/Loose", 0.3f, 10f, 0.16f), (2.3f, "Crossbow/Aim", 0f, -28f, 0f));
        Make("Crossbow/Rain", 0.7f, 1.1f, 2.1f, (0f, "Crossbow/Aim", 0f, -28f, 0f), (0.7f, "Crossbow/Aim", 0f, 46f, 0.06f), (1.1f, "Crossbow/Aim", 0.5f, 52f, 0.08f), (1.22f, "Crossbow/Loose", 0.3f, 58f, 0.04f), (2.1f, "Crossbow/Aim", 0f, -28f, 0f));
        model.Free();
    }

    /// Picture by picture one key, at these moments.
    static Animation Poses(Clip clip, Figure body, string path, float[] at)
    {
        var made = new Animation { Length = clip.Length };
        int Track(Animation.TrackType type, string bone)
        {
            int t = made.AddTrack(type);
            made.TrackSetPath(t, $"{path}:{bone}");
            made.TrackSetInterpolationType(t, Animation.InterpolationType.Cubic);
            return t;
        }
        int place = Track(Animation.TrackType.Position3D, body[Bone.Hips].Name);
        for (int p = 0; p < at.Length; p++) made.PositionTrackInsertKey(place, at[p], clip.Hips[p]);
        for (int i = 0; i < body.Joints.Length; i++)
        {
            int track = Track(Animation.TrackType.Rotation3D, body.Joints[i].Name);
            Quaternion before = clip.Turns[i];
            for (int p = 0; p < at.Length; p++)
            {
                Quaternion turn = clip.Turns[p * clip.Bones + i].Normalized();
                if (turn.Dot(before) < 0f) turn = -turn;
                made.RotationTrackInsertKey(track, at[p], before = turn);
            }
        }
        return made;
    }

    // ---------- between the teeth ----------

    /// Its legs stand, all else is turned from how it stands: pitch, yaw, roll, and whatever hangs on it goes along. pelvis @: metres.
    static void Jaws(Node on)
    {
        var blows = new[]
        {
            // The blade lies across and sticks out to the right.
            new Blow("MawCut/Side", 0.4f, 0.58f, 0.8f, 1.4f, (0f, ""), (0.4f, "pelvis @ 0 -.05 -.08; pelvis 0 8 0; chest 0 16 0; neck -8 24 0; head 0 16 8"), (0.58f, "pelvis @ 0 -.08 .02; chest 4 0 0; neck 6 -8 0; head 0 -12 0"),
                (0.8f, "pelvis @ 0 -.08 .08; pelvis 0 -8 0; chest 4 -26 0; neck 6 -42 0; head 0 -38 -6"), (1.4f, "")),
            new Blow("MawCut/Back", 0.4f, 0.56f, 0.76f, 1.35f, (0f, ""), (0.4f, "pelvis @ 0 -.06 -.06; pelvis 0 -10 0; chest 0 -26 0; neck 0 -44 0; head 0 -40 0"), (0.56f, "pelvis @ 0 -.08 .02; chest 4 -16 0; neck 4 -34 0; head 0 -30 0"),
                (0.76f, "pelvis @ 0 -.05 .06; pelvis 0 8 0; chest -2 14 0; neck -6 20 0; head 0 10 10"), (1.35f, "")),
            new Blow("MawCut/Chop", 0.5f, 0.74f, 0.9f, 1.7f, (0f, ""), (0.5f, "pelvis @ 0 .02 -.08; pelvis -10 0 0; chest -12 8 0; neck -26 0 -20; head 0 0 -46"), (0.74f, "pelvis @ 0 -.02 .02; chest -4 -10 0; neck -10 -24 -10; head 0 -30 -30"),
                (0.9f, "pelvis @ 0 -.12 .1; pelvis 4 0 0; chest 14 -18 0; neck 26 -30 0; head 10 -34 0"), (1.15f, "pelvis @ 0 -.12 .1; pelvis 4 0 0; chest 14 -18 0; neck 24 -30 0; head 10 -34 0"), (1.7f, "")),
            // It runs past with the blade held out.
            new Blow("MawCut/Rush", 0.5f, 0.75f, 1.1f, 1.8f, (0f, ""), (0.5f, "pelvis @ 0 -.14 -.14; chest 6 10 0; neck 10 14 0; head -10 10 0"), (0.75f, "pelvis @ 0 -.1 .06; chest 4 0 0; neck 10 -6 0; head -8 -10 0"),
                (1.1f, "pelvis @ 0 -.06 .1; chest 0 -18 0; neck 4 -32 0; head -4 -30 0"), (1.8f, "")),

            new Blow("MawThrust/Thrust", 0.4f, 0.56f, 0.72f, 1.3f, (0f, ""), (0.4f, "pelvis @ 0 -.08 -.14; chest -6 0 0; neck -20 0 0; head 26 0 0"), (0.56f, "pelvis @ 0 -.08 .02; chest 4 0 0; neck 10 0 0; head -10 0 0"),
                (0.72f, "pelvis @ 0 -.06 .16; chest 8 0 0; neck 22 0 0; head -26 0 0"), (1.3f, "")),
            new Blow("MawThrust/Rush", 0.55f, 0.8f, 1.15f, 1.9f, (0f, ""), (0.55f, "pelvis @ 0 -.16 -.16; chest 4 0 0; neck -6 0 0; head 4 0 0"), (0.8f, "pelvis @ 0 -.1 .06; chest 6 0 0; neck 14 0 0; head -18 0 0"),
                (1.15f, "pelvis @ 0 -.08 .14; chest 6 0 0; neck 18 0 0; head -24 0 0"), (1.9f, "")),
            new Blow("MawThrust/Sweep", 0.42f, 0.6f, 0.82f, 1.45f, (0f, ""), (0.42f, "pelvis @ 0 -.06 -.06; pelvis 0 8 0; chest 0 18 0; neck 0 28 0; head 0 22 0"), (0.6f, "pelvis @ 0 -.08 .02; chest 4 8 0; neck 6 12 0; head 0 8 0"),
                (0.82f, "pelvis @ 0 -.08 .06; pelvis 0 -8 0; chest 4 -18 0; neck 6 -30 0; head 0 -24 0"), (1.45f, "")),
            // From below, and up.
            new Blow("MawThrust/Toss", 0.5f, 0.68f, 0.86f, 1.6f, (0f, ""), (0.5f, "pelvis @ 0 -.12 -.08; chest 14 0 0; neck 24 0 0; head 6 0 0"), (0.68f, "pelvis @ 0 -.08 .06; chest 8 0 0; neck 10 0 0; head -6 0 0"),
                (0.86f, "pelvis @ 0 .02 .1; pelvis -8 0 0; chest -14 0 0; neck -26 0 0; head -18 0 0"), (1.6f, "")),

            new Blow("MawBlow/Side", 0.52f, 0.76f, 0.96f, 1.75f, (0f, ""), (0.52f, "pelvis @ 0 -.08 -.1; pelvis 0 10 0; chest 0 20 4; neck -4 26 6; head 0 16 8"), (0.76f, "pelvis @ 0 -.12 .02; chest 6 2 0; neck 8 -4 0; head 0 -8 0"),
                (0.96f, "pelvis @ 0 -.12 .08; pelvis 0 -10 0; chest 6 -26 0; neck 8 -42 0; head 0 -36 0"), (1.2f, "pelvis @ 0 -.08 .04; pelvis 0 -10 0; chest 4 -28 0; neck 10 -44 0; head 4 -38 0"), (1.75f, "")),
            new Blow("MawBlow/Back", 0.5f, 0.72f, 0.92f, 1.65f, (0f, ""), (0.5f, "pelvis @ 0 -.08 -.08; pelvis 0 -10 0; chest 0 -28 0; neck 0 -44 0; head 0 -40 0"), (0.72f, "pelvis @ 0 -.1 .02; chest 4 -16 0; neck 6 -32 0; head 0 -28 0"),
                (0.92f, "pelvis @ 0 -.08 .06; pelvis 0 10 0; chest 0 16 0; neck -4 22 0; head 0 14 6"), (1.65f, "")),
            new Blow("MawBlow/Smash", 0.7f, 1f, 1.14f, 2.1f, (0f, ""), (0.7f, "pelvis @ 0 .03 -.1; pelvis -14 0 0; chest -14 8 0; neck -28 0 -22; head 0 0 -50"), (1f, "pelvis @ 0 0 0; pelvis -8 0 0; chest -8 -8 0; neck -14 -22 -12; head 0 -30 -32"),
                (1.14f, "pelvis @ 0 -.16 .1; pelvis 6 0 0; chest 18 -18 0; neck 30 -30 0; head 12 -36 0"), (1.45f, "pelvis @ 0 -.16 .1; pelvis 6 0 0; chest 18 -18 0; neck 28 -30 0; head 12 -36 0"), (2.1f, "")),
            new Blow("MawBlow/Rush", 0.6f, 0.9f, 1.15f, 2f, (0f, ""), (0.6f, "pelvis @ 0 -.16 -.16; chest 6 16 0; neck 8 22 0; head -6 14 0"), (0.9f, "pelvis @ 0 -.12 .06; chest 6 0 0; neck 10 -8 0; head -6 -10 0"),
                (1.15f, "pelvis @ 0 -.1 .12; chest 4 -24 0; neck 8 -40 0; head -4 -34 0"), (2f, ""))
        };
        if (!blows.Any(b => Missing(b.Name))) return;
        Node wolf = StrayRig.ShapeOf(StrayKind.Wolf).Body.Instantiate();
        Skeleton3D puppet = StrayPuppet.Make((Skeleton3D)wolf.FindChildren("*", "Skeleton3D", true, false)[0], StrayRig.ShapeOf(StrayKind.Wolf), StrayStance.Of(StrayKind.Wolf));
        wolf.Free();
        on.AddChild(puppet);
        var body = new Figure(puppet);
        Clip still = ClipLibrary.Read("Still", GD.Load<Animation>(ClipLibrary.FileOf("Wolf", "Still")), body);
        foreach (Blow b in blows)
        {
            if (!Missing(b.Name)) continue;
            var clip = new Clip(b.Name, b.Length, body.Joints.Length, b.Poses.Length);
            for (int p = 0; p < b.Poses.Length; p++)
            {
                foreach (Joint j in body.Joints) j.LocalRotation = still.Turns[j.Index];
                Joint hips = body.Find("pelvis");
                hips.LocalPosition = still.Hips[0];
                Quaternion[] stood = Array.ConvertAll(body.Joints, j => j.Rotation);
                Vector3[] places = Array.ConvertAll(body.Joints, j => j.Position);
                var turns = new Dictionary<string, Quaternion>();
                foreach (string part in b.Poses[p].pose.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    string[] w = part.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (w[1] == "@") hips.LocalPosition += new Vector3(-PoseWriter.Number(w[2]), PoseWriter.Number(w[3]), PoseWriter.Number(w[4]));
                    else turns[w[0]] = PoseWriter.Turned(PoseWriter.Number(w[1]), PoseWriter.Number(w[2]), PoseWriter.Number(w[3]));
                }
                Quaternion all = Quaternion.Identity;
                foreach (string bone in new[] { "pelvis", "chest", "neck", "head" })
                {
                    if (turns.TryGetValue(bone, out Quaternion turn)) all = (all * turn).Normalized();
                    Joint j = body.Find(bone);
                    j.Rotation = all * stood[j.Index];
                }
                foreach (string limb in StrayMoves.Limbs)
                {
                    Joint upper = body.Find(limb + "upper"), lower = body.Find(limb + "lower"), end = body.Find(limb + "end");
                    (upper.Rotation, lower.Rotation) = (stood[upper.Index], stood[lower.Index]);
                    TwoBone.Bend(upper, lower, end, places[end.Index], places[lower.Index] - (places[upper.Index] + places[end.Index]) * 0.5f, 1f);
                    end.Rotation = stood[end.Index];
                }
                for (int i = 0; i < body.Joints.Length; i++) clip.Turns[p * clip.Bones + i] = body.Joints[i].LocalRotation;
                clip.Hips[p] = hips.LocalPosition;
            }
            Keep(b.Name, Poses(clip, body, BonesOf, Array.ConvertAll(b.Poses, p => p.at)), b.Raised, b.From, b.To);
        }
        puppet.Free();
    }

    // ---------- what can be done with them, and in which order ----------

    static void Sets()
    {
        void Set(string name, MovesetMove[] moves, string[] calm, string[] furious)
        {
            string file = $"res://Data/Movesets/{name}.tres";
            if (!FileAccess.FileExists(file)) GD.Print("moves  ", name, " ", ResourceSaver.Save(new Moveset { Moves = moves, Calm = calm, Furious = furious }, file));
        }
        const string right = "right";
        Set("Morningstar", new[]
        {
            Does("Side", Swing.Side, 1.15f, 28f, 1.6f, cuts: right), Does("Back", Swing.Back, 1.05f, 26f, 1.4f, cuts: right), Does("Overhead", Swing.Overhead, 1.4f, 40f, 1.6f, true, 3f, cuts: right),
            Does("Whirl", Swing.Overhead, 1.6f, 48f, 1f, true, 4f, Unblessed.Art.Furrow, cuts: right), Does("Lunge", Swing.Side, 1.3f, 34f, 5.5f, cuts: right)
        }, new[] { "Side Back:q Overhead:h", "Back Side:q", "Overhead:h Back", "Lunge Back:q", "Whirl Lunge", "Side:h Back:q Lunge", "Whirl:l Side:q", "Overhead Side:q Back:q" },
        new[] { "Side Back:q Side:q Overhead:l", "Lunge Side:q Back:q Whirl:h", "Whirl Lunge:q Overhead:h" });
        Set("Bow", new[]
        {
            Does("Shot", Swing.Thrust, 0.7f, 24f, 0f, art: Unblessed.Art.Javelin, cuts: right), Does("Fan", Swing.Thrust, 1f, 24f, 0f, true, art: Unblessed.Art.Fan, cuts: right), Does("Rain", Swing.Cast, 1f, 24f, 0f, true, art: Unblessed.Art.Hail, cuts: right),
            Does("Bash", Swing.Side, 0.75f, 20f, 1.6f, cuts: right), Does("BashBack", Swing.Back, 0.7f, 18f, 1.4f, cuts: right)
        }, new[] { "Shot Shot:q", "Shot Shot:q Shot:h", "Fan Shot:q", "Rain Shot:h", "Bash BashBack:q", "Bash:h Shot", "BashBack Bash:q Fan", "Shot:l Fan" },
        new[] { "Shot Shot:q Shot:q Fan:h", "Rain Fan Shot:q", "Bash BashBack:q Fan:q Shot:h" });
        Set("Crossbow", new[]
        {
            Does("Shot", Swing.Thrust, 0.9f, 26f, 0f, art: Unblessed.Art.Javelin, cuts: right), Does("Fan", Swing.Thrust, 1.2f, 26f, 0f, true, art: Unblessed.Art.Fan, cuts: right), Does("Rain", Swing.Cast, 1.1f, 24f, 0f, true, art: Unblessed.Art.Hail, cuts: right),
            Does("Butt", Swing.Thrust, 0.7f, 20f, 2f, cuts: right), Does("Bash", Swing.Side, 0.8f, 24f, 1.6f, cuts: right)
        }, new[] { "Shot", "Shot:h Shot", "Fan", "Rain Shot", "Butt Bash:q", "Bash:h Butt:q", "Butt Shot:q", "Fan:h Butt" },
        new[] { "Shot Shot:q Fan:h", "Butt Bash:q Shot:q", "Rain Fan Shot:h" });
        Set("MawCut", new[] { Does("Side", Swing.Side, 0.7f, 22f, 1.4f), Does("Back", Swing.Back, 0.65f, 20f, 1.4f), Does("Chop", Swing.Overhead, 0.9f, 30f, 1.2f, true), Does("Rush", Swing.Side, 0.9f, 26f, 6f) },
            new[] { "Side Back:q", "Back Side:q", "Chop:h Side", "Rush Back:q", "Side:h Rush" }, new[] { "Side Back:q Side:q Chop:h", "Rush Side:q Rush" });
        Set("MawThrust", new[] { Does("Thrust", Swing.Thrust, 0.65f, 24f, 1.8f), Does("Rush", Swing.Thrust, 0.95f, 30f, 6.5f, true), Does("Sweep", Swing.Side, 0.75f, 18f, 1f), Does("Toss", Swing.Back, 0.9f, 28f, 1.2f, true) },
            new[] { "Thrust Thrust:q", "Sweep Thrust:q", "Rush", "Toss:h", "Thrust Rush:h" }, new[] { "Thrust Thrust:q Rush:h", "Sweep Toss:q Rush" });
        Set("MawBlow", new[] { Does("Side", Swing.Side, 0.9f, 28f, 1.4f, true), Does("Back", Swing.Back, 0.85f, 26f, 1.4f), Does("Smash", Swing.Overhead, 1.2f, 38f, 1f, true, 3.4f), Does("Rush", Swing.Side, 1.1f, 32f, 5.5f, true) },
            new[] { "Side Back", "Back Side:h", "Smash", "Rush Smash:h", "Side:h Rush" }, new[] { "Side Back:q Smash:h", "Rush Back:q Smash" });
    }
}
#endif
