#if TOOLS
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// Makes a movement out of a few poses that are written down: Bake.tscn -- Pose Hero Shoulder_Idle path/to/poses.json
/// Everything is said as the body itself would: right, up, ahead, in metres; and turns as degrees forward, to the right, and over to the right.
/// What a pose does not say it has from the one before. All bones have their keys at the moments of the poses, the engine does the rest.
/// Bake.tscn -- Poses Hero path/to/many.json [Club/Light1 ...] makes several: the file has one entry for each, by its name. In front of the
/// slash stands the weapon that is in his hand (Data/Weapons), and "marks" are the markers of the movement.
/// Of a second blade "blade_l" and "knuckles_l" say the same.
/// "haft": his other hand holds it so many metres behind the first one. "tip": its end lies so high above the ground. "around": all of him is turned.
public sealed partial class ClipBaker
{
    void Pose(string kind, string name, string from) => Pose(kind, name, Json.ParseString(FileAccess.GetFileAsString(from)).AsGodotDictionary());

    void Poses(string kind, string from, string[] only)
    {
        foreach ((Variant name, Variant said) in Json.ParseString(FileAccess.GetFileAsString(from)).AsGodotDictionary())
            if (only.Length == 0 || only.Contains(name.AsString())) Pose(kind, name.AsString(), said.AsGodotDictionary());
    }

    void Pose(string kind, string name, Godot.Collections.Dictionary said)
    {
        Node model = GD.Load<PackedScene>($"res://Art/{kind}/Models/{kind}.glb").Instantiate();
        AddChild(model);
        var skeleton = (Skeleton3D)model.FindChildren("*", "Skeleton3D", true, false)[0];
        string path = "Model/" + model.GetPathTo(skeleton);
        var body = new Figure(skeleton);
        var weapon = new HeldWeapon(name.Contains('/') && !name.StartsWith("Sword/") && !name.StartsWith("Climb/") ? WeaponType.Called(name.Split('/')[0]) : WeaponType.All[0], body, this);
        float length = said["length"].AsSingle();
        bool loops = said.TryGetValue("loop", out Variant l) && l.AsBool();
        var poses = said["poses"].AsGodotArray();

        var made = new Animation { Length = length, Step = 1f / 60f, LoopMode = loops ? Animation.LoopModeEnum.Linear : Animation.LoopModeEnum.None, ResourceName = name };
        int Track(Animation.TrackType type, string bone)
        {
            int t = made.AddTrack(type);
            made.TrackSetPath(t, $"{path}:{bone}");
            made.TrackSetInterpolationType(t, Animation.InterpolationType.Cubic);
            made.TrackSetInterpolationLoopWrap(t, loops);
            return t;
        }
        int place = Track(Animation.TrackType.Position3D, body[Bone.Hips].Name);
        int[] turns = body.Joints.Select(j => Track(Animation.TrackType.Rotation3D, j.Name)).ToArray();
        var last = new Quaternion[body.Joints.Length];
        var pose = new Godot.Collections.Dictionary();
        foreach (Variant one in poses)
        {
            foreach ((Variant key, Variant value) in one.AsGodotDictionary()) pose[key] = value;
            Take(body, weapon, pose);
            float at = pose["at"].AsSingle();
            made.PositionTrackInsertKey(place, at, body[Bone.Hips].LocalPosition);
            for (int i = 0; i < turns.Length; i++)
            {
                Quaternion turn = body.Joints[i].LocalRotation;
                if (last[i] != default && turn.Dot(last[i]) < 0f) turn = -turn;
                made.RotationTrackInsertKey(turns[i], at, last[i] = turn);
            }
        }
        if (said.TryGetValue("marks", out Variant marks))
            foreach ((Variant mark, Variant at) in marks.AsGodotDictionary()) made.AddMarker(mark.AsString(), at.AsSingle());
        string file = ClipLibrary.FileOf(kind, name);
        made.ResourceName = name.GetFile();
        // One made anew stays one: what it stands in for is written in the file, see WeaponMove.Made.
        if (ResourceLoader.Exists(file) && GD.Load<Animation>(file) is { } was && was.HasMeta(ClipLibrary.Replaces)) made.SetMeta(ClipLibrary.Replaces, was.GetMeta(ClipLibrary.Replaces));
        DirAccess.MakeDirRecursiveAbsolute(file.GetBaseDir());
        GD.Print(name, " ", poses.Count, " poses ", ResourceSaver.Save(made, file));
        model.Free();
    }

    static Vector3 Vector(Variant v) { float[] f = v.AsFloat32Array(); return new Vector3(-f[0], f[1], f[2]); }
    static Quaternion Turned(Variant v) { float[] f = v.AsFloat32Array(); return Mathx.Turn(f[1], Vector3.Up) * Mathx.Turn(f[0], Mathx.Right) * Mathx.Turn(f[2], Mathx.Ahead); }

    /// The body takes this pose, from its bind pose on.
    static void Take(Figure body, HeldWeapon weapon, Godot.Collections.Dictionary pose)
    {
        body.Stand(Vector3.Zero, Quaternion.Identity, 1f);
        body.Spread();
        Variant Of(string what, Variant usual) => pose.TryGetValue(what, out Variant v) ? v : usual;
        Variant none = new float[] { 0f, 0f, 0f };
        // About the axes of whatever it hangs on, as that is turned by now.
        void Turn(Joint joint, Variant by)
        {
            Quaternion above = joint.Parent.Rotation * body.Rest[joint.Parent.Index].Basis.GetRotationQuaternion().Inverse();
            joint.Rotation = above * Turned(by) * above.Inverse() * joint.Rotation;
        }
        Joint hips = body[Bone.Hips], chest = body[Bone.UpperChest], grip = weapon.Grip;
        string holds = weapon.Type.Hands == Hands.Bow ? "l" : "r";
        hips.Position += Vector(Of("hips", none));
        hips.Rotation = Turned(Of("hips_turn", none)) * hips.Rotation;
        Turn(body[Bone.Spine], Of("waist", none));
        Turn(body[Bone.Chest], Of("back", none));
        Turn(chest, Of("chest", none));
        Turn(body[Bone.Neck], Of("neck", none));
        Turn(body[Bone.Head], Of("head", none));
        foreach (string side in holds == "r" ? new[] { "r", "l" } : new[] { "l", "r" }) // the other hand may lie on what the first one holds
        {
            // foot: where its ankle is. foot_turn: heel up, toes out.
            Joint thigh = body.Find("thigh_" + side), calf = body.Find("calf_" + side), foot = body.Find("foot_" + side), ball = body.Find("ball_" + side);
            Quaternion sole = body.Rest[foot.Index].Basis.GetRotationQuaternion(), toes = body.Rest[ball.Index].Basis.GetRotationQuaternion();
            float[] by = Of("foot_turn_" + side, none).AsFloat32Array();
            Quaternion yaw = Mathx.Turn(by[1], Vector3.Up);
            TwoBone.Bend(thigh, calf, foot, Vector(Of("foot_" + side, none)), yaw * Mathx.Ahead, 1f);
            foot.Rotation = Turned(Of("foot_turn_" + side, none)) * sole;
            ball.Rotation = yaw * toes; // they stay flat on the ground

            Turn(body.Find("clavicle_" + side), Of("shoulder_" + side, none));
            Quaternion trunk = chest.Rotation * body.Rest[chest.Index].Basis.GetRotationQuaternion().Inverse();
            Joint upper = body.Find("upperarm_" + side), lower = body.Find("lowerarm_" + side), hand = body.Find("hand_" + side);
            Vector3 goal = upper.Position + trunk * Vector(pose["hand_" + side]), elbow = trunk * Vector(pose["elbow_" + side]);
            string its = side == holds ? "" : "_" + side;
            if ((side == holds || weapon.Type.Hands == Hands.Pair) && pose.TryGetValue("blade" + its, out Variant blade))
            {
                // The hand is where the fist is, blade where the weapon points or shoots, knuckles where they do; of what shoots: where its upper
                // side is. Without them the wrist is straight, and the knuckles go on from the forearm.
                Vector3 points = trunk * Vector(blade);
                Joint fist = side == holds ? grip : weapon.Guard;
                if (side == holds && pose.TryGetValue("tip", out Variant tip) && tip.AsSingle() >= 0f)
                {
                    // Its end lies so high above the ground: only which way it goes is said.
                    float drop = Mathf.Clamp((goal.Y - tip.AsSingle()) / weapon.Type.Tip, -0.99f, 0.99f);
                    points = points.Flat().Normalized() * Mathf.Sqrt(1f - drop * drop) + Vector3.Down * drop;
                }
                bool said = pose.TryGetValue("knuckles" + its, out Variant knuckles), haft = weapon.Type.Hands is Hands.One or Hands.Both or Hands.Pair;
                for (int again = said ? 1 : 4; again > 0; again--)
                {
                    Vector3 on = said ? trunk * Vector(knuckles) : (hand.Position - lower.Position).Normalized();
                    // Where the weapon goes on from the arm in one line, that says nothing: then they look down, as with a hammer.
                    if (!said) on += trunk * new Vector3(0f, -1f, -0.3f) * (0.1f + 0.7f * Mathf.Pow(Mathf.Abs(on.Dot(points.Normalized())), 4f));
                    Quaternion held = Mathx.Look(points, haft ? Mathx.Cross(on, points) : on), wrist = held * fist.LocalRotation.Inverse();
                    TwoBone.Bend(upper, lower, hand, goal - wrist * fist.LocalPosition, elbow, 1f);
                    hand.Rotation = wrist;
                }
                Wring(body, lower, hand);
            }
            else if (Of("haft", 0f).AsSingle() is var along && along != 0f)
            {
                // So many metres behind the other fist, closed around the same haft: as HeroRig.Shoulder does it in the game.
                Transform3D made = body.Rest[hand.Index];
                Vector3 Rests(string name) => body.Rest[body.Find(name).Index].Origin;
                Quaternion inverse = made.Basis.GetRotationQuaternion().Inverse();
                Vector3 fist = inverse * (Rests("index_01_" + side) - Rests("pinky_01_" + side)), palm = inverse * (Rests("middle_01_" + side) - made.Origin).Normalized();
                Vector3 place = grip.Position - weapon.Along * along;
                for (int again = 0; again < 4; again++)
                {
                    TwoBone.Bend(upper, lower, hand, place - hand.Rotation * palm * 0.07f, elbow, 1f);
                    TwoBone.Aim(hand, hand.Rotation * fist, weapon.Along, 1f);
                }
            }
            else
            {
                TwoBone.Bend(upper, lower, hand, goal, elbow, 1f);
                Turn(hand, Of("wrist_" + side, none));
            }
            Close(body, side, Of("fist_" + side, 0.3f).AsSingle());
        }
        // All of him, feet as well, about the middle between them: for whoever spins.
        Quaternion around = Mathx.Yaw(Of("around", 0f).AsSingle());
        (Vector3 at, Quaternion now) = (hips.Position, hips.Rotation);
        hips.Position = around * at;
        hips.Rotation = around * now;
    }

    /// The forearm takes half of the twist of its hand.
    static void Wring(Figure body, Joint lower, Joint hand)
    {
        Quaternion made = body.Skeleton.GetBoneRest(hand.Index).Basis.GetRotationQuaternion(), kept = hand.Rotation, by = hand.LocalRotation * made.Inverse();
        Vector3 axis = hand.LocalPosition.Normalized();
        if (by.W < 0f) by = -by;
        float angle = 2f * Mathf.Atan2(new Vector3(by.X, by.Y, by.Z).Dot(axis), by.W);
        lower.LocalRotation *= new Quaternion(axis, 0.5f * angle);
        hand.Rotation = kept;
    }

    /// 0 straight fingers, 1 a fist around a grip.
    static void Close(Figure body, string side, float share)
    {
        Joint hand = body.Find("hand_" + side);
        Quaternion back = body.Rest[hand.Index].Basis.GetRotationQuaternion().Inverse();
        Vector3 palm = Vector3.Down, along = (body.Rest[body.Find("middle_01_" + side).Index].Origin - body.Rest[hand.Index].Origin).Normalized();
        foreach (string finger in new[] { "index", "middle", "ring", "pinky", "thumb" })
            for (int i = 1; i <= 3; i++)
            {
                Joint joint = body.Find($"{finger}_0{i}_{side}");
                Vector3 axis = finger == "thumb" ? along : along.Cross(palm);
                float degrees = finger == "thumb" ? (side == "r" ? -1f : 1f) * (i == 1 ? 25f : 30f) : i switch { 1 => 68f, 2 => 88f, _ => 50f };
                Quaternion now = hand.Rotation * back; // from the bind pose to where the hand is
                joint.Rotation = now * new Quaternion(axis.Normalized(), degrees * share * Mathx.Rad) * now.Inverse() * joint.Rotation;
            }
    }
}
#endif
