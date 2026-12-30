using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// Everything that is the same for all of one kind: the body it has, what it can do with it, and how it carries its weight.
/// A new kind needs an entry in Kind, a breed in Of, and, unless it is built like a man, a WarlordBody of its own.
/// The host's mind, the health, the elements, the rite and the network are shared: see Warlord.
public class Breed
{
    static readonly Breed fiend = new();

    static readonly Dictionary<Kind, Breed> creatures = new();

    public static Breed Of(Kind kind)
    {
        if (BodyType.Of(kind) is not BodyType body) return fiend;
        return creatures.TryGetValue(kind, out Breed known) ? known : creatures[kind] = new CreatureBreed(body);
    }

    /// What it is called in the boss lab.
    public virtual string Title(Kind kind) => kind.ToString();
    /// It comes in no hunt, unless Cast says so.
    public virtual bool Trial => false;
    /// The body it is made of, if that is a file. Null: it is one of the old ones.
    public virtual BodyType Type => null;

    /// It is the last one of a run and stays the only one of its kind.
    public virtual bool Crowned => false;
    /// Who guards the bell together with it. Null: nobody. Both have to fall.
    public virtual Kind? Partner => null;
    /// It holds one of the weapons. Others strike with what has grown on them.
    public virtual bool Armed => true;

    public virtual WarlordBody Body() => new FiendRig();
    public virtual School School(WarlordGenome g)
    {
        if (schools.TryGetValue((g.Kind, g.Weapon), out School known)) return known;
        return schools[(g.Kind, g.Weapon)] = new School(g.Kind.ToString(), (g.Weapon + "/", Moveset.Of(g.Weapon), null, null));
    }
    readonly Dictionary<(Kind, Weapon), School> schools = new();

    /// Its measures. Called while it is drawn from its seed. True: done, nothing else shapes it.
    public virtual bool Shape(WarlordGenome g, ref Rng rng) => false;
    /// The last word on its name, its health, its pace and its strength.
    public virtual void Temper(WarlordGenome g) { }
    /// What comes out of the ground when it calls. Null: it follows from its body.
    public virtual Element? Own => null;
    public virtual bool Exposes(WarlordGenome g, Spot spot) => spot switch
    {
        // A bell for a head leaves nothing to strike at there.
        Spot.Head => g.Kind is Kind.Saint or Kind.Wax or Kind.Koloss,
        Spot.Feet => g.Kind is Kind.Bell or Kind.Root or Kind.Koloss,
        _ => true
    };
    /// Metres around its middle that nothing in the world may enter.
    public virtual float Radius(WarlordGenome g) => 0.18f * g.Height * Mathx.Lerp(1f, g.Bulk, 0.5f);
    /// Times how fast it turns.
    public virtual float Turns => 1f;
}
