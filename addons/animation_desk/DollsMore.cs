#if TOOLS
using System;
using System.Linq;
using Godot;

namespace Unblessed;

/// The jointed dolls on six legs, on none, or on their fists, and those that come in twos. See Tools/build_dolls.py for their bones.
static partial class TrialBodies
{
    // ---------- the trunk of a man on six legs ----------

    /// One foot on each side of the middle, and two on the other: every other one in this list steps at the same time.
    static readonly string[] sixFeet = { "front_r_foot", "front_l_foot", "mid_l_foot", "mid_r_foot", "hind_r_foot", "hind_l_foot" };

    static Plan SixLegs()
    {
        var p = new Plan { Name = "TrialLegs", Doll = true };
        foreach (string leg in new[] { "front", "mid", "hind" }) p.Limb(leg + "_*_upper", leg + "_*_lower", leg + "_*_foot", 0.35f, 1f, 0f);
        p.Limb("upperarm_*", "lowerarm_*", "hand_*", 0.5f, -0.4f, -0.8f);
        // Each leg ends in a spike, and cuts with its last half metre.
        BodyGrip Spike(string foot)
        {
            float m = foot.Contains("_l_") ? 1f : -1f, z = foot[0] == 'f' ? 0.2f : foot[0] == 'm' ? 0.03f : -0.22f;
            var way = new Vector3(0.32f * m, -1.17f, z);
            return Claw(foot[..^5], foot.Replace("foot", "lower"), way * 0.55f, way * 1.07f, 0.1f);
        }
        p.Type = new BodyType
        {
            Title = "Trial: six legs", Trial = true, Size = 3f, Tall = 1.85f, Wide = 0.36f, Bulk = 1.4f, Pace = 5f, Turns = 0.9f, Front = 1.5f, Reach = 1.75f,
            Spine = new[] { "spine_01", "spine_02", "spine_03" }, WeakBone = "spine_01", Weak = new Vector3(0f, 0.08f, 0.2f),
            Legs = sixFeet.Select(f => new BodyLeg { Upper = f.Replace("foot", "upper"), Lower = f.Replace("foot", "lower"), Foot = f, Knee = Vector3.Up, Thick = 0.09f }).ToArray(),
            Grips = new[] { Hand("right", "hand_r"), Hand("left", "hand_l", true) }.Concat(sixFeet.Select(Spike)).ToArray(),
            Flesh = new[]
            {
                Part("pelvis", "waist", 0.24f, core: true), Part("pelvis", "tail_1", 0.22f, core: true, beyond: 1.7f), Part("waist", "Head", 0.17f, core: true, beyond: 0.85f), Part("neck_01", "Head", 0.13f, Spot.Head, beyond: 2.1f),
                Part("upperarm_l", "lowerarm_l", 0.08f), Part("upperarm_r", "lowerarm_r", 0.08f), Part("lowerarm_l", "hand_l", 0.07f), Part("lowerarm_r", "hand_r", 0.07f)
            }.Concat(sixFeet.SelectMany(f => new[] { Part(f.Replace("foot", "upper"), f.Replace("foot", "lower"), 0.1f), Part(f.Replace("foot", "lower"), f, 0.09f, Spot.Feet) })).ToArray(),
            Own = new Moveset
            {
                Moves = new[]
                {
                    Does("Lances", Swing.Thrust, 1.2f, 18f, 1.8f, cuts: new[] { "front_r", "front_l", "mid_r", "mid_l" }), Does("Rear", Swing.Overhead, 1.4f, 40f, 1.4f, true, 4.2f, cuts: "front_r+front_l+mid_r+mid_l"),
                    Does("Scythe", Swing.Side, 1f, 28f, 1f, cuts: new[] { "front_r+mid_r", "front_l+mid_l" }), Does("Cage", Swing.Overhead, 1.6f, 38f, 6f, true, 3.4f, cuts: string.Join('+', sixFeet.Select(f => f[..^5]))),
                    Does("Behind", Swing.Thrust, 0.9f, 28f, 0f, bearing: 180f, cuts: new[] { "hind_r", "hind_l" })
                },
                Calm = new[] { "Lances", "Rear:h", "Scythe Lances:q", "Cage", "Behind Scythe:q" },
                Furious = new[] { "Lances Rear:h", "Scythe Lances:q Rear", "Cage Scythe:q Lances", "Behind Rear:q" }
            }
        };
        p.Moves = (plan, w) =>
        {
            w.Base = "pelvis @ 0 -.07 0; tail_1 -4 0 0; spine_01 6 0 0; hand_r = .4 1.08 .68 > .1 .1 1; hand_l = -.4 1.1 .66 > 0 .1 1; front_*_foot @ 0 0 0; mid_*_foot @ 0 0 0; hind_*_foot @ 0 0 0";
            plan.Move(w, "Idle", 3.8f, true, new[]
            {
                (0f, ""), (1f, "pelvis @ .02 -.1 0; pelvis 1 0 1; spine_02 2 3 0; tail_1 -1 3 0; front_r_foot @ 0 0 0"), (1.3f, "pelvis @ .03 -.1 0; pelvis 1 0 1; spine_02 2 4 0; tail_1 0 4 0; front_l_foot @ 0 .14 .06"),
                (1.6f, "pelvis @ .02 -.1 0; spine_02 2 2 0; tail_1 -1 2 0"), (2.8f, "pelvis @ -.02 -.06 0; pelvis -1 0 -1; spine_02 0 -4 0; Head 0 6 0; tail_1 -7 -4 0")
            });
            float[] falls = { 0f, 0.5f, 0f, 0.5f, 0f, 0.5f }; // three carry it while three are in the air
            plan.Move(w, "Walk", 1.1f, true, Steps(sixFeet, falls, 0.58f, 0.6f, 0.2f, 1.1f, 8, t =>
                $"pelvis @ {N(0.025f * Wave(t))} {N(-0.08f + 0.018f * Wave(2f * t, 0.1f))} 0; pelvis {N(1.5f * Wave(2f * t))} {N(3f * Wave(t, 0.1f))} {N(2.5f * Wave(t))}; spine_01 7 {N(-5f * Wave(t, 0.1f))} {N(-2f * Wave(t))}; tail_1 {N(-4f + 3f * Wave(2f * t, 0.3f))} {N(5f * Wave(t, 0.3f))} 0; " +
                $"hand_r = .4 1.06 {N(0.68f + 0.05f * Wave(t, 0.6f))} > .1 .05 1; hand_l = -.4 1.08 {N(0.66f + 0.05f * Wave(t, 0.1f))} > 0 .05 1"));
            plan.Move(w, "Run", 0.62f, true, Steps(sixFeet, falls, 0.46f, 0.8f, 0.26f, 0.62f, 8, t =>
                $"pelvis @ {N(0.02f * Wave(t))} {N(-0.14f + 0.025f * Wave(2f * t, 0.1f))} 0; pelvis {N(5f + 2f * Wave(2f * t))} {N(4f * Wave(t, 0.1f))} {N(3f * Wave(t))}; spine_01 20 {N(-6f * Wave(t, 0.1f))} {N(-3f * Wave(t))}; Head -18 0 0; tail_1 {N(-8f + 4f * Wave(2f * t, 0.3f))} {N(6f * Wave(t, 0.3f))} 0; hand_r = .5 .95 .5 > .2 -.1 1; hand_l = -.5 .97 .48 > -.1 -.1 1"));
            plan.Threatens(w, new[]
            {
                (0f, ""), (0.6f, "pelvis @ 0 -.24 -.1; pelvis 5 0 0; spine_01 20 0 0; hand_* = .3 .95 .85 > 0 -.3 1; tail_1 10 0 0"),
                (1.2f, "pelvis @ 0 -.02 -.16; pelvis -24 0 0; spine_01 -4 0 0; spine_03 -8 0 0; Head 14 0 0; hand_* = .66 1.75 .3 > .5 .8 .2; front_*_foot = .95 1.5 .85; front_*_foot -60 0 0; tail_1 -6 0 0"),
                (2f, "pelvis @ 0 -.04 -.16; pelvis -22 0 0; spine_01 -4 0 0; spine_03 -8 0 0; Head 12 8 0; hand_* = .68 1.7 .3 > .5 .8 .2; front_*_foot = 1.02 1.4 .9; front_*_foot -60 0 0; tail_1 -2 6 0"), (2.6f, "")
            });
            plan.Move(w, "Stun", 1.1f, false, new[]
            {
                (0f, ""), (0.35f, "pelvis @ .06 -.25 -.05; pelvis -3 0 8; spine_01 -8 0 6; hand_* = .55 1 .5 > .2 -.4 1; front_r_foot @ .12 .06 .1"),
                (0.75f, "pelvis @ .02 -.62 0; pelvis 4 0 5; spine_01 22 0 3; Head 24 0 0; hand_* = .45 .45 .8 > .2 -.3 1; front_*_foot @ .2 0 .12; mid_*_foot @ .24 0 0; hind_*_foot @ .2 0 -.12; tail_1 10 0 0"),
                (1.1f, "pelvis @ 0 -.69 0; pelvis 5 0 6; spine_01 30 0 3; spine_02 10 0 0; Head 30 0 8; hand_r = .42 .24 .85 > .2 -.1 1; hand_l = -.46 .3 .8 > 0 -.2 1; front_*_foot @ .2 0 .12; mid_*_foot @ .24 0 0; hind_*_foot @ .2 0 -.12; tail_1 6 0 0")
            });
            // Its legs fold in over it, as those of such creatures do.
            const string folds = "front_r_foot = .3 .75 .62; front_l_foot = -.22 .82 .6; mid_r_foot = .26 .85 .02; mid_l_foot = -.3 .78 .05; hind_r_foot = .24 .7 -.55; hind_l_foot = -.28 .8 -.5; front_*_foot 0 0 150; mid_*_foot 0 0 150; hind_*_foot 0 0 150; ";
            plan.Move(w, "Fall", 2f, false, new[]
            {
                (0f, ""), (0.35f, "pelvis @ 0 .02 -.1; pelvis -16 0 4; spine_01 -14 0 0; Head -20 0 0; hand_* = .7 1.5 .3 > .3 .6 1; front_*_foot = .9 1 .9"),
                (0.8f, "pelvis @ .03 -.5 0; pelvis 4 0 8; spine_01 20 0 0; Head 20 0 0; hand_* = .5 .6 .9 > .3 0 1; front_*_foot @ .3 0 .1; mid_*_foot @ .32 0 0; hind_*_foot @ .3 0 -.1; tail_1 8 0 0"),
                (1.3f, folds + "pelvis @ .04 -.76 0; pelvis 3 0 10; spine_01 52 0 6; spine_02 22 0 0; Head 0 20 0; hand_r = .5 .1 1.2 > .6 0 1; hand_l = -.45 .1 1.15 > 0 0 1; tail_1 4 0 0"),
                (2f, folds + "pelvis @ .04 -.78 0; pelvis 3 0 12; spine_01 56 0 6; spine_02 24 0 0; Head 4 30 0; hand_r = .5 .08 1.2 > .6 0 1; hand_l = -.45 .08 1.15 > 0 0 1; tail_1 2 0 0")
            });
            plan.Leaps(w, new[]
            {
                (0f, ""), (0.6f, "pelvis @ 0 -.5 -.08; pelvis 4 0 0; spine_01 26 0 0; hand_* = .5 .7 .3 > .1 -.4 1"), (0.8f, "pelvis @ 0 .1 .05; pelvis -14 0 0; spine_01 -6 0 0; hand_* = .5 1.8 .5 > .1 .9 -.2"),
                (1.1f, "pelvis @ 0 0 0; spine_01 -8 0 0; hand_* = .4 1.95 .3 > .1 .5 -1; front_*_foot @ .1 .5 .15; mid_*_foot @ .15 .45 0; hind_*_foot @ .1 .5 -.15"), (1.45f, "pelvis @ 0 0 0; pelvis 6 0 0; spine_01 16 0 0; hand_* = .4 1.5 .9 > .1 .2 1; front_*_foot @ -.05 .1 0; mid_*_foot @ -.05 .1 0; hind_*_foot @ -.05 .1 0"),
                (1.65f, "pelvis @ 0 -.5 0; spine_01 40 0 0; hand_* = .35 .6 1.05 > .1 -.4 1; front_*_foot @ .1 0 .05; mid_*_foot @ .12 0 0; hind_*_foot @ .1 0 -.05"), (2.6f, "")
            });

            // Four legs, one after the other, each drawn up high while the one before comes down.
            const string crouched = "pelvis @ 0 -.12 -.02; pelvis -5 0 0; spine_01 12 0 0; ";
            string Up(string leg, float m) => leg == "front" ? $"front_{(m > 0 ? "r" : "l")}_foot = {N(0.6f * m)} 1.5 1; front_{(m > 0 ? "r" : "l")}_foot -40 0 0; " : $"mid_{(m > 0 ? "r" : "l")}_foot = {N(0.95f * m)} 1.35 .55; mid_{(m > 0 ? "r" : "l")}_foot -30 0 0; ";
            string Stabs(string leg, float m) => leg == "front" ? $"front_{(m > 0 ? "r" : "l")}_foot = {N(0.1f * m)} .12 1.72; front_{(m > 0 ? "r" : "l")}_foot -40 0 0; " : $"mid_{(m > 0 ? "r" : "l")}_foot = {N(0.35f * m)} .1 1.42; mid_{(m > 0 ? "r" : "l")}_foot -30 0 0; ";
            string Back(string leg, float m) => leg == "front" ? $"front_{(m > 0 ? "r" : "l")}_foot @ 0 0 .12; " : "";
            plan.Move(w, "Lances", 3f, false, new[]
            {
                (0f, ""), (0.65f, crouched + "pelvis @ -.05 -.1 -.08; pelvis -7 6 -3; " + Up("front", 1f)), (0.98f, crouched + "pelvis @ .02 -.2 .08; pelvis 3 -4 2; " + Stabs("front", 1f) + Up("front", -1f)),
                (1.36f, crouched + "pelvis @ -.02 -.2 .08; pelvis 3 4 -2; " + Stabs("front", -1f) + Back("front", 1f) + Up("mid", 1f)), (1.74f, crouched + "pelvis @ .02 -.22 .1; pelvis 3 -8 2; " + Stabs("mid", 1f) + Back("front", -1f) + Up("mid", -1f)),
                (2.12f, crouched + "pelvis @ -.02 -.22 .1; pelvis 3 8 -2; " + Stabs("mid", -1f)), (2.45f, crouched + "pelvis @ 0 -.16 .03; mid_l_foot @ 0 .15 .2"), (3f, "")
            }, ("raised", 0.65f), ("hit_from", 0.8f), ("hit_to", 0.98f), ("hit_from 2", 1.18f), ("hit_to 2", 1.36f), ("hit_from 3", 1.56f), ("hit_to 3", 1.74f), ("hit_from 4", 1.94f), ("hit_to 4", 2.12f));
            // Up on its hind legs, four in the air, and all of them down at once.
            plan.Blow(w, "Rear", 0.95f, 1.3f, 1.48f, 2.7f, (0f, ""), (0.4f, "pelvis @ 0 -.28 -.12; pelvis 6 0 0; spine_01 20 0 0; hand_* = .45 .8 .6 > .1 -.3 1"),
                (0.95f, "pelvis @ 0 .1 -.36; pelvis -48 0 0; spine_01 12 0 0; Head 24 0 0; hand_* = .62 1.9 -.1 > .3 1 .2; front_*_foot = .5 2.1 1; front_*_foot -70 0 0; mid_*_foot = .95 1.5 .7; mid_*_foot -50 0 0; hind_*_foot @ .05 0 .12; tail_1 30 0 0"),
                (1.26f, "pelvis @ 0 .13 -.34; pelvis -52 0 0; spine_01 12 0 0; Head 26 0 0; hand_* = .64 1.95 -.15 > .3 1 .2; front_*_foot = .46 2.25 1.05; front_*_foot -70 0 0; mid_*_foot = .92 1.65 .75; mid_*_foot -50 0 0; hind_*_foot @ .05 0 .12; tail_1 34 0 0"),
                (1.44f, "pelvis @ 0 -.24 .1; pelvis 6 0 0; spine_01 26 0 0; Head -14 0 0; hand_* = .5 .85 .85 > .1 -.5 1; front_*_foot = .3 .08 1.68; mid_*_foot = .62 .08 1.2; tail_1 -14 0 0"),
                (1.75f, "pelvis @ 0 -.32 .08; pelvis 7 0 0; spine_01 30 0 0; Head -14 0 0; hand_* = .5 .78 .85 > .1 -.5 1; front_*_foot = .3 .08 1.68; mid_*_foot = .62 .08 1.2; tail_1 -10 0 0"), (2.2f, "pelvis @ 0 -.15 .03; spine_01 14 0 0; front_*_foot @ -.1 .2 .4; mid_*_foot @ 0 0 .2"), (2.7f, ""));
            // Low over the ground from the right, then from the left, two legs each time.
            static string Side(float m, float near, float up, float far, float farUp) => $"front_{(m > 0 ? "r" : "l")}_foot = {N(near * m)} {N(up)} {N(far)}; mid_{(m > 0 ? "r" : "l")}_foot = {N((near + 0.32f) * m)} {N(up)} {N(farUp)}; ";
            plan.Move(w, "Scythe", 2.4f, false, new[]
            {
                (0f, ""), (0.6f, "pelvis @ -.08 -.14 -.05; pelvis 0 16 -5; spine_01 8 14 0; Head 0 -24 0; " + Side(1f, 1.4f, 0.62f, 0.55f, 0.1f)), (0.78f, "pelvis @ -.04 -.22 0; pelvis 4 6 -2; spine_01 14 4 0; " + Side(1f, 1.2f, 0.18f, 1.15f, 0.7f)),
                (0.96f, "pelvis @ .02 -.24 .04; pelvis 4 -14 0; spine_01 14 -12 0; Head 0 16 0; " + Side(1f, -0.25f, 0.14f, 1.62f, 1.36f) + Side(-1f, 1.05f, 0.35f, 0.75f, 0.2f)),
                (1.32f, "pelvis @ .08 -.16 -.03; pelvis 0 -18 5; spine_01 8 -14 0; Head 0 24 0; " + Side(-1f, 1.4f, 0.62f, 0.55f, 0.1f)), (1.5f, "pelvis @ .04 -.22 0; pelvis 4 -6 2; spine_01 14 -4 0; " + Side(-1f, 1.2f, 0.18f, 1.15f, 0.7f)),
                (1.68f, "pelvis @ -.02 -.24 .04; pelvis 4 14 0; spine_01 14 12 0; Head 0 -16 0; " + Side(-1f, -0.25f, 0.14f, 1.62f, 1.36f)), (2f, "pelvis @ 0 -.14 0; pelvis 0 6 0; front_l_foot @ 0 .15 .3; mid_l_foot @ 0 .15 .3"), (2.4f, "")
            }, ("raised", 0.6f), ("hit_from", 0.74f), ("hit_to", 0.98f), ("hit_from 2", 1.46f), ("hit_to 2", 1.7f));
            // It throws itself over somebody, and all six come together under it.
            plan.Blow(w, "Cage", 0.75f, 1.12f, 1.4f, 2.9f, (0f, ""), (0.75f, "pelvis @ 0 -.5 -.12; pelvis -6 0 0; spine_01 26 0 0; Head -24 0 0; hand_* = .55 .8 .3 > .2 -.3 1"),
                (1.08f, "pelvis @ 0 .34 .05; pelvis 6 0 0; spine_01 10 0 0; Head -4 0 0; hand_* = .72 1.9 .5 > .5 .6 .5; front_*_foot = 1 1.25 1.15; mid_*_foot = 1.35 1.2 .1; hind_*_foot = 1 1.15 -.95; front_*_foot 0 0 40; mid_*_foot 0 0 40; hind_*_foot 0 0 40"),
                (1.36f, "pelvis @ 0 .16 .05; pelvis 4 0 0; spine_01 34 0 0; Head 6 0 0; hand_* = .55 1.1 .95 > .2 -.6 1; front_*_foot = .2 .08 .62; mid_*_foot = .24 .08 .1; hind_*_foot = .2 .08 -.42"),
                (1.8f, "pelvis @ 0 .1 .05; pelvis 4 0 0; spine_01 38 0 0; Head 8 0 0; hand_* = .55 1 .95 > .2 -.6 1; front_*_foot = .2 .08 .62; mid_*_foot = .24 .08 .1; hind_*_foot = .2 .08 -.42"), (2.35f, "pelvis @ 0 -.05 0; spine_01 14 0 0; front_*_foot @ -.2 .1 -.05; mid_*_foot @ 0 0 0; hind_*_foot @ -.2 .1 .05"), (2.9f, ""));
            // Whoever stands behind it is not safe either.
            plan.Move(w, "Behind", 2f, false, new[]
            {
                (0f, ""), (0.5f, "pelvis @ 0 -.14 .1; pelvis 12 0 0; spine_01 10 26 0; Head 0 34 0; tail_1 26 0 0; hind_r_foot = .7 1.4 -.95; hind_r_foot 40 0 0"),
                (0.8f, "pelvis @ 0 -.16 -.02; pelvis 3 0 0; spine_01 6 28 0; Head 0 34 0; tail_1 30 0 0; hind_r_foot = .15 .12 -1.72; hind_r_foot 40 0 0; hind_l_foot = -.7 1.4 -.95; hind_l_foot 40 0 0"),
                (1.16f, "pelvis @ 0 -.16 -.02; pelvis 3 0 0; spine_01 6 28 0; Head 0 34 0; tail_1 30 0 0; hind_r_foot @ 0 0 -.15; hind_l_foot = -.15 .12 -1.72; hind_l_foot 40 0 0"), (1.5f, "pelvis @ 0 -.1 0; tail_1 6 0 0; hind_l_foot @ 0 .15 -.3"), (2f, "")
            }, ("raised", 0.5f), ("hit_from", 0.62f), ("hit_to", 0.8f), ("hit_from 2", 0.98f), ("hit_to 2", 1.16f));
        };
        return p;
    }

    // ---------- the one who leads a beast on a chain ----------

    static Plan Keeper()
    {
        Plan p = Manlike("TrialKeeper", "Trial: beast master", 1.4f);
        BodyType t = p.Type;
        (t.Size, t.Bulk, t.Pace, t.Turns, t.Front, t.Reach, t.Leads, t.Leash, t.ChainBone, t.ChainAt) = (2.4f, 1.3f, 4f, 0.9f, 0.9f, 1.5f, "TrialHound", 4.6f, "hand_l", new Vector3(0f, -0.09f, 0f));
        t.Grips = new[]
        {
            Hand("right", "hand_r"), new BodyGrip { Name = "lash", Bone = "hand_l", Kind = GripKind.Own, Thick = 0.09f, Loose = 1.9f }, new BodyGrip { Name = "chain", Bone = "hand_l", Kind = GripKind.Own, Thick = 0.09f }
        };
        t.Own = new Moveset
        {
            Moves = new[]
            {
                Does("Lash", Swing.Side, 0.9f, 22f, 1.2f, cuts: "lash"), Does("LashDown", Swing.Overhead, 1.1f, 30f, 1f, true, cuts: "lash"),
                Does("Reel", Swing.Thrust, 1f, 20f, 0f, true, cuts: "chain"), Does("Sling", Swing.Spin, 1.3f, 22f, 0f, true, cuts: "chain")
            },
            Calm = new[] { "Lash", "LashDown:h", "Lash LashDown:q" }, Furious = new[] { "Lash LashDown:q Lash:q", "LashDown Lash:h" }
        };
        p.Moves = (plan, w) =>
        {
            w.Base = "pelvis @ 0 -.06 0; pelvis 0 -8 0; spine_01 8 0 0; Head -2 8 0; foot_r @ .07 0 -.1; foot_l @ -.07 0 .12; hand_r = .46 1 .2 > .1 .1 1; hand_l = -.42 .92 .4 > -.05 -.3 1";
            Upright(plan, w);
            // Out to his left, and flat through everything in front of him.
            plan.Blow(w, "Lash", 0.6f, 0.86f, 1.16f, 2f, (0f, ""),
                (0.6f, "pelvis @ .03 -.12 -.04; pelvis 0 -34 0; spine_02 0 -20 0; Head 0 44 0; hand_l = -.66 1.3 -.3 > -.9 .4 -.7; hand_r = .36 1 .4 > .1 .1 1"), (0.86f, "pelvis @ 0 -.2 .02; pelvis 4 -14 0; spine_01 14 -6 0; Head 0 20 0; hand_l = -.62 1.05 .3 > -1 -.12 .5; hand_r = .5 1 .1 > .3 0 1"),
                (1f, "pelvis @ -.02 -.24 .05; pelvis 5 12 0; spine_01 16 10 0; hand_l = -.2 .92 .6 > -.12 -.18 1; hand_r = .54 .95 -.05 > .4 0 1"), (1.16f, "pelvis @ -.02 -.24 .05; pelvis 5 32 0; spine_01 16 22 0; Head 0 -36 0; hand_l = .3 .92 .5 > 1 -.12 .5; hand_r = .56 .92 -.2 > .5 0 .8"),
                (1.45f, "pelvis @ 0 -.18 .02; pelvis 3 24 0; spine_01 12 12 0; Head 0 -26 0; hand_l = .2 .85 .5 > .6 -.5 .5"), (2f, ""));
            // Back over his shoulder, and down to the ground.
            plan.Blow(w, "LashDown", 0.75f, 1.08f, 1.3f, 2.3f, (0f, ""),
                (0.75f, "pelvis @ 0 -.04 -.08; pelvis -6 -16 0; spine_01 -12 -8 0; spine_02 -8 0 0; Head 12 18 0; hand_l = -.32 1.75 -.2 > -.1 .3 -1; hand_r = .5 1.1 .3 > .2 .3 1"), (1.04f, "pelvis @ 0 -.04 -.04; pelvis -6 -10 0; spine_01 -12 -4 0; spine_02 -8 0 0; Head 14 10 0; hand_l = -.26 1.85 0 > -.05 1 -.5; hand_r = .5 1.1 .3 > .2 .3 1"),
                (1.16f, "pelvis @ 0 -.2 .06; pelvis 10 4 0; spine_01 18 4 0; hand_l = -.16 1.35 .58 > 0 .1 1; hand_r = .54 .95 0 > .3 0 1"), (1.3f, "pelvis @ 0 -.32 .1; pelvis 16 8 0; spine_01 30 6 0; Head -26 0 0; hand_l = -.12 .74 .72 > 0 -.3 1; hand_r = .56 .9 -.1 > .4 0 1; foot_l @ -.07 0 .3"),
                (1.65f, "pelvis @ 0 -.32 .1; pelvis 16 8 0; spine_01 30 6 0; Head -26 0 0; hand_l = -.12 .68 .7 > 0 -.35 1; hand_r = .56 .9 -.1 > .4 0 1; foot_l @ -.07 0 .3"), (2.3f, ""));
            // Both hands on the chain, his whole weight against it, and he tears it back past his hip.
            plan.Blow(w, "Reel", 0.75f, 1f, 1.5f, 2.6f, (0f, ""),
                (0.75f, "pelvis @ 0 -.24 .12; pelvis 12 0 0; spine_01 24 0 0; Head -22 0 0; hand_l = -.1 1.02 .74 > 0 0 1; hand_r = .1 .96 .64 > .8 .5 .3; foot_l @ -.07 0 .34; foot_r @ .07 0 -.2"),
                (0.95f, "pelvis @ 0 -.32 -.06; pelvis -8 -14 0; spine_01 6 -10 0; Head 0 20 0; hand_l = -.18 .98 .5 > 0 0 1; hand_r = .06 .92 .42 > .8 .5 .3; foot_l @ -.07 0 .34; foot_r @ .07 0 -.2"),
                (1.25f, "pelvis @ 0 -.38 -.2; pelvis -22 -40 0; spine_01 -2 -24 0; Head 4 58 0; hand_l = -.56 .88 .05 > 0 .1 1; hand_r = -.26 .9 .24 > .8 .5 .3; foot_l @ -.07 0 .36; foot_r @ .08 0 -.3"),
                (1.5f, "pelvis @ 0 -.36 -.2; pelvis -22 -52 0; spine_01 -4 -30 0; Head 4 70 0; hand_l = -.66 .86 -.2 > 0 .2 1; hand_r = -.4 .9 .1 > .8 .5 .3; foot_l @ -.07 0 .36; foot_r @ .08 0 -.3"), (1.9f, "pelvis @ 0 -.2 -.08; pelvis -6 -26 0; hand_l = -.5 .85 .1 > -.05 -.2 1"), (2.6f, ""));
            // Leaning out against it he turns once around himself, and the beast flies round at the other end.
            static string Round(float at, float lean) => $"pelvis @ 0 {N(-0.2f - 0.06f * lean)} 0; pelvis {N(-12f * lean)} {N(at)} 0; spine_01 {N(6f - 8f * lean)} 0 0; Head 6 0 0; arms {N(at)}; hand_l = -.08 1.02 .68 > 0 -.05 1; hand_r = .1 1 .62 > .8 .5 .3; " +
                $"foot_r = {N(0.2f * Mathf.Cos(at * Mathx.Rad) - 0.1f * Mathf.Sin(at * Mathx.Rad))} {N(0.09f + 0.05f * Mathf.Abs(Mathf.Sin(at * Mathx.Rad)))} {N(-0.2f * Mathf.Sin(at * Mathx.Rad) - 0.1f * Mathf.Cos(at * Mathx.Rad))}; foot_r 0 {N(at)} 0; " +
                $"foot_l = {N(-0.2f * Mathf.Cos(at * Mathx.Rad) + 0.14f * Mathf.Sin(at * Mathx.Rad))} {N(0.09f + 0.05f * Mathf.Abs(Mathf.Cos(at * Mathx.Rad)))} {N(0.2f * Mathf.Sin(at * Mathx.Rad) + 0.14f * Mathf.Cos(at * Mathx.Rad))}; foot_l 0 {N(at)} 0";
            plan.Blow(w, "Sling", 0.9f, 1.25f, 2.9f, 4.3f, (0f, ""), (0.6f, Round(0f, -0.6f)), (0.9f, Round(-18f, 0.3f)), (1.25f, Round(35f, 0.9f)), (1.6f, Round(118f, 1.2f)), (1.95f, Round(215f, 1.3f)), (2.3f, Round(310f, 1.3f)), (2.6f, Round(384f, 1.1f)), (2.9f, Round(425f, 0.7f)),
                (3.3f, "pelvis @ 0 -.2 .06; pelvis 10 385 0; spine_01 20 0 0; arms 375; hand_l = -.3 .8 .6 > 0 -.3 1; hand_r = .5 .9 .2 > .3 0 1; foot_* 0 360 0"), (4.3f, "pelvis 0 352 0; arms 360; foot_* 0 360 0"));
        };
        return p;
    }

    static Plan Hound()
    {
        Plan p = Beast();
        p.Name = "TrialHound";
        BodyType t = p.Type;
        (t.Title, t.Size, t.Tall, t.Wide, t.Bulk, t.Pace, t.Turns, t.Front, t.Reach, t.SeatBone, t.Led, t.ChainBone, t.ChainAt) = ("Trial: beast on a chain", 1.7f, 1.95f, 0.38f, 1.1f, 5.6f, 1.1f, 1.2f, 1.7f, "", true, "neck_1", new Vector3(0f, 0.26f, -0.05f));
        t.Grips = new[] { Claw("teeth", "head", new Vector3(0f, -0.06f, 0.12f), new Vector3(0f, -0.08f, 0.44f), 0.15f), Claw("flank", "spine", new Vector3(0f, 0f, -0.75f), new Vector3(0f, 0f, 0.75f), 0.34f) }.Concat(t.Grips.Where(g => g.Name.StartsWith("paw"))).ToArray();
        t.Own = new Moveset
        {
            Moves = new[]
            {
                Does("Swipe", Swing.Side, 0.8f, 18f, 1.6f, cuts: "paw_r"), Does("SwipeBack", Swing.Back, 0.75f, 18f, 1.6f, cuts: "paw_l"), Does("Bite", Swing.Thrust, 0.8f, 22f, 2.6f, cuts: "teeth"),
                Does("Pounce", Swing.Overhead, 1f, 28f, 7f, true, cuts: "paw_r+paw_l+teeth"), Does("Hauled", Swing.Thrust, 1.2f, 26f, 0f, true, cuts: "flank"), Does("Slung", Swing.Spin, 1.5f, 32f, 0f, true, cuts: "flank")
            },
            Calm = new[] { "Bite", "Swipe SwipeBack:q", "Pounce", "Bite Swipe:q", "Pounce Bite:q" }, Furious = new[] { "Bite Bite:q Swipe", "Pounce Swipe:q SwipeBack:q", "Swipe Bite:q Pounce:h" }
        };
        Action<Plan, PoseWriter> walks = p.Moves;
        p.Moves = (plan, w) =>
        {
            walks(plan, w);
            plan.Blow(w, "Bite", 0.42f, 0.58f, 0.74f, 1.4f, (0f, ""), (0.42f, "pelvis @ 0 -.18 -.2; chest -4 0 0; neck_1 -30 0 0; neck_2 -14 0 0; head 22 0 0; jaw 34 0 0"),
                (0.62f, "pelvis @ 0 -.24 .1; chest 10 0 0; neck_1 48 0 0; neck_2 14 0 0; head -24 0 0; jaw 38 0 0"), (0.74f, "pelvis @ 0 -.24 .18; chest 10 0 0; neck_1 50 0 0; neck_2 14 0 0; head -26 0 0; jaw 2 0 0"), (0.95f, "pelvis @ 0 -.16 .06; neck_1 26 14 0; neck_2 6 10 0; head 0 0 14; jaw 2 0 0"), (1.4f, ""));
            plan.Blow(w, "Pounce", 0.6f, 0.95f, 1.22f, 2f, (0f, ""), (0.6f, "pelvis @ 0 -.42 -.2; pelvis -3 0 0; neck_1 24 0 0; head 4 0 0; tail_1 -10 0 0"), (0.88f, "pelvis @ 0 .16 .1; pelvis -22 0 0; neck_1 4 0 0; jaw 26 0 0; front_*_foot @ 0 .8 .55; hind_*_foot @ 0 .1 -.45; tail_1 -10 0 0"),
                (1.05f, "pelvis @ 0 .18 .1; pelvis 4 0 0; neck_1 22 0 0; jaw 34 0 0; front_*_foot @ -.05 .55 .75; hind_*_foot @ 0 .5 -.4; tail_1 -10 0 0"), (1.22f, "pelvis @ 0 -.3 .1; pelvis 8 0 0; chest 6 0 0; neck_1 48 0 0; head -14 0 0; jaw 8 0 0; front_*_foot @ 0 0 .45; hind_*_foot @ 0 .1 .1"), (1.55f, "pelvis @ 0 -.26 .05; neck_1 30 0 0; front_*_foot @ 0 0 .25"), (2f, ""));
            // All four against the ground, and it is torn away all the same, over on its side.
            const string braced = "pelvis @ 0 -.3 -.16; pelvis -6 0 0; neck_1 -16 0 0; neck_2 -8 0 0; head -6 0 0; jaw 24 0 0; front_*_foot @ .08 0 .3; hind_*_foot @ .08 0 .25; tail_1 -40 0 0";
            const string torn = "neck_1 42 0 0; neck_2 6 0 0; head -12 0 0; jaw 30 0 0; tail_1 -10 -12 0; tail_2 0 -14 0; chest 0 6 0; spine 0 5 0; ";
            plan.Blow(w, "Hauled", 0.75f, 1f, 1.5f, 3f, (0f, ""), (0.65f, braced), (0.95f, torn + "pelvis @ 0 -.5 0; pelvis 6 0 34; front_r_foot = .5 .25 .3; front_l_foot = -.7 .35 .35; hind_r_foot = .2 .2 -.95; hind_l_foot = -.7 .3 -.95"),
                (1.25f, torn + "pelvis @ .1 -.86 0; pelvis 0 0 80; front_r_foot = -.55 .3 .5; front_l_foot = -.75 .75 .3; hind_r_foot = -.6 .25 -1; hind_l_foot = -.75 .7 -1.1"), (1.5f, torn + "pelvis @ .1 -.9 0; pelvis 0 0 86; front_r_foot = -.6 .2 .4; front_l_foot = -.7 .6 .1; hind_r_foot = -.6 .2 -1.1; hind_l_foot = -.72 .55 -1.2"),
                (2f, "pelvis @ .1 -.82 0; pelvis 0 0 60; neck_1 20 14 0; front_r_foot = -.3 .12 .6; front_l_foot = -.6 .2 .5; hind_r_foot = -.2 .12 -.6; hind_l_foot = -.6 .2 -.7"), (2.5f, "pelvis @ .02 -.4 0; pelvis 4 0 12; neck_1 30 0 14"), (3f, ""));
            plan.Blow(w, "Slung", 0.9f, 1.25f, 2.9f, 4.7f, (0f, ""), (0.8f, braced), (1.15f, torn + "pelvis @ 0 -.45 0; pelvis 6 0 -34; front_r_foot = .7 .35 .35; front_l_foot = -.5 .25 .3; hind_r_foot = .7 .3 -.95; hind_l_foot = -.2 .2 -.95"),
                (1.55f, torn + "pelvis @ -.05 -.66 0; pelvis -4 0 -82; front_r_foot = .75 1 .1; front_l_foot = .6 .5 .3; hind_r_foot = .75 .95 -1.2; hind_l_foot = .6 .45 -1.1"), (2.2f, torn + "pelvis @ -.05 -.6 0; pelvis -6 0 -96; front_r_foot = .8 1 -.1; front_l_foot = .7 .55 .15; hind_r_foot = .75 1 -1.35; hind_l_foot = .65 .5 -1.2"),
                (2.9f, torn + "pelvis @ -.05 -.8 0; pelvis -2 0 -88; front_r_foot = .72 .7 .2; front_l_foot = .6 .25 .4; hind_r_foot = .72 .65 -1.1; hind_l_foot = .6 .22 -1"), (3.5f, "pelvis @ -.08 -.86 0; pelvis 0 0 -72; neck_1 24 -10 0; front_r_foot = .6 .3 .5; front_l_foot = .4 .12 .6; hind_r_foot = .6 .28 -.8; hind_l_foot = .35 .12 -.7"),
                (4.1f, "pelvis @ -.02 -.42 0; pelvis 4 0 -12; neck_1 34 0 -14"), (4.7f, ""));
        };
        return p;
    }

    // ---------- what somebody rides on ----------

    static Plan Mount()
    {
        Plan p = Beast();
        p.Name = "TrialMount";
        BodyType t = p.Type;
        (t.Title, t.Size, t.Tall, t.Wide, t.Bulk, t.Pace, t.Turns, t.Front, t.Reach, t.Seat, t.Led) = ("Trial: mount", 2.3f, 2.5f, 0.38f, 1.4f, 5.4f, 0.85f, 1.1f, 1.6f, new Vector3(0f, 0.24f, 0.28f), true);
        Vector3 heel = new(0f, 0.1f, 0f), tip = new(0f, -0.09f, 0.1f);
        t.Grips = t.Grips.Where(g => g.Name.StartsWith("hoof")).Concat(new[] { Claw("paw_r", "front_r_foot", heel, tip, 0.13f), Claw("paw_l", "front_l_foot", heel, tip, 0.13f), Claw("breast", "chest", new Vector3(-0.2f, -0.12f, 0.42f), new Vector3(0.2f, -0.12f, 0.42f), 0.26f), Claw("skull", "head", new Vector3(0f, 0.05f, 0f), new Vector3(0f, 0f, 0.38f), 0.14f) }).ToArray();
        t.Own = new Moveset
        {
            Moves = new[]
            {
                Does("Swipe", Swing.Side, 0.8f, 18f, 1.4f, cuts: "paw_r"), Does("SwipeBack", Swing.Back, 0.75f, 18f, 1.4f, cuts: "paw_l"), Does("Hooves", Swing.Overhead, 1.2f, 32f, 1.4f, true, 3.2f, cuts: new[] { "paw_r+paw_l" }),
                Does("HindKick", Swing.Thrust, 0.9f, 30f, 0f, true, bearing: 180f, cuts: "hoof_r+hoof_l"), Does("Trample", Swing.Thrust, 1.1f, 32f, 0f, true, art: Unblessed.Art.Charge, cuts: "breast+paw_r+paw_l"), Does("SkullSwing", Swing.Side, 0.8f, 20f, 1.2f, cuts: "skull")
            },
            Calm = new[] { "Hooves:h", "Trample", "SkullSwing", "HindKick SkullSwing:q", "Trample Hooves:h" }, Furious = new[] { "Trample HindKick:q Trample", "SkullSwing Hooves", "Hooves Hooves:q" }
        };
        Action<Plan, PoseWriter> walks = p.Moves;
        p.Moves = (plan, w) =>
        {
            walks(plan, w);
            const string air = "neck_1 16 0 0; neck_2 14 0 0; head 26 0 0; jaw 14 0 0; ";
            plan.Blow(w, "Hooves", 0.75f, 1.05f, 1.2f, 2.1f, (0f, ""), (0.3f, "pelvis @ 0 -.24 -.06; chest 6 0 0; neck_1 26 0 0"),
                (0.75f, air + "pelvis @ 0 0 -.05; pelvis -46 0 0; spine -8 0 0; chest -8 0 0; front_r_foot @ 0 1.6 .25; front_l_foot @ 0 1.35 .4"), (1f, air + "pelvis @ 0 .02 -.02; pelvis -50 0 0; spine -8 0 0; chest -8 0 0; front_r_foot @ 0 1.6 .55; front_l_foot @ 0 1.85 .35"),
                (1.17f, "pelvis @ 0 -.24 .1; pelvis 4 0 0; chest 6 0 0; neck_1 40 0 0; front_*_foot @ 0 0 .4"), (1.4f, "pelvis @ 0 -.28 .08; chest 6 0 0; neck_1 34 0 0; front_*_foot @ 0 0 .4"), (2.1f, ""));
            plan.Blow(w, "HindKick", 0.45f, 0.62f, 0.78f, 1.6f, (0f, ""), (0.45f, "pelvis @ 0 .02 .15; pelvis 16 0 0; neck_1 25 28 0; tail_1 0 0 0; hind_*_foot @ 0 .5 .45"),
                (0.62f, "pelvis @ 0 -.1 .12; pelvis 10 0 0; neck_1 25 30 0; tail_1 20 0 0; hind_*_foot @ 0 .4 -.2"), (0.76f, "pelvis @ 0 -.16 .08; pelvis 8 0 0; neck_1 20 28 0; tail_1 25 0 0; hind_*_foot @ -.1 .45 -1.05"), (1f, "pelvis @ 0 -.05 .05; pelvis 6 0 0; hind_*_foot @ 0 .2 -.2"), (1.6f, ""));
            // At a gallop, right over whoever does not get out of its way.
            static string Leap(float t) => $"pelvis @ 0 {N(-0.12f + 0.07f * Wave(t, 0.1f))} 0; pelvis {N(8f * Wave(t, 0.35f))} 0 0; chest {N(-6f * Wave(t, 0.3f))} 0 0; neck_1 {N(50f + 8f * Wave(t, 0.4f))} 0 0; neck_2 14 0 0; head -14 0 0; tail_1 0 0 0; ";
            plan.Blow(w, "Trample", 0.7f, 1f, 1.9f, 2.8f, (0f, ""), (0.35f, "pelvis @ 0 -.1 -.12; neck_1 6 0 0; neck_2 -6 0 0; front_r_foot @ 0 .4 .15"), (0.52f, "pelvis @ 0 -.14 -.14; neck_1 22 0 0; front_r_foot @ 0 0 -.2"), (0.7f, "pelvis @ 0 -.26 -.24; pelvis -4 0 0; neck_1 34 0 0; neck_2 10 0 0"),
                (1f, Leap(0f) + "front_r_foot @ 0 .5 .5; front_l_foot @ 0 .4 .35; hind_*_foot @ 0 0 -.45"), (1.22f, Leap(0.4f) + "front_*_foot @ 0 .02 .1; hind_*_foot @ 0 .3 .1"), (1.45f, Leap(0f) + "front_r_foot @ 0 .5 .5; front_l_foot @ 0 .4 .35; hind_*_foot @ 0 0 -.45"),
                (1.68f, Leap(0.4f) + "front_*_foot @ 0 .02 .1; hind_*_foot @ 0 .3 .1"), (1.9f, Leap(0f) + "front_r_foot @ 0 .4 .5; front_l_foot @ 0 .3 .35; hind_*_foot @ 0 0 -.4"), (2.2f, "pelvis @ 0 -.24 -.12; pelvis -8 0 0; neck_1 -6 0 0; front_*_foot @ 0 0 .35"), (2.8f, ""));
            plan.Blow(w, "SkullSwing", 0.5f, 0.68f, 0.86f, 1.5f, (0f, ""), (0.5f, "pelvis @ .04 -.16 -.05; chest 0 14 0; neck_1 20 38 0; neck_2 14 26 0; head 10 20 0"), (0.68f, "pelvis @ .02 -.24 0; chest 10 6 0; neck_1 74 16 0; neck_2 24 6 0; head -62 0 0"),
                (0.86f, "pelvis @ -.02 -.24 .02; chest 10 -12 0; neck_1 72 -32 0; neck_2 22 -28 0; head -60 -16 0"), (1.1f, "pelvis @ 0 -.15 0; neck_1 30 -20 0; neck_2 10 -10 0"), (1.5f, ""));
        };
        return p;
    }

    // ---------- the trunk of a man on the body of a snake ----------

    static Plan Serpent()
    {
        var p = new Plan { Name = "TrialSerpent", Doll = true };
        p.Limb("upperarm_*", "lowerarm_*", "hand_*", 0.5f, -0.4f, -0.8f);
        string[] tail = Enumerable.Range(1, 12).Select(i => "tail_" + i).ToArray();
        float[] thick = { 0.165f, 0.175f, 0.18f, 0.175f, 0.168f, 0.155f, 0.145f, 0.13f, 0.11f, 0.095f, 0.075f, 0.055f };
        // From the fifth piece on every one of them cuts.
        BodyGrip[] coils = Enumerable.Range(5, 8).Select(i => Claw("tail_" + i, "tail_" + i, Vector3.Zero, new Vector3(0f, 0f, i < 12 ? -0.45f : -0.4f), thick[i - 1])).ToArray();
        string whole = string.Join('+', coils.Select(c => c.Name)), far = string.Join('+', coils.Skip(2).Select(c => c.Name));
        p.Type = new BodyType
        {
            Title = "Trial: serpent", Trial = true, Size = 2.5f, Tall = 1.75f, Wide = 0.3f, Bulk = 1.35f, Pace = 4.8f, Turns = 1f, Front = 1.5f, Reach = 1.5f, Tail = tail,
            Spine = new[] { "spine_01", "spine_02", "spine_03" }, WeakBone = "spine_01", Weak = new Vector3(0f, 0.06f, 0.18f),
            Grips = new[] { Hand("right", "hand_r"), Hand("left", "hand_l", true), Claw("trunk", "spine_01", new Vector3(0f, 0f, 0.05f), new Vector3(0f, 0.5f, 0.1f), 0.24f) }.Concat(coils).ToArray(),
            Flesh = new[]
            {
                Part("pelvis", "Head", 0.17f, core: true, beyond: 0.85f), Part("pelvis", "tail_1", 0.17f, core: true), Part("neck_01", "Head", 0.13f, Spot.Head, beyond: 2.1f),
                Part("upperarm_l", "lowerarm_l", 0.08f), Part("upperarm_r", "lowerarm_r", 0.08f), Part("lowerarm_l", "hand_l", 0.07f), Part("lowerarm_r", "hand_r", 0.07f)
            }.Concat(Enumerable.Range(1, 11).Select(i => Part("tail_" + i, "tail_" + (i + 1), thick[i], i > 1 ? Spot.Feet : Spot.Body))).ToArray(),
            Own = new Moveset
            {
                Moves = new[]
                {
                    Does("Swat", Swing.Side, 1f, 26f, 1f, cuts: far), Does("Unwind", Swing.Spin, 1.5f, 32f, 0.6f, true, cuts: whole), Does("Sting", Swing.Overhead, 1.1f, 34f, 1f, true, cuts: "tail_11+tail_12"),
                    Does("Tower", Swing.Overhead, 1.6f, 40f, 1.6f, true, 3.6f, cuts: "trunk+right")
                },
                Calm = new[] { "Swat", "Unwind", "Sting Swat:q", "Tower", "Sting:h" }, Furious = new[] { "Sting Sting:q Tower:h", "Swat Unwind:q", "Tower Swat:q Sting" }
            }
        };
        p.Moves = (plan, w) =>
        {
            // Lying about like this it is seen in the editor. In the game it lies along the way it has come, see Coils.
            const string lies = "tail ~ .05 .2 -.55 / .32 .18 -1.2 / -.05 .17 -1.95 / -.34 .14 -2.6 / 0 .1 -3.3 / .26 .07 -4 / 0 .04 -4.8";
            w.Base = "pelvis @ 0 -.02 0; spine_01 6 0 0; Head -2 0 0; hand_r = .4 1.02 .26 > .1 .1 1; hand_l = -.4 1.04 .24 > 0 .1 1; " + lies;
            plan.Move(w, "Idle", 4f, true, new[]
            {
                (0f, ""), (1f, "pelvis @ .07 -.05 0; pelvis 0 0 -5; spine_01 6 4 7; spine_02 2 0 3; Head 0 -4 -4; hand_* = .41 1 .28 > .1 .08 1"), (2f, "pelvis @ .01 -.03 .02; spine_01 8 0 0; hand_* = .4 1.02 .27 > .1 .08 1"),
                (3f, "pelvis @ -.07 -.05 0; pelvis 0 0 5; spine_01 6 -4 -7; spine_02 2 0 -3; Head 0 4 4; hand_* = .41 1.03 .25 > .1 .1 1")
            });
            // The trunk rides on the bends that run through what is behind it.
            string Winds(float t, float swing, float low, float lean) => $"pelvis @ {N(swing * Wave(t))} {N(-low + 0.02f * Wave(2f * t, 0.1f))} 0; pelvis {N(lean)} {N(14f * Wave(t, 0.25f))} {N(-50f * swing * Wave(t))}; spine_01 {N(6f + lean * 0.4f)} {N(-9f * Wave(t, 0.25f))} {N(60f * swing * Wave(t))}; Head {N(-lean)} {N(-5f * Wave(t, 0.25f))} 0; " +
                $"hand_r = {N(0.42f + 0.05f * Wave(t, 0.1f))} {N(1f - low + 0.4f * lean / 60f)} {N(0.24f + lean / 90f + 0.05f * Wave(t, 0.3f))} > .1 0 1; hand_l = {N(-0.42f + 0.05f * Wave(t, 0.1f))} {N(1.02f - low + 0.4f * lean / 60f)} {N(0.24f + lean / 90f - 0.05f * Wave(t, 0.3f))} > 0 0 1; " +
                $"tail ~ {N(0.1f * Wave(t, 0.1f))} .2 -.55 / {N(0.32f * Wave(t, 0.28f))} .18 -1.2 / {N(0.34f * Wave(t, 0.55f))} .17 -1.95 / {N(0.34f * Wave(t, 0.8f))} .14 -2.6 / {N(0.32f * Wave(t, 0.06f))} .1 -3.3 / {N(0.28f * Wave(t, 0.32f))} .07 -4 / {N(0.2f * Wave(t, 0.6f))} .04 -4.8";
            (float, string)[] Round(float length, float swing, float low, float lean) => Enumerable.Range(0, 8).Select(k => (k * length / 8f, Winds(k / 8f, swing, low, lean))).ToArray();
            plan.Move(w, "Walk", 1.8f, true, Round(1.8f, 0.09f, 0.08f, 6f));
            plan.Move(w, "Run", 1.2f, true, Round(1.2f, 0.12f, 0.24f, 24f));
            plan.Threatens(w, new[]
            {
                (0f, ""), (0.6f, "pelvis @ 0 -.2 -.1; spine_01 24 0 0; spine_02 10 0 0; hand_* = .3 .8 .4 > 0 -.3 1"),
                (1.2f, "pelvis @ 0 .4 -.1; pelvis -8 0 0; spine_01 -8 0 0; spine_03 -10 0 0; Head 10 0 0; hand_* = .66 1.95 -.1 > .5 .8 .1; tail ~ 0 .45 -.4 / .2 .18 -.95 / -.1 .17 -1.7 / -.34 .14 -2.4 / 0 .1 -3.1 / .26 .07 -3.8 / 0 .04 -4.5"),
                (2f, "pelvis @ .04 .36 -.1; pelvis -7 0 0; spine_01 -7 0 0; spine_03 -10 0 0; Head 8 10 0; hand_* = .68 1.9 -.1 > .5 .8 .1; tail ~ 0 .45 -.4 / .2 .18 -.95 / -.1 .17 -1.7 / -.34 .14 -2.4 / 0 .1 -3.1 / .26 .07 -3.8 / 0 .04 -4.5"), (2.6f, "")
            });
            plan.Move(w, "Stun", 1.1f, false, new[]
            {
                (0f, ""), (0.35f, "pelvis @ .1 -.08 -.08; pelvis -6 0 8; spine_01 -8 0 8; Head 14 0 6; hand_* = .55 1 0 > .2 -.4 1"), (0.75f, "pelvis @ .04 -.48 .05; pelvis 16 0 4; spine_01 22 0 3; Head 26 0 0; hand_* = .4 .35 .5 > .2 -.2 1"),
                (1.1f, "pelvis @ .02 -.58 .05; pelvis 20 0 5; spine_01 28 0 3; spine_02 10 0 0; Head 32 0 8; hand_r = .38 .16 .6 > .2 0 1; hand_l = -.42 .2 .55 > 0 -.1 1")
            });
            plan.Move(w, "Fall", 2f, false, new[]
            {
                (0f, ""), (0.4f, "pelvis @ .1 .12 -.1; pelvis -12 0 8; spine_01 -14 0 8; Head -20 0 10; hand_* = .6 1.4 -.1 > .3 .5 1"), (0.85f, "pelvis @ .25 -.3 .1; pelvis 30 -10 30; spine_01 16 0 10; Head 10 0 10; hand_* = .55 .6 .5 > .3 0 1"),
                (1.3f, "pelvis @ .35 -.72 .2; pelvis 74 -20 30; spine_01 8 0 6; Head 0 30 0; hand_r = .75 .1 .95 > 1 0 .4; hand_l = -.15 .12 1.1 > -.3 0 1"), (2f, "pelvis @ .36 -.74 .2; pelvis 80 -20 34; spine_01 8 0 6; Head 4 36 0; hand_r = .77 .08 .95 > 1 0 .4; hand_l = -.13 .08 1.1 > -.3 0 1")
            });
            const string trails = "; tail ~ 0 .5 -.5 / .15 .5 -1.2 / -.1 .4 -1.95 / -.2 .3 -2.7 / 0 .25 -3.4 / .15 .2 -4.1 / 0 .15 -4.8";
            plan.Leaps(w, new[]
            {
                (0f, ""), (0.6f, "pelvis @ 0 -.42 -.1; spine_01 28 0 0; hand_* = .45 .55 -.1 > .1 -.4 1"), (0.8f, "pelvis @ 0 .2 .1; spine_01 -8 0 0; hand_* = .42 1.95 .2 > 0 .9 -.3" + trails), (1.1f, "pelvis @ 0 .15 0; spine_01 -12 0 0; hand_* = .34 2 -.05 > 0 .5 -1" + trails),
                (1.45f, "pelvis @ 0 0 0; pelvis 10 0 0; spine_01 16 0 0; hand_* = .34 1.5 .5 > 0 .2 1" + trails), (1.6f, "pelvis @ 0 -.42 .05; spine_01 42 0 0; hand_* = .3 .45 .65 > 0 -.4 1"), (2.6f, "")
            });

            // The end of it comes round on the right, flat over the ground, and clears everything before it.
            plan.Blow(w, "Swat", 0.65f, 0.9f, 1.25f, 2.3f, (0f, ""), (0.65f, "pelvis @ -.08 -.1 0; pelvis 0 24 -4; spine_01 8 14 0; Head 0 -34 0; hand_* = .5 1.1 .1 > .4 .2 1; tail ~ .1 .2 -.5 / .7 .18 -.95 / 1.5 .18 -1.1 / 2.2 .3 -.75 / 2.5 .5 .1 / 2.3 .6 .7"),
                (0.9f, "pelvis @ -.08 -.16 0; pelvis 4 10 -6; spine_01 10 4 0; Head 0 -10 0; hand_* = .52 1.1 .05 > .4 .2 1; tail ~ .3 .2 -.45 / .95 .18 -.5 / 1.6 .17 0 / 1.9 .18 .75 / 1.7 .2 1.5 / 1.3 .2 2.1"),
                (1.08f, "pelvis @ -.06 -.18 0; pelvis 5 -8 -4; spine_01 12 -8 0; hand_* = .54 1.12 0 > .4 .2 1; tail ~ .4 .2 -.4 / .95 .18 -.1 / 1.15 .17 .6 / .8 .17 1.3 / .1 .18 1.75 / -.6 .2 2"),
                (1.25f, "pelvis @ -.04 -.18 0; pelvis 5 -22 0; spine_01 12 -16 0; Head 0 26 0; hand_* = .54 1.12 0 > .4 .2 1; tail ~ .45 .2 -.35 / .85 .18 .1 / .75 .17 .75 / .1 .17 1.25 / -.8 .18 1.3 / -1.6 .2 1.05"),
                (1.65f, "pelvis @ 0 -.1 0; pelvis 0 -8 0; tail ~ .4 .2 -.45 / .95 .18 -.5 / 1.2 .17 .1 / .8 .17 .8 / .2 .15 1.2 / -.4 .15 1.2"), (2.3f, "tail ~ .1 .2 -.55 / .7 .18 -1 / 1.3 .17 -1.4 / 1.6 .14 -2 / 1.4 .1 -2.7 / 1.2 .07 -3.3"));
            // It draws itself in, ring upon ring, and lets go all at once.
            static string Ring(float turned, float rounds, float near, float wide, float up)
            {
                string line = "tail ~ ";
                for (int k = 0; k <= 7; k++)
                {
                    float a = (turned + 180f + 30f - rounds * 360f * k / 7f) * Mathx.Rad, r = Mathx.Lerp(near, wide, k / 7f);
                    line += (k > 0 ? " / " : "") + $"{N(r * Mathf.Sin(a))} {N(0.2f + up * k / 7f)} {N(r * Mathf.Cos(a))}";
                }
                return line;
            }
            plan.Blow(w, "Unwind", 0.95f, 1.25f, 2.1f, 3.6f, (0f, ""), (0.5f, "pelvis @ 0 -.12 0; pelvis 0 -20 0; spine_01 14 -10 0; Head 0 24 0; hand_* = .34 .95 .34 > -.3 .2 1; " + Ring(-20f, 0.7f, 0.5f, 1.3f, 0f)),
                (0.95f, "pelvis @ 0 -.3 0; pelvis 4 -46 0; spine_01 26 -18 0; Head -10 54 0; arms -30; hand_* = .22 .85 .4 > -.8 .2 1; " + Ring(-46f, 1.15f, 0.5f, 0.85f, 0.25f)), (1.22f, "pelvis @ 0 -.26 0; pelvis 4 -20 0; spine_01 18 -6 0; Head 0 26 0; hand_* = .3 .95 .4 > -.4 .2 1; " + Ring(-20f, 1.05f, 0.5f, 1f, 0.1f)),
                (1.45f, "pelvis @ 0 -.12 0; pelvis 2 70 0; spine_01 6 10 0; arms 75; hand_* = .7 1.3 .1 > 1 .3 .2; " + Ring(70f, 0.75f, 0.5f, 1.6f, 0f)), (1.68f, "pelvis @ 0 -.1 0; pelvis 2 165 0; spine_01 6 12 0; arms 170; hand_* = .74 1.35 .05 > 1 .3 .1; " + Ring(165f, 0.55f, 0.5f, 2.1f, 0f)),
                (1.9f, "pelvis @ 0 -.12 0; pelvis 2 262 0; spine_01 8 10 0; arms 265; hand_* = .7 1.25 .1 > 1 .2 .2; " + Ring(262f, 0.5f, 0.5f, 2.3f, 0f)), (2.12f, "pelvis @ 0 -.16 0; pelvis 2 335 0; spine_01 10 6 0; arms 340; hand_* = .6 1.1 .15 > .8 0 .6; " + Ring(335f, 0.48f, 0.5f, 2.3f, 0f)),
                (2.6f, "pelvis @ 0 -.14 0; pelvis 0 366 0; arms 362; " + Ring(366f, 0.42f, 0.5f, 2.4f, 0f)), (3.6f, "pelvis 0 360 0; arms 360"));
            // Over its own shoulder, and the tip goes in right in front of it.
            const string arches = "tail ~ .15 .2 -.5 / .28 .24 -1.15 / .34 1.1 -1.75 / ";
            plan.Blow(w, "Sting", 0.8f, 1.12f, 1.28f, 2.3f, (0f, ""), (0.45f, "pelvis @ -.08 -.2 .05; pelvis 10 0 -4; spine_01 16 0 -4; tail ~ .15 .2 -.55 / .3 .2 -1.3 / .3 .5 -2.1 / .3 1.3 -2.6 / .3 2.1 -2.4"),
                (0.8f, "pelvis @ -.12 -.34 .08; pelvis 14 0 -6; spine_01 20 0 -6; Head -24 0 6; hand_* = .46 .62 .5 > .1 0 1; " + arches + ".34 2.2 -1.6 / .32 2.75 -.75 / .3 2.6 .1"), (1.08f, "pelvis @ -.12 -.36 .08; pelvis 14 0 -6; spine_01 22 0 -6; Head -26 0 6; hand_* = .46 .6 .5 > .1 0 1; " + arches + ".34 2.3 -1.6 / .32 2.85 -.7 / .3 2.75 .2"),
                (1.24f, "pelvis @ -.14 -.42 .1; pelvis 18 0 -8; spine_01 26 0 -8; Head -30 0 8; hand_* = .5 .5 .45 > .1 0 1; tail ~ .2 .2 -.35 / .32 .7 -.9 / .34 1.6 -.85 / .32 2.05 -.1 / .26 1.55 .8 / .12 .1 1.5"),
                (1.55f, "pelvis @ -.14 -.42 .1; pelvis 18 0 -8; spine_01 26 0 -8; Head -30 0 8; hand_* = .5 .5 .45 > .1 0 1; tail ~ .2 .2 -.35 / .32 .7 -.9 / .34 1.55 -.85 / .32 1.98 -.1 / .26 1.5 .78 / .12 .06 1.46"),
                (1.9f, "pelvis @ -.06 -.2 .05; pelvis 6 0 -3; tail ~ .15 .2 -.5 / .3 .2 -1.15 / .3 .8 -1.8 / .3 1.5 -1.9 / .3 1.9 -1.2"), (2.3f, "tail ~ .1 .2 -.55 / .3 .18 -1.25 / .2 .2 -2 / 0 .3 -2.7 / 0 .4 -3.4"));
            // Up as high as a tower, and then all of that falls on somebody.
            const string stands = "tail ~ 0 1.2 -.12 / .04 .6 -.35 / .18 .19 -.85 / 0 .17 -1.6 / -.3 .14 -2.2 / 0 .1 -2.9 / .2 .07 -3.6";
            plan.Blow(w, "Tower", 1.15f, 1.55f, 1.74f, 3.3f, (0f, ""), (0.4f, "pelvis @ 0 -.2 -.08; spine_01 20 0 0; hand_* = .4 .7 .2 > .1 -.3 1"),
                (1.15f, "pelvis @ 0 .95 -.1; pelvis -10 0 0; spine_01 -10 0 0; spine_02 -8 0 0; Head 26 0 0; hand_* = .5 2.75 -.3 > .2 .8 -.6; " + stands), (1.5f, "pelvis @ 0 1.02 -.04; pelvis -8 0 0; spine_01 -12 0 0; spine_02 -8 0 0; Head 28 0 0; hand_* = .46 2.85 -.25 > .1 .9 -.6; " + stands),
                (1.72f, "pelvis @ 0 -.5 .85; pelvis 72 0 0; spine_01 8 0 0; Head -44 0 0; hand_* = .34 .3 1.95 > 0 -.1 1; tail ~ 0 .3 .1 / .05 .2 -.55 / .2 .18 -1.2 / 0 .16 -1.95 / -.3 .13 -2.6 / 0 .1 -3.3"), (2.2f, "pelvis @ 0 -.54 .85; pelvis 74 0 0; spine_01 6 0 0; Head -40 10 0; hand_* = .36 .2 1.9 > 0 0 1; tail ~ 0 .28 .1 / .05 .2 -.55 / .2 .18 -1.2 / 0 .16 -1.95 / -.3 .13 -2.6 / 0 .1 -3.3"),
                (2.75f, "pelvis @ 0 -.3 .3; pelvis 24 0 0; spine_01 20 0 0; Head -20 0 0; hand_* = .44 .6 .7 > .1 0 1"), (3.3f, ""));
        };
        return p;
    }

    // ---------- on two fists and two feet ----------

    static Plan Knuckles()
    {
        var p = new Plan { Name = "TrialKnuckles", Doll = true };
        p.Limb("thigh_*", "calf_*", "foot_*", 0.35f, 0f, 1f);
        p.Limb("upperarm_*", "lowerarm_*", "hand_*", 0.4f, 0f, -0.9f);
        string[] four = { "hand_r", "hand_l", "foot_r", "foot_l" };
        BodyLeg Leg(string upper, string lower, string foot, float knee, float thick) => new() { Upper = upper, Lower = lower, Foot = foot, Knee = new Vector3(0f, 0f, knee), Thick = thick };
        Vector3 knuckle = new(0f, -0.26f, 0.02f);
        p.Type = new BodyType
        {
            Title = "Trial: knuckle walker", Trial = true, Size = 3.5f, Tall = 1.5f, Wide = 0.36f, Bulk = 1.6f, Pace = 4.8f, Turns = 0.8f, Front = 1f, Reach = 1.35f,
            Spine = new[] { "spine_01", "spine_02", "spine_03" }, WeakBone = "spine_03", Weak = new Vector3(0f, 0f, 0.3f),
            Legs = new[] { Leg("upperarm_r", "lowerarm_r", "hand_r", -1f, 0.16f), Leg("upperarm_l", "lowerarm_l", "hand_l", -1f, 0.16f), Leg("thigh_r", "calf_r", "foot_r", 1f, 0.13f), Leg("thigh_l", "calf_l", "foot_l", 1f, 0.13f) },
            Grips = new[] { Claw("fist_r", "hand_r", Vector3.Zero, knuckle, 0.17f), Claw("fist_l", "hand_l", Vector3.Zero, knuckle, 0.17f), Claw("foot_r", "foot_r", soleHeel, new Vector3(0f, -0.08f, 0.26f), 0.13f), Claw("foot_l", "foot_l", soleHeel, new Vector3(0f, -0.08f, 0.26f), 0.13f), Claw("shoulders", "spine_03", new Vector3(-0.36f, 0.08f, 0.16f), new Vector3(0.36f, 0.08f, 0.16f), 0.26f) },
            Flesh = new[]
            {
                Part("pelvis", "spine_03", 0.26f, core: true), Part("spine_02", "neck_01", 0.3f, core: true), Part("neck_01", "Head", 0.14f, Spot.Head, beyond: 2.4f),
                Part("upperarm_l", "lowerarm_l", 0.15f), Part("upperarm_r", "lowerarm_r", 0.15f), Part("lowerarm_l", "hand_l", 0.15f, Spot.Feet, beyond: 1.3f), Part("lowerarm_r", "hand_r", 0.15f, Spot.Feet, beyond: 1.3f),
                Part("thigh_l", "calf_l", 0.13f), Part("thigh_r", "calf_r", 0.13f), Part("calf_l", "foot_l", 0.11f, Spot.Feet), Part("calf_r", "foot_r", 0.11f, Spot.Feet)
            },
            Own = new Moveset
            {
                Moves = new[]
                {
                    Does("Drum", Swing.Overhead, 1.2f, 24f, 2f, true, cuts: new[] { "fist_r", "fist_l", "fist_r+fist_l" }), Does("Slam", Swing.Overhead, 1.5f, 42f, 1.2f, true, 5f, cuts: "fist_r+fist_l"), Does("Haymaker", Swing.Side, 1f, 32f, 1.6f, true, cuts: "fist_r"),
                    Does("Backhand", Swing.Back, 0.9f, 26f, 1.2f, cuts: "fist_l"), Does("Vault", Swing.Thrust, 1.3f, 34f, 5f, true, cuts: "foot_r+foot_l"), Does("Bowl", Swing.Thrust, 1.3f, 36f, 0f, true, art: Unblessed.Art.Charge, cuts: "shoulders")
                },
                Calm = new[] { "Drum", "Slam:h", "Haymaker Backhand:q", "Vault", "Bowl", "Backhand Vault:h" }, Furious = new[] { "Haymaker Backhand:q Slam", "Bowl Vault:q Drum", "Vault Slam:q", "Drum Haymaker:l" }
            }
        };
        p.Moves = (plan, w) =>
        {
            w.Base = "pelvis @ 0 -.04 0; spine_01 0 0 0; Head -4 0 0; hand_* @ .04 0 0; foot_* @ .04 0 0; foot_* 0 14 0";
            plan.Move(w, "Idle", 4.2f, true, new[]
            {
                (0f, ""), (1.4f, "pelvis @ .03 -.06 0; pelvis 0 0 2; spine_02 -3 0 0; spine_03 -3 4 0; Head -4 8 0"), (1.9f, "pelvis @ .04 -.055 0; pelvis 0 0 3; spine_02 -2 0 0; spine_03 -2 3 0; Head -2 8 0; hand_l @ -.02 .07 .08"),
                (2.3f, "pelvis @ .02 -.06 0; spine_03 0 2 0; Head 0 2 0; hand_l @ .04 0 .02"), (3.3f, "pelvis @ -.03 -.04 0; pelvis 0 0 -2; spine_02 3 0 0; Head -6 -8 0")
            });
            plan.Move(w, "Walk", 1.5f, true, Steps(four, new[] { 0.72f, 0.22f, 0.5f, 0f }, 0.64f, 0.56f, 0.16f, 1.5f, 8, t =>
                $"pelvis @ {N(0.05f * Wave(t, 0.1f))} {N(-0.07f + 0.02f * Wave(2f * t, 0.1f))} 0; pelvis 0 {N(6f * Wave(t, 0.35f))} {N(4f * Wave(t, 0.1f))}; spine_02 {N(3f * Wave(2f * t))} {N(-6f * Wave(t, 0.35f))} 0; spine_03 0 {N(-8f * Wave(t, 0.35f))} {N(-5f * Wave(t, 0.1f))}; Head -6 {N(7f * Wave(t, 0.35f))} 0"));
            // Both fists far ahead, and the hind legs swung through behind them.
            plan.Move(w, "Run", 0.95f, true, Steps(four, new[] { 0f, 0.07f, 0.46f, 0.52f }, 0.4f, 0.84f, 0.24f, 0.95f, 8, t =>
                $"pelvis @ 0 {N(-0.06f + 0.08f * Wave(t, 0.4f))} {N(0.05f * Wave(t, 0.2f))}; pelvis {N(4f + 14f * Wave(t, 0.05f))} 0 0; spine_02 {N(-8f * Wave(t, 0.1f))} 0 0; spine_03 {N(-8f * Wave(t, 0.1f))} 0 0; Head {N(-14f - 8f * Wave(t, 0.05f))} 0 0"));
            // On his short legs, drumming on his chest.
            const string up = "pelvis @ 0 .02 .1; pelvis -52 0 0; spine_01 -4 0 0; spine_02 0 0 0; Head 34 0 0; ";
            plan.Threatens(w, new[]
            {
                (0f, ""), (0.55f, "pelvis @ 0 -.16 -.04; spine_01 6 0 0; Head -20 0 0"), (1f, up + "hand_* = .62 1.35 .5 > 0 1 .3"), (1.2f, up + "hand_r = .2 1.3 .22 > -1 .2 -.2; hand_l = -.62 1.35 .5 > 0 1 .3"), (1.4f, up + "hand_l = -.2 1.3 .22 > 1 .2 -.2; hand_r = .62 1.35 .5 > 0 1 .3"),
                (1.6f, up + "hand_r = .2 1.3 .22 > -1 .2 -.2; hand_l = -.62 1.35 .5 > 0 1 .3"), (1.8f, up + "hand_l = -.2 1.3 .22 > 1 .2 -.2; hand_r = .62 1.35 .5 > 0 1 .3"), (2.15f, "pelvis @ 0 -.12 0; spine_01 4 0 0; Head -14 0 0; hand_* @ .06 0 .1"), (2.6f, "")
            });
            plan.Move(w, "Stun", 1.1f, false, new[]
            {
                (0f, ""), (0.35f, "pelvis @ .06 -.08 -.06; pelvis -8 0 8; spine_02 -8 0 4; Head 10 0 8; hand_r @ .2 .14 .1"), (0.75f, "pelvis @ 0 -.32 0; pelvis 14 0 4; spine_02 8 0 0; Head 24 0 0; hand_* @ .22 0 .24; foot_* @ .14 0 -.05"),
                (1.1f, "pelvis @ 0 -.38 0; pelvis 20 0 5; spine_02 10 0 0; Head 34 0 8; hand_* @ .26 -.02 .28; foot_* @ .16 0 -.05")
            });
            plan.Move(w, "Fall", 1.9f, false, new[]
            {
                (0f, ""), (0.4f, "pelvis @ 0 .02 -.06; pelvis -34 0 6; Head -10 0 0; hand_* = .7 1.1 .4 > .3 .3 1"), (0.9f, "pelvis @ .05 -.3 0; pelvis 10 0 14; spine_02 10 0 0; Head 14 0 0; hand_r @ .3 0 .3; hand_l @ .2 0 .2; foot_* @ .1 0 -.1"),
                (1.35f, "pelvis @ .1 -.52 .06; pelvis 34 0 10; spine_01 6 0 0; Head 0 30 0; hand_r = .8 .2 .7 > .6 0 1; hand_l = -.8 .2 .5 > -.8 0 .8; foot_* = .3 .1 -.75; foot_* 60 0 0"), (1.9f, "pelvis @ .1 -.54 .06; pelvis 37 0 11; spine_01 6 0 0; Head 4 40 0; hand_r = .82 .18 .68 > .6 0 1; hand_l = -.82 .18 .48 > -.8 0 .8; foot_* = .3 .1 -.78; foot_* 60 0 0")
            });
            plan.Leaps(w, new[]
            {
                (0f, ""), (0.6f, "pelvis @ 0 -.3 -.12; pelvis -4 0 0; spine_02 8 0 0; Head -20 0 0"), (0.8f, "pelvis @ 0 .2 .1; pelvis -34 0 0; Head 20 0 0; hand_* = .5 1.75 .5 > 0 1 .2; foot_* @ 0 .02 -.1; foot_* 30 0 0"),
                (1.1f, "pelvis @ 0 .2 0; pelvis -30 0 0; Head 20 0 0; hand_* = .36 1.95 .1 > 0 .6 -1; foot_* @ .05 .4 .1"), (1.45f, "pelvis @ 0 .05 0; pelvis -6 0 0; hand_* = .36 1.4 .8 > 0 .1 1; foot_* @ .08 .1 .05"), (1.6f, "pelvis @ 0 -.28 0; pelvis 14 0 0; spine_02 10 0 0; Head -24 0 0; hand_* @ .06 0 .3; foot_* @ .08 0 .05"), (2.6f, "")
            });

            // Right, left, and then both.
            const string bent = "pelvis @ 0 -.12 .04; pelvis -12 0 0; Head -8 0 0; ";
            plan.Move(w, "Drum", 2.9f, false, new[]
            {
                (0f, ""), (0.6f, "pelvis @ -.08 -.06 -.04; pelvis -20 -10 -6; spine_03 -6 -12 0; Head 4 16 0; hand_r = .5 1.55 .3 > .1 1 -.2"), (0.92f, bent + "pelvis 2 8 0; spine_03 6 10 0; hand_r = .22 .26 .92 > 0 -1 .2; hand_l @ .06 0 -.05"),
                (1.12f, bent + "pelvis @ .08 -.06 0; pelvis -18 10 6; spine_03 -6 12 0; Head 4 -16 0; hand_r = .24 .26 .9 > 0 -1 .2; hand_l = -.5 1.55 .3 > -.1 1 -.2"), (1.42f, bent + "pelvis 2 -8 0; spine_03 6 -10 0; hand_l = -.22 .26 .92 > 0 -1 .2; hand_r @ .06 0 .1"),
                (1.75f, "pelvis @ 0 0 .02; pelvis -44 0 0; spine_02 -6 0 0; Head 26 0 0; hand_* = .34 1.9 .1 > 0 1 -.4"), (2.02f, "pelvis @ 0 -.22 .08; pelvis 8 0 0; spine_02 10 0 0; Head -28 0 0; hand_* = .2 .25 .98 > 0 -1 .2"), (2.35f, "pelvis @ 0 -.24 .08; pelvis 9 0 0; spine_02 10 0 0; Head -28 0 0; hand_* = .2 .25 .96 > 0 -1 .2"), (2.9f, "")
            }, ("raised", 0.6f), ("hit_from", 0.76f), ("hit_to", 0.92f), ("hit_from 2", 1.27f), ("hit_to 2", 1.42f), ("hit_from 3", 1.88f), ("hit_to 3", 2.04f));
            plan.Blow(w, "Slam", 0.95f, 1.32f, 1.5f, 2.9f, (0f, ""), (0.4f, "pelvis @ 0 -.2 -.08; pelvis 4 0 0; spine_02 8 0 0; Head -20 0 0; hand_* @ .1 0 -.05"), (0.95f, "pelvis @ 0 .06 .1; pelvis -62 0 0; spine_02 -8 0 0; Head 36 0 0; hand_* = .4 2.1 -.35 > 0 1 -.6; foot_* @ .06 0 .1"),
                (1.28f, "pelvis @ 0 .09 .14; pelvis -64 0 0; spine_02 -10 0 0; spine_03 -6 0 0; Head 40 0 0; hand_* = .32 2.15 -.45 > 0 .8 -1; foot_* @ .06 .03 .1; foot_* 18 0 0"), (1.46f, "pelvis @ 0 -.3 .16; pelvis 14 0 0; spine_02 14 0 0; Head -36 0 0; hand_* = .24 .25 1.15 > 0 -1 .3; foot_* @ .08 0 0"),
                (1.9f, "pelvis @ 0 -.32 .16; pelvis 15 0 0; spine_02 14 0 0; Head -36 0 0; hand_* = .24 .24 1.13 > 0 -1 .3; foot_* @ .08 0 0"), (2.9f, ""));
            // On three of them, and the fourth comes round like a tree.
            plan.Blow(w, "Haymaker", 0.65f, 0.9f, 1.14f, 2.1f, (0f, ""), (0.65f, "pelvis @ -.06 -.1 -.06; pelvis -6 26 -6; spine_02 0 14 0; spine_03 0 18 0; Head 0 -46 0; hand_r = 1.05 .85 -.35 > 1 .1 -.4"), (0.9f, "pelvis @ -.05 -.18 0; pelvis 2 10 0; spine_03 4 6 0; Head 0 -14 0; hand_r = 1.05 .42 .55 > 1 -.1 .6"),
                (1.02f, "pelvis @ -.03 -.2 .04; pelvis 4 -8 0; spine_03 6 -10 0; hand_r = .45 .36 1.15 > .3 -.1 1"), (1.14f, "pelvis @ 0 -.2 .04; pelvis 4 -24 0; spine_03 6 -22 0; Head 0 36 0; hand_r = -.4 .42 1.02 > -1 0 .7"), (1.5f, "pelvis @ 0 -.14 0; pelvis 0 -14 0; spine_03 0 -12 0; Head 0 20 0; hand_r = -.1 .45 .85 > -.6 -.6 .7"), (2.1f, ""));
            plan.Blow(w, "Backhand", 0.6f, 0.82f, 1.02f, 1.9f, (0f, ""), (0.6f, "pelvis @ .06 -.1 -.05; pelvis -6 20 6; spine_02 0 12 0; spine_03 0 14 0; Head 0 -34 0; hand_l = .42 1 .5 > 1 .4 .2"), (0.82f, "pelvis @ .05 -.16 0; pelvis 0 0 4; spine_03 2 0 0; hand_l = -.1 .7 1.1 > .4 0 1"),
                (0.92f, "pelvis @ .04 -.16 .02; pelvis 0 -14 2; spine_03 2 -10 0; hand_l = -.75 .62 .95 > -.7 0 .8"), (1.02f, "pelvis @ .03 -.14 0; pelvis -2 -26 0; spine_03 0 -18 0; Head 0 34 0; hand_l = -1.12 .7 .2 > -1 .1 .1"), (1.4f, "pelvis @ 0 -.1 0; pelvis 0 -10 0; hand_l = -.8 .5 .3 > -.6 -.8 .2"), (1.9f, ""));
            // Down on both fists, and he swings himself through between them, feet first.
            plan.Blow(w, "Vault", 0.6f, 0.95f, 1.22f, 2.5f, (0f, ""), (0.6f, "pelvis @ 0 -.24 -.26; pelvis -2 0 0; spine_02 10 0 0; Head -20 0 0; hand_* @ .1 0 .3"), (0.92f, "pelvis @ 0 .06 .3; pelvis -26 0 0; Head 14 0 0; hand_* @ .14 0 .12; foot_* = .14 .5 .2; foot_* -10 0 0"),
                (1.1f, "pelvis @ 0 .1 .62; pelvis -58 0 0; spine_02 6 0 0; Head 30 0 0; hand_* @ .14 0 -.12; foot_* = .13 .78 .98; foot_* -62 0 0"), (1.24f, "pelvis @ 0 0 .74; pelvis -56 0 0; spine_02 8 0 0; Head 30 0 0; hand_* @ .14 0 -.2; foot_* = .13 .58 1.12; foot_* -56 0 0"),
                (1.5f, "pelvis @ 0 -.24 .5; pelvis -36 0 0; Head 14 0 0; hand_* = .62 .8 .4 > .2 -.6 1; foot_* @ .08 0 .72"), (1.95f, "pelvis @ 0 -.2 .2; pelvis -8 0 0; hand_* @ .08 0 .2; foot_* @ .06 0 .3"), (2.5f, ""));
            // Head down, and nothing holds him.
            static string Rolls(float t) => $"pelvis @ 0 {N(-0.14f + 0.06f * Wave(t, 0.4f))} 0; pelvis {N(10f + 9f * Wave(t, 0.05f))} 0 0; spine_02 8 0 0; Head -34 0 0; ";
            plan.Blow(w, "Bowl", 0.75f, 1.05f, 1.9f, 3f, (0f, ""), (0.35f, "pelvis @ 0 -.12 -.1; Head -10 0 0; hand_r = .42 .75 .55 > 0 -1 .2"), (0.5f, "pelvis @ 0 -.16 -.1; Head -14 0 0; hand_r @ .06 0 .15"), (0.75f, "pelvis @ 0 -.26 -.22; pelvis 4 0 0; spine_02 10 0 0; Head -26 0 0; hand_* @ .08 0 .1"),
                (1.05f, Rolls(0f) + "hand_* @ .04 .22 .42; foot_* @ .04 0 -.35"), (1.27f, Rolls(0.4f) + "hand_* @ .04 0 -.2; foot_* @ .04 .22 .15"), (1.48f, Rolls(0f) + "hand_* @ .04 .22 .42; foot_* @ .04 0 -.35"), (1.69f, Rolls(0.4f) + "hand_* @ .04 0 -.2; foot_* @ .04 .22 .15"), (1.9f, Rolls(0f) + "hand_* @ .04 .2 .42; foot_* @ .04 0 -.3"),
                (2.3f, "pelvis @ 0 -.2 -.1; pelvis -8 0 0; Head -4 0 0; hand_* @ .1 0 .3; foot_* @ .04 0 .1"), (3f, ""));
        };
        return p;
    }
}
#endif
