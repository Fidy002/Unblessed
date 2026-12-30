using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// A kind that is a file in Data/Bodies. Its body, its weapon and what is done with that are three things that know nothing of each other.
public sealed class CreatureBreed : Breed
{
    readonly BodyType body;
    readonly Dictionary<Weapon, School> schools = new();

    public CreatureBreed(BodyType body) => this.body = body;

    public override BodyType Type => body;
    public override string Title(Kind kind) => body.Title;
    public override bool Trial => body.Trial;
    public override bool Armed => System.Array.Exists(body.Grips, g => g.Kind != GripKind.Own);
    public override WarlordBody Body() => new CreatureRig(body);

    public override School School(WarlordGenome g)
    {
        Weapon weapon = Armed ? g.Weapon : default;
        if (schools.TryGetValue(weapon, out School known)) return known;
        var sets = new List<(string, Moveset, string, string)>();
        if (body.Own != null) sets.Add(("", body.Own, null, null));
        BodyGrip[] hands = System.Array.FindAll(body.Grips, g => g.Kind == GripKind.Hand && !g.Pair);
        foreach (BodyGrip grip in body.Grips)
        {
            if (grip.Kind == GripKind.Own || grip.Pair || Arming.In(grip, weapon) is not Weapon held) continue;
            if (grip.Kind == GripKind.Maw) { sets.Add((Arming.Maw(held) + "/", Moveset.Called(Arming.Maw(held)), null, grip.Name)); continue; }
            // Each of many arms fights with what it holds; two hands alone do everything together.
            bool alone = hands.Length > 1;
            sets.Add((held + "/", Moveset.Of(held), !alone ? null : Arming.Shoots(held) ? "both" : grip.Bone, alone ? grip.Name : null));
        }
        return schools[weapon] = new School(body.Name, sets.ToArray());
    }

    public override bool Shape(WarlordGenome g, ref Rng rng)
    {
        g.Height = body.Size * body.Tall / 1.8f;
        g.Bulk = body.Bulk;
        g.HeadScale = g.ArmLeft = g.ArmRight = 1f;
        g.Mask = (Mask)rng.Range(0, 6); // it only decides what comes out of the ground when this one calls
        g.Skin = Colors.White;
        g.Paint = Colors.White;
        return true;
    }

    public override void Temper(WarlordGenome g) => g.MoveSpeed = body.Pace;
    public override bool Exposes(WarlordGenome g, Spot spot) => spot == Spot.Body || System.Array.Exists(body.Flesh, p => p.Spot == spot);
    public override float Radius(WarlordGenome g) => body.Wide * 1.8f * g.Height / body.Tall;
    public override float Turns => body.Turns;
}
