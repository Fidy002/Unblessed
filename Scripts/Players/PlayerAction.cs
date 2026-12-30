namespace Unblessed;

/// What somebody is doing. New ones go to the end: the numbers stand in the files under Data.
public enum PlayerAction : byte
{
    Free, Light1, Light2, Light3, Charge, Heavy, Heavy2, ChargedHeavy, GuardCounter, JumpAttack, DashAttack, Skill,
    Jump, Fall, Dodge, Flask, Stagger, Stunned, Down,
    Defiance, Ultimate, Finisher, Cling, Climb,
    Draw, Loose, Bash, RollAttack, Reload, Item,
    WallKick, Pull
}

/// What he carries in his belt.
public enum PlayerItem : byte { EmberOil, GraveSalt }

public static class PlayerMoves
{
    public static bool IsAttack(PlayerAction a) => a is PlayerAction.Light1 or PlayerAction.Light2 or PlayerAction.Light3 or PlayerAction.Heavy or PlayerAction.Heavy2 or
        PlayerAction.ChargedHeavy or PlayerAction.GuardCounter or PlayerAction.JumpAttack or PlayerAction.DashAttack or PlayerAction.Skill or PlayerAction.Defiance or PlayerAction.Ultimate or
        PlayerAction.Bash or PlayerAction.RollAttack;

    /// In the air under his own power, free to strike.
    public static bool IsAirborne(PlayerAction a) => a is PlayerAction.Jump or PlayerAction.Fall or PlayerAction.WallKick;

    /// Whether a press in the middle of this move is kept for afterwards. Whoever hammers the button on the way down means
    /// the blow that is already falling, not one more.
    public static bool Heeds(PlayerAction now, float time, in AttackDef move, PlayerAction wanted) =>
        now != PlayerAction.JumpAttack || time >= move.Windup + move.Active || !(IsAttack(wanted) || wanted == PlayerAction.Charge);

    /// Seconds after a light blow in which the next one still goes on with the row.
    public const float ComboOpen = 1.2f;

    /// The light blow that comes after this one. since: seconds since that one was over.
    public static PlayerAction NextLight(PlayerAction last, float since) => since > ComboOpen ? PlayerAction.Light1 : last switch
    {
        PlayerAction.Light1 => PlayerAction.Light2,
        PlayerAction.Light2 => PlayerAction.Light3,
        _ => PlayerAction.Light1
    };
}
