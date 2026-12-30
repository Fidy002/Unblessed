namespace Unblessed;

/// White jointed dolls and plain building blocks in place of everything finished, to make movement, timing, ways and hits right on them.
/// They are there in admin mode only, see Stash.Admin; otherwise foes, bosses, places and weapons have all their looks.
/// It is settled anew with every loading and never in the middle of a game. Guests have the same as their host, see Session.
public static class Draft
{
    /// What is being played now.
    public static bool On { get; private set; } = Stash.Mine.Admin;

    /// Before anything of the next game is loaded. host: what he has told a guest, or null for whoever plays on his own word.
    public static void Settle(bool? host = null) => On = host ?? Stash.Mine.Admin;
}
