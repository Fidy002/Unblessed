using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// What soldiers need of the body they share with the players: the blows of the weapons no player holds. And a second blade, for both.
public sealed partial class HeroRig
{
    readonly BladeTrace second = new();
    BladeTrail secondSlash;
    float secondAt;

    /// From now on he can do these as well.
    public void Learn(IEnumerable<string> clips) => mixer.Learn("Hero", clips.ToArray());

    /// Metres to a man whom this blow meets best. 0: nobody.
    public float Meets(Stroke blow, float bearing)
    {
        figure.Stand(Vector3.Zero, Quaternion.Identity, 1f);
        var edges = new List<(string, System.Func<Edge>)> { ("right", () => Steel(Sword)) };
        if (Type.Hands == Hands.Pair) edges.Add(("left", () => Steel(Shield)));
        return Meeting.Of(mixer, blow, bearing, edges);
    }

    Edge Steel(Joint grip) => new(grip.Position + grip.Forward * Type.Heel, grip.Position + grip.Forward * Type.Tip);

    /// Right after Step: the blade in his left hand cuts along with the other.
    public void StepSecond(float dt)
    {
        if (Type.Hands != Hands.Pair || corpse.Lies || dt <= 0f)
        {
            if (IsInstanceValid(secondSlash)) secondSlash.Draw(dt);
            return;
        }
        secondSlash ??= Stage.Add(new BladeTrail(steelLight, 0.2f));
        second.Push(Steel(Shield), dt);
        bool live = striking && attack.WasLive(secondAt, actionTime);
        secondAt = striking ? actionTime : 0f;
        secondSlash.Add(second, live ? 1f : 0f, dt);
        secondSlash.Draw(dt);
        if (live) Swept?.Invoke(second);
    }

    public void PutAway() { if (IsInstanceValid(secondSlash)) secondSlash.QueueFree(); }
}
