using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// All the blood on one hero: on what he wears, his cape, his pelt and his weapon, the clots that stick to him, and now and then a
/// piece of gut. Every burst of blood in the arena flies at everybody near it, on every machine, so all see it on all.
/// It lies in the space of the body at rest and goes along with it. What it looks like is in Art/Shaders/blood.gdshaderinc.
public sealed partial class Drenched : Node3D
{
    const float Shown = 1f / 30f; // seconds between two steps of its fading
    const int AtOnce = 2; // bursts reckoned in one picture

    static readonly List<Drenched> all = new();
    static readonly Shader shader = GD.Load<Shader>("res://Art/Shaders/drenched.gdshader"), carried = GD.Load<Shader>("res://Art/Shaders/drenched_carried.gdshader");

    /// Something with a net of its own.
    sealed class Piece
    {
        public BloodMap Map;
        public BloodCoat Coat;
        public MeshInstance3D Stiff; // null: his body
        public byte[][] Slices;
        public Godot.Collections.Array<Image> Pictures;
        public ImageTexture3D Net;
        public bool Changed;
    }

    readonly Figure figure;
    readonly Cape cape;
    readonly List<Piece> held = new();
    readonly Queue<Gush> coming = new();
    Transform3D[] back, moved;
    Piece body;
    BloodCoat cloth, pelt;
    byte[] clothBytes;
    Image clothPicture;
    ImageTexture clothNet;
    ShaderMaterial capeLook;
    Clots clots;
    Bowel bowel;
    float shownIn;
    bool posed, clean;

    static Texture3D Pattern => GD.Load<Texture3D>("res://Art/Effects/BloodPattern.png");

    public Drenched() { }
    public Drenched(Figure figure, Cape cape)
    {
        Name = "Blood";
        this.figure = figure;
        this.cape = cape;
        Measure();
        AddChild(clots = new Clots());
        AddChild(bowel = new Bowel());
        if (cape == null) return;
        const int points = CapeCloth.Sheet.Points;
        cloth = new BloodCoat(points);
        clothBytes = new byte[points * 2];
        clothPicture = Image.CreateFromData(CapeCloth.Sheet.Wide, CapeCloth.Sheet.High * 2, false, Image.Format.Rg8, clothBytes);
        clothNet = ImageTexture.CreateFromImage(clothPicture);
        cape.MaterialOverride = capeLook = (ShaderMaterial)cape.MaterialOverride.Duplicate();
        capeLook.SetShaderParameter("blood_pattern", Pattern);
        capeLook.SetShaderParameter("blood_cloth", clothNet);
        BloodLook.Now.On(capeLook);
        BloodLook.Now.On(cape.Fur.Look);
        cloth.Looks.Add(capeLook);
        pelt = new BloodCoat(FurFit.Count);
        cape.Fur.Soaked = pelt;
        cape.Fur.Look.SetShaderParameter("blood_pattern", Pattern);
        pelt.Looks.Add(cape.Fur.Look);
        foreach (VisualInstance3D one in new VisualInstance3D[] { cape, cape.Fur }) one.Layers = Dry;
    }

    void Measure()
    {
        back = Array.ConvertAll(figure.Rest, r => r.AffineInverse());
        moved = new Transform3D[back.Length];
        posed = false;
    }

    /// Stains on the ground are only painted on what is in the first layer. He would wear them like a slide show while he walks through.
    const uint Dry = 2;

    public override void _EnterTree() => all.Add(this);
    public override void _ExitTree() => all.Remove(this);

    // ---------- what it lies on ----------

    /// He has something else on, and that is clean. spotless: and stays so, with all he holds.
    public void Dress(MeshInstance3D[] parts, bool spotless = false)
    {
        Measure(); // he may have other bones now, or more of them
        clean = spotless;
        if (spotless)
        {
            Wash();
            body = null;
            foreach (MeshInstance3D part in parts) part.Layers = Dry;
            return;
        }
        body = Make(BloodMap.Of(figure, parts), null);
        foreach (MeshInstance3D part in parts) Coat(part, body);
        clots.Clear();
        bowel.Clear();
    }

    /// So is what he takes into his hands.
    public void Arm(HeldWeapon weapon)
    {
        held.Clear();
        foreach (Node3D whole in new[] { weapon.Body, weapon.Shield })
        {
            if (whole == null) continue;
            foreach (MeshInstance3D part in whole.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>())
            {
                part.Layers = Dry;
                // No blood on strings and links of chains.
                if (clean || part.Mesh is not ArrayMesh || part.Mesh.GetAabb().Size.Length() * part.GlobalTransform.Basis.Scale.X < 0.2f) continue;
                Piece piece = Make(BloodMap.Of(part), part);
                Coat(part, piece);
                held.Add(piece);
            }
        }
    }

    static Piece Make(BloodMap map, MeshInstance3D stiff)
    {
        var piece = new Piece { Map = map, Coat = new BloodCoat(map.Count), Stiff = stiff, Slices = new byte[map.Cells.Z][], Pictures = new() };
        for (int z = 0; z < map.Cells.Z; z++)
        {
            piece.Slices[z] = new byte[map.Cells.X * map.Cells.Y * 2];
            piece.Pictures.Add(Image.CreateFromData(map.Cells.X, map.Cells.Y, false, Image.Format.Rg8, piece.Slices[z]));
        }
        piece.Net = new ImageTexture3D();
        piece.Net.Create(Image.Format.Rg8, map.Cells.X, map.Cells.Y, map.Cells.Z, false, piece.Pictures);
        return piece;
    }

    /// The same look as before, with blood over it.
    static void Coat(MeshInstance3D part, Piece piece)
    {
        part.Layers = Dry;
        for (int s = 0; s < part.Mesh.GetSurfaceCount(); s++)
        {
            var was = part.MaterialOverride as BaseMaterial3D ?? part.Mesh.SurfaceGetMaterial(s) as BaseMaterial3D;
            ShaderMaterial look;
            if (part.MaterialOverride is ShaderMaterial colours)
            {
                // Its colours go along: both have them from carried.gdshaderinc.
                look = (ShaderMaterial)colours.Duplicate();
                look.Shader = carried;
            }
            else if (was == null) continue;
            else
            {
                look = new ShaderMaterial { Shader = shader };
                look.SetShaderParameter("tint", was.AlbedoColor);
                if (was.AlbedoTexture != null) look.SetShaderParameter("colour_map", was.AlbedoTexture);
                if (was is OrmMaterial3D orm) look.SetShaderParameter("orm_map", orm.OrmTexture);
                else look.SetShaderParameter("orm", new Vector3(1f, was.Roughness, was.Metallic));
                if (was.NormalEnabled) look.SetShaderParameter("normal_map", was.NormalTexture);
                look.SetShaderParameter("bump", was.NormalEnabled ? was.NormalScale : 0f);
            }
            look.SetShaderParameter("blood_pattern", Pattern);
            BloodLook.Now.On(look);
            look.SetShaderParameter("blood_cells", piece.Net);
            look.SetShaderParameter("blood_from", piece.Map.From);
            look.SetShaderParameter("blood_room", piece.Map.Room);
            look.SetShaderParameter("blood_metres", piece.Map.Metres);
            look.SetShaderParameter("bends", piece.Stiff == null);
            if (piece.Stiff == null) look.SetShaderParameter("rest_map", BloodMap.Rest(part.Mesh, s));
            part.SetSurfaceOverrideMaterial(s, look);
            piece.Coat.Looks.Add(look);
        }
        part.MaterialOverride = null;
    }

    // ---------- blood ----------

    /// Somewhere blood bursts out of a body. force: see Blood.Burst.
    public static void Splash(Vector3 at, float force)
    {
        foreach (Drenched one in all)
        {
            Vector3 middle = one.figure.Root.Position + Vector3.Up;
            if (one.coming.Count < 8 && middle.DistanceTo(at) < 2.5f + 1.1f * Mathf.Min(force, 5f)) one.coming.Enqueue(new Gush(at, force, middle));
        }
    }

    /// Whether a piece of gut hangs on him already, or the last one still lies there.
    public bool Hangs => bowel.Any;
    /// It comes flying from there and stays on him. seed: the same on every machine, and so is the way it lies.
    public void Hang(BowelPlace place, int seed, Vector3 from)
    {
        if (Hangs || body == null) return;
        Pose();
        bowel.Hang(place, seed, from, figure, body.Map, moved, cape);
    }

    /// Clean again, at once.
    public void Wash()
    {
        coming.Clear();
        body?.Coat.Clear();
        foreach (Piece piece in held) piece.Coat.Clear();
        cloth?.Clear();
        pelt?.Clear();
        clots.Clear();
        bowel.Clear();
    }

    /// Once a picture, after he has moved for the last time. ground: height of the floor.
    public void Step(float dt, float ground)
    {
        posed = false;
        for (int i = 0; i < AtOnce && coming.Count > 0; i++) Take(coming.Dequeue());
        Tell();

        bool show = (shownIn -= dt) <= 0f;
        if (show) shownIn = Shown;
        body?.Coat.Step(dt, show);
        foreach (Piece piece in held) piece.Coat.Step(dt, show);
        cloth?.Step(dt, show);
        pelt?.Step(dt, false); // the pelt is told anew with every picture anyway

        if (clots.Any)
        {
            Pose();
            clots.Step(dt, figure, body.Map, moved, cape, ground);
        }
        if (bowel.Any)
        {
            Pose();
            bowel.Step(dt, figure, body.Map, moved, cape, ground);
        }
    }

    void Pose()
    {
        if (posed) return;
        posed = true;
        for (int i = 0; i < moved.Length; i++) moved[i] = figure.Joints[i].World * back[i];
    }

    void Take(in Gush gush)
    {
        if (body == null) return;
        Pose();
        BloodMap map = body.Map;
        // Clots stick where most of it lands, but not all in one place: each place draws, and those with the best draws get one.
        int clotted = Mathf.Min(Mathf.FloorToInt(0.8f + gush.Force * 4f + Chance.Value), spots.Length);
        Array.Clear(draws);
        for (int i = 0; i < map.Count; i++)
        {
            float gain = gush.On(map.Place(i, moved), map.Turned(i, moved));
            body.Coat.Add(i, gain);
            if (gain < 0.08f) continue;
            float drawn = Mathf.Pow(Chance.Value, 0.2f / gain);
            int spot = i;
            for (int k = 0; k < clotted; k++) if (drawn > draws[k]) (draws[k], spots[k], drawn, spot) = (drawn, spot, draws[k], spots[k]);
        }
        for (int k = 0; k < clotted; k++) if (draws[k] > 0f) clots.Stick(spots[k], map, moved, cape);
        body.Changed = true;

        foreach (Piece piece in held)
        {
            if (!IsInstanceValid(piece.Stiff) || !piece.Stiff.IsVisibleInTree()) continue;
            Transform3D at = piece.Stiff.GlobalTransform;
            Basis turned = at.Basis.Orthonormalized();
            // It has been in the wound: more of it than anything else.
            for (int i = 0; i < piece.Map.Count; i++) piece.Coat.Add(i, gush.On(at * piece.Map.At[i], turned * piece.Map.Way[i]) * 1.4f);
            piece.Changed = true;
        }

        if (cape == null || !cape.Visible) return;
        Vector3 from = cape.GlobalPosition;
        Vector3[] points = cape.Cloth.Points, ways = cape.Cloth.Normals;
        for (int i = 0; i < points.Length; i++) cloth.Add(i, gush.On(from + points[i], ways[i]) * (i < CapeCloth.Sheet.Side ? 1f : 0.35f)); // his body is before the inner side
        Vector3[] skin = cape.Fur.Places, up = cape.Fur.Normals;
        for (int i = 0; i < skin.Length; i++) pelt.Add(i, gush.On(from + skin[i], up[i]));
        clothChanged = true;
    }

    bool clothChanged;
    readonly float[] draws = new float[9];
    readonly int[] spots = new int[9];

    /// Whatever has changed goes to the shaders.
    void Tell()
    {
        if (body is { Changed: true }) Tell(body);
        foreach (Piece piece in held) if (piece.Changed) Tell(piece);
        if (!clothChanged) return;
        clothChanged = false;
        for (int i = 0; i < CapeCloth.Sheet.Points; i++) cloth.Tell(i, clothBytes, i * 2);
        clothPicture.SetData(CapeCloth.Sheet.Wide, CapeCloth.Sheet.High * 2, false, Image.Format.Rg8, clothBytes);
        clothNet.Update(clothPicture);
        cloth.Told();
        pelt.Told();
    }

    static void Tell(Piece piece)
    {
        piece.Changed = false;
        BloodMap map = piece.Map;
        int layer = map.Cells.X * map.Cells.Y;
        void Put(int cell, int of) => piece.Coat.Tell(of, piece.Slices[cell / layer], cell % layer * 2);
        for (int i = 0; i < map.Count; i++) Put(map.Own[i], i);
        foreach ((int cell, int of) in map.Beside) Put(cell, of);
        for (int z = 0; z < map.Cells.Z; z++) piece.Pictures[z].SetData(map.Cells.X, map.Cells.Y, false, Image.Format.Rg8, piece.Slices[z]);
        piece.Net.Update(piece.Pictures);
        piece.Coat.Told();
    }
}
