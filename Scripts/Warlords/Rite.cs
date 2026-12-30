using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// One explosion of a rite.
public readonly struct Bang
{
    public readonly float At;       // seconds after the weapon has come down: from then on the ground shows it
    public readonly Vector3 Place;  // metres. Seen from the warlord, +Z ahead; or from its mark, +Z away from the warlord
    public readonly bool Marked;    // from the mark: where its prey stood when the verse began. It does not move any more after that
    public readonly float Radius;
    public Bang(float at, Vector3 place, float radius, bool marked = false) { At = at; Place = place; Radius = radius; Marked = marked; }
}

/// The one attack that only this warlord has. Drawn from its seed: an element, and verses, each a figure of explosions
/// with its own size, rhythm and direction. Wounded, it knows one verse more.
public sealed class Rite
{
    public enum Figure : byte { Rings, Spiral, Star, Hunt, Hail, Cage, March }

    /// These begin where its prey stands. There is never more than one of them in a rite.
    static bool Seeks(Figure figure) => figure is Figure.Hunt or Figure.Hail or Figure.Cage;

    const float Breath = 0.8f; // seconds of rest before and after a verse that seeks its prey

    public readonly struct Verse
    {
        public readonly Figure Figure;
        public readonly int Count;     // arms, rays, rings, or steps of a hunt
        public readonly float Radius;  // of one explosion
        public readonly float Pace;    // seconds between two steps
        public readonly bool Turned;   // the other way round: inwards, or to the left

        public Verse(Figure figure, ref Rng rng)
        {
            Figure = figure;
            Count = figure switch
            {
                Figure.Rings => rng.Range(3, 5),
                Figure.Spiral => rng.Range(2, 5),
                Figure.Star => rng.Range(5, 9),
                Figure.Hunt => rng.Range(4, 7),
                Figure.Hail => rng.Range(9, 14),
                Figure.Cage => rng.Range(2, 4),
                _ => rng.Range(5, 8)
            };
            Radius = rng.Range(1.8f, 2.2f) + (figure is Figure.Hunt or Figure.Cage ? 0.4f : 0f);
            Pace = rng.Range(1.15f, 1.65f);
            Turned = rng.Chance(0.5f);
        }
    }

    public readonly Element Element;
    public readonly Verse[] Verses; // the last one only for the wounded
    public readonly float Fuse;     // seconds between the sign on the ground and the explosion
    readonly string form, matter;
    /// In the language of the player.
    public string Name => "{0} of {1}".Told(form.Told(), matter.Told());

    public Rite(int seed, Element own)
    {
        var rng = new Rng(unchecked(seed * 31337 + 101));
        Element = rng.Chance(0.7f) ? own : (Element)rng.Range(0, Elements.Count);
        var figures = new List<Figure> { Figure.Rings, Figure.Spiral, Figure.Star, Figure.Hunt, Figure.Hail, Figure.Cage, Figure.March };
        Verses = new Verse[3];
        for (int i = 0; i < Verses.Length; i++)
        {
            int pick = rng.Range(0, figures.Count);
            Verses[i] = new Verse(figures[pick], ref rng);
            figures.RemoveAt(pick);
            if (Seeks(Verses[i].Figure)) figures.RemoveAll(Seeks);
        }
        Fuse = rng.Range(1f, 1.3f);
        form = Verses[0].Figure switch
        {
            Figure.Rings => rng.Pick(new[] { "Crown", "Halo", "Toll" }),
            Figure.Spiral => rng.Pick(new[] { "Wheel", "Coil", "Dance" }),
            Figure.Star => rng.Pick(new[] { "Star", "Verdict", "Rose" }),
            Figure.Hunt => rng.Pick(new[] { "Hounds", "Footsteps", "Hunger" }),
            Figure.Hail => rng.Pick(new[] { "Rain", "Tears", "Harvest" }),
            Figure.Cage => rng.Pick(new[] { "Cradle", "Embrace", "Grave" }),
            _ => rng.Pick(new[] { "March", "Tide", "Procession" })
        };
        matter = Element switch
        {
            Element.Fire => rng.Pick(new[] { "Embers", "the Pyre", "Cinders", "Tallow", "the Vigil" }),
            Element.Thorn => rng.Pick(new[] { "Thorns", "the Buried", "Roots" }),
            Element.Light => rng.Pick(new[] { "False Dawn", "the Saints", "Judgement" }),
            Element.Frost => rng.Pick(new[] { "Winter", "the Drowned", "Pale Glass" }),
            _ => rng.Pick(new[] { "Marrow", "the Flayed", "Red Bones" })
        };
    }

    /// Every explosion of it, in order. dice: a new number for each time it is cast.
    public List<Bang> Score(bool enraged, int dice)
    {
        var all = new List<Bang>();
        var rng = new Rng(dice);
        float start = 0f;
        for (int i = 0; i < Verses.Length - (enraged ? 0 : 1); i++)
        {
            float end = Write(Verses[i], start, ref rng, all);
            // The next one begins before this one is over, unless one of the two seeks its prey: that one has the ground to itself.
            bool alone = Seeks(Verses[i].Figure) || i + 1 < Verses.Length && Seeks(Verses[i + 1].Figure);
            start = alone ? end + Breath : Mathx.Lerp(start, end, 0.75f) + 0.25f;
        }
        all.Sort((a, b) => a.At.CompareTo(b.At));
        return all;
    }

    static Vector3 Out(float degrees, float metres) => Mathx.Way(degrees) * metres;

    /// Returns when it is over.
    static float Write(in Verse v, float start, ref Rng rng, List<Bang> all)
    {
        float t = start, first = rng.Range(0f, 360f), hand = v.Turned ? -1f : 1f, wide = v.Radius * 2f;
        switch (v.Figure)
        {
            case Figure.Rings: // each ring has a gap, somewhere else than the one before
                for (int ring = 0; ring < v.Count; ring++, t += 0.5f * v.Pace)
                {
                    float away = 4f + (v.Turned ? v.Count - 1 - ring : ring) * wide * 1.1f;
                    int around = Mathf.RoundToInt(2f * Mathf.Pi * away / (wide * 1.02f)), gap = rng.Range(0, around);
                    for (int i = 0; i < around; i++)
                        if (i != gap && (i != (gap + 1) % around || around < 9)) all.Add(new Bang(t, Out(first + i * 360f / around, away), v.Radius));
                }
                break;

            case Figure.Spiral:
                for (int step = 0; step < 9; step++, t += 0.15f * v.Pace)
                    for (int arm = 0; arm < v.Count; arm++)
                        all.Add(new Bang(t, Out(first + arm * 360f / v.Count + hand * step * 21f, 3.6f + step * 1.9f), v.Radius));
                break;

            case Figure.Star: // and then once more, exactly in between
                for (int turn = 0; turn < 2; turn++, t += 0.45f)
                    for (int step = 0; step < 5; step++, t += 0.07f * v.Pace)
                        for (int ray = 0; ray < v.Count; ray++)
                            all.Add(new Bang(t, Out(first + (ray + turn * 0.5f) * 360f / v.Count, 4f + step * wide * 0.95f), v.Radius));
                break;

            case Figure.Hunt: // footsteps in a straight line, over its prey and on: whoever steps aside is out of it
                for (int step = 0; step < v.Count; step++, t += 0.62f * v.Pace) all.Add(new Bang(t, new Vector3(0f, 0f, (step - 1) * v.Radius * 1.6f), v.Radius, true));
                break;

            case Figure.Hail: // over one place, only the first right on its prey
                for (int i = 0; i < v.Count; i++, t += 0.3f * v.Pace)
                    all.Add(new Bang(t, i == 0 ? Vector3.Zero : Out(rng.Range(0f, 360f), rng.Range(3f, 11f)), v.Radius, true));
                break;

            case Figure.Cage: // around where its prey stood, closer and closer: out through a gap, or over a ring that has burst
                for (int ring = 0; ring < v.Count; ring++, t += 0.9f * v.Pace)
                {
                    float away = (v.Count - ring) * wide * 0.95f;
                    int around = Mathf.RoundToInt(2f * Mathf.Pi * away / (wide * 1.05f)), gap = rng.Range(0, around);
                    for (int i = 0; i < around; i++) if (i != gap) all.Add(new Bang(t, Out(first + i * 360f / around, away), v.Radius, true));
                }
                all.Add(new Bang(t, Vector3.Zero, v.Radius * 1.3f, true));
                break;

            default: // rows that come across the arena, each with one way through
                for (int row = 0; row < v.Count; row++, t += 0.36f * v.Pace)
                {
                    int gap = rng.Range(1, 6);
                    for (int i = 0; i < 7; i++)
                        if (i != gap) all.Add(new Bang(t, new Vector3((3 - i) * wide * 1.02f * hand, 0f, 4.5f + row * wide * 0.92f), v.Radius));
                }
                break;
        }
        return t;
    }
}
