using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// Clusters of candles stuck in the skin. They really burn, lean away from the way it moves, and go out when it dies.
public sealed class CandleGrowth : Growth
{
    static readonly string[] models = { "CandleA", "CandleB", "CandleC" };

    readonly struct Candle
    {
        public readonly Joint It;
        public readonly float Wick; // metres above its foot, before it is scaled
        public readonly Node3D Flame;
        public readonly float Beat;
        public Candle(Joint it, float wick, Node3D flame, float beat) { It = it; Wick = wick; Flame = flame; Beat = beat; }
    }

    readonly List<Candle> candles = new();
    static SphereMesh fire;
    FireLight lamp; // one is enough: it hangs over the first cluster
    Vector3 lampAt, lean, leanPace;
    float burns = 1f;
    bool dead;

    protected override void Grow(ref Rng rng)
    {
        var hosts = new List<int>();
        for (int i = 0; i < Map.Skins.Length; i++)
        {
            if (Map.Skins[i].Zone is not (Zone.Head or Zone.Shoulders or Zone.Back or Zone.Chest) || !Map.IsBare(i)) continue;
            Map.Place(Map.Skins[i].Spot, out _, out Vector3 normal);
            if (normal.Y > 0.3f) hosts.Add(i);
        }
        var taken = new HashSet<int>();
        for (int c = rng.Range(2, 5); c > 0 && hosts.Count > 0; c--)
        {
            int at = hosts[rng.Range(0, hosts.Count)];
            for (int i = rng.Range(3, 7); i > 0; i--)
            {
                if (taken.Add(at)) Plant(at, ref rng);
                int[] near = Map.Skins[at].Near;
                if (near.Length == 0) break;
                int next = near[rng.Range(0, near.Length)];
                if (hosts.Contains(next)) at = next;
            }
        }
    }

    void Plant(int at, ref Rng rng)
    {
        fire ??= new SphereMesh { Radius = 0.017f, Height = 0.095f, RadialSegments = 8, Rings = 6, Material = GD.Load<Material>("res://Art/Ruins/Materials/CandleFlame.tres") };
        BodyMap.Spot spot = Map.Skins[at].Spot;
        Map.Place(spot, out Vector3 point, out Vector3 normal);
        var model = Model(models[rng.Range(0, models.Length)]).Instantiate<Node3D>();
        Rig.AddChild(model);
        var crooked = new Vector3(rng.Range(-0.15f, 0.15f), 0f, rng.Range(-0.15f, 0.15f));
        Joint parent = Map.Joints[spot.Main];
        var it = new Joint("candle", parent)
        {
            Rotation = Mathx.FromTo(Vector3.Up, Mathx.Arc(normal, Vector3.Up, 0.6f) + crooked) * Mathx.Yaw(rng.Range(0f, 360f)),
            Position = point,
            LocalScale = Vector3.One * (Rig.Size * rng.Range(1.4f, 2.1f) / parent.Scale)
        };
        Rig.Carry(it, model);
        var body = (MeshInstance3D)model.FindChildren("*", "MeshInstance3D", true, false)[0];
        float wick = body.GetAabb().End.Y + 0.032f;
        var flame = new MeshInstance3D { Mesh = fire, TopLevel = true, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        Rig.AddChild(flame);
        if (candles.Count == 0)
        {
            lamp = new FireLight { LightColor = new Color(1f, 0.58f, 0.27f), OmniRange = 2.6f * WarlordGenome.Giant, LightEnergy = 3.6f, OmniAttenuation = 1.4f, TopLevel = true };
            Rig.AddChild(lamp);
            lampAt = (Vector3.Up * 0.6f + normal) * (0.12f * Rig.Size);
        }
        candles.Add(new Candle(it, wick, flame, rng.Range(0f, 10f)));
    }

    public override void Follow(float dt)
    {
        lean = Mathx.Damp(lean, dead ? Vector3.Zero : Mathx.Clamp(-Rig.Velocity * 0.22f, 0.9f), ref leanPace, 0.18f, dt);
        if (dead) burns = Mathf.MoveToward(burns, 0f, dt * 0.8f);
        for (int i = 0; i < candles.Count; i++)
        {
            Candle c = candles[i];
            c.Flame.Visible = burns > 0.01f;
            float beat = Clock.Now * 11f + c.Beat, scale = c.It.Scale * burns;
            Vector3 flicker = new Vector3(Mathf.Sin(beat), 0f, Mathf.Sin(beat * 1.37f)) * 0.07f, at = c.It.TransformPoint(Vector3.Up * c.Wick);
            float tall = 1f + 0.16f * Mathf.Sin(beat * 1.9f);
            c.Flame.GlobalTransform = new Transform3D(new Basis(Mathx.FromTo(Vector3.Up, Vector3.Up + lean + flicker)) * Basis.FromScale(new Vector3(1f, tall, 1f) * Mathf.Max(scale, 0.001f)), at);
            if (i == 0) lamp.GlobalPosition = at + lampAt;
        }
        if (lamp != null) lamp.Dim = burns;
    }

    public override void Die() => dead = true;
}
