using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// Carries a body from one movement into the next (inertialization). The clips are cut hard; what the eye sees is the
/// difference between the old pose and the new one, which keeps its speed and settles like a damped spring.
/// So nothing stops dead when a clip ends, and a clip may even follow itself.
public sealed class Momentum
{
    const float Fastest = 6f; // radians a second a joint may carry over. More would throw the limbs past their goal.

    readonly Joint[] bones, everything;
    readonly Quaternion[] shown, target, still;
    readonly Vector3[] turn, turnPace, pace;
    readonly Joint hips;
    Vector3 hipsStill, hipsShown, hipsTarget, hipsOff, hipsOffPace, hipsPace;
    float stiffness = 12f;
    int age = -1; // pictures since the last change; -1 before the first one
    bool changed;

    public Momentum(Figure body)
    {
        bones = body.Joints;
        hips = body[Bone.Hips];
        everything = body.Joints;
        shown = new Quaternion[bones.Length];
        target = new Quaternion[bones.Length];
        still = new Quaternion[everything.Length];
        turn = new Vector3[bones.Length];
        turnPace = new Vector3[bones.Length];
        pace = new Vector3[bones.Length];
    }

    /// The clips change in this frame. After this many seconds the old movement is as good as gone.
    public void Change(float seconds)
    {
        stiffness = 4.7f / Mathf.Max(seconds, 0.05f);
        changed = true;
    }

    /// Right after the clips have posed the body, before anything else bends it.
    public void Apply(float dt)
    {
        bool first = age < 0, begins = changed && !first;
        changed = false;
        age = first ? 1000 : begins ? 0 : Mathf.Min(age + 1, 1000);
        float fall = Mathf.Exp(-stiffness * dt);
        for (int i = 0; i < bones.Length; i++)
        {
            Quaternion now = bones[i].LocalRotation;
            if (begins)
            {
                turn[i] = Between(now, shown[i]);
                turnPace[i] = Mathx.Clamp(pace[i], Fastest);
            }
            // One picture later it is known how fast the new clip moves by itself.
            else if (age == 1 && dt > 0f) turnPace[i] = Mathx.Clamp(turnPace[i] - Between(target[i], now) / dt, Fastest);
            target[i] = now;
            Settle(ref turn[i], ref turnPace[i], fall, dt);
            Quaternion pose = Turned(turn[i]) * now;
            if (dt > 0f && !first) pace[i] = Between(shown[i], pose) / dt;
            bones[i].LocalRotation = shown[i] = pose;
        }

        Vector3 place = hips.LocalPosition;
        if (begins) { hipsOff = hipsShown - place; hipsOffPace = hipsPace; }
        else if (age == 1 && dt > 0f) hipsOffPace -= (place - hipsTarget) / dt;
        hipsTarget = place;
        Settle(ref hipsOff, ref hipsOffPace, fall, dt);
        place += hipsOff;
        if (dt > 0f && !first) hipsPace = (place - hipsShown) / dt;
        hips.LocalPosition = hipsShown = place;
    }

    /// Once everything else has bent it: remember the pose, to show it again while time stands still.
    public void Remember()
    {
        for (int i = 0; i < everything.Length; i++) still[i] = everything[i].LocalRotation;
        hipsStill = hips.LocalPosition;
    }

    public void ShowAgain()
    {
        if (age < 0) return;
        for (int i = 0; i < everything.Length; i++) everything[i].LocalRotation = still[i];
        hips.LocalPosition = hipsStill;
    }

    /// A critically damped spring towards zero, solved exactly, so the frame rate does not matter.
    void Settle(ref Vector3 off, ref Vector3 speed, float fall, float dt)
    {
        Vector3 push = speed + stiffness * off;
        off = (off + push * dt) * fall;
        speed = (speed - stiffness * dt * push) * fall;
    }

    /// The turn from one rotation to another the short way round: its axis, as long as its angle.
    static Vector3 Between(Quaternion from, Quaternion to)
    {
        Quaternion q = to * Mathx.Inverse(from);
        if (q.W < 0f) q = new Quaternion(-q.X, -q.Y, -q.Z, -q.W);
        var axis = new Vector3(q.X, q.Y, q.Z);
        float sin = axis.Length();
        return sin < 1e-5f ? axis * 2f : axis * (2f * Mathf.Atan2(sin, q.W) / sin);
    }

    static Quaternion Turned(Vector3 by)
    {
        float angle = by.Length();
        return angle < 1e-5f ? Quaternion.Identity : new Quaternion(by / angle, angle);
    }
}
