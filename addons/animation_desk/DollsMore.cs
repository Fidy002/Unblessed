#if TOOLS
using System;
using System.Linq;
using Godot;

namespace Unblessed;

/// The jointed dolls on six legs, and the two on one chain. See Tools/build_dolls.py for their bones.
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
}
#endif
