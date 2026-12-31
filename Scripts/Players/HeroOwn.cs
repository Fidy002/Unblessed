using System.Collections.Generic;

namespace Unblessed;

/// Movements that are only for his class, his weapon, or against one foe: see Own. Blows are chosen by Player, everything else here.
public sealed partial class HeroRig
{
    string calling, against = ""; // null: he is no player and has none

    /// kind: his class, "" if he has none. foe: whom he has to do with.
    public void Suit(string kind, string foe)
    {
        if (kind == calling && foe == against) return;
        (calling, against) = (kind, foe);
        Resort();
    }

    void Resort()
    {
        if (calling == null) return;
        var instead = new Dictionary<string, string>();
        foreach (string clip in mixer.Names)
            if (!clip.StartsWith(Own.Set + "/") && Own.Find(Own.Movement(clip), calling, Own.NameOf(Type), against) is string own) instead[clip] = own;
        if (mixer.Instead(instead) && cut <= 0f) cut = 0.25f; // so that nothing jumps in the middle of a movement
    }
}
