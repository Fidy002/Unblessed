using System;
using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// For the test area: a warlord does the one thing it is told to, as soon as it has its hands free. Whether it fights by itself in between is up to Obeys.
public sealed partial class Warlord
{
    const int Nothing = -1;

    /// They stand and look at whoever is there, and only strike when they are told to.
    public static bool Obeys { get; set; }

    int ordered = Nothing;

    /// What it can be told to do right now: the number of the blow, and what that is called. From the saddle that is something else than on foot.
    public IEnumerable<(int move, string name)> Orders()
    {
        School school = School;
        if (saddled)
        {
            var seen = new HashSet<int>();
            foreach (Beat[] some in school.Saddle) foreach (Beat one in some) if (seen.Add(one.Move)) yield return (one.Move, school.Names[one.Move]);
            yield break;
        }
        bool Rides(int move) => Array.Exists(school.Saddle, r => Array.Exists(r, b => b.Move == move));
        var times = new Dictionary<string, int>();
        for (int i = 0; i < school.Names.Length; i++)
        {
            string name = school.Names[i];
            if (name is Hauled or Slung || name is Reel or Sling && Led == null || Rides(i)) continue; // that is done to it, or needs another one
            times[name] = times.GetValueOrDefault(name) + 1;
            yield return (i, times[name] == 1 ? name : name + " " + times[name]); // each of many arms has its own
        }
        if (school.Leap != null) yield return (WarlordMoves.LeapIndex, "Leap");
        if (school.Rite != null) yield return (WarlordMoves.RiteIndex, "Rite");
    }

    /// Host. The last order counts.
    public void Order(int move) { if (Multiplayer.IsServer() && IsAlive) ordered = move; }

    bool IsOrdered => ordered != Nothing;
    bool Airy(int move) => Flier && move < School.Names.Length && (School.Names[move] == "Swoop" || Array.Exists(School.Air, r => r[0].Move == move));
    int Take() { int move = ordered; ordered = Nothing; return move; }

    /// Host, on its feet, between two blows. True: it is on the way to do as it was told.
    bool Heeds()
    {
        if (!IsOrdered || prey == null) return false;
        if (Airy(ordered)) { TakeOff(); return true; } // up there first
        bool pulls = ordered < School.Names.Length && School.Names[ordered] is Reel or Sling;
        if (pulls && Led is { } busy && (busy.flying || busy.mind is not (Mind.Approach or Mind.Circle))) return false; // as soon as the beast is free
        int move = Take();
        if (move == WarlordMoves.LeapIndex) StartLeap(prey.GlobalPosition);
        else if (move == WarlordMoves.RiteIndex) StartRite();
        else if (School.Names[move] == "TakeOff") TakeOff();
        else if (pulls)
        {
            if (Led is not { } beast) return false;
            bool reels = School.Names[move] == Reel, chilled = Chilled;
            Begin(reels ? Reel : Sling, Mind.Attack, chilled);
            beast.Begin(reels ? Hauled : Slung, Mind.Hurled, chilled, Enraged);
        }
        else
        {
            row = new[] { new Beat(move, Timing.Straight) };
            beat = 0;
            Strike();
        }
        return true;
    }

    /// Host, while it circles up there. True: it does as it was told.
    bool HeedsAloft()
    {
        if (!IsOrdered || prey == null) return false;
        if (!Airy(ordered))
        {
            if (ordered < School.Names.Length && School.Names[ordered] == "TakeOff") { ordered = Nothing; return false; } // there it is
            Plunge(); // and once it is down, the rest
            return true;
        }
        string name = School.Names[Take()];
        wing = name == "Swoop" ? Wing.Swoop : Wing.Hover;
        Announce(name);
        return true;
    }
}
