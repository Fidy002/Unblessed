using System.Linq;
using Godot;

namespace Unblessed;

/// One of the seven as they stand in the class choice. Its scene in Scenes/Animation is the white doll in its stature, with two movements of its
/// own in Animations/<Class>: Choice, while it passes the time, and Chosen, with its arms crossed. In admin mode it is seen like that. Otherwise the
/// hero follows its bones, dressed as the player is, and what it has with it is in colour.
public sealed partial class ClassFigure : Node3D
{
    const string Real = "res://Art/Weapons/", Painted = "res://Art/Props/Carried/";
    const float Turns = 0.55f; // seconds from one movement into the other

    /// As in Data/Statures.
    [Export] public string Class = "";

    /// Shown in the class choice. They do nothing in the game yet.
    [ExportGroup("Stats")]
    [Export] public int Dexterity = 5, Strength = 8, Magic = 8;

    AnimationPlayer moves;
    Skeleton3D bones;
    HeroRig hero;

    public override void _Ready()
    {
        bones = GetNode<Skeleton3D>("Model/MannequinRig/Skeleton3D");
        moves = GetNode<AnimationPlayer>("Animations");
        moves.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual; // the menu may have stopped the time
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
        if (moves.CurrentAnimation == wanted && !atOnce) return;
        moves.Play(wanted, atOnce ? 0f : Turns);
        moves.Seek(crossed ? 0.0 : now % moves.CurrentAnimationLength, atOnce);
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
