using Godot;

namespace Unblessed;

/// Two bones, one target: the law of cosines, with the elbow or knee pushed towards the pole.
public static class TwoBone
{
    public static void Bend(Joint upper, Joint lower, Joint end, Vector3 target, Vector3 pole, float weight)
    {
        Vector3 root = upper.Position;
        float first = Mathx.Distance(root, lower.Position), second = Mathx.Distance(lower.Position, end.Position);
        target = Mathx.Lerp(end.Position, target, weight);
        Vector3 line = target - root;
        float length = Mathf.Clamp(line.Length(), 0.2f * (first + second), (first + second) * 0.995f);
        line = line.Normalized();
        float cos = Mathf.Clamp((first * first + length * length - second * second) / (2f * first * length), -1f, 1f);
        Vector3 joint = root + line * (first * cos) + Mathx.OnPlane(pole, line).Normalized() * (first * Mathf.Sqrt(1f - cos * cos));
        Aim(upper, lower.Position - root, joint - root, weight);
        Aim(lower, end.Position - lower.Position, root + line * length - lower.Position, weight);
    }

    public static void Aim(Joint bone, Vector3 from, Vector3 to, float weight) =>
        bone.Rotation = Mathx.Part(Mathx.FromTo(from, to), weight) * bone.Rotation;
}
