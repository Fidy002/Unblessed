using System.Linq;
using Godot;

namespace Unblessed;

/// One of the seven as they stand in the class choice. Its scene in Scenes/Animation is the white doll in its stature, with two movements of its
/// own in Animations/<Class>: Choice, while it passes the time, and Chosen, with its arms crossed. Stow, if there is one, is the
/// way from the first to the second: Wrath puts the arrow back into the quiver of Envy, and from the marker "given" on it is hers. In admin mode it is seen like that. Otherwise the
/// hero follows its bones, dressed as the player is, and what it has with it is in colour.
public sealed partial class ClassFigure : Node3D
{
    const string Real = "res://Art/Weapons/", Painted = "res://Art/Props/Carried/";
    const float Turns = 0.55f; // seconds from one movement into the other

    /// As in Data/Statures.
    [Export] public string Class = "";

    AnimationPlayer moves;
    Skeleton3D bones;
    HeroRig hero;
    Node3D arrow, returned; // in the hand of Wrath, in the quiver of Envy
    double given;

    public override void _Ready()
    {
        bones = GetNode<Skeleton3D>("Model/MannequinRig/Skeleton3D");
        moves = GetNode<AnimationPlayer>("Animations");
        moves.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual; // the menu may have stopped the time
        if (moves.HasAnimation("Stow")) given = moves.GetAnimation("Stow").GetMarkerTime("given");
        arrow = bones.GetNodeOrNull<Node3D>("Arrow/Held");
        returned = bones.GetNodeOrNull<Node3D>("Quiver/Held/Returned");
        if (Classes.Dolls) return;
        foreach (Node child in bones.GetChildren()) if (child is MeshInstance3D doll) doll.Visible = false;
        foreach (Node3D held in FindChildren("*", "Node3D", true, false).Cast<Node3D>().Where(n => n.SceneFilePath.StartsWith("res://Art/Mannequin/Weapons/")).ToArray()) Paint(held);
        hero = LookStage.Hero(this, 0f);
        hero.Wear(Classes.Look());
        hero.Mimic(bones, 1f / 60f);
    }

    /// The thing itself, if there is one of these measures. Otherwise the white one gets its colours.
    static void Paint(Node3D held)
    {
        string name = held.SceneFilePath.GetFile().GetBaseName();
        var white = (MeshInstance3D)held.FindChildren("*", "MeshInstance3D", true, false)[0];
        if (ResourceLoader.Exists($"{Real}{name}.glb"))
        {
            white.Mesh = null;
            white.AddChild(GD.Load<PackedScene>($"{Real}{name}.glb").Instantiate());
        }
        else white.MaterialOverride = GD.Load<Material>($"{Painted}{name}.tres");
    }

    /// crossed: he is the one that is played. now: seconds that all seven go by, for what they do to each other. at once: without a way from one to the other.
    public void Do(bool crossed, double now, bool atOnce = false)
    {
        string wanted = crossed ? "Chosen" : "Choice";
        if (!atOnce && moves.HasAnimation("Stow") && Between(crossed)) return;
        if (moves.CurrentAnimation == wanted && !atOnce) return;
        moves.Play(wanted, atOnce ? 0f : Turns);
        moves.Seek(crossed ? 0.0 : now % moves.CurrentAnimationLength, atOnce);
    }

    bool stows;

    /// The way there, and the same way back. True: he is still on it.
    bool Between(bool crossed)
    {
        if (moves.CurrentAnimation == (crossed ? "Chosen" : "Choice")) return false;
        bool on = moves.CurrentAnimation == "Stow";
        if (!on || stows != crossed)
        {
            stows = crossed;
            if (crossed) moves.Play("Stow", on ? -1 : 0.25); else moves.PlayBackwards("Stow", on ? -1 : 0.4);
            return true;
        }
        return crossed ? moves.CurrentAnimationPosition < moves.CurrentAnimationLength - 0.02 : moves.CurrentAnimationPosition > 0.02;
    }

    /// Wrath has given the arrow back.
    public bool Gave => arrow != null && (moves.CurrentAnimation == "Chosen" || moves.CurrentAnimation == "Stow" && moves.CurrentAnimationPosition >= given);
    /// Whether it is in the quiver of Envy.
    public void Has(bool back)
    {
        if (arrow != null) arrow.Visible = !back;
        if (returned != null) returned.Visible = back;
    }

    float waited;

    /// One picture. cloak: it swings as well, which is most of the work.
    public void Step(float dt, bool cloak)
    {
        moves.Advance(dt);
        waited += dt;
        hero?.Mimic(bones, cloak ? waited : 0f);
        if (cloak) waited = 0f;
    }
}
