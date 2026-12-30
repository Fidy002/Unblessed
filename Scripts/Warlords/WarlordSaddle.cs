using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// Those that ride: two warlords, each with a life, blows and a bar of its own. As long as the one sits on the other it goes where that
/// goes, and strikes from up there. Struck so hard that it reels, it comes off, and climbs up again once it can. If its mount falls it is
/// thrown and fights on on foot; if it falls itself, its mount goes on alone.
public sealed partial class Warlord
{
    const float Thrown = 2.4f, Afoot = 9f, Mounts = 16f, Twists = 40f; // seconds on its knees when its mount has died under it, on foot before it wants up again, metres it leaps for that, and degrees it turns in the saddle

    int mountSeed; // of the one it came on. 0: it walks
    Warlord mount;
    bool saddled, seated, mounting, paired;
    float afoot, twist, twistPace;

    /// The one it rides, as long as that lives. Null: it has none, or none any more.
    Warlord Mount
    {
        get
        {
            if (mountSeed == 0) return null;
            if (mount == null || !IsInstanceValid(mount)) mount = all.Find(w => w != this && w.Genome.Seed == mountSeed && With(w) && !all.Exists(r => r != this && r.mount == w && r.IsAlive));
            return mount is { IsAlive: true } ? mount : null;
        }
    }
    /// Somebody sits on it.
    bool Bears => all.Exists(w => w.saddled && w.mount == this && w.IsAlive);
    /// Whoever came with it has fallen: nothing holds it back any more.
    bool Bereft => paired && Partner == null;
    /// It stands in the way of men.
    public override bool Blocks => !saddled && Rig != null && GlobalPosition.Y - Rig.Ground < 2.5f;

    /// Every machine, before its body moves.
    void Sit()
    {
        if (mountSeed == 0 || Rig is not CreatureRig body) return;
        if (!seated) { seated = true; saddled = Mount != null && !dead; }
        if (saddled && (Mount == null || dead)) { saddled = false; if (Multiplayer.IsServer() && !dead) Unhorse(Thrown); }
        body.On = saddled ? Mount.Rig as CreatureRig : null;
        if (saddled) GlobalPosition = Saddle;
    }

    /// Its own feet, when it sits on it.
    Vector3 Saddle => (mount.Rig as CreatureRig).Seat.at + Vector3.Down * ((CreatureRig)Rig).Sits;

    /// Host. It comes off, to the side, and is down for so long.
    void Unhorse(float seconds)
    {
        saddled = false;
        afoot = 0f;
        ((CreatureRig)Rig).On = null;
        kneels = seconds;
        Rpc(MethodName.StunRpc, seconds);
        Enter(Mind.Stunned);
        IsStunned = true;
        fall = 3f;
        shove = Mathx.Cross(Vector3.Up, Ahead) * (Chance.Value < 0.5f ? 9f : -9f);
    }

    /// Host. In the saddle it neither walks nor turns by itself: it only looks for somebody to strike at.
    void Ride(float dt)
    {
        prey = IsInstanceValid(mount.prey) && !mount.prey.IsDown ? mount.prey : ChoosePrey();
        float aside = 0f;
        if (prey != null)
        {
            Vector3 to = (prey.GlobalPosition - GlobalPosition).Flat();
            float distance = to.Length();
            Vector3 toward = distance > 0.01f ? to / distance : Ahead;
            float bears = Mathx.DeltaAngle(mount.Yaw, Mathx.YawOf(toward));
            float To(Beat[] some) => bears - School.Bearings[some[0].Move];
            aside = Mathf.Clamp(mind == Mind.Attack ? To(row[beat..]) : bears * 0.6f, -Twists, Twists);
            if (mind == Mind.Attack) SwingWeapon(toward, 0f, dt);
            else if (mind != Mind.Intro && Heeds()) { }
            else if (!Obeys && mindTime > (mind == Mind.Intro ? IntroTime : eager) && School.Saddle.Length > 0 && !Yields
                && System.Array.FindAll(School.Saddle, r => Mathf.Abs(To(r)) < Twists + 8f && Mathf.Abs(distance - Rig.Best(r[0].Move)) < 1.6f) is { Length: > 0 } fit)
            {
                List<Beat[]> rows = new(fit);
                if (rows.Count > 1) rows.Remove(rowBefore);
                row = rowBefore = rows[Chance.Range(0, rows.Count)];
                beat = 0;
                Strike();
            }
            else if (mind is Mind.Intro && mindTime > IntroTime) Enter(Mind.Approach);
        }
        else if (mind != Mind.Approach && mindTime > IntroTime) Enter(Mind.Approach);
        twist = Mathx.Damp(twist, aside, ref twistPace, 0.35f, dt);
        Yaw = mount.Yaw + twist;
        pace = pacePush = shove = Vector3.Zero;
        fall = 0f;
    }

    /// Host. On foot, with its mount still alive: back up, if it is near enough.
    bool Remounts(float dt)
    {
        if ((afoot += dt) < Afoot || Mount is not { } to || to.mind == Mind.Stunned || to.mind == Mind.Attack || to.GlobalPosition.DistanceTo(GlobalPosition) > Mounts) return false;
        mounting = true;
        StartLeap(to.GlobalPosition);
        return true;
    }
}
