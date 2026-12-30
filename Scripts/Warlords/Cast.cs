using System;
using System.Linq;

namespace Unblessed;

/// Who comes in a hunt. For now white jointed dolls play every part, so that movement, timing and hits can be made right on them first.
public static class Cast
{
    /// The one switch. False: the warlords, strays and armoured soldiers of before are back, just as they were.
    public static readonly bool Dolls = true;

    /// The doll at the seventh bell. It guards no other, so that nobody has seen anything like it before.
    const string Crowned = "TrialGiant";

    /// What soldiers have on: pieces of the Wardrobe, by their materials.
    public static readonly string[] Wears = Dolls ? new[] { "Figure01" } : Soldier.Armour;

    static BodyType[] bosses;
    /// Every doll of a boss there is. A new one needs nothing here: it is a trial in Data/Bodies whose model comes from Tools/build_dolls.py.
    /// Those that only come on somebody's chain or under somebody's saddle are left out here. Those that are still put together out of boxes are scenes, and stay in the boss lab.
    static BodyType[] Bosses => bosses ??= BodyType.All.Where(b => b.Trial && !b.Led && b.Model.ResourcePath.EndsWith(".glb")).ToArray();

    /// All that may be met.
    public static Kind[] Kinds => Dolls ? Array.ConvertAll(Bosses, b => b.Kind) : Enum.GetValues<Kind>();

    /// Who waits in which arena, and with what. Every doll once before any comes again, and never the same one twice in a row.
    public static (Kind kind, Weapon weapon)[] Deal(int seed, int count)
    {
        if (!Dolls) return WarlordGenome.Deal(seed, count);
        var rng = new Rng(unchecked(seed * 7901 + 3));
        Kind last = BodyType.Called(Crowned).Kind;
        Kind[] others = Shuffled(Array.FindAll(Kinds, k => k != last), ref rng);
        Weapon[] weapons = Shuffled(Enum.GetValues<Weapon>(), ref rng);
        var all = new (Kind, Weapon)[count];
        for (int i = 0; i < count; i++) all[i] = (i == count - 1 ? last : others[i % others.Length], weapons[i % weapons.Length]);
        return all;
    }

    static T[] Shuffled<T>(T[] all, ref Rng rng)
    {
        for (int i = all.Length - 1; i > 0; i--) { int j = rng.Range(0, i + 1); (all[i], all[j]) = (all[j], all[i]); }
        return all;
    }
}
