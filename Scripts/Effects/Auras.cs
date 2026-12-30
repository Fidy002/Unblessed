using Godot;

namespace Unblessed;

/// What the elements look like on blades and bodies: flames, spores, rays, cold mist, drops.
/// One of these serves everybody; who wears what is up to each Aura.
public static class Auras
{
    sealed class Kit { public Motes Flame, Mote, Ray, Mist, Drop; }
    static readonly Kit[] kits = new Kit[Elements.Count];

    static Kit Of(Element e)
    {
        Kit kit = kits[(int)e];
        if (kit != null && GodotObject.IsInstanceValid(kit.Mote)) return kit;
        Shine shine = Elements.Of(e);
        Color core = Whole(shine.Core), rim = Whole(shine.Rim), mixed = core.Lerp(rim, 0.5f);
        Motes Glowing(string picture, int most, Color from, Color to, float strength, float alpha)
        {
            var made = Stage.Add(new Motes(most, true, Stage.Texture<Texture2D>(picture)) { Tint = new Color(1f, 1f, 1f, alpha) });
            made.Look.SetShaderParameter("tint", from);
            made.Look.SetShaderParameter("cools", new Vector3(to.R / Mathf.Max(from.R, 0.05f), to.G / Mathf.Max(from.G, 0.05f), to.B / Mathf.Max(from.B, 0.05f)));
            made.Look.SetShaderParameter("strength", strength);
            return made;
        }
        Motes Dull(string picture, int most, Color tint, float alpha)
        {
            var made = Stage.Add(new Motes(most, false, Stage.Texture<Texture2D>(picture)) { Tint = new Color(1f, 1f, 1f, alpha) });
            made.Look.SetShaderParameter("tint", tint);
            return made;
        }
        kit = kits[(int)e] = new Kit
        {
            Flame = Glowing("Mist", 700, mixed, rim, 2.2f, e == Element.Light ? 0.16f : 0.55f),
            Mote = Glowing("Spark", 700, core, mixed, 3f, 1f),
            Ray = Glowing("Spark", 400, core, core, 3f, 1f),
            Mist = Dull("Mist", 300, e == Element.Frost ? core : rim * 0.45f, 0.24f),
            Drop = Dull("BloodDrop", 400, rim * 0.6f, 1f)
        };
        kit.Flame.Gravity = -0.5f;
        kit.Flame.Grows = 0.3f;
        kit.Mote.Drag = 0.7f;
        kit.Ray.Streak = 0.1f;
        kit.Mist.Grows = 1.8f;
        kit.Drop.Gravity = 9.8f;
        kit.Drop.Streak = 0.03f;
        kit.Drop.Look.SetShaderParameter("soft", 0.02f);
        return kit;
    }

    /// The same hue, as bright as a plain colour can be.
    static Color Whole(Color c)
    {
        float most = Mathf.Max(c.R, Mathf.Max(c.G, c.B));
        return new Color(c.R / most, c.G / most, c.B / most);
    }

    /// The colour of a lamp that burns with it.
    public static Color Lamp(Element e) => Whole(Elements.Of(e).Rim);

    /// One breath of it. away: from the body. size: 1 for a man's arm or blade.
    public static void Breathe(Element e, Vector3 at, Vector3 away, float size)
    {
        if (e >= Element.None) return;
        Kit k = Of(e);
        float dice = Chance.Value;
        switch (e)
        {
            case Element.Fire:
                k.Flame.Throw(at, away * 0.15f + Vector3.Up * Chance.Range(0.6f, 1.5f), Chance.Range(0.12f, 0.27f) * size, Chance.Range(0.3f, 0.6f));
                if (dice < 0.18f) k.Mote.Throw(at, away * 0.5f + Vector3.Up * Chance.Range(1f, 2.4f), Chance.Range(0.012f, 0.026f), Chance.Range(0.5f, 1.1f));
                break;
            case Element.Thorn: // spores, that take their time
                k.Mote.Throw(at + away * 0.04f, away * 0.22f + Chance.InSphere() * 0.25f, Chance.Range(0.018f, 0.04f) * size, Chance.Range(0.9f, 1.8f));
                if (dice < 0.12f) k.Mist.Throw(at, away * 0.1f + Vector3.Up * 0.1f, Chance.Range(0.2f, 0.4f) * size, Chance.Range(0.7f, 1.3f));
                break;
            case Element.Light: // straight up, every one of them
                k.Ray.Throw(at, Vector3.Up * Chance.Range(0.9f, 2.6f), Chance.Range(0.014f, 0.03f) * size, Chance.Range(0.35f, 0.8f));
                if (dice < 0.1f) k.Flame.Throw(at, Vector3.Up * 0.2f, Chance.Range(0.3f, 0.55f) * size, 0.3f);
                break;
            case Element.Frost: // cold air sinks
                if (dice < 0.4f) k.Mist.Throw(at, away * 0.18f + Vector3.Down * Chance.Range(0.15f, 0.45f), Chance.Range(0.22f, 0.45f) * size, Chance.Range(0.7f, 1.3f));
                else k.Mote.Throw(at, away * 0.15f + Vector3.Down * Chance.Range(0.05f, 0.35f), Chance.Range(0.01f, 0.024f), Chance.Range(0.5f, 1.2f));
                break;
            default:
                k.Drop.Throw(at, away * 0.25f, Chance.Range(0.016f, 0.034f) * Mathf.Sqrt(size), 0.8f);
                if (dice < 0.12f) k.Mist.Throw(at, Vector3.Down * 0.15f, Chance.Range(0.16f, 0.32f) * size, 0.6f);
                break;
        }
    }

    /// It goes into flesh, or takes hold of it. force: 0.4 for a light blow, 1.5 for the moment it takes hold.
    public static void Burst(Element e, Vector3 at, Vector3 way, float force)
    {
        if (e >= Element.None) return;
        for (int i = Mathf.RoundToInt(26f * force); i > 0; i--)
        {
            Vector3 away = (Chance.OnSphere() + way * 0.8f).Normalized();
            Breathe(e, at + away * Chance.Range(0f, 0.22f * force), away * (Chance.Range(1.5f, 7f) * Mathf.Sqrt(force)), 1f + 0.5f * force);
        }
    }

    // ---------- what grows on bodies ----------

    static ArrayMesh coil, shard;
    public static Mesh Coil => coil ??= MakeCoil();
    public static Mesh Shard => shard ??= MakeShard();

    static StandardMaterial3D Solid(Color colour, float rough, Color glow) => new()
    {
        AlbedoColor = colour, Roughness = rough, EmissionEnabled = true, Emission = glow, CullMode = BaseMaterial3D.CullModeEnum.Disabled
    };

    /// Two and a half turns around a limb of radius 1 and height 1, thinner towards the end.
    static ArrayMesh MakeCoil()
    {
        const int steps = 44, sides = 5;
        var points = new Vector3[(steps + 1) * sides];
        var normals = new Vector3[points.Length];
        var corners = new int[steps * sides * 6];
        int n = 0;
        for (int s = 0; s <= steps; s++)
        {
            float t = s / (float)steps, angle = t * 2.5f * Mathf.Tau, thick = Mathf.Lerp(0.24f, 0.05f, t), bend = 1f + 0.12f * Mathf.Sin(angle * 2.3f);
            var way = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            for (int k = 0; k < sides; k++)
            {
                float round = k * Mathf.Tau / sides;
                // Limbs are far longer than thick: flat in this space, round on the limb.
                points[s * sides + k] = way * (bend + Mathf.Cos(round) * thick) + Vector3.Up * (t + Mathf.Sin(round) * thick * 0.22f);
                normals[s * sides + k] = way * Mathf.Cos(round) + Vector3.Up * Mathf.Sin(round);
                if (s == steps) continue;
                int a = s * sides + k, b = s * sides + (k + 1) % sides, c = a + sides, d = b + sides;
                foreach (int corner in new[] { a, b, c, b, d, c }) corners[n++] = corner;
            }
        }
        return Made(points, normals, corners, Solid(new Color(0.14f, 0.11f, 0.06f), 0.8f, new Color(0.05f, 0.1f, 0.01f)));
    }

    /// Six flat sides and a point.
    static ArrayMesh MakeShard()
    {
        const int sides = 6;
        var points = new Vector3[sides * 3];
        var normals = new Vector3[points.Length];
        var corners = new int[points.Length];
        for (int k = 0; k < sides; k++)
        {
            points[k * 3] = Mathx.Way(k * 60f) * 0.5f;
            points[k * 3 + 1] = Mathx.Way(k * 60f + 60f) * 0.5f;
            points[k * 3 + 2] = Vector3.Up;
            for (int i = 0; i < 3; i++) { corners[k * 3 + i] = k * 3 + i; normals[k * 3 + i] = (Mathx.Way(k * 60f + 30f) + Vector3.Up * 0.4f).Normalized(); }
        }
        return Made(points, normals, corners, Solid(new Color(0.5f, 0.72f, 0.92f), 0.1f, new Color(0.05f, 0.16f, 0.32f)));
    }

    static ArrayMesh Made(Vector3[] points, Vector3[] normals, int[] corners, Material look)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = points;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.Index] = corners;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        mesh.SurfaceSetMaterial(0, look);
        return mesh;
    }
}
