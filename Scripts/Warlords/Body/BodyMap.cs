using System;
using System.Collections.Generic;
using Godot;

namespace Unblessed;

public enum Zone : byte { Head, Shoulders, Chest, Back, Belly, Arms, Legs }

/// Where things can sit on a warlord: spots spread over its skin and rings around its limbs, measured once by
/// Tools/convert_fiends.py. They follow the joints, so nothing has to read the mesh while the game runs.
public sealed class BodyMap
{
    public struct Spot
    {
        public int A, B;     // the two joints that move this piece of skin most, see Joints
        public float Share;  // how much of it is A's
        public Vector3 PointA, PointB, NormalA, NormalB;
        public readonly int Main => Share >= 0.5f ? A : B;
    }

    public struct Skin
    {
        public Spot Spot;
        public Zone Zone;
        public int Covers; // which of the coverings lie over it, one bit each
        public int[] Near; // the spots next to it
    }

    /// A closed ring around the body, as tight as a chain would lie.
    struct Ring { public string Name; public bool Plated; public Spot[] Spots; }

    /// Everything on one kind of body, as it was measured.
    sealed class Chart
    {
        public Color Flesh;
        public string[] Bones, Coverings;
        public Skin[] Skins;
        public Ring[] Rings;
    }

    static readonly Dictionary<Kind, Chart> charts = new();

    public readonly Joint[] Joints;
    public Skin[] Skins => chart.Skins;
    /// The average colour of its skin.
    public Color Flesh => chart.Flesh;

    readonly Chart chart;
    readonly int worn; // the coverings it wears today, one bit each
    readonly Vector3[] at;
    readonly Quaternion[] turned;
    readonly float[] size;

    /// wears: whether it wears this piece today.
    public BodyMap(Kind kind, Figure body, Func<string, bool> wears)
    {
        if (!charts.TryGetValue(kind, out chart)) charts[kind] = chart = Read(kind, body);
        Joints = Array.ConvertAll(chart.Bones, body.Find);
        at = new Vector3[Joints.Length];
        turned = new Quaternion[Joints.Length];
        size = new float[Joints.Length];
        for (int i = 0; i < chart.Coverings.Length; i++) if (wears(chart.Coverings[i])) worn |= 1 << i;
        Follow();
    }

    static Chart Read(Kind kind, Figure body)
    {
        var all = GD.Load<Json>("res://Data/Bodies/" + kind + ".json").Data.AsGodotDictionary();
        float[] flesh = all["flesh"].AsFloat32Array();
        var chart = new Chart { Flesh = new Color(flesh[0], flesh[1], flesh[2]), Bones = all["bones"].AsStringArray(), Coverings = all["coverings"].AsStringArray() };
        Transform3D[] rest = Array.ConvertAll(chart.Bones, name => body.Rest[body.Find(name).Index]);
        Spot Place(Godot.Collections.Array n)
        {
            float N(int i) => n[i].AsSingle();
            var spot = new Spot { A = n[0].AsInt32(), B = n[1].AsInt32(), Share = N(2) };
            Vector3 point = new(N(3), N(4), N(5)), normal = new(N(6), N(7), N(8));
            spot.PointA = rest[spot.A].AffineInverse() * point;
            spot.PointB = rest[spot.B].AffineInverse() * point;
            spot.NormalA = rest[spot.A].Basis.GetRotationQuaternion().Inverse() * normal;
            spot.NormalB = rest[spot.B].Basis.GetRotationQuaternion().Inverse() * normal;
            return spot;
        }
        var skin = all["skin"].AsGodotArray();
        chart.Skins = new Skin[skin.Count];
        for (int i = 0; i < skin.Count; i++)
        {
            var n = skin[i].AsGodotArray();
            chart.Skins[i] = new Skin { Spot = Place(n), Zone = (Zone)n[9].AsInt32(), Covers = n[10].AsInt32(), Near = n[11].AsInt32Array() };
        }
        var rings = all["rings"].AsGodotArray();
        chart.Rings = new Ring[rings.Count];
        for (int i = 0; i < rings.Count; i++)
        {
            var r = rings[i].AsGodotDictionary();
            var spots = r["spots"].AsGodotArray();
            chart.Rings[i] = new Ring { Name = r["name"].AsString(), Plated = r["plated"].AsBool(), Spots = new Spot[spots.Count] };
            for (int k = 0; k < spots.Count; k++) chart.Rings[i].Spots[k] = Place(spots[k].AsGodotArray());
        }
        return chart;
    }

    /// Once a picture, after the body has moved.
    public void Follow()
    {
        for (int i = 0; i < Joints.Length; i++)
        {
            at[i] = Joints[i].Position;
            turned[i] = Joints[i].Rotation;
            size[i] = Joints[i].Scale;
        }
    }

    public void Place(in Spot s, out Vector3 point, out Vector3 normal)
    {
        point = at[s.A] + turned[s.A] * (s.PointA * size[s.A]);
        normal = turned[s.A] * s.NormalA;
        if (s.Share >= 1f) return;
        point = Mathx.Lerp(at[s.B] + turned[s.B] * (s.PointB * size[s.B]), point, s.Share);
        normal = Mathx.Arc(turned[s.B] * s.NormalB, normal, s.Share);
    }

    /// Not under any piece of armour or cloth it wears today.
    public bool IsBare(int i) => (chart.Skins[i].Covers & worn) == 0;

    /// Null: this body has no such ring.
    public Spot[] FindRing(string wanted)
    {
        int plate = Array.IndexOf(chart.Coverings, "Plate");
        bool plated = plate >= 0 && (worn & 1 << plate) != 0;
        int found = Array.FindIndex(chart.Rings, r => r.Name == wanted && r.Plated == plated);
        if (found < 0) found = Array.FindIndex(chart.Rings, r => r.Name == wanted);
        return found < 0 ? null : chart.Rings[found].Spots;
    }
}
