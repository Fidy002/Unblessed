using Godot;

namespace Unblessed;

/// What of a blow of a player hurts. It hangs on his weapon and goes where that goes, but it is a good deal thicker than the steel, begins in his
/// fist and ends beyond the point: WeaponType.HitThick and HitOver. The arm that strikes belongs to it, so nobody right before him is missed.
/// It counts from hit_from to hit_to, however slowly it moves. The desk draws the very same, see DollView.Hits.
public static class HitShape
{
    /// As many lines as there can be, each as thick as WeaponType.HitThick.
    public const int Most = 3;

    /// chest: of whoever holds it. longer: by which share the blow cuts further. How many lines it is.
    public static int Of(HeldWeapon held, Vector3 chest, float longer, Edge[] into)
    {
        WeaponType type = held.Type;
        Vector3 fist = held.Grip.Position, along = held.Along;
        float heel = Mathf.Min(type.Heel, 0f), tip = type.Tip * (1f + longer) + type.HitOver;
        int count = 0;
        if (held.Flail != null)
        {
            // From the hand to the ball, wherever that flies, and the haft as well.
            Vector3 ball = held.Flail.Edge.Tip;
            into[count++] = new Edge(fist, ball + (ball - fist).Normalized() * type.HitOver);
            into[count++] = new Edge(fist, held.Grip.TransformPoint(type.Eye));
        }
        else into[count++] = new Edge(fist + along * heel, fist + along * tip);
        if (type.Hands == Hands.Pair && held.Guard != null) into[count++] = new Edge(held.Guard.Position, held.Guard.Position + held.Guard.Forward * tip);
        into[count++] = new Edge(chest, fist);
        return count;
    }
}
