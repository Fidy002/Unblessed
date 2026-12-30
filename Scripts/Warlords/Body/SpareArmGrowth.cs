using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// Arms that should not be there, each somewhere else on the body and with a will of its own: see SpareArm.
public sealed class SpareArmGrowth : Growth
{
    static readonly Color flesh = new(0.4299f, 0.3999f, 0.3915f); // the average colour of their skin texture

    enum Place { None, Shoulder, Flank, Chest, Belly, UpperBack, LowerBack }

    static readonly Strike Curve = new("", 0f, 1f, 1.3f, 2f, 3f); // see SpareArm.Strike

    readonly List<SpareArm> arms = new();
    readonly List<ArmSite> sites = new();
    bool dead;
    int blow = -1;
    float before, push, pushPace;

    /// What it can do with them. It follows from where they have grown.
    public ArmBlow[] Blows { get; private set; } = Array.Empty<ArmBlow>();
    /// Degrees its trunk leans into the blow.
    public float Push => push;
    /// What it does right now goes at whoever stands behind it.
    public bool Backwards => blow >= 0 && Blows[blow].Behind;

    public override IEnumerable<SpareLimb> Limbs => arms.ConvertAll(a => new SpareLimb(a.Upper, a.Fore, a.Hand));

    protected override void Grow(ref Rng rng)
    {
        // First the place, then the spot: otherwise nearly all would sit on the back, where most of the free skin is.
        var places = new SortedDictionary<int, List<int>>();
        for (int i = 0; i < Map.Skins.Length; i++)
        {
            int key = PlaceOf(i);
            if (key == 0) continue;
            if (!places.TryGetValue(key, out List<int> spots)) places[key] = spots = new List<int>();
            spots.Add(i);
        }
        for (int n = rng.Range(1, 4); n > 0 && places.Count > 0; n--)
        {
            var keys = new List<int>(places.Keys);
            int key = keys[rng.Range(0, keys.Count)];
            Vector3 point = Plant(Map.Skins[places[key][rng.Range(0, places[key].Count)]].Spot, ref rng);
            places.Remove(key);
            foreach (int other in keys)
            {
                if (other == key) continue;
                places[other].RemoveAll(h =>
                {
                    Map.Place(Map.Skins[h].Spot, out Vector3 at, out _);
                    return Mathx.Distance(at, point) < 0.17f * Rig.Size;
                });
                if (places[other].Count == 0) places.Remove(other);
            }
        }
        // It stoops for every blow, and its arms go down with it.
        for (int i = 0; i < sites.Count; i++) sites[i] = new ArmSite(Stoop.Lowered(sites[i].Shoulder, Rig.Size, Mathf.Abs(sites[i].Bearing) < 100f), sites[i].Bearing, sites[i].Length, sites[i].Side);
        Blows = ArmMoves.Compose(sites, 0.8f * Rig.Stature * Rig.Size, 0.3f * Rig.Size, ref rng);
    }

    /// Which part of the body a spot belongs to, left and right apart. 0 where no arm can grow.
    int PlaceOf(int i)
    {
        if (Map.Skins[i].Zone is not (Zone.Shoulders or Zone.Back or Zone.Chest or Zone.Belly) || !Map.IsBare(i)) return 0;
        BodyMap.Spot spot = Map.Skins[i].Spot;
        Joint bone = Map.Joints[spot.Main], armL = Rig.Bone(Bone.LeftUpperArm), armR = Rig.Bone(Bone.RightUpperArm);
        if (HangsOn(bone, armL) || HangsOn(bone, armR)) return 0;
        Map.Place(spot, out Vector3 point, out Vector3 normal);
        float free = 0.09f * Rig.Size; // not in the joint of an arm he was born with
        if (Mathx.Distance(point, armL.Position) < free || Mathx.Distance(point, armR.Position) < free) return 0;
        normal = Mathx.Inverse(Rig.Facing) * normal;
        if (Mathf.Abs(normal.Y) > 0.75f) return 0; // straight up or down the shoulder would not sink in
        Place place = Map.Skins[i].Zone switch
        {
            Zone.Shoulders => Place.Shoulder,
            _ when Mathf.Abs(normal.X) > 0.75f => Place.Flank,
            Zone.Chest => Place.Chest,
            Zone.Belly => Mathf.Abs(normal.X) > 0.3f ? Place.Belly : Place.None, // the middle stays free for its weak spot
            _ => point.Y > Rig.Bone(Bone.Chest).Position.Y ? Place.UpperBack : Place.LowerBack
        };
        return place == Place.None ? 0 : (int)place * 2 + ((Mathx.Inverse(Rig.Facing) * (point - Rig.At)).X < 0f ? 1 : 0);
    }

    static bool HangsOn(Joint one, Joint other)
    {
        while (one != null && one != other) one = one.Parent;
        return one != null;
    }

    Vector3 Plant(in BodyMap.Spot spot, ref Rng rng)
    {
        Map.Place(spot, out Vector3 point, out Vector3 normal);
        float across = -(Mathx.Inverse(Rig.Facing) * normal).X;
        float side = Mathf.Abs(across) > 0.25f ? Mathf.Sign(across) : rng.Chance(0.5f) ? 1f : -1f; // in the middle either will do
        Vector3 along = (Mathx.OnPlane(normal, Vector3.Up).Normalized() + Vector3.Up * Mathf.Clamp(normal.Y, -0.3f, 0.6f)).Normalized(), ahead = Mathx.Cross(along, Vector3.Up) * side;
        var model = Model(side < 0f ? "ArmL" : "ArmR").Instantiate<Node3D>();
        Rig.AddChild(model);
        Joint host = Map.Joints[spot.Main];
        var body = new Figure((Skeleton3D)model.FindChildren("*", "Skeleton3D", true, false)[0], host);
        body.Stand(host.InverseTransformPoint(point - normal * (0.05f * Rig.Size)), Mathx.Inverse(host.Rotation) * Mathx.Look(ahead, Mathx.Cross(ahead, along * side)), Rig.Size * rng.Range(0.75f, 1.05f) / host.Scale);
        var skin = model.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>().ToArray();
        // On a body in clean materials it has the same skin, elsewhere its own in the colour of the body.
        Color own = new Color(Rig.Flesh.R / flesh.R, Rig.Flesh.G / flesh.G, Rig.Flesh.B / flesh.B).SrgbToLinear();
        foreach (MeshInstance3D part in skin)
        {
            if (SkinCoat.Clean(Rig))
            {
                part.MaterialOverride = GD.Load<Material>("res://Art/Growths/Materials/ArmClean.tres");
                part.SetInstanceShaderParameter("dye", Rig.Genome.Skin);
            }
            else
            {
                part.SetInstanceShaderParameter("tint", new Vector3(own.R, own.G, own.B));
                Rig.Coat?.Dress(part, (ShaderMaterial)part.Mesh.SurfaceGetMaterial(0), 0.1f);
            }
            part.ExtraCullMargin = 6f;
        }
        var arm = new SpareArm(body, skin);
        arm.Join(Rig.Lead, ref rng);
        arms.Add(arm);
        along = Mathx.Inverse(Rig.Facing) * along;
        sites.Add(new ArmSite(Mathx.Inverse(Rig.Facing) * (arm.Upper.Position - Rig.At), Mathx.YawOf(along), arm.Length, side));
        return point;
    }

    public override void Follow(float dt)
    {
        if (dt > 0f && !dead) Move(dt);
        foreach (SpareArm arm in arms) arm.Body.Show();
    }

    void Move(float dt)
    {
        float time = Rig.ArmTime;
        bool on = time >= 0f && blow >= 0;
        ArmBlow now = blow >= 0 ? Blows[blow] : default;
        AttackDef def = Rig.ArmDef;
        bool lunging = on && time > def.Windup - 0.12f && time < def.Windup + def.Active + 0.1f;
        push = Mathx.Damp(push, lunging ? now.Behind ? -8f : 11f : 0f, ref pushPace, 0.18f, dt);
        for (int i = 0; i < arms.Count; i++)
        {
            SpareArm arm = arms[i];
            arm.Pose(dt, Rig.Striking, Rig.Threat, Rig.Limp);
            bool mine = on && Array.IndexOf(now.Arms, i) >= 0;
            if (!mine) { arm.Relax(dt); continue; }
            float face = Rig.Yaw + now.Bearing;
            Vector3 goal = Rig.At + Mathx.Way(face) * now.Reach;
            goal.Y = Rig.Ground + ArmMoves.Height(sites[i].Shoulder.Y, arm.Length);
            // It glows just before it can hurt, like any other blade: the moment to dodge.
            arm.Strike(dt, Curve.At(time, def), now.Style, face, goal, sites[i].From(now.Bearing), time > def.Windup - 0.36f && time < def.Windup + def.Active);
            if (def.WasLive(before, time)) Rig.Swept?.Invoke(arm.Trace, arm.Thick);
            if (now.Style == ArmStyle.Slam && before < def.Lands && time >= def.Lands && arm.Hand.Position.Y - Rig.Ground < 1.8f) Rig.Stomp(arm.Hand.Position, 0.9f, false);
        }
        before = on ? time : 0f;
    }

    /// which: see Blows. The timing comes from the rig.
    public void Begin(int which) { blow = which; before = 0f; }

    public override void Die() => dead = true;
}
