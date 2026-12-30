using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// What a warlord throws, and what it makes burst out of the ground. The host says when, where to and with which dice;
/// every machine then lets the same things fly, and judges them for its own player.
public sealed partial class Warlord
{
    Element Element => Genome.Element;
    Node3D stone; // the one it has torn out of the ground and not struck yet

    /// Its rite is running, and the name of it is worth reading.
    public bool Chants => IsAlive && Clock.Now < chantsUntil;
    bool sent; // what the blow being shown sends out is on its way
    float chantsUntil, struckAt = -1f;
    Vector3 mark; // where the verse that seeks its prey begins
    float markYaw;

    /// aim: the ground under its prey, or where that will be. enraged: more of everything. peer: whose player it is after.
    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void LooseRpc(int art, Vector3 aim, int dice, bool enraged, int peer)
    {
        sent = true;
        if (!IsAlive) return;
        switch ((Art)art)
        {
            case Art.Hurl: Hurl(aim); break;
            case Art.Furrow: Furrow(aim, enraged); break;
            case Art.Boulder: Strike(aim, dice, enraged); break;
            case Art.Quake: Quake(enraged); break;
            case Art.Javelin: Javelin(aim, enraged); break;
            case Art.Fan: foreach (float turn in fan) Javelin(Beside(aim, turn), enraged && turn == 0f); break;
            case Art.Hail: Hail(aim, dice, enraged); break;
            case Art.Crescent: Crescent(aim); break;
            case Art.Sown: Sown(dice, enraged); break;
            case Art.Rite: Chant(aim, dice, enraged, Player.All.Find(p => p.Peer == peer)); break;
        }
    }

    bool Stands => IsInstanceValid(this) && IsAlive;

    /// For everything that comes out of one cast. Whoever has been caught is left alone by the rest of it for a moment.
    Sting Stinging(float damage, bool cuts = false, bool heavy = true)
    {
        var blow = new AttackDef(Swing.Overhead, 0f, 0f, 0f, damage * Genome.DamageScale, 0f, heavy);
        float spared = 0f;
        return (from, at) =>
        {
            Player me = Player.Local;
            if (!Stands || me == null || Clock.Now < spared || Clock.Now < struckAt + 0.45f) return true;
            bool blood = me.TakeBlow(blow, cuts, from, at, Element, Elements.ByArt);
            if (!blood && (me.IsRolling || me.Action == PlayerAction.Ultimate)) return false;
            spared = Clock.Now + 0.6f;
            if (blood && Genome.Has(Strength.Bloodthirsty)) RpcId(1, MethodName.DrankBloodRpc);
            return true;
        };
    }

    Vector3 Toward(Vector3 aim, out float distance)
    {
        Vector3 to = (aim - GlobalPosition).Flat();
        distance = to.Length();
        return distance > 0.3f ? to / distance : Ahead;
    }

    // ---------- what flies ----------

    const float Notice = 0.95f; // seconds the ground shows what is going to burst out of it: circles this wide take time to leave
    const float Man = 0.3f; // half as wide as a man: whoever stands in a lane with his middle is hit
    const float ThrownShare = 0.6f; // of its weapon, for whatever flies on its own

    /// Half the length of what it throws.
    float ThrownHalf => 0.5f * ThrownShare * Rig.Length;

    /// What flies straight does so at the height of a man, so it leaves from in front of its feet.
    Vector3 Low(Vector3 way, float share, float high) => (GlobalPosition + way * (Rig.Reach * share)) with { Y = Rig.Ground + high };

    void Hurl(Vector3 aim)
    {
        const float flight = 2.3f;
        Vector3 way = Toward(aim, out float distance), side = Mathx.Cross(Vector3.Up, way), from = Rig.Hand;
        float reach = HurlFar(distance), low = Rig.Ground + 1f, half = ThrownHalf;
        Node3D cleaver = Rig.Copy(ThrownShare);
        Rig.Disarm(true);
        Missile thrown = Missile.Throw(cleaver, t =>
        {
            float gone = t / flight, far = Mathf.Sin(gone * Mathf.Pi);
            Vector3 at = from + way * (reach * far) + side * (2.4f * Mathf.Sin(gone * Mathf.Tau));
            at.Y = Mathf.Lerp(from.Y, low, Mathf.Sin(Mathf.Min(gone * 3f, 1f) * Mathf.Pi * 0.5f));
            return IsInstanceValid(this) ? at.Lerp(Rig.Hand, Mathx.Smooth(0f, 1f, (gone - 0.72f) / 0.28f)) : at;
        });
        thrown.Life = flight;
        thrown.Radius = HurlThick;
        thrown.Points = new[] { Vector3.Zero, new Vector3(0f, 0f, half * 0.5f), new Vector3(0f, 0f, -half * 0.5f), new Vector3(0f, 0f, half), new Vector3(0f, 0f, -half) };
        thrown.Spin = new Vector3(0f, 620f, 0f);
        thrown.Again = flight * 0.5f; // it comes back
        thrown.Sting = Stinging(28f, true);
        thrown.Ends = _ => { if (IsInstanceValid(this)) Rig.Disarm(false); };
        thrown.Trailing(Element, half * 1.4f, 0.25f);
        for (int i = 1; i < 5; i++) Hazards.Later(i * 0.5f, () => { if (IsInstanceValid(thrown)) Sfx.Play(Sound.Swing, thrown.GlobalPosition, 0.7f, 0.6f); });
    }

    const float HurlThick = 0.45f;
    static float HurlFar(float distance) => Mathf.Clamp(distance + 3f, 9f, 22f);

    static readonly float[] fan = { 0f, 16f, -16f };
    Vector3 Beside(Vector3 aim, float turn) => GlobalPosition + Mathx.Yaw(turn) * (aim - GlobalPosition);

    void Javelin(Vector3 aim, bool enraged)
    {
        Vector3 from = Low(Toward(aim, out _), JavelinFrom, 1.3f), way = (aim + Vector3.Up * 0.95f - from).Normalized();
        float half = ThrownHalf;
        Missile spear = Missile.Throw(Rig.Copy(ThrownShare), t => from + way * (JavelinSpeed * t));
        spear.Life = JavelinFar / JavelinSpeed;
        spear.Radius = JavelinThick;
        spear.Points = new[] { Vector3.Zero, new Vector3(0f, 0f, half * 0.5f), new Vector3(0f, 0f, half * 0.9f) };
        spear.Sticks = true;
        spear.Sting = Stinging(24f, true, false);
        spear.Trailing(Element, 0.7f, 0.3f).Lit(Element, 9f);
        // The wounded do not leave it at a hole in the ground.
        if (enraged) spear.Ends = at => { if (Stands) Hazards.Burst(at, 2.6f, 0f, Notice, Element, Stinging(20f)); };
    }

    /// Half as wide as what comes along with a charge.
    float ChargeHalf => 0.36f * Rig.Length + Man;

    const float JavelinSpeed = 21f, JavelinFar = 43f, JavelinThick = 0.35f, JavelinFrom = 0.3f;
    const float CrescentSpeed = 12f, CrescentLife = 1.6f, CrescentWide = 4.2f, CrescentThick = 0.3f, QuakeReach = 17f;

    void Crescent(Vector3 aim)
    {
        Vector3 way = Toward(aim, out _), from = Low(way, 0.55f, 0.85f);
        Missile cut = Missile.Throw(Missile.Crescent(Element, CrescentWide), t => Over(from + way * (CrescentSpeed * t), 0.85f));
        cut.Life = CrescentLife;
        cut.Radius = CrescentThick;
        cut.Points = System.Array.ConvertAll(new[] { Vector3.Zero, new Vector3(0.22f, 0f, -0.05f), new Vector3(-0.22f, 0f, -0.05f), new Vector3(0.42f, 0f, -0.2f), new Vector3(-0.42f, 0f, -0.2f) }, p => p * CrescentWide);
        cut.Sting = Stinging(18f, true, false);
        cut.Lit(Element, 7f);
    }

    /// So high over the ground, wherever that is.
    static Vector3 Over(Vector3 at, float high)
    {
        if (Floor.Under(at, 1.5f, 6f, out float ground)) at.Y = ground + high;
        return at;
    }

    /// It rises while the hammer is drawn back. progress: 0 to 1.
    void Tear(float progress)
    {
        Vector3 at = GlobalPosition + Ahead * (Rig.Reach * 0.62f) + Mathx.Cross(Vector3.Up, Ahead) * 0.6f;
        at.Y = Rig.Ground;
        if (!IsInstanceValid(stone))
        {
            stone = Hazards.Boulder(at);
            stone.Scale = Vector3.One * Mathx.Lerp(2.1f, 2.8f, Genome.Heft);
            Dust.Burst(at, 2f);
            Sfx.Play(Sound.Crumble, at, 0.5f, 0.8f);
        }
        stone.GlobalPosition = at + Vector3.Up * (Mathx.Lerp(-1.7f, 2.4f, Mathx.Smooth(0f, 1f, progress)) + 0.06f * Mathf.Sin(Clock.Now * 6f));
        Vector3 size = stone.Scale;
        stone.Quaternion = (stone.Quaternion * Mathx.Aim(14f * Clock.Delta, 32f * Clock.Delta)).Normalized();
        stone.Scale = size;
    }

    /// Its blow has not come: the stone falls back.
    void Drop()
    {
        if (!IsInstanceValid(stone)) return;
        Dust.Burst(stone.GlobalPosition, 0.8f);
        stone.QueueFree();
        stone = null;
    }

    void Strike(Vector3 aim, int dice, bool enraged)
    {
        if (!IsInstanceValid(stone)) Tear(1f);
        Node3D ball = stone;
        stone = null;
        Vector3 from = ball.GlobalPosition;
        float distance = from.DistanceTo(aim), flight = BoulderFlies(distance), high = Mathx.Lerp(1f, 5f, Mathx.Inverse(4f, 20f, distance));
        Sparks.Burst(from, Ahead, 1f);
        Sfx.Play(Sound.Slam, from, 0.8f, 1.2f);
        Missile flying = Missile.Throw(ball, t => from.Lerp(aim + Vector3.Up * 0.3f, t / flight) + Vector3.Up * (high * 4f * (t / flight) * (1f - t / flight)));
        Sting sting = Stinging(30f);
        flying.Life = flight;
        flying.Radius = 1.2f;
        flying.Spin = new Vector3(230f, 60f, 0f);
        flying.Sting = sting;
        flying.Trailing(Element, 1.9f, 0.3f);
        // The ground shows where it comes down as soon as it flies, and bursts with it.
        Hazards.Burst(aim, 3.6f, 0f, flight, Element, sting);
        // And what flies off it bursts as well, all around.
        var rng = new Rng(dice);
        int pieces = enraged ? 9 : 6;
        float first = rng.Range(0f, 360f);
        for (int i = 0; i < pieces; i++)
            Hazards.Burst(aim + Mathx.Way(first + i * 360f / pieces) * rng.Range(4.6f, 6.6f), 1.8f, flight + 0.2f + 0.12f * i, Notice, Element, sting);
    }

    /// Seconds it is in the air. Never so short that nobody could get out of its way.
    static float BoulderFlies(float distance) => Mathf.Clamp(0.55f + distance * 0.05f, Notice, 1.7f);

    // ---------- what the ground shows beforehand ----------

    Art warned; // what is about to fly
    Vector3 warnedAim, landing, chargeFrom;
    float warnedAt, warnedFor;

    /// The host has made up its mind where the next one flies. From now on that does not change any more.
    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void WarnRpc(int art, Vector3 aim, float seconds)
    {
        warned = (Art)art;
        warnedAim = aim;
        warnedAt = Clock.Now;
        warnedFor = seconds;
        chargeFrom = GlobalPosition with { Y = Rig.Ground };
    }

    /// Where its leap is going to end.
    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void LandingRpc(Vector3 at) => landing = at;

    /// For every picture of a blow: where it will come down and how far its wave will run, or which way something will fly.
    void ShowWarning()
    {
        bool leap = shownMove == WarlordMoves.LeapIndex, quake = WarlordMoves.ArtOf(Genome, shownMove) == Art.Quake;
        float reach = quake ? QuakeReach : shown.Shock, lands = leap ? shown.Windup : shown.Lands;
        if (reach > 0f && shown.Swing is Swing.Overhead or Swing.Cast && shownTime < lands)
        {
            float notice = Mathf.Min(leap ? 1.7f : 1.3f, lands * 0.9f), share = 1f - (lands - shownTime) / notice;
            Vector3 at = leap ? landing : (GlobalPosition + Ahead * Rig.Front) with { Y = Rig.Ground };
            if (share > 0f) Hazards.Warn(at, reach, Element, share);
        }

        float since = Clock.Now - warnedAt;
        if (warned == Art.None || since > warnedFor + 0.35f) { warned = Art.None; return; }
        float ready = Mathx.Clamp01(since / warnedFor), gone = Mathx.Clamp01((since - warnedFor) / 0.35f);
        Vector3 way = Toward(warnedAim, out float distance), from = GlobalPosition with { Y = Rig.Ground };
        switch (warned)
        {
            case Art.Hurl: Hazards.Warn(from, way, HurlFar(distance) + ThrownHalf, ThrownHalf + HurlThick + Man, 2.4f, Element, ready, gone); break;
            case Art.Crescent: Hazards.Warn(from + way * (Rig.Reach * 0.55f), way, CrescentSpeed * CrescentLife, 0.42f * CrescentWide + CrescentThick + Man, 0f, Element, ready, gone); break;
            case Art.Charge: Hazards.Warn(chargeFrom + way * (Rig.Reach * 0.6f), way, distance, ChargeHalf, 0f, Element, ready, gone); break;
            case Art.Javelin: Line(warnedAim); break;
            case Art.Fan: foreach (float turn in fan) Line(Beside(warnedAim, turn)); break;
        }

        void Line(Vector3 aim)
        {
            Vector3 way = Toward(aim, out _), start = Low(way, JavelinFrom, 1.3f), line = (aim + Vector3.Up * 0.95f - start).Normalized();
            float far = Floor.Ray(start, start + line * JavelinFar, out Vector3 stopped) ? stopped.DistanceTo(start) : JavelinFar;
            Hazards.Warn(start + Vector3.Down * 1.2f, way, Mathf.Max(2f, far * line.Flat().Length()), JavelinThick + Man, 0f, Element, ready, gone);
        }
    }

    // ---------- what comes out of the ground ----------

    void Furrow(Vector3 aim, bool enraged)
    {
        Vector3 way = Toward(aim, out float distance), from = GlobalPosition + way * (Rig.Reach * 0.5f);
        Sting sting = Stinging(26f);
        const float apart = 2.6f;
        int steps = Mathf.CeilToInt(Mathf.Clamp(distance + 3f, 10f, 24f) / apart);
        foreach (float turn in enraged ? new[] { 0f, 24f, -24f } : new[] { 0f })
            for (int i = 0; i < steps; i++)
                Hazards.Burst(from + Mathx.Yaw(turn) * way * (i * apart), 1.9f, i * 0.14f, Notice, Element, sting);
    }

    void Quake(bool enraged)
    {
        Vector3 at = (GlobalPosition + Ahead * Rig.Front) with { Y = Rig.Ground };
        Sting sting = Stinging(26f);
        for (int i = 0; i < (enraged ? 3 : 2); i++)
            Hazards.Later(0.01f + i * 1.05f, () =>
            {
                bool settled = false;
                if (!Stands) return;
                Shock.Send(at, QuakeReach, Element, wave =>
                {
                    Player me = Player.Local;
                    if (!settled && me != null && wave.Touches(me.GlobalPosition, 0.3f)) settled = sting(at, me.GlobalPosition + Vector3.Up * 0.6f);
                });
                Sfx.Play(Sound.Slam, at, 0.7f, 0.9f);
            });
    }

    void Hail(Vector3 aim, int dice, bool enraged)
    {
        var rng = new Rng(dice);
        Sting sting = Stinging(24f, true);
        const float fuse = 1.2f;
        for (int i = 0; i < (enraged ? 11 : 7); i++)
        {
            Vector3 at = i == 0 ? aim : aim + Mathx.Way(rng.Range(0f, 360f)) * rng.Range(2.6f, 9.5f);
            float wait = i * 0.24f;
            Hazards.Burst(at, 2f, wait, fuse, Element, sting);
            Hazards.Later(wait + fuse - 0.4f, () =>
            {
                if (!Stands) return;
                Vector3 ground = Over(at, 0.1f), sky = ground + new Vector3(2f, 19f, 1.4f);
                Missile spear = Missile.Throw(Rig.Copy(ThrownShare), t => sky.Lerp(ground, t / 0.4f));
                spear.Life = 0.4f;
                spear.Trailing(Element, 0.9f, 0.25f);
            });
        }
    }

    void Sown(int dice, bool enraged)
    {
        Sting sting = Stinging(22f);
        Vector3 middle = GlobalPosition;
        float first = new Rng(dice).Range(0f, 360f);
        for (int ring = 0; ring < (enraged ? 3 : 2); ring++)
        {
            float away = 4.4f + ring * 3.9f;
            int around = Mathf.RoundToInt(away * 1.65f);
            for (int i = 0; i < around; i++)
                Hazards.Burst(middle + Mathx.Way(first + i * 360f / around) * away, 1.75f, ring * 0.65f + i * 0.02f, Notice, Element, sting);
        }
    }

    const float MarksEarly = 0.3f; // seconds before the verse begins, so that everybody knows in time
    const float RiteRest = 8f;     // seconds without a rite, at the least, after the last explosion of one

    /// The host has seen where its prey stands. The whole verse is laid out from there.
    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void MarkRpc(Vector3 at, float yaw) => (mark, markYaw) = (at, yaw);

    void Chant(Vector3 aim, int dice, bool enraged, Player after)
    {
        Rite rite = Genome.Rite;
        Sting sting = Stinging(28f);
        Vector3 middle = GlobalPosition;
        Quaternion turn = Mathx.Yaw(Yaw);
        List<Bang> all = rite.Score(enraged, dice);
        MarkRpc(aim, Mathx.YawOf(Toward(aim, out _)));
        foreach (Bang bang in all)
            if (!bang.Marked) Hazards.Burst(middle + turn * bang.Place, bang.Radius, bang.At, rite.Fuse, Element, sting);
            else Hazards.Burst(() => mark + Mathx.Yaw(markYaw) * bang.Place, bang.Radius, bang.At, rite.Fuse, Element, sting);
        float lasts = all[^1].At + rite.Fuse;
        chantsUntil = Clock.Now + lasts;
        if (!Multiplayer.IsServer()) return;
        riteIn = Mathf.Max(riteIn, lasts + RiteRest);
        int seeks = all.FindIndex(b => b.Marked);
        if (seeks < 0 || all[seeks].At <= 0f) return; // it begins at once, from where the cast was aimed
        Hazards.Later(Mathf.Max(0f, all[seeks].At - MarksEarly), () =>
        {
            if (!Stands || !IsInstanceValid(after) || after.IsDown) return;
            Vector3 at = after.GlobalPosition;
            Rpc(MethodName.MarkRpc, at, Mathx.YawOf(Toward(at, out _)));
        });
    }
}
