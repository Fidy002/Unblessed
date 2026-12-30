namespace Unblessed;

/// One blow of a school. art: what it sends out besides itself. bearing: which way it goes, 180 for a kick at whoever stands behind.
public readonly struct Move
{
    public readonly AttackDef Blow;
    public readonly Art Art;
    public readonly float Bearing;
    public Move(AttackDef blow, Art art = Art.None, float bearing = 0f) { Blow = blow; Art = art; Bearing = bearing; }
}

/// Everything one can do with this weapon, or this body. calm and furious: rows of blows, one word each: the number of the move,
/// and then q for Quick, h for Held, l for Late.
public sealed class School
{
    const int LongestCalm = 3, LongestFurious = 4;

    public readonly AttackDef[] Blows;
    public readonly Art[] Arts;
    public readonly float[] Bearings;
    public readonly Beat[][] Rows;
    public readonly int Calm;

    public School(Move[] moves, string[] calm, string[] furious)
    {
        Blows = System.Array.ConvertAll(moves, m => m.Blow);
        Arts = System.Array.ConvertAll(moves, m => m.Art);
        Bearings = System.Array.ConvertAll(moves, m => m.Bearing);
        Calm = calm.Length;
        Rows = new Beat[calm.Length + furious.Length][];
        for (int i = 0; i < Rows.Length; i++) Rows[i] = i < Calm ? Read(calm[i], LongestCalm) : Read(furious[i - Calm], LongestFurious);
    }

    /// Of a row that is too long for so much mass only the beginning and the last blow are left.
    static Beat[] Read(string row, int longest)
    {
        string[] words = row.Split(' ');
        if (words.Length > longest) { words[longest - 1] = words[^1]; words = words[..longest]; }
        return System.Array.ConvertAll(words, word => new Beat(word[0] - '0',
            word.Length == 1 ? Timing.Straight : word[1] == 'q' ? Timing.Quick : word[1] == 'h' ? Timing.Held : Timing.Late));
    }
}
