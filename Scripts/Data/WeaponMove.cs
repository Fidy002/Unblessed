using Godot;

namespace Unblessed;

/// One move: its timeline and force, the part of a clip that shows it, and what it costs.
[Tool, GlobalClass]
public sealed partial class WeaponMove : Resource
{
    /// The same move carries this name with every weapon.
    [Export] public PlayerAction Action;
    [Export] public Swing Swing;

    /// Only for a move that is cut out of a longer clip. One with a clip of its own has its times from the markers in there.
    [ExportGroup("Seconds")]
    [Export] public float Windup, Active, Recovery;

    [ExportGroup("Blow")]
    [Export] public float Damage;
    /// Metres it carries him.
    [Export] public float Lunge;
    [Export] public bool Heavy;
    /// A light blow does not throw him out of it, until his own has passed.
    [Export] public bool Firm;
    /// Metres its wave runs over the ground. 0: none.
    [Export] public float Shock;
    [Export] public float Breath;

    /// Seconds of the clip: where it begins, where he is drawn back, where the blade begins and ceases to cut, where it ends.
    /// To 0: the clip belongs to this move alone and runs as it was made. Its markers raised, hit_from and hit_to say when he is drawn
    /// back, when it begins and when it ceases to hurt, so whoever moves them in the editor changes the blow itself.
    [ExportGroup("Clip")]
    [Export] public string Clip = "";
    [Export] public float From, Draw, Hit, HitEnd, To;
    /// The clip that goes on where that one ends.
    [Export] public string Rest = "";

    /// How many arrows it looses instead of cutting, 0: none. Fan: degrees from the first to the last.
    [ExportGroup("Volley")]
    [Export] public int Arrows;
    [Export] public float Fan;
    /// Takes none out of the quiver; goes through everybody.
    [Export] public bool Costless, Pierces;

    public AttackDef Blow => Marks is { } m ? new(Swing, m.from, m.to - m.from, m.end - m.to, Damage, Lunge, Heavy, Shock)
        : new(Swing, Windup, Active, Recovery, Damage, Lunge, Heavy, Shock);
    public Strike Show => Marks is { } m ? new(Clip, 0f, m.raised, m.from, m.to, m.end) { Raised = m.raised / m.from }
        : new(Clip, From, Draw, Hit, HitEnd, To, Rest == "" ? null : Rest);

    (float raised, float from, float to, float end)? marks;
    bool read;

    (float raised, float from, float to, float end)? Marks
    {
        get
        {
            if (read) return marks;
            read = true;
            if (Clip == "" || To > 0f || GD.Load<Animation>(ClipLibrary.FileOf("Hero", Clip)) is not Animation clip) return null;
            (float raised, (float from, float to)[] cuts, float end) = MovesetMove.Marks(clip);
            float from = Mathf.Max(cuts[0].from, 0.02f);
            return marks = (Mathf.Clamp(raised, 0.01f, from - 0.005f), from, Mathf.Max(cuts[0].to, from + 0.01f), Mathf.Max(end, cuts[0].to + 0.02f));
        }
    }
}
