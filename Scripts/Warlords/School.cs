using System;
using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// One blow of a school. art: what it sends out besides itself. bearing: which way it goes, 180 for a kick at whoever stands behind.
public readonly struct Move
{
    public readonly AttackDef Blow;
    public readonly Art Art;
    public readonly float Bearing;
    public Move(AttackDef blow, Art art = Art.None, float bearing = 0f) { Blow = blow; Art = art; Bearing = bearing; }
}

/// How a blow looks: its movement, and what of it cuts when.
public sealed class Stroke
{
    public readonly Strike Way;
    /// In seconds of the movement. What: the names of the grips, none for all.
    public readonly (float From, float To, string[] What)[] Cuts;

    public Stroke(string clip, Animation movement, string[] what)
    {
        (float drawn, (float from, float to)[] cuts, float end) = MovesetMove.Marks(movement);
        Way = new Strike(clip, 0f, drawn, cuts[0].from, cuts[^1].to, end);
        Cuts = new (float, float, string[])[cuts.Length];
        for (int i = 0; i < cuts.Length; i++) Cuts[i] = (cuts[i].from, cuts[i].to, i < what.Length ? what[i].Split('+') : Array.Empty<string>());
    }
}

/// Everything one can do with this weapon, or this body, read from its movesets and their movements.
public sealed class School
{
    const int LongestCalm = 3, LongestFurious = 4;

    public readonly AttackDef[] Blows;
    public readonly Art[] Arts;
    public readonly float[] Bearings;
    public readonly Beat[][] Rows;
    public readonly int Calm;
    /// So many of its blows are done with its body alone, and come first.
    public readonly int Bodily;
    /// What they are called, how they look, and the rows for the saddle and for the air.
    public readonly string[] Names = Array.Empty<string>();
    public readonly Stroke[] Strokes = Array.Empty<Stroke>();
    public readonly Beat[][] Saddle = Array.Empty<Beat[]>(), Air = Array.Empty<Beat[]>();

    /// Everybody can do these two. Their movements run in the very seconds of the game, however large it is.
    public readonly Stroke Leap, Rite;

    /// Those of a body, and those of what it holds. Their movements say how long each blow takes, so they are read from there.
    /// hand: only this one strikes them, and grip is what that is called. Null: whichever the moveset says.
    public School(string body, params (string folder, Moveset set, string hand, string grip)[] sets)
    {
        var moves = new List<Move>();
        var names = new List<string>();
        var strokes = new List<Stroke>();
        var calm = new List<Beat[]>();
        var furious = new List<Beat[]>();
        var saddle = new List<Beat[]>();
        var air = new List<Beat[]>();
        var mixed = new List<Beat>();
        foreach ((string folder, Moveset set, string hand, string grip) in sets)
        {
            int first = moves.Count;
            foreach (MovesetMove m in set.Moves)
            {
                string clip = folder + m.Name + (hand == null ? "" : "@" + hand);
                var stroke = new Stroke(clip, GD.Load<Animation>(ClipLibrary.Path(body, clip) ?? throw new ArgumentException("There is no movement " + clip + " for " + body)), grip == null ? m.Cuts : new[] { grip });
                strokes.Add(stroke);
                names.Add(m.Name);
                moves.Add(new Move(new AttackDef(m.Swing, stroke.Way.Hit, stroke.Way.HitEnd - stroke.Way.Hit, m.Recovery, m.Damage, m.Lunge, m.Heavy, m.Shock), m.Art, m.Bearing));
            }
            Beat[] Words(string row, int longest) => Short(Array.ConvertAll(row.Split(' '), word =>
            {
                string[] halves = word.Split(':');
                int at = Array.FindIndex(set.Moves, m => m.Name == halves[0]);
                if (at < 0) throw new ArgumentException("There is no blow " + halves[0] + " in " + set.ResourcePath);
                return new Beat(first + at, halves.Length == 1 ? Timing.Straight : TimingOf(halves[1][0]));
            }), longest);
            if (folder == "") Bodily = moves.Count;
            foreach (string row in set.Calm) calm.Add(Words(row, LongestCalm));
            for (int i = 0; hand != null && i < set.Calm.Length; i++) mixed.Insert(Math.Min(mixed.Count, i * (Array.FindIndex(sets, s => s.hand == hand) + 1)), Words(set.Calm[i], LongestCalm)[0]);
            foreach (string row in set.Furious) furious.Add(Words(row, LongestFurious));
            foreach (string row in set.Saddle) saddle.Add(Words(row, LongestCalm));
            foreach (string row in set.Air) air.Add(Words(row, LongestCalm));
        }
        Blows = moves.ConvertAll(m => m.Blow).ToArray();
        Arts = moves.ConvertAll(m => m.Art).ToArray();
        Bearings = moves.ConvertAll(m => m.Bearing).ToArray();
        Names = names.ToArray();
        Strokes = strokes.ToArray();
        // With several arms one of them strikes right after another.
        for (int i = 0; sets.Length > 2 && i < mixed.Count; i++) calm.Add(new[] { mixed[i], new Beat(mixed[(i + 1) % mixed.Count].Move, Timing.Quick) });
        Calm = calm.Count;
        calm.AddRange(furious);
        Rows = calm.ToArray();
        (Saddle, Air) = (saddle.ToArray(), air.ToArray());
        // Its own, or else that of what it holds.
        Stroke Either(string name)
        {
            string clip = ClipLibrary.Path(body, name) != null ? name : sets[^1].folder + name;
            if (ClipLibrary.Path(body, clip) == null) return null; // nothing small ever does
            return new Stroke(clip, GD.Load<Animation>(ClipLibrary.Path(body, clip)), new[] { "nothing" });
        }
        (Leap, Rite) = (Either("Leap"), Either("Rite"));
    }

    /// The number of the blow of that name. -1: there is none.
    public int Named(string name) => Array.IndexOf(Names, name);

    static Timing TimingOf(char letter) => letter switch { 'q' => Timing.Quick, 'h' => Timing.Held, _ => Timing.Late };

    static Beat[] Short(Beat[] row, int longest)
    {
        if (row.Length <= longest) return row;
        row[longest - 1] = row[^1];
        return row[..longest];
    }

    /// Of a row that is too long for so much mass only the beginning and the last blow are left.
    static Beat[] Read(string row, int longest)
    {
        string[] words = row.Split(' ');
        if (words.Length > longest) { words[longest - 1] = words[^1]; words = words[..longest]; }
        return Array.ConvertAll(words, word => new Beat(word[0] - '0',
            word.Length == 1 ? Timing.Straight : word[1] == 'q' ? Timing.Quick : word[1] == 'h' ? Timing.Held : Timing.Late));
    }
}
