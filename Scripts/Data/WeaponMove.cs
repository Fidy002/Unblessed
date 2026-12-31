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
    /// Rest then goes on as it was made as well. The marker free, in the last of them, says from when on he can do anything else, or else its end.
    /// The markers roll, next and walk let him out of it sooner, see Leaves.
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

    public AttackDef Blow => Timed.blow;
    public Strike Show => Timed.show;

    (AttackDef blow, Strike show)? timed;
    (AttackDef blow, Strike show) Timed => timed ??= Times(Clip == "" || To > 0f ? null : Movement(Clip));

    static Animation Movement(string clip) => GD.Load<Animation>(ClipLibrary.FileOf("Hero", ClipLibrary.Played("Hero", clip)));

    /// Rest and the seconds belong to what was played before its clip was made anew. Once that one is more than a pose it is played alone, as it was
    /// made. Null: it is still empty, and nothing was there before.
    public WeaponMove Made => Engine.IsEditorHint() ? Make() : (made = made.known ? made : (true, Make())).move;
    (bool known, WeaponMove move) made;

    WeaponMove Make()
    {
        if (Clip == "" || !ResourceLoader.Exists(ClipLibrary.FileOf("Hero", Clip)) || GD.Load<Animation>(ClipLibrary.FileOf("Hero", Clip)) is not { } clip || !clip.HasMeta(ClipLibrary.Replaces)) return this;
        return !ClipLibrary.IsEmpty(clip) ? Own.Shown(this, Clip) : clip.GetMeta(ClipLibrary.Replaces).AsString() == "" ? null : this;
    }

    /// The blow and what is seen of it, with the markers as they are in this clip right now.
    public (AttackDef blow, Strike show) Times(Animation clip)
    {
        string rest = Rest == "" ? null : Rest;
        if (clip == null || To > 0f) return (new(Swing, Windup, Active, Recovery, Damage, Lunge, Heavy, Shock), new(Clip, From, Draw, Hit, HitEnd, To, rest));
        (float raised, (float from, float to)[] cuts, float end) = MovesetMove.Marks(clip);
        float Over(Animation last) => (float)(last.HasMarker(Done) ? last.GetMarkerTime(Done) : last.Length);
        if (rest == null) end = Over(clip);
        else if (Movement(rest) is Animation then) end += Over(then);
        float from = Mathf.Max(cuts[0].from, 0.02f), to = Mathf.Max(cuts[0].to, from + 0.01f);
        raised = Mathf.Clamp(raised, 0.01f, from - 0.005f);
        end = Mathf.Max(end, to + 0.02f);
        return (new(Swing, from, to - from, end - to, Damage, Lunge, Heavy, Shock), new(Clip, 0f, raised, from, to, end, rest) { Raised = raised / from, AsMade = true });
    }

    /// The marker from which on he can do anything else.
    public const string Done = "free";
    /// And before that, once the blade has passed: he can roll out of it, strike or do whatever else has a button, walk away. In the clip or in its Rest.
    public const string Roll = "roll", Next = "next", Walk = "walk";

    /// Those three in seconds after the blade has ceased to cut. Below 0: no marker says so.
    public (float roll, float next, float walk) Leaves => leaves ??= Leaving();
    (float, float, float)? leaves;

    (float, float, float) Leaving()
    {
        if (Clip == "" || To > 0f || Movement(Clip) is not { } clip) return (-1f, -1f, -1f);
        Animation then = Rest == "" ? null : Movement(Rest);
        float over = Blow.Windup + Blow.Active;
        float After(string marker) =>
            clip.HasMarker(marker) ? Mathf.Max((float)clip.GetMarkerTime(marker) - over, 0f) :
            then != null && then.HasMarker(marker) ? Mathf.Max((float)(clip.Length + then.GetMarkerTime(marker)) - over, 0f) : -1f;
        return (After(Roll), After(Next), After(Walk));
    }
}
