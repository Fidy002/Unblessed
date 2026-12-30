#if TOOLS
using System;
using System.Linq;
using Godot;

namespace Unblessed;

/// The jointed dolls on two legs: what they can do is up to how they are built. See Tools/build_dolls.py for their bones.
static partial class TrialBodies
{
    static BodyGrip Hand(string name, string bone, bool pair = false, int next = 0) => new() { Name = name, Bone = bone, Kind = GripKind.Hand, Pair = pair, Next = next };
    static readonly Vector3 fistHeel = new(0f, 0f, 0f), fistTip = new(0f, -0.2f, 0f), soleHeel = new(0f, -0.02f, -0.08f), soleTip = new(0f, -0.06f, 0.2f);

    /// A doll with the trunk, the legs and the names of a man. thick: times as thick as one.
    static Plan Manlike(string name, string title, float thick)
    {
        var p = new Plan { Name = name, Doll = true };
        p.Limb("thigh_*", "calf_*", "foot_*", 0f, 0f, 1f);
        p.Limb("upperarm_*", "lowerarm_*", "hand_*", 0.5f, -0.4f, -0.8f);
        BodyPart Of(string from, string to, float radius, Spot spot = Spot.Body, bool core = false, float beyond = 1f) => Part(from, to, radius * thick, spot, core, beyond);
        p.Type = new BodyType
        {
            Title = title, Trial = true, Tall = 1.8f, Wide = 0.28f, Spine = new[] { "spine_01", "spine_02", "spine_03" }, WeakBone = "spine_01", Weak = new Vector3(0f, 0.05f, 0.2f),
            Legs = new[] { "r", "l" }.Select(s => new BodyLeg { Upper = "thigh_" + s, Lower = "calf_" + s, Foot = "foot_" + s, Knee = new Vector3(0f, 0f, 1f), Thick = 0.12f * thick }).ToArray(),
            Flesh = new[]
            {
                Of("thigh_l", "Head", 0.16f, core: true, beyond: 0.8f), Of("thigh_r", "Head", 0.16f, core: true, beyond: 0.8f), Part("neck_01", "Head", 0.13f, Spot.Head, beyond: 2.1f),
                Of("thigh_l", "calf_l", 0.1f), Of("thigh_r", "calf_r", 0.1f), Of("calf_l", "foot_l", 0.08f, Spot.Feet), Of("calf_r", "foot_r", 0.08f, Spot.Feet),
                Of("upperarm_l", "lowerarm_l", 0.08f), Of("upperarm_r", "lowerarm_r", 0.08f), Of("lowerarm_l", "hand_l", 0.07f), Of("lowerarm_r", "hand_r", 0.07f)
            }
        };
        return p;
    }

    // ---------- a man, twice as tall as the hero ----------

    static Plan Man()
    {
        Plan p = Manlike("TrialHuman", "Trial: human", 1f);
        BodyType t = p.Type;
        (t.Size, t.Bulk, t.Pace, t.Turns, t.Front, t.Reach) = (2f, 1f, 4.6f, 1.2f, 0.85f, 1.1f);
        t.Grips = new[] { Hand("right", "hand_r"), Hand("left", "hand_l", true), Claw("heel_r", "foot_r", soleHeel, soleTip, 0.14f), Claw("shoulder", "spine_03", new Vector3(0.05f, 0f, 0.05f), new Vector3(0.36f, 0.12f, 0.1f), 0.2f) };
        t.Own = new Moveset
        {
            Moves = new[]
            {
                Does("Kick", Swing.Thrust, 0.6f, 20f, 1.6f, cuts: "heel_r"), Does("HeelSpin", Swing.Spin, 0.8f, 26f, 1.4f, true, cuts: "heel_r"), Does("Shoulder", Swing.Thrust, 0.9f, 30f, 0f, true, art: Unblessed.Art.Charge, cuts: "shoulder")
            },
            Calm = new[] { "Kick", "Kick HeelSpin:q", "Shoulder", "HeelSpin:h", "Shoulder Kick:q" },
            Furious = new[] { "Kick HeelSpin:q Kick:l", "Shoulder HeelSpin:q", "HeelSpin Kick:q Shoulder:h" }
        };
        p.Moves = (plan, w) =>
        {
            w.Base = "pelvis @ 0 -.05 0; pelvis 0 8 0; spine_01 8 -4 0; Head 0 -4 0; foot_r @ .06 0 -.12; foot_l @ -.05 0 .14; hand_r = .3 1.06 .28 > .1 .35 1; hand_l = -.24 1.18 .32 > 0 .5 1";
            Upright(plan, w);
            // The knee comes up first, then the sole goes straight ahead, right through whoever stands there.
            plan.Blow(w, "Kick", 0.5f, 0.66f, 0.8f, 1.5f, (0f, ""),
                (0.5f, "pelvis @ -.05 -.05 -.05; pelvis -4 14 0; spine_01 12 0 0; foot_r = .12 .62 .34; foot_r 20 0 0; hand_r = .36 1.05 .12 > .1 .5 1; hand_l = -.26 1.22 .3 > 0 .6 1"),
                (0.66f, "pelvis @ -.04 -.04 .03; pelvis -18 6 0; spine_01 -2 0 0; Head 16 0 0; foot_r = .08 .92 .6; foot_r -50 0 0; hand_r = .5 1.02 -.05 > .3 .2 1; hand_l = -.34 1.2 .22 > 0 .6 1"),
                (0.8f, "pelvis @ -.03 -.06 .14; pelvis -28 0 0; spine_01 -6 0 0; Head 28 0 0; foot_r = .05 .98 .97; foot_r -72 0 0; hand_r = .56 .95 -.16 > .4 0 1; hand_l = -.42 1.12 .1 > -.2 .5 1"),
                (1.05f, "pelvis @ -.02 -.1 .08; pelvis 2 8 0; foot_r = .12 .45 .42; foot_r 0 0 0"), (1.5f, ""));
            // Once around on the left foot, the right heel far out.
            static string Round(float far, float up) => $"pelvis @ -.04 {N(-0.08f + 0.03f * up)} 0; pelvis {N(4f)} {N(far - 96f)} {N(34f * up)}; spine_01 6 0 {N(10f * up)}; Head 0 {N(38f * up)} -14; foot_l @ .06 0 0; " +
                $"foot_l 0 {N(far - 200f)} 0; foot_r = {N(0.98f * Mathf.Sin(far * Mathx.Rad))} {N(0.35f + 0.72f * up)} {N(0.98f * Mathf.Cos(far * Mathx.Rad))}; foot_r 0 {N(far - 96f)} {N(-80f * up)}; arms {N(far - 96f)}; hand_r = .34 1.05 .2 > .2 .3 1; hand_l = -.34 1.12 .14 > -.2 .4 1";
            plan.Blow(w, "HeelSpin", 0.5f, 0.72f, 1.06f, 1.9f, (0f, ""), (0.5f, "pelvis @ 0 -.2 0; pelvis 6 -42 0; spine_01 12 -14 0; Head 0 44 0; hand_r = .05 1.02 .42 > -.6 .3 1; hand_l = -.5 1.05 -.02 > -.6 .3 -.4; foot_r @ .1 0 -.1"),
                (0.72f, Round(185f, 0.75f)), (0.84f, Round(275f, 1f)), (0.95f, Round(355f, 1f)), (1.06f, Round(425f, 0.7f)),
                (1.3f, "pelvis @ 0 -.2 0; pelvis 6 392 0; spine_01 14 10 0; Head 0 -20 0; arms 360; hand_r = .5 .9 -.05 > .5 0 .6; hand_l = -.2 1.05 .38 > .2 .4 1; foot_r @ .14 0 -.05; foot_l 0 360 0; foot_r 0 360 0"), (1.9f, "pelvis 0 368 0; arms 360; foot_l 0 360 0; foot_r 0 360 0"));
            // Low, the left shoulder ahead, and through.
            const string rams = "spine_01 24 26 0; spine_02 10 18 0; Head -14 -40 0; hand_l = -.12 .98 .3 > .6 .5 .6; hand_r = .34 .92 -.12 > .1 -.3 1; ";
            plan.Blow(w, "Shoulder", 0.6f, 0.85f, 1.55f, 2.4f, (0f, ""), (0.6f, "pelvis @ 0 -.28 -.14; pelvis 14 20 0; spine_01 26 22 0; spine_02 10 14 0; Head -22 -36 0; hand_l = -.2 .86 .22 > .6 .4 .6; hand_r = .4 .78 -.2 > .1 -.3 1; foot_r @ .05 0 -.36; foot_l @ -.05 0 .16"),
                (0.85f, rams + "pelvis @ 0 -.2 .08; pelvis 24 16 0; foot_r @ 0 .05 -.5; foot_l @ 0 .12 .34"), (1.03f, rams + "pelvis @ 0 -.16 .08; pelvis 26 8 0; foot_r @ 0 .24 .1; foot_l @ 0 0 -.1"),
                (1.2f, rams + "pelvis @ 0 -.2 .08; pelvis 26 14 0; foot_r @ 0 .06 .42; foot_l @ 0 .06 -.5"), (1.38f, rams + "pelvis @ 0 -.16 .08; pelvis 26 18 0; foot_r @ 0 0 -.08; foot_l @ 0 .24 .1"),
                (1.55f, rams + "pelvis @ 0 -.2 .08; pelvis 26 16 0; foot_r @ 0 .06 -.5; foot_l @ 0 .05 .42"), (1.85f, "pelvis @ 0 -.22 -.06; pelvis -4 10 0; spine_01 10 6 0; hand_r = .5 1 .1 > .3 .2 1; hand_l = -.44 1.05 .2 > -.2 .3 1; foot_l @ -.06 0 .34; foot_r @ .06 0 -.2"), (2.4f, ""));
        };
        return p;
    }

    // ---------- a mountain on two legs ----------

    static Plan Giant()
    {
        Plan p = Manlike("TrialGiant", "Trial: giant", 1.75f);
        BodyType t = p.Type;
        (t.Size, t.Tall, t.Wide, t.Bulk, t.Pace, t.Turns, t.Front, t.Reach, t.Arms) = (5f, 1.74f, 0.42f, 1.8f, 4f, 0.55f, 0.9f, 1.2f, 1.25f);
        t.Grips = new[]
        {
            Hand("right", "hand_r"), Hand("left", "hand_l", true), Claw("fist_r", "hand_r", fistHeel, fistTip, 0.16f), Claw("fist_l", "hand_l", fistHeel, fistTip, 0.16f),
            Claw("sole_r", "foot_r", new Vector3(0f, -0.03f, -0.12f), new Vector3(0f, -0.07f, 0.24f), 0.17f), Claw("belly", "spine_01", new Vector3(0f, -0.1f, 0.2f), new Vector3(0f, 0.55f, 0.24f), 0.36f)
        };
        t.Own = new Moveset
        {
            Moves = new[]
            {
                Does("Stamp", Swing.Overhead, 1.2f, 36f, 0.6f, true, 4.5f, cuts: "sole_r"), Does("Hammer", Swing.Overhead, 1.4f, 44f, 0.8f, true, 4f, cuts: "fist_r+fist_l"), Does("Topple", Swing.Overhead, 2.6f, 60f, 1f, true, 7f, cuts: "belly")
            },
            Calm = new[] { "Stamp", "Hammer", "Topple", "Stamp Hammer:h", "Stamp Topple:h" },
            Furious = new[] { "Stamp Stamp:q Hammer", "Hammer Topple:h", "Stamp:q Hammer:q Topple:l" }
        };
        p.Moves = (plan, w) =>
        {
            w.Base = "pelvis @ 0 -.05 0; spine_01 10 0 0; spine_02 4 0 0; Head -8 0 0; foot_r @ .07 0 -.05; foot_l @ -.07 0 .08; hand_r = .58 .82 .18 > .15 .1 1; hand_l = -.58 .82 .2 > -.1 .1 1";
            plan.Move(w, "Idle", 4.6f, true, new[] { (0f, ""), (1.6f, "pelvis @ .02 -.06 0; pelvis 0 0 2; spine_02 0 0 -2; spine_03 -3 0 0; hand_r = .6 .85 .17 > .15 .1 1; hand_l = -.6 .85 .19 > -.1 .1 1"), (3.1f, "pelvis @ -.025 -.07 0; pelvis 0 0 -2; spine_02 6 0 2; Head -6 8 0; hand_* = .57 .79 .2 > .1 .05 1") });
            // The whole weight goes over onto each foot before the other can leave the ground.
            plan.Move(w, "Walk", 1.9f, true, Steps(twoFeet, new[] { 0f, 0.5f }, 0.64f, 0.5f, 0.13f, 1.9f, 8, t =>
                $"pelvis @ {N(0.09f * Wave(t, 0.07f))} {N(-0.08f - 0.035f * Mathf.Cos(2f * (t - 0.06f) * Mathf.Tau))} 0; pelvis 0 {N(-9f * Mathf.Cos(t * Mathf.Tau))} {N(5f * Wave(t, 0.07f))}; spine_01 10 0 {N(-4f * Wave(t, 0.05f))}; spine_02 5 {N(13f * Mathf.Cos((t - 0.05f) * Mathf.Tau))} {N(-4f * Wave(t))}; " +
                $"hand_r = .58 {N(0.82f + 0.04f * Wave(t, 0.3f))} {N(0.16f + 0.2f * Wave(t, 0.8f))} > .15 -.05 1; hand_l = -.58 {N(0.82f + 0.04f * Wave(t, 0.8f))} {N(0.16f + 0.2f * Wave(t, 0.3f))} > -.1 -.05 1"));
            plan.Move(w, "Run", 1.25f, true, Steps(twoFeet, new[] { 0f, 0.5f }, 0.5f, 0.66f, 0.2f, 1.25f, 8, t =>
                $"pelvis @ {N(0.07f * Wave(t, 0.05f))} {N(-0.1f - 0.05f * Mathf.Cos(2f * (t - 0.08f) * Mathf.Tau))} 0; pelvis 8 {N(-12f * Mathf.Cos(t * Mathf.Tau))} {N(5f * Wave(t, 0.05f))}; spine_01 16 0 {N(-4f * Wave(t, 0.05f))}; spine_02 6 {N(18f * Mathf.Cos((t - 0.05f) * Mathf.Tau))} 0; Head -20 0 0; " +
                $"hand_r = .56 {N(0.88f + 0.08f * Wave(t, 0.3f))} {N(0.24f + 0.32f * Wave(t, 0.8f))} > .1 .1 1; hand_l = -.56 {N(0.88f + 0.08f * Wave(t, 0.8f))} {N(0.24f + 0.32f * Wave(t, 0.3f))} > -.1 .1 1"));
            plan.Threatens(w, new[]
            {
                (0f, ""), (0.7f, "pelvis @ 0 -.2 0; spine_01 26 0 0; spine_02 14 0 0; Head -4 0 0; hand_* = .4 .56 .5 > -.3 0 1"),
                (1.3f, "pelvis @ 0 -.03 -.03; spine_01 -10 0 0; spine_02 -8 0 0; spine_03 -8 0 0; Head -12 0 0; hand_* = .92 1.55 -.08 > .2 .8 .5"), (2f, "pelvis @ 0 -.05 -.03; spine_01 -8 0 0; spine_02 -8 0 0; spine_03 -6 0 0; Head -8 10 0; hand_* = .92 1.48 -.06 > .2 .8 .5"), (2.6f, "")
            });
            plan.Move(w, "Stun", 1.1f, false, new[]
            {
                (0f, ""), (0.35f, "pelvis @ .06 -.12 -.05; pelvis 0 0 5; spine_01 -4 0 8; Head 14 0 6; hand_* = .72 .9 .1 > .3 0 1"),
                (0.75f, "pelvis @ .02 -.36 0; pelvis 14 0 3; spine_01 24 0 0; Head 24 0 0; hand_r = .42 .3 .55 > .2 0 1; hand_l = -.6 .5 .3 > -.1 0 1; foot_r @ .05 .04 -.4; foot_l @ -.08 0 .16"),
                (1.1f, "pelvis @ .02 -.42 0; pelvis 18 0 4; spine_01 32 0 2; spine_02 10 0 0; Head 34 0 6; hand_r = .4 .17 .62 > .2 0 1; hand_l = -.5 .4 .4 > -.1 0 1; foot_r @ .05 .06 -.44; foot_r 40 0 0; foot_l @ -.08 0 .16")
            });
            const string prone = "pelvis 85 0 0; spine_01 2 0 0; spine_02 0 0 0; foot_* = .22 .14 .0; foot_* 75 0 0; ";
            plan.Move(w, "Fall", 2.1f, false, new[]
            {
                (0f, ""), (0.5f, "pelvis @ 0 -.05 -.12; spine_01 -16 0 0; Head -20 0 0; hand_* = .85 1.2 .05 > .2 .4 1"), (1.05f, "pelvis @ 0 -.36 .05; pelvis 18 0 0; spine_01 20 0 0; Head 24 0 0; hand_* = .62 .6 .5 > .3 -.1 1; foot_* @ .05 .05 -.35; foot_* 45 0 0"),
                (1.5f, prone + "pelvis @ 0 -.58 .62; Head -10 20 0; hand_r = .7 .14 1.5 > -1 0 .3; hand_l = -.7 .14 1.3 > 1 0 .3"), (2.1f, prone + "pelvis @ 0 -.6 .64; Head -4 46 0; hand_r = .72 .12 1.48 > -1 0 .3; hand_l = -.72 .12 1.26 > 1 0 .3")
            });
            plan.Leaps(w, new[]
            {
                (0f, ""), (0.6f, "pelvis @ 0 -.3 -.06; spine_01 32 0 0; hand_* = .66 .6 -.2 > .1 -.4 1"), (0.8f, "pelvis @ 0 .03 .06; spine_01 -8 0 0; hand_* = .55 1.9 .2 > .2 .5 -1; foot_* @ 0 0 -.05; foot_* 30 0 0"),
                (1.1f, "pelvis @ 0 .02 0; spine_01 -14 0 0; hand_* = .4 2 -.05 > .1 .3 -1; foot_r @ 0 .24 -.2; foot_l @ 0 .3 .1"), (1.45f, "pelvis @ 0 -.05 0; spine_01 20 0 0; hand_* = .36 1.5 .6 > .1 .6 1; foot_* @ .08 0 .05"),
                (1.6f, "pelvis @ 0 -.3 0; spine_01 46 0 0; hand_* = .3 .3 .82 > .1 .8 .5; foot_* @ .1 0 .05"), (2.6f, "")
            });
            // The knee up to the belly, a moment on one leg, and down with all of it.
            plan.Blow(w, "Stamp", 0.95f, 1.28f, 1.42f, 2.6f, (0f, ""), (0.4f, "pelvis @ -.12 -.1 0; pelvis 0 0 5; spine_01 12 0 -4; hand_* = .66 .8 .1 > .2 0 1"),
                (0.95f, "pelvis @ -.17 -.02 -.06; pelvis -10 0 8; spine_01 0 0 4; spine_02 0 0 4; Head 14 0 -10; foot_r = .27 .62 .46; foot_r -8 0 0; hand_r = .95 1.18 .1 > .3 .2 1; hand_l = -.88 1.05 -.05 > -.3 .2 1"),
                (1.22f, "pelvis @ -.13 0 0; pelvis -8 0 7; spine_01 2 0 4; Head 16 0 -8; foot_r = .27 .74 .56; foot_r -14 0 0; hand_r = .95 1.3 .08 > .3 .3 1; hand_l = -.9 1.1 -.05 > -.3 .3 1"),
                (1.36f, "pelvis @ .02 -.16 .16; pelvis 6 0 -4; spine_01 26 0 -4; Head -6 0 0; foot_r @ .07 0 .46; hand_* = .74 .62 .2 > .3 -.1 1"), (1.65f, "pelvis @ .02 -.2 .15; pelvis 6 0 -4; spine_01 30 0 -4; Head -6 0 0; foot_r @ .07 0 .46; hand_* = .7 .56 .24 > .3 -.1 1"), (2.6f, ""));
            // Both fists over his head, and all the way down to the ground.
            plan.Blow(w, "Hammer", 1.05f, 1.42f, 1.6f, 3f, (0f, ""), (0.45f, "pelvis @ 0 -.16 0; spine_01 24 0 0; hand_* = .16 .7 .55 > 0 1 .3"),
                (1.05f, "pelvis @ 0 0 -.06; pelvis -6 0 0; spine_01 -14 0 0; spine_02 -10 0 0; Head 6 0 0; hand_* = .13 1.92 -.18 > 0 .2 -1"), (1.36f, "pelvis @ 0 .01 0; pelvis -4 0 0; spine_01 -16 0 0; spine_02 -12 0 0; Head 10 0 0; hand_* = .12 1.98 -.2 > 0 .2 -1"),
                (1.54f, "pelvis @ 0 -.27 .06; pelvis 16 0 0; spine_01 40 0 0; spine_02 18 0 0; Head -34 0 0; hand_* = .12 .2 .98 > 0 1 .4"), (1.9f, "pelvis @ 0 -.29 .06; pelvis 17 0 0; spine_01 42 0 0; spine_02 18 0 0; Head -34 0 0; hand_* = .12 .17 .97 > 0 1 .4"),
                (2.4f, "pelvis @ 0 -.16 .02; pelvis 4 0 0; spine_01 22 0 0; hand_* = .46 .56 .5 > .1 .2 1"), (3f, ""));
            // Up on his toes, arms wide, and he lets himself go. For a while he lies there.
            plan.Blow(w, "Topple", 1.2f, 1.62f, 1.86f, 4.8f, (0f, ""), (0.5f, "pelvis @ 0 -.18 -.05; spine_01 20 0 0; hand_* = .6 .62 -.05 > .2 -.2 1"),
                (1.2f, "pelvis @ 0 .05 -.05; pelvis -8 0 0; spine_01 -12 0 0; spine_02 -10 0 0; Head 16 0 0; foot_* @ .05 .07 -.04; foot_* 32 0 0; hand_* = .98 1.52 -.15 > .1 .6 1"),
                (1.6f, "pelvis @ 0 -.02 .24; pelvis 32 0 0; spine_01 -8 0 0; spine_02 -8 0 0; Head -12 0 0; foot_* @ .05 .08 -.05; foot_* 48 0 0; hand_* = 1 1.4 .45 > .1 .6 1"),
                (1.84f, prone + "pelvis @ 0 -.56 .66; Head -34 0 0; hand_* = .86 .18 1.34 > -.3 .1 1"), (2.7f, prone + "pelvis @ 0 -.58 .66; Head -26 12 0; hand_* = .84 .15 1.3 > -.3 .1 1"),
                (3.5f, "pelvis @ 0 -.44 .32; pelvis 50 0 0; spine_01 4 0 0; Head -30 0 0; foot_* = .22 .12 .05; foot_* 45 0 0; hand_* = .44 .15 .95 > -.3 .1 1"), (4.1f, "pelvis @ 0 -.3 .1; pelvis 16 0 0; spine_01 26 0 0; hand_* = .5 .45 .5 > 0 .1 1; foot_* @ .06 0 0"), (4.8f, ""));
        };
        return p;
    }

    // ---------- six arms, and none that only hangs there ----------

    /// The end of an arm: where, and where what it holds points. Said for the right one, mirrored for a left one.
    static string Holds(string bone, float x, float y, float z, float px, float py, float pz)
    {
        float m = bone.EndsWith("_l") ? -1f : 1f;
        return $"; {bone} = {N(x * m)} {N(y)} {N(z)} > {N(px * m)} {N(py)} {N(pz)}";
    }

    /// Where the first pair of arms goes, the others go as well, one below the other.
    static string Fan(string pose)
    {
        string more = "";
        foreach (string part in pose.Split(';', StringSplitOptions.TrimEntries))
        {
            string[] words = part.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length < 9 || !words[0].StartsWith("hand_") || words[1] != "=") continue;
            float x = PoseWriter.Number(words[2]), y = PoseWriter.Number(words[3]), z = PoseWriter.Number(words[4]);
            string points = string.Join(' ', words[6..9]);
            more += $"; mid_{words[0]} = {N(x * 1.25f)} {N(Mathf.Max(0.1f, y - 0.2f))} {N(z * 0.9f)} > {points}; low_{words[0]} = {N(x * 1.05f)} {N(Mathf.Max(0.08f, y - 0.42f))} {N(z * 0.85f + 0.04f)} > {points}";
        }
        return pose + more;
    }

    static Plan Arms()
    {
        Plan p = Manlike("TrialArms", "Trial: many arms", 1.05f);
        p.Limb("mid_upperarm_*", "mid_lowerarm_*", "mid_hand_*", 0.5f, -0.6f, -0.6f);
        p.Limb("low_upperarm_*", "low_lowerarm_*", "low_hand_*", 0.7f, -0.3f, -0.7f);
        BodyType t = p.Type;
        (t.Size, t.Tall, t.Bulk, t.Pace, t.Front, t.Reach) = (3.4f, 1.95f, 1.3f, 4f, 0.9f, 1.35f);
        string[] arms = { "hand_r", "hand_l", "mid_hand_r", "mid_hand_l", "low_hand_r", "low_hand_l" }, names = { "right", "left", "mid_right", "mid_left", "low_right", "low_left" };
        t.Grips = arms.Select((bone, i) => Hand(names[i], bone, next: i)).ToArray();
        t.Flesh = t.Flesh.Concat(new[] { "mid_", "low_" }.SelectMany(a => new[] { "r", "l" }.Select(s => Part(a + "upperarm_" + s, a + "lowerarm_" + s, 0.08f)))).ToArray();
        string everyone = string.Join('+', names);
        t.Own = new Moveset
        {
            Moves = new[]
            {
                Does("Mill", Swing.Side, 1.3f, 16f, 2.6f, cuts: names), Does("Cascade", Swing.Overhead, 1.2f, 24f, 2.2f, true, cuts: new[] { "right+left", "mid_right+mid_left", "low_right+low_left" }),
                Does("Embrace", Swing.Side, 1.3f, 40f, 1.6f, true, cuts: everyone), Does("Whirl", Swing.Spin, 1.2f, 26f, 1f, cuts: everyone)
            },
            Calm = new[] { "Mill", "Cascade", "Embrace:h", "Whirl", "Cascade Whirl:q" },
            Furious = new[] { "Mill Embrace:h", "Cascade Whirl:q Embrace", "Whirl Mill:q", "Embrace Cascade:l" }
        };
        p.Moves = (plan, w) =>
        {
            const string trunk = "pelvis @ 0 -.05 0; spine_01 6 0 0; Head 0 0 0; foot_r @ .06 0 -.08; foot_l @ -.06 0 .1";
            // Fanned out, each a little by itself: how far each has got is up to when it is asked.
            string Fanned(Func<int, float> way)
            {
                string all = "";
                for (int i = 0; i < 6; i++)
                {
                    float a = way(i);
                    all += i < 2 ? Holds(arms[i], 0.5f + 0.02f * a, 1.7f + 0.05f * a, 0.14f + 0.03f * a, 0.35f, 1f, 0.35f + 0.1f * a)
                        : i < 4 ? Holds(arms[i], 0.66f, 1.2f + 0.05f * a, 0.16f + 0.05f * a, 0.8f, 0.2f + 0.15f * a, 0.7f) : Holds(arms[i], 0.42f, 0.88f + 0.04f * a, 0.3f + 0.05f * a, 0.2f, 0.05f, 1f);
                }
                return all;
            }
            w.Base = trunk + Fanned(_ => 0f);
            plan.Move(w, "Idle", 3.6f, true, new[] { (0f, Fanned(i => Wave(0f, i * 0.17f))), (0.9f, "pelvis @ 0 -.06 0; spine_02 2 0 0" + Fanned(i => Wave(0.25f, i * 0.17f))), (1.8f, "pelvis @ .01 -.065 0; spine_02 3 0 0" + Fanned(i => Wave(0.5f, i * 0.17f))), (2.7f, "pelvis @ 0 -.055 0; spine_02 1 0 0" + Fanned(i => Wave(0.75f, i * 0.17f))) });
            plan.Move(w, "Walk", 1.15f, true, Steps(twoFeet, new[] { 0f, 0.5f }, 0.6f, 0.62f, 0.12f, 1.15f, 8, t =>
                $"pelvis @ {N(0.03f * Wave(t, -0.05f))} {N(-0.07f - 0.025f * Mathf.Cos(2f * t * Mathf.Tau))} 0; pelvis 0 {N(-7f * Mathf.Cos(t * Mathf.Tau))} 0; spine_02 0 {N(8f * Mathf.Cos(t * Mathf.Tau))} 0" + Fanned(i => 1.6f * Wave(t, i * 0.17f + 0.5f * (i % 2)))));
            plan.Move(w, "Run", 0.78f, true, Steps(twoFeet, new[] { 0f, 0.5f }, 0.38f, 0.8f, 0.3f, 0.78f, 8, t =>
                $"pelvis @ 0 {N(-0.09f - 0.04f * Mathf.Cos(2f * (t - 0.1f) * Mathf.Tau))} 0; pelvis 10 {N(-10f * Mathf.Cos(t * Mathf.Tau))} 0; spine_02 10 {N(12f * Mathf.Cos(t * Mathf.Tau))} 0; Head -16 0 0" + Fanned(i => 2.4f * Wave(t, i * 0.17f + 0.5f * (i % 2)))));
            Upright(plan, w, all: Fan);

            // One after the other, from the first pair down to the last. While one comes through, the next is drawn already.
            string Drawn(int i) => i < 2 ? Holds(arms[i], 0.48f, 1.8f, -0.12f, 0.2f, 0.6f, -1f) : i < 4 ? Holds(arms[i], 0.74f, 1.18f, -0.2f, 0.9f, 0.3f, -0.5f) : Holds(arms[i], 0.55f, 0.62f, -0.24f, 0.8f, -0.1f, -0.5f);
            string Through(int i) => i < 2 ? Holds(arms[i], -0.1f, 0.68f, 0.82f, -0.3f, -0.5f, 1f) : i < 4 ? Holds(arms[i], -0.14f, 0.6f, 0.72f, -0.9f, -0.2f, 0.7f) : Holds(arms[i], -0.02f, 0.5f, 0.68f, -0.5f, 0.05f, 1f);
            const float first = 0.9f, apart = 0.3f;
            var mill = new System.Collections.Generic.List<(float, string)> { (0f, ""), (0.6f, "pelvis @ 0 -.12 -.05; pelvis 0 18 0; spine_02 0 12 0; Head 0 -22 0" + Drawn(0) + Drawn(1)) };
            var marks = new System.Collections.Generic.List<(string, float)> { ("raised", 0.6f) };
            for (int i = 0; i < 6; i++)
            {
                float side = i % 2 == 0 ? -1f : 1f, at = first + i * apart;
                mill.Add((at, $"pelvis @ 0 -.28 {N(0.05f + 0.01f * i)}; pelvis 12 {N(14f * side)} 0; spine_01 20 {N(6f * side)} 0; spine_02 10 {N(6f * side)} 0; Head -26 {N(-18f * side)} 0" + Through(i) + (i < 5 ? Drawn(i + 1) : "") + (i < 4 ? Drawn(i + 2) : "")));
                marks.Add((i == 0 ? "hit_from" : "hit_from " + (i + 1), at - 0.17f));
                marks.Add((i == 0 ? "hit_to" : "hit_to " + (i + 1), at));
            }
            mill.Add((3.2f, ""));
            plan.Move(w, "Mill", 3.2f, false, mill.ToArray(), marks.ToArray());

            // In pairs: down from above, together from the sides, and the last two straight ahead.
            string Pair(int i, float x, float y, float z, float px, float py, float pz) => Holds(arms[i], x, y, z, px, py, pz) + Holds(arms[i + 1], x, y, z, px, py, pz);
            string open = Pair(2, 0.76f, 1.2f, -0.2f, 1f, 0.3f, -0.4f), back = Pair(4, 0.42f, 0.86f, -0.3f, 0.05f, -0.1f, 1f);
            plan.Move(w, "Cascade", 3f, false, new[]
            {
                (0f, ""), (0.75f, "pelvis @ 0 -.04 -.06; pelvis -6 0 0; spine_01 -6 0 0; spine_02 -6 0 0; Head 8 0 0" + Pair(0, 0.3f, 2.05f, -0.12f, 0.1f, 0.4f, -1f) + open + back),
                (1.12f, "pelvis @ 0 -.26 .02; pelvis 12 0 0; spine_01 22 0 0; spine_02 14 0 0; Head -34 0 0" + Pair(0, 0.14f, 0.7f, 0.86f, -0.05f, -0.4f, 1f) + Pair(2, 0.78f, 0.9f, 0f, 1f, 0f, 0f) + back),
                (1.5f, "pelvis @ 0 -.32 .06; pelvis 12 0 0; spine_01 22 0 0; spine_02 10 0 0; Head -32 0 0" + Pair(0, 0.55f, 1.2f, 0.4f, 0.6f, 0.8f, 0.6f) + Pair(2, 0.02f, 0.58f, 0.74f, -0.8f, -0.2f, 1f) + Pair(4, 0.44f, 0.6f, -0.24f, 0f, -0.15f, 1f)),
                (1.86f, "pelvis @ 0 -.36 .16; pelvis 16 0 0; spine_01 18 0 0; spine_02 8 0 0; Head -32 0 0; foot_l @ -.06 0 .4; foot_r @ .06 0 -.26" + Pair(0, 0.62f, 1.3f, 0.2f, 0.7f, 1f, 0.2f) + Pair(2, 0.7f, 0.8f, 0.3f, 1f, 0.1f, 0.5f) + Pair(4, 0.13f, 0.52f, 0.86f, 0f, -0.2f, 1f)),
                (2.35f, "pelvis @ 0 -.16 .05; spine_01 12 0 0; foot_l @ -.06 0 .2"), (3f, "")
            }, ("raised", 0.75f), ("hit_from", 0.95f), ("hit_to", 1.12f), ("hit_from 2", 1.3f), ("hit_to 2", 1.5f), ("hit_from 3", 1.68f), ("hit_to 3", 1.86f));

            // Wide open first, and then all of them close around whoever stands there.
            plan.Blow(w, "Embrace", 0.85f, 1.18f, 1.42f, 2.7f, (0f, ""),
                (0.85f, "pelvis @ 0 -.1 -.08; pelvis -4 0 0; spine_01 -4 0 0; spine_03 -10 0 0; Head 12 0 0" + Pair(0, 0.72f, 1.78f, -0.22f, 0.9f, 0.5f, -0.4f) + Pair(2, 0.78f, 1.3f, -0.26f, 1f, 0f, -0.4f) + Pair(4, 0.72f, 0.88f, -0.24f, 1f, -0.4f, -0.3f)),
                (1.2f, "pelvis @ 0 -.28 .06; pelvis 10 0 0; spine_01 18 0 0; spine_02 8 0 0; Head -26 0 0" + Pair(0, 0.72f, 1f, 0.5f, 1f, -0.3f, 0.6f) + Pair(2, 0.76f, 0.75f, 0.35f, 1f, -0.2f, 0.6f) + Pair(4, 0.66f, 0.5f, 0.3f, 1f, -0.1f, 0.6f)),
                (1.42f, "pelvis @ 0 -.34 .12; pelvis 14 0 0; spine_01 24 0 0; spine_02 12 0 0; Head -36 0 0" + Pair(0, 0.1f, 0.78f, 0.88f, -0.9f, -0.35f, 0.8f) + Pair(2, 0.08f, 0.58f, 0.78f, -1f, -0.2f, 0.7f) + Pair(4, 0.06f, 0.38f, 0.66f, -1f, 0f, 0.7f)),
                (1.75f, "pelvis @ 0 -.34 .12; pelvis 14 0 0; spine_01 26 0 0; spine_02 12 0 0; Head -36 0 0" + Pair(0, 0.04f, 0.76f, 0.86f, -1f, -0.3f, 0.6f) + Pair(2, 0.02f, 0.56f, 0.76f, -1f, -0.15f, 0.5f) + Pair(4, 0.02f, 0.36f, 0.64f, -1f, 0f, 0.5f)), (2.7f, ""));

            // All out, and once around.
            string outward = Pair(0, 0.8f, 0.98f, 0.04f, 1f, -0.5f, 0.1f)[2..] + Pair(2, 0.8f, 0.76f, -0.06f, 1f, -0.35f, -0.3f) + Pair(4, 0.7f, 0.5f, 0.14f, 1f, -0.1f, 0.5f) + "; ";
            plan.Blow(w, "Whirl", 0.65f, 0.88f, 1.55f, 2.5f, (0f, ""),
                (0.65f, "pelvis @ 0 -.2 0; pelvis 0 -40 0; spine_02 0 -20 0; Head 0 40 0; arms -50" + Pair(0, 0.5f, 1.2f, 0.4f, 0.3f, 0.3f, 1f) + Pair(2, 0.6f, 0.95f, 0.3f, 0.6f, 0f, 1f) + Pair(4, 0.5f, 0.7f, 0.3f, 0.6f, 0f, 1f)),
                (0.88f, outward + "pelvis @ 0 -.3 0; pelvis 6 20 0; arms 20"), (1.1f, outward + "pelvis @ 0 -.32 0; pelvis 6 135 0; arms 135"), (1.32f, outward + "pelvis @ 0 -.32 0; pelvis 6 245 0; arms 245"), (1.55f, outward + "pelvis @ 0 -.3 0; pelvis 4 350 0; arms 350"),
                (1.9f, "pelvis @ 0 -.15 0; pelvis 0 372 0; spine_02 0 10 0; arms 370"), (2.5f, "pelvis 0 360 0; arms 360"));
        };
        return p;
    }
}
#endif
