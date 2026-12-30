using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// An arm that should not be there and has a will of its own: see ArmWhims. It also swings when he walks and
/// strikes when he strikes, a little later than the arm it takes after. What it does of its own are clips, see ArmClips.
public sealed class SpareArm
{
    /// How fast it follows its whims, and how far it moves.
    readonly float pace = 1f, reach = 1f;

    sealed class Finger
    {
        public Joint it;
        public Quaternion rest;
        public Vector3 close, splay; // the axes it bends about, in its own space
        public float most, wide;     // degrees when shut, degrees when spread
        public int which, clip; // clip: which joint that is in the clips
        public Quaternion made;  // its rest, as seen from the arm
    }

    static readonly string[] Names = { "thumb", "index", "middle", "ring", "pinky" };
    static readonly float[] Wide = { 14f, 11f, 2f, -7f, -14f }, Shut = { 74f, 94f, 58f }, ShutThumb = { 26f, 40f, 52f };

    public Joint Upper { get; private set; }
    public Joint Fore { get; private set; }
    public Joint Hand { get; private set; }

    readonly List<Finger> fingers = new();
    readonly ArmClips clips = ArmClips.All;
    int upperClip, foreClip, handClip;
    Vector3 handAlong, handPalm; // in the space of the hand
    Quaternion upperMade, foreMade, handMade; // their rest, as seen from the arm
    bool lefty;
    Quaternion upperRest, foreRest, handRest, swing = Quaternion.Identity, facing = Quaternion.Identity;
    float side, delay, lift, fist = 0.8f;
    bool crossed;
    ArmLead lead;
    ArmWhims whims;

    /// The arm itself. Its shoulder is the root of it.
    public readonly Figure Body;

    public SpareArm(Figure body, GeometryInstance3D[] skin) { Body = body; this.skin = skin; }

    /// While it still stretches out in its rest pose.
    public void Join(ArmLead of, ref Rng rng)
    {
        Survey();
        lead = of;
        delay = rng.Range(0.05f, 0.16f);
        lift = rng.Range(14f, 34f);
        crossed = rng.Chance(0.5f);
        fist = rng.Range(0.5f, 0.95f);
        Quaternion inverse = Mathx.Inverse(lead.Body), mine = lead.Frame(Upper, Fore, Hand), born = lead.FrameOf(side);
        // Laid over the arm he was born with; `swing` then turns it back out to where it grows.
        Quaternion over = born * Mathx.Inverse(mine) * inverse;
        upperRest = over * Upper.Rotation;
        foreRest = over * Fore.Rotation;
        handRest = over * Hand.Rotation;
        Vector3 from = born * Mathx.Ahead, to = mine * Mathx.Ahead;
        swing = Mathx.FromTo(from, to);
        facing = Mathx.Turn(Mathx.SignedAngle(Mathx.OnPlane(from, Vector3.Up), Mathx.OnPlane(to, Vector3.Up), Vector3.Up), Vector3.Up);
        whims = new ArmWhims(rng.Range(0, int.MaxValue));
    }

    /// Finds its bones and the way each of them bends: it lies along X, palm down, thumb ahead.
    void Survey()
    {
        Joint Find(string start) => Array.Find(Body.Joints, t => t.Name.StartsWith(start));
        Upper = Find("upperarm");
        Fore = Find("lowerarm");
        Hand = Find("hand");
        Vector3 palm = -Body.Root.Up, thumbwards = Body.Root.Forward, knuckles = Find("middle_01").Position;
        side = -Mathf.Sign(Body.Root.InverseTransformPoint(Hand.Position).X);
        Vector3 hand = (knuckles - Hand.Position).Normalized();
        static Vector3 Own(Joint bone, Vector3 axis) => (Mathx.Inverse(bone.Rotation) * axis).Normalized();
        lefty = Hand.Name.EndsWith("_l");
        Quaternion Made(Joint bone) => Body.Rest[bone.Index].Basis.GetRotationQuaternion();
        (upperMade, foreMade, handMade) = (Made(Upper), Made(Fore), Made(Hand));
        (upperClip, foreClip, handClip) = (clips.IndexOf(Upper.Name), clips.IndexOf(Fore.Name), clips.IndexOf(Hand.Name));
        handAlong = Own(Hand, hand);
        handPalm = Own(Hand, palm);
        palmLong = Mathx.Distance(Hand.Position, knuckles) / Hand.Scale;
        grown = Upper.LocalScale;
        Length = Mathx.Distance(Upper.Position, Fore.Position) + Mathx.Distance(Fore.Position, Hand.Position) + 1.5f * palmLong * Hand.Scale;

        fingers.Clear();
        for (int f = 0; f < Names.Length; f++)
            for (int j = 0; j < 3; j++)
            {
                Joint it = Find($"{Names[f]}_0{j + 1}"), next = j < 2 ? Find($"{Names[f]}_0{j + 2}") : it;
                Vector3 along = (j < 2 ? next.Position - it.Position : it.Position - it.Parent.Position).Normalized();
                // The thumb closes across the palm, over the other fingers.
                Vector3 towards = f > 0 ? palm : knuckles + palm * (0.35f * Mathx.Distance(Hand.Position, knuckles)) - it.Position;
                fingers.Add(new Finger
                {
                    it = it, rest = it.LocalRotation, clip = clips.IndexOf(it.Name), made = Made(it), which = f, most = f > 0 ? Shut[j] : ShutThumb[j], wide = j == 0 ? Wide[f] : 0f,
                    close = Own(it, Mathx.Cross(along, towards)), splay = Own(it, Mathx.Cross(along, thumbwards))
                });
            }
    }

    /// A turn from the clips as this arm makes it, about its own bone.
    Quaternion Own(Quaternion moved, Quaternion made) => (made.Inverse() * (lefty ? ArmClips.Mirrored(moved) : moved) * made).Normalized();

    /// strike, open and limp run from 0 to 1: he attacks, he threatens, he is stunned.
    public void Pose(float dt, float strike, float open, float limp)
    {
        if (dt <= 0f) return;
        whims.Step(dt * pace);
        float will = reach * (1f - strike) * (1f - 0.45f * open) * (1f - 0.85f * limp);

        Quaternion body = lead.Body;
        ArmLead.Turns same = lead.At(side, delay), other = lead.At(-side, delay).Mirrored, blow = side > 0f ? same : other; // the right arm leads every blow
        ArmLead.Turns t = ArmLead.Turns.Between(ArmLead.Turns.Between(crossed ? other : same, same, open), blow, strike);
        // While he does nothing in particular it only half listens to him.
        float listen = Mathf.Max(strike, open);
        Quaternion shoulder = Mathx.Between(Quaternion.Identity, t.shoulder, Mathx.Lerp(0.62f, 1f, Mathf.Max(listen, 0.8f * limp)));
        Quaternion elbow = Mathx.Between(Quaternion.Identity, t.elbow, Mathx.Lerp(0.3f, 1f, listen));
        Quaternion wrist = Mathx.Between(Quaternion.Identity, t.wrist, Mathx.Lerp(0.3f, 1f, listen));
        Quaternion turned = Mathx.Between(facing, Quaternion.Identity, 0.45f * strike);
        Quaternion outward = Mathx.Between(swing, Quaternion.Identity, 0.45f * strike);
        float up = lift * (1f - 0.6f * Mathf.Max(strike, limp));
        // Up and sideways as seen from where it grows, not from his chest.
        // Swinging the arm and rolling it are two things: the one is seen from where it grows, the other goes along with it.
        Quaternion moved = Mathx.Part(lefty ? ArmClips.Mirrored(whims[upperClip]) : whims[upperClip], will);
        Vector3 along = Mathx.Right * (lefty ? -1f : 1f), goes = moved * along;
        Quaternion swings = Mathx.FromTo(along, goes), rolls = swings.Inverse() * moved;
        Quaternion aim = Mathx.Turn(-side * whims.Aside * will, Vector3.Up) * swings * Mathx.Turn(side * (up + whims.High * will), Mathx.Ahead);
        shoulder = turned * aim * shoulder * Mathx.Inverse(turned) * outward;

        Quaternion upperAt = body * shoulder * upperRest, foreAt = body * shoulder * elbow * foreRest, handAt = body * shoulder * elbow * wrist * handRest;
        Upper.Rotation = upperAt * (upperMade.Inverse() * rolls * upperMade);
        Fore.Rotation = Upper.Rotation * Mathx.Inverse(upperAt) * foreAt * Mathx.Part(Own(whims[foreClip], foreMade), will);
        Hand.Rotation = Fore.Rotation * Mathx.Inverse(foreAt) * handAt * Mathx.Part(Own(whims[handClip], handMade), will);

        // Of its fingers so much does what it feels like. The rest makes a fist when he strikes, spreads when he threatens and droops when he is stunned.
        float own = (1f - strike) * (1f - open) * (1f - 0.8f * limp);
        float shut = Mathx.Lerp(Mathx.Lerp(fist * strike, 0.22f, open), 0.3f, 0.8f * limp) / Mathf.Max(1f - own, 0.01f);
        foreach (Finger j in fingers)
        {
            Quaternion does = j.rest * Own(whims[j.clip], j.made);
            if (own < 0.999f) does = Mathx.Between(j.rest * Mathx.Turn(j.wide * open, j.splay) * Mathx.Turn(j.most * Mathx.Clamp01(shut), j.close), does, own);
            j.it.LocalRotation = grip > 0.001f ? Mathx.Between(does, j.rest * Own(clips.Moved(style, Mathf.Min(stage, 3f), j.clip), j.made), grip) : does;
        }
    }

    // ---------- blows ----------

    float grip, gripPace, palmLong, heat, stage = 9f;
    ArmClips.Reach blow; // as seen from where it strikes to, in lengths of the arm
    Vector3 off, offPace; // of the hand: left over from what it did before
    float face; // degrees
    Vector3 held;
    const float Fastest = 40f; // metres per second
    float from = 1f, beam, beamPace, heading, headingPace, twist, twistPace; // smoothed: where the blow comes from and goes, how the hand is turned
    ArmStyle style;
    Vector3 grown;
    readonly GeometryInstance3D[] skin;

    /// Shoulder to fingertips in metres, as it grew.
    public float Length { get; private set; }
    /// The way of its forearm and hand.
    public BladeTrace Trace { get; } = new();
    /// How far around the line of its bones it hits, in metres.
    public float Thick => 0.075f * Hand.Scale;

    /// After Pose. at: 0 to 1 it draws back, to 2 it strikes, to 3 it lets go again. facing: the way the blow goes.
    /// goal: where it is to end. side: which side it comes from, -1 or 1.
    public void Strike(float dt, float at, ArmStyle how, float facing, Vector3 goal, float side, bool warn)
    {
        bool anew = at < stage - 0.5f;
        Vector3 was = Mathx.Yaw(face - facing) * (blow.Hand + off);
        stage = at;
        style = how;
        face = facing;
        from = side;
        Vector3 to = Mathx.Yaw(-face) * (goal - Upper.Position);
        float yaw = Mathx.YawOf(to), pitch = Mathf.Asin(Mathf.Clamp(to.Y / Mathf.Max(to.Length(), 0.01f), -1f, 1f)) * Mathx.Deg;
        // The clip strikes at somebody straight ahead. How far beside and above that this one stands is made up for here: right from the
        // beginning where the whole arm goes one way, only with the blow itself where it first swings out to the side.
        blow = clips.At(how, at, from < 0f);
        Vector3 end = clips.End(how);
        float struck = Mathx.Clamp01(at - 1f);
        (float round, float over) = how switch { ArmStyle.Slap => (0f, 1f), ArmStyle.Slam => (1f, struck), _ => (struck, 1f) };
        Quaternion aim = Mathx.Yaw((yaw - Mathx.YawOf(end) * from) * round);
        Vector3 beside = Mathx.Cross(Vector3.Up, aim * blow.Hand.Flat());
        if (how == ArmStyle.Slam) beside = Mathx.Yaw(yaw) * Mathx.Right; // over its head and down
        aim = Mathx.Turn(-(pitch - Mathf.Asin(Mathf.Clamp(end.Normalized().Y, -1f, 1f)) * Mathx.Deg) * over, beside) * aim;
        (blow.Hand, blow.Elbow, blow.Point, blow.Palm) = (aim * blow.Hand, aim * blow.Elbow, aim * blow.Point, aim * blow.Palm);
        if (anew)
        {
            off = grip < 0.01f ? Vector3.Zero : was - blow.Hand; // out of one blow into the next without a jump
            offPace = Vector3.Zero;
        }
        off = Mathx.Damp(off, Vector3.Zero, ref offPace, 0.16f, dt);
        Bring(dt, Mathx.Smooth(0f, 1f, at / 0.75f) * (1f - Mathx.Smooth(0f, 1f, (at - 2.1f) / 0.8f)), warn);
    }

    /// After Pose, while it strikes nobody. Whatever it was in the middle of runs out softly.
    public void Relax(float dt)
    {
        stage = 9f;
        Bring(dt, 0f, false);
    }

    void Bring(float dt, float wanted, bool warn)
    {
        grip = Mathx.Damp(grip, wanted, ref gripPace, wanted < grip ? 0.18f : 0.07f, dt);
        if (grip < 0.001f && wanted <= 0f) grip = gripPace = 0f;
        Upper.LocalScale = grown * Mathx.Lerp(1f, ArmMoves.Grow, grip);
        Glow(Mathf.MoveToward(heat, warn ? 1f : 0f, dt * (warn ? 9f : 4f)));
        if (grip > 0f)
        {
            Vector3 root = Upper.Position, now = Hand.Position - root, bent = Fore.Position - root, go = blow.Hand + off;
            float most = Mathx.Distance(root, Fore.Position) + Mathx.Distance(Fore.Position, Hand.Position);
            Vector3 straight = Mathx.Yaw(face) * go.Normalized(), point = Mathx.Yaw(face) * (Mathx.FromTo(blow.Hand, go) * blow.Point);
            bool fresh = grip < 0.02f;
            beam = fresh ? from : Mathx.Damp(beam, from, ref beamPace, 0.14f, dt);
            heading = fresh ? face : Mathx.DampAngle(heading, face, ref headingPace, 0.14f, dt);
            Vector3 beside = Mathx.Yaw(heading) * Mathx.Right * beam;
            // Eased from what the arm is doing anyway into the blow, elbow and all.
            // Always around the outside: straight from hanging down to overhead there would be no telling which way.
            Vector3 outside = (Mathx.Yaw(heading) * Mathx.Ahead * 0.5f + beside * 0.8f + Vector3.Up * 0.3f).Normalized();
            Vector3 there = Mathx.Arc(Mathx.Arc(now.Normalized(), outside, grip), Mathx.Arc(outside, straight, grip), grip) * Mathx.Lerp(now.Length(), Mathf.Min(go.Length(), 1f) * most, grip);
            // However far it has to come round, the hand travels no faster than this.
            held = fresh ? there.Normalized() : Mathx.TurnToward(held, there.Normalized(), Fastest / most * dt * Mathx.Deg).Normalized();
            there = held * there.Length();
            // Its elbow changes sides by way of the middle, like the rest of it.
            Vector3 elbow = Mathx.Yaw(heading) * new Vector3(blow.Elbow.X * beam * from, blow.Elbow.Y, blow.Elbow.Z);
            TwoBone.Bend(Upper, Fore, Hand, root + there, Mathx.Arc(bent.Normalized(), elbow.Normalized(), grip), 1f);
            TwoBone.Aim(Hand, Hand.TransformDirection(handAlong), point, grip);
            Vector3 palm = Mathx.OnPlane(Hand.TransformDirection(handPalm), point), ahead = Mathx.OnPlane(Mathx.Yaw(face) * blow.Palm, point);
            twist = Mathx.Damp(twist, 70f * Mathf.Sin(Mathx.SignedAngle(palm, ahead, point) * Mathx.Rad), ref twistPace, 0.07f, dt);
            Hand.Rotation = Mathx.Turn(twist * grip, point) * Hand.Rotation;
        }
        Vector3 fingers = Hand.TransformDirection(handAlong) * (palmLong * Hand.Scale * (style == ArmStyle.Slam && grip > 0.5f ? 1.1f : 1.6f));
        Trace.Push(new Edge(Mathx.Lerp(Fore.Position, Hand.Position, 0.3f), Hand.Position + fingers), dt);
    }

    void Glow(float hot)
    {
        if (hot == heat) return;
        heat = hot;
        foreach (GeometryInstance3D part in skin) part.SetInstanceShaderParameter("heat", heat);
    }
}
