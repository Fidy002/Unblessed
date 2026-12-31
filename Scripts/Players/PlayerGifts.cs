using System;
using Godot;

namespace Unblessed;

/// What he brings along and what he takes on the way: the boons of all he wears, the elements of slain warlords, oil and salt.
/// What a boon does stands in PlayerBoons, its numbers in Boons.
public sealed partial class Player
{
    const float ItemTime = 0.7f, ItemAt = 0.4f, OilTime = 25f;
    public const int MostItems = 2;

    /// For trying things out: blows are felt, but cost nothing.
    public static bool Unhurt { get; set; }

    /// What he wears, and what all of it gives him, on every machine: some of it helps those beside him.
    public Look Worn { get; private set; }
    public BoonSet Gains { get; private set; }

    // Only true on his own machine.
    readonly PlayerBoons gifts = new();
    readonly int[] powers = new int[TraitText.StrengthCount], items = new int[Enum.GetValues<PlayerItem>().Length];
    PlayerItem wantedItem, usedItem;
    ArmourVoice armour;

    public int Power(Strength s) => powers[(int)s];
    public int Count(PlayerItem item) => items[(int)item];
    public float OilLeft { get; private set; }
    public float DefianceLeft => Mathf.Max(0f, defianceLeft);
    /// Seen, or not: he stands between the lens and a warlord that makes its entrance.
    public void ShowBody(bool seen) { if (rig.Visible != seen) rig.Visible = seen; }
    /// 0 to 1: how far he vanishes before an eye that is too close to him.
    public void Fade(float share) => rig.Fade(share);
    /// On his feet and whole again, wherever he is. For practice.
    public void Raise() { Refresh(); Begin(PlayerAction.Free); }
    /// Whole again, and with everything he has ready. For practice.
    public void Renew() { Rest(); UltimateCharge = 1f; }
    /// When he last wanted to do something and had no breath for it, or no mana.
    public float RefusedAt { get; private set; } = -10f;
    public float DryAt { get; private set; } = -10f;
    /// How close he is to being stunned, 0 to 1.
    public float Dazed => daze.Share;
    /// With what his items add. On every machine.
    public float MostHealth => Class.Health + Gains.Value(BoonKind.Life);
    public float MostMana => Class.Mana + Gains.Value(BoonKind.Mana);
    int MostFlasks => Class.Flasks + (Gains.Has(BoonKind.SmallSips) ? 1 : 0);

    // ---------- the start of a hunt ----------

    /// Fresh body, no powers, and whatever he has put on. tell: the others already have him before them.
    void BeginRun(bool tell)
    {
        Array.Clear(powers);
        Array.Clear(elements);
        chosen = Element.None;
        UltimateCharge = OilLeft = 0f;
        Gains = gifts.Set = Stash.Mine.Gained;
        Deepen();
        gifts.Begin();
        if (Mine) Classes.NewRun();
        GainElement(gifts.Birthmark());
        if (Gains.Has(BoonKind.OldPower)) GainPower((Strength)Chance.Range(0, TraitText.StrengthCount));
        PutOn(Classes.Look());
        if (tell) Rpc(MethodName.LookRpc, Worn.Told, Gains.First, Gains.Second, Gains.Third, calling);
        Refresh();
    }

    /// He has put on something else in the middle of a hunt. On his own machine.
    public void Redress()
    {
        Gains = gifts.Set = Stash.Mine.Gained;
        Deepen();
        Health = Mathf.Min(Health, MostHealth);
        Mana = Mathf.Min(Mana, MostMana);
        PutOn(Classes.Look());
        Rpc(MethodName.LookRpc, Worn.Told, Gains.First, Gains.Second, Gains.Third, calling);
    }

    void PutOn(Look look)
    {
        if (Mine) calling = Classes.Chosen;
        Worn = look;
        rig.Wear(look);
        Take(Wardrobe.WeaponOf(look));
        rig.Suit(calling, against);
        armour.Dress(Wardrobe.Worn(look));
    }

    /// Whoever has just made him asks what he looks like.
    void AskLook() => RpcId(Peer, MethodName.AskLookRpc);

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void AskLookRpc()
    {
        if (Mine) RpcId(Multiplayer.GetRemoteSenderId(), MethodName.LookRpc, Worn.Told, Gains.First, Gains.Second, Gains.Third, calling);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void LookRpc(long[] look, long first, long second, long third, string kind)
    {
        calling = kind;
        Gains = new BoonSet(first, second, third);
        PutOn(Unblessed.Look.From(look));
    }

    // ---------- powers ----------

    /// Some items bring one along.
    void GainPower(Strength power)
    {
        powers[(int)power]++;
        Deepen();
    }

    void Deepen() => Breath.Max = Class.Breath + Gains.Value(BoonKind.Stamina) + 20f * Power(Strength.Relentless);

    /// Times what unsettles him.
    float Firm => Mathf.Pow(0.67f, Power(Strength.Unshakable));

    /// Times the seconds his moves take.
    float Tempo => 1f / (1f + 0.12f * Power(Strength.Frenzied));

    /// The blow of this move, with what his powers make of it.
    AttackDef Empowered(PlayerAction a)
    {
        AttackDef d = BlowOf(a);
        float tempo = Tempo, thunder = d.Heavy ? Power(Strength.Thunderous) : 0f;
        return PlayerMoves.IsAttack(a)
            ? new AttackDef(d.Swing, d.Windup * tempo, d.Active, d.Recovery * tempo, d.Damage * (1f + 0.2f * thunder), d.Lunge, d.Heavy, d.Shock * (1f + 0.15f * thunder), 0.2f * thunder)
            : d;
    }

    // ---------- his blows and those he takes ----------

    /// The damage of a blow, with everything his items add to it against this foe.
    float BlowOn(Foe foe, float damage, bool heavy, Spot spot, float gained)
    {
        return gifts.Hits(damage, heavy, foe, spot, gained, Health / MostHealth, Ails.Mask != 0, Director.Instance.Felled, All.Exists(Beside));
    }

    /// On his feet, and near him.
    bool Beside(Player other) => other != this && !other.IsDown && other.GlobalPosition.DistanceTo(GlobalPosition) < Boons.Beside;

    /// Times the damage he takes: his own bargains, and the best shelter one of the others gives him.
    float Sheltered()
    {
        float shelter = 0f;
        foreach (Player p in All) if (Beside(p)) shelter = Mathf.Max(shelter, p.Gains.Share(BoonKind.Shelter));
        return gifts.Hurts * (1f - shelter);
    }

    void Fill(float share) => UltimateCharge = Mathf.Min(1f, UltimateCharge + share);

    void Mend(float amount) { if (amount > 0f && !IsDown) Health = Mathf.Min(MostHealth, Health + amount); }

    /// The others beside him, and he himself if he is meant as well.
    void MendAll(float amount, bool himself)
    {
        if (amount <= 0f) return;
        if (himself) Mend(amount);
        foreach (Player p in All) if (Beside(p)) p.RpcId(p.Peer, MethodName.MendRpc, amount);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void MendRpc(float amount) { if (Mine) Mend(amount); }

    /// A warlord has been roused, and he is there.
    public void Meets() => gifts.Meets(Warlord.IntroTime);

    /// The bells of this hunt are heard by everybody.
    public void BellCalled()
    {
        gifts.BellCalled();
        Fill(Gains.Share(BoonKind.TollArt));
    }

    // ---------- oil and salt ----------

    void UseItem()
    {
        applied = true;
        items[(int)usedItem]--;
        if (usedItem == PlayerItem.EmberOil) { OilLeft = OilTime + Gains.Value(BoonKind.LongOil); return; }
        Breath.Fill();
        defianceLeft = 0f;
        if (!Gains.Has(BoonKind.SaltMends)) return;
        Mend(Gains.Value(BoonKind.SaltMends));
        Ails.Clear();
    }
}
