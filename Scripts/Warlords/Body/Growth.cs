using System;
using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// Something that can grow on or hang from any warlord. To add a new one, put it into All with how often and on whom it appears.
public abstract class Growth
{
    readonly struct Sort
    {
        public readonly float Chance;
        public readonly Kind[] Never;
        public readonly Func<Growth> Make;
        public Sort(float chance, Func<Growth> make, params Kind[] never) { Chance = chance; Make = make; Never = never; }
    }

    // The same order on every machine. With a chance of 0 it is switched off.
    static readonly Sort[] All =
    {
        new(0.4f, () => new CandleGrowth(), Kind.Wax),
        new(0.3f, () => new ChainGrowth(new[] { "WristL", "WristR", "AnkleL", "AnkleR", "Neck" }, (1, 3), (1, 1), (0.35f, 0.8f), 1.35f)), // shackles
        new(0.35f, () => new ChainGrowth(new[] { "SlingL", "SlingR" }, (1, 2), (1, 2), (0.5f, 1f), 1.7f)), // slung around the trunk
        new(0f, () => new MaggotGrowth()), // off until there is a good model for Maggot.glb; they came with 0.35
        new(0.7f, () => new SkinCoat()),
        new(0f, () => new SpareArmGrowth(), Kind.Veil) // off, they do not suit the bodies; they came with 0.3
    };

    protected FiendRig Rig { get; private set; }
    protected BodyMap Map { get; private set; }

    /// Called once, while the body still stands in its rest pose. Everything random must come from rng.
    public void Attach(FiendRig rig, BodyMap map, ref Rng rng)
    {
        Rig = rig;
        Map = map;
        Grow(ref rng);
    }

    protected abstract void Grow(ref Rng rng);
    /// After the body has moved.
    public virtual void Follow(float dt) { }
    public virtual void Die() { }
    /// Its bearer is taken away.
    public virtual void Gone() { }
    /// Arms that fall for themselves once it is dead.
    public virtual IEnumerable<SpareLimb> Limbs => Array.Empty<SpareLimb>();

    /// What this warlord gets. The same on every machine, because it depends on nothing but the seed.
    public static List<Growth> Draw(Kind kind, ref Rng rng)
    {
        var allowed = new List<Sort>();
        var drawn = new List<Sort>();
        foreach (Sort sort in All)
        {
            bool lucky = rng.Chance(sort.Chance);
            if (sort.Chance <= 0f || Array.IndexOf(sort.Never, kind) >= 0) continue;
            allowed.Add(sort);
            if (lucky) drawn.Add(sort);
        }
        // Nobody comes quite bare, and nobody disappears under it all.
        if (drawn.Count == 0) drawn.Add(allowed[rng.Range(0, allowed.Count)]);
        while (drawn.Count > 3) drawn.RemoveAt(rng.Range(0, drawn.Count));
        return drawn.ConvertAll(s => s.Make());
    }

    protected static PackedScene Model(string name) => GD.Load<PackedScene>("res://Art/Growths/Models/" + name + ".glb");

    /// Many of the same, each told anew with every picture where it is.
    protected sealed class Swarm
    {
        readonly MultiMesh all;
        readonly float[] told;
        int count;

        public Swarm(FiendRig rig, string model, int most)
        {
            Node scene = Model(model).Instantiate();
            var one = (MeshInstance3D)scene.FindChildren("*", "MeshInstance3D", true, false)[0];
            all = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = one.Mesh, InstanceCount = most };
            told = new float[most * 12];
            scene.Free();
            var shown = new MultiMeshInstance3D { Multimesh = all, TopLevel = true, CustomAabb = new Aabb(Vector3.One * -500f, Vector3.One * 1000f) };
            rig.AddChild(shown);
            shown.GlobalTransform = Transform3D.Identity;
        }

        public void Add(Vector3 at, Quaternion turn, Vector3 scale)
        {
            var b = new Basis(turn.Normalized());
            Vector3 x = b.X * scale.X, y = b.Y * scale.Y, z = b.Z * scale.Z;
            Span<float> t = told.AsSpan(count++ * 12, 12);
            t[0] = x.X; t[1] = y.X; t[2] = z.X; t[3] = at.X;
            t[4] = x.Y; t[5] = y.Y; t[6] = z.Y; t[7] = at.Y;
            t[8] = x.Z; t[9] = y.Z; t[10] = z.Z; t[11] = at.Z;
        }

        public void Show()
        {
            count = 0;
            RenderingServer.MultimeshSetBuffer(all.GetRid(), told);
        }
    }
}
