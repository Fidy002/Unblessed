using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// Maggots that crawl over the skin from spot to spot, stretching and bunching up as they go.
public sealed class MaggotGrowth : Growth
{
    // The model lies along Y, its head towards -Y and its back towards +Z.
    struct Crawler { public int Last, From, To, Next; public float Along, Speed, Size, Beat; }

    Crawler[] all;
    Swarm swarm;
    bool[] bare;
    Rng way;

    protected override void Grow(ref Rng rng)
    {
        bare = new bool[Map.Skins.Length];
        var hosts = new List<int>();
        for (int i = 0; i < bare.Length; i++)
            if (bare[i] = Map.IsBare(i) && Map.Skins[i].Near.Length > 0) hosts.Add(i);
        all = new Crawler[hosts.Count > 0 ? rng.Range(26, 49) : 0];
        if (all.Length == 0) return;
        swarm = new Swarm(Rig, "Maggot", all.Length);
        // Most come out of one or two places rather than evenly from everywhere.
        int nestA = hosts[rng.Range(0, hosts.Count)], nestB = hosts[rng.Range(0, hosts.Count)];
        way = new Rng(rng.Range(0, int.MaxValue));
        for (int i = 0; i < all.Length; i++)
        {
            int at = i % 4 == 3 ? hosts[rng.Range(0, hosts.Count)] : i % 2 == 0 ? nestA : nestB;
            for (int s = rng.Range(0, 7); s > 0; s--) at = Next(at, at);
            int to = Next(at, at);
            all[i] = new Crawler
            {
                Last = at, From = at, To = to, Next = Next(to, at), Along = rng.Value,
                Speed = rng.Range(0.03f, 0.08f), Size = rng.Range(1.4f, 2.6f), Beat = rng.Range(0f, 10f)
            };
        }
    }

    /// Any bare neighbour, rather not straight back.
    int Next(int at, int came)
    {
        int[] near = Map.Skins[at].Near;
        for (int tries = 0; tries < 8; tries++)
        {
            int pick = near[way.Range(0, near.Length)];
            if (bare[pick] && (pick != came || tries > 4)) return pick;
        }
        return came;
    }

    public override void Follow(float dt)
    {
        if (all.Length == 0) return;
        for (int i = 0; i < all.Length; i++)
        {
            ref Crawler c = ref all[i];
            Map.Place(Map.Skins[c.Last].Spot, out Vector3 l, out _);
            Map.Place(Map.Skins[c.From].Spot, out Vector3 a, out Vector3 na);
            Map.Place(Map.Skins[c.To].Spot, out Vector3 b, out Vector3 nb);
            Map.Place(Map.Skins[c.Next].Spot, out Vector3 n, out _);
            float gap = Mathf.Max(a.DistanceTo(b), 0.01f), t = Mathx.Clamp01(c.Along);

            // A smooth curve through the spots, so they never turn a corner.
            Vector3 ta = (b - l) * 0.5f, tb = (n - a) * 0.5f;
            float t2 = t * t, t3 = t2 * t;
            Vector3 at = (2f * t3 - 3f * t2 + 1f) * a + (t3 - 2f * t2 + t) * ta + (3f * t2 - 2f * t3) * b + (t3 - t2) * tb;
            Vector3 ahead = (6f * t2 - 6f * t) * a + (3f * t2 - 4f * t + 1f) * ta + (6f * t - 6f * t2) * b + (3f * t2 - 2f * t) * tb;
            Vector3 up = Mathx.Arc(na, nb, t);
            if (Mathx.Cross(up, ahead).LengthSquared() < 1e-8f) ahead = Mathx.Cross(up, new Vector3(0.6f, 0.3f, 0.74f));
            // The skin bulges between two spots.
            at += up * (gap * 0.5f * t * (1f - t) * Mathx.Angle(na, nb) * Mathx.Rad);
            float wave = Mathf.Sin(c.Beat), s = c.Size * Rig.Size;
            swarm.Add(at, Mathx.Look(up, -ahead) * Mathx.Turn(Mathf.Sin(c.Beat * 0.5f) * 10f, Mathx.Ahead), new Vector3(1f - 0.1f * wave, 1f + 0.2f * wave, 1f - 0.12f * wave) * s);

            // They push forward only while they stretch.
            c.Beat += dt * c.Speed * 90f;
            c.Along += dt * c.Speed * (1f + 0.9f * Mathf.Cos(c.Beat)) * Rig.Size / gap;
            if (c.Along < 1f) continue;
            c.Along = 0f;
            c.Last = c.From; c.From = c.To; c.To = c.Next; c.Next = Next(c.To, c.From);
        }
        swarm.Show();
    }
}
