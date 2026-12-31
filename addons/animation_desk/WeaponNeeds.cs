#if TOOLS
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// Every movement the game asks of a weapon, and whether it has one of its own for that. It is asked for as in Player (what the buttons do),
/// HeroRig and HeroArms (standing, guard, carrying) and the Stance of whatever shoots: whoever adds something there adds it here.
public static class WeaponNeeds
{
    public enum State { Own, Borrowed, Missing }

    /// Clip: what is played, "" if nothing is. From: whose it is if it is borrowed, or what is seen instead if it is missing.
    public readonly record struct Need(string Name, string Clip, State State, string From);

    static readonly PlayerAction[] strikes =
    {
        PlayerAction.Light1, PlayerAction.Light2, PlayerAction.Light3, PlayerAction.Heavy, PlayerAction.Heavy2, PlayerAction.ChargedHeavy,
        PlayerAction.GuardCounter, PlayerAction.JumpAttack, PlayerAction.DashAttack, PlayerAction.RollAttack
    };
    static readonly PlayerAction[] always = { PlayerAction.Skill, PlayerAction.Defiance, PlayerAction.Ultimate, PlayerAction.Finisher };

    /// The folder in Animations/Hero with what was made for it.
    public static string SetOf(WeaponType type) => type == WeaponType.All[0] ? "Sword" : type.ResourcePath.GetFile().GetBaseName();

    public static List<Need> Of(WeaponType type)
    {
        var kind = GD.Load<PlayerClass>("res://Data/Classes/Wanderer.tres");
        var all = new List<Need>();
        var seen = new Dictionary<(string clip, float hit), string>();
        string set = SetOf(type);

        void Add(string name, string clip, float hit = -1f)
        {
            string folder = clip.Contains('/') ? clip[..clip.IndexOf('/')] : "";
            if (clip == "" || !ResourceLoader.Exists(ClipLibrary.FileOf("Hero", clip))) all.Add(new(name, "", State.Missing, "nothing"));
            else if (folder != set) all.Add(new(name, clip, State.Borrowed, folder == "" ? "the general ones" : folder));
            // Parts of one long clip are movements of their own, the same blow once more is not.
            else if (!seen.TryAdd((clip, hit), name)) all.Add(new(name, clip, State.Borrowed, "its own " + seen[(clip, hit)]));
            else all.Add(new(name, clip, State.Own, ""));
        }
        void Move(PlayerAction action)
        {
            WeaponMove move = type.Of(action) ?? kind.Of(action)?.Move ?? type.Show(action);
            Add(action.ToString(), move?.Clip ?? "", move?.Hit ?? -1f);
        }

        bool shoots = type.Shot != null, either = type.Hands == Hands.Either;
        Add("Idle", type.Idle != "" ? type.Idle : type.Hands == Hands.Both ? "Sword/Idle" : "Idle_Loop");
        if (either && type.Idle == "") Add("Idle, two-handed", "Sword/Idle");
        if (type.Ease != "") Add("Idle, at ease", type.Ease);
        else all.Add(new("Idle, at ease", all[0].Clip, State.Missing, "Idle"));
        if (type.Hands == Hands.Both) Add("Carry", type.Carry != "" ? type.Carry : "Shoulder_Loop");
        if (shoots)
        {
            foreach (string clip in type.Hands == Hands.Bow ? Archery.Own : type.Hands == Hands.Crossbow ? Arbalest.Own : Casting.Own) Add(clip.GetFile(), clip);
            Move(PlayerAction.Bash); // on the guard button
        }
        else
        {
            if (either || type.Hands == Hands.Pair && type.GuardClip == "") Add("Guard", "Idle_Shield_Loop");
            if (type.Hands != Hands.Pair || type.GuardClip != "") Add(either ? "Guard, two-handed" : "Guard", type.GuardClip != "" ? type.GuardClip : "Sword/Block");
            Add("Charge", type.ChargeClip);
            foreach (PlayerAction action in strikes)
                if (action == PlayerAction.RollAttack && type.Of(action) == null) all.Add(new(action.ToString(), type.Show(PlayerAction.Light1).Clip, State.Missing, "Light1"));
                else Move(action);
        }
        foreach (PlayerAction action in always) Move(action);
        return all;
    }

    /// Whether it ever plays this, the second half of a blow included.
    public static bool Plays(WeaponType type, string clip) =>
        Of(type).Any(n => n.State != State.Missing && n.Clip == clip) || type.Moves.Any(m => m.Rest == clip);
}
#endif
