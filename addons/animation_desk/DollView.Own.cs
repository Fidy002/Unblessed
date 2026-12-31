#if TOOLS
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// Movements for one class, one weapon, against one foe: which there are, and how a new one begins. See Own for their names.
public sealed partial class DollView
{
    public string[] Classes() => Own.Classes;
    public string[] Foes() => Own.Foes;

    /// All there are, the ones nobody will ever play because of their name included.
    public Godot.Collections.Array<Godot.Collections.Dictionary> OwnOnes()
    {
        Own.Forget();
        var all = new Godot.Collections.Array<Godot.Collections.Dictionary>();
        foreach (string clip in Own.Files()) all.Add(Whose(clip));
        return all;
    }

    /// known: false if the name means nothing.
    public Godot.Collections.Dictionary Whose(string clip)
    {
        Own.Tag? tag = clip.StartsWith(Own.Set + "/") ? Own.Read(clip) : null;
        return new() { ["clip"] = clip, ["known"] = tag != null, ["movement"] = tag?.Movement ?? "", ["class"] = tag?.Class ?? "", ["weapon"] = tag?.Weapon ?? "", ["foe"] = tag?.Foe ?? "" };
    }

    /// What the movement that is open is to the game: one movement may be two different blows. weapon: the one it is seen with.
    public string[] Movements(string open, string weapon)
    {
        if (open.StartsWith(Own.Set + "/")) return Own.Read(open) is { } tag ? new[] { tag.Movement } : Array.Empty<string>();
        WeaponType held = Armed(weapon);
        string[] blows = Blows(held, open);
        if (blows.Length == 0) blows = WeaponType.All.SelectMany(t => Blows(t, open)).Distinct().ToArray();
        return blows.Length > 0 ? blows : new[] { Own.Movement(open) };
    }
    static string[] Blows(WeaponType type, string clip) => Enum.GetValues<PlayerAction>().Where(a => MoveOf(type, a) is { } m && (m.Clip == clip || m.Rest == clip)).Select(a => a.ToString()).ToArray();

    static WeaponType Armed(string weapon) => WeaponType.All.FirstOrDefault(t => NameOf(t) == weapon) ?? WeaponType.All[0];

    /// What the game would play for them now. move: the blow it belongs to, if it is one that is cut out of a longer clip.
    static string Now(string movement, string kind, string weapon, string foe, string held, string open, out WeaponMove move)
    {
        move = null;
        WeaponType type = Armed(weapon != "" ? weapon : held);
        if (Own.Find(movement, kind, weapon, foe) is string own) return own;
        if (Enum.TryParse(movement, out PlayerAction action) && MoveOf(type, action) is { Clip: not "" } blow)
        {
            move = blow;
            return ClipLibrary.Played("Hero", blow.Clip);
        }
        if (WeaponNeeds.Of(type).FirstOrDefault(n => n.State != WeaponNeeds.State.Missing && Own.Movement(n.Clip) == movement) is { Clip: { } clip }) return clip;
        return open;
    }

    public string NameFor(string movement, string kind, string weapon, string foe) => new Own.Tag(movement, kind, weapon, foe).Clip;
    public string From(string movement, string kind, string weapon, string foe, string held, string open) => Now(movement, kind, weapon, foe, held, open, out _);

    /// A new file that is a copy of what was played for them until now. A blow that the game used to run at other paces than its clip gets the
    /// paces of the game, its second half and its markers: from here on it is played just as it is seen. "" if that went wrong.
    public string MakeOwn(string movement, string kind, string weapon, string foe, string held, string open)
    {
        Own.Forget();
        string name = NameFor(movement, kind, weapon, foe), file = ClipLibrary.FileOf("Hero", name);
        if (kind + weapon + foe == "" || FileAccess.FileExists(file)) return "";
        string from = Now(movement, kind, weapon, foe, held, open, out WeaponMove move);
        if (GD.Load<Animation>(ClipLibrary.FileOf("Hero", from)) is not { } source) return "";
        Animation made = move != null && (move.To > 0f || move.Rest != "") ? AsPlayed(move, source) : (Animation)source.Duplicate(true);
        made.ResourceName = name.GetFile();
        DirAccess.MakeDirRecursiveAbsolute(file.GetBaseDir());
        if (ResourceSaver.Save(made, file) is not Error.Ok and var why) { GD.PushError($"{file}: {why}"); return ""; }
        Own.Forget();
        return name;
    }

    Animation AsPlayed(WeaponMove move, Animation first)
    {
        Strike strike = move.Show;
        AttackDef blow = move.Blow;
        Animation second = strike.Recovery == null ? null : GD.Load<Animation>(ClipLibrary.FileOf("Hero", strike.Recovery));
        float seam = (float)first.Length, last = second == null ? Mathf.Min(strike.To, seam) : Mathf.Min(strike.To, seam + (float)second.Length);
        // When the game is at this moment of the clip: it never runs backwards.
        float When(float moment)
        {
            float low = 0f, high = blow.Duration;
            for (int i = 0; i < 30; i++)
            {
                float middle = (low + high) * 0.5f;
                if (strike.At(middle, blow) < moment) low = middle; else high = middle;
            }
            return high;
        }
        var made = new Animation { Length = blow.Duration, Step = 1f / 60f };
        var paths = new List<(NodePath path, Animation.TrackType type)>();
        foreach (Animation clip in new[] { first, second })
            for (int t = 0; t < (clip?.GetTrackCount() ?? 0); t++)
                if (clip.TrackGetType(t) is Animation.TrackType.Rotation3D or Animation.TrackType.Position3D && !paths.Contains((clip.TrackGetPath(t), clip.TrackGetType(t)))) paths.Add((clip.TrackGetPath(t), clip.TrackGetType(t)));
        foreach ((NodePath path, Animation.TrackType type) in paths)
        {
            bool turns = type == Animation.TrackType.Rotation3D;
            int a = first.FindTrack(path, type), b = second?.FindTrack(path, type) ?? -1, bone = follows.FindBone(path.GetConcatenatedSubNames());
            Transform3D rest = bone < 0 ? Transform3D.Identity : follows.GetBoneRest(bone);
            Variant Value(float moment)
            {
                (Animation clip, int t, float at) = second != null && moment > seam ? (second, b, moment - seam) : (first, a, moment);
                if (t < 0) return turns ? rest.Basis.GetRotationQuaternion() : rest.Origin;
                return turns ? clip.RotationTrackInterpolate(t, at).Normalized() : clip.PositionTrackInterpolate(t, at);
            }
            // The poses that are there, and one where it begins and where it ends.
            var moments = new SortedSet<float> { strike.From };
            int count = 0;
            void Keys(Animation clip, int t, float offset)
            {
                if (t < 0) return;
                count = Mathf.Max(count, clip.TrackGetKeyCount(t));
                for (int k = 0; k < clip.TrackGetKeyCount(t); k++)
                    if (offset + (float)clip.TrackGetKeyTime(t, k) is var at && at > strike.From + 0.02f && at < last - 0.02f && !moments.Any(m => Mathf.Abs(m - at) < 0.003f)) moments.Add(at);
            }
            Keys(first, a, 0f);
            if (second != null) Keys(second, b, seam);
            if (count > 1 || moments.Count > 1) moments.Add(last);
            int track = made.AddTrack(type);
            made.TrackSetPath(track, path);
            made.TrackSetInterpolationType(track, Animation.InterpolationType.Cubic);
            made.TrackSetInterpolationLoopWrap(track, false);
            Quaternion before = Quaternion.Identity;
            foreach (float moment in moments)
            {
                Variant value = Value(moment);
                float at = moment <= strike.From ? 0f : moment >= last ? blow.Duration : When(moment);
                if (turns)
                {
                    Quaternion turn = value.AsQuaternion();
                    if (turn.Dot(before) < 0f) turn = -turn;
                    made.RotationTrackInsertKey(track, at, before = turn);
                }
                else made.PositionTrackInsertKey(track, at, value.AsVector3());
            }
        }
        made.AddMarker("raised", (blow.Windup - blow.Hold) * strike.Raised);
        made.AddMarker("hit_from", blow.Windup);
        made.AddMarker("hit_to", blow.Windup + blow.Active);
        (float roll, float next, float walk) = move.Leaves;
        float over = blow.Windup + blow.Active, taken = over;
        // Never two at one moment: the editor keeps only one of them.
        foreach ((string marker, float after) in new[] { (WeaponMove.Roll, roll), (WeaponMove.Next, next), (WeaponMove.Walk, walk) }.Where(m => m.Item2 >= 0f).OrderBy(m => m.Item2))
            made.AddMarker(marker, taken = Mathf.Max(Mathf.Min(over + after, blow.Duration - 0.01f), taken + 0.002f));
        return made;
    }
}
#endif
