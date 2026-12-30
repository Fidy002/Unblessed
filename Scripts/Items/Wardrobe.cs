using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Unblessed;

/// What a piece sounds like when he moves. A piece can be made of several.
[Flags] public enum Stuff { None = 0, Cloth = 1, Leather = 2, Chain = 4, Plate = 8 }

/// Everything a hero can wear or hold, and which of it he has on.
/// A new piece needs a mesh called slot + number (_R and _L for a pair) in Hero.glb, a material of that name in Art/Hero/Materials,
/// and a line in the list below. A new texture for a piece needs its material, <piece>~<name>, and a line.
/// Weapons need no line: every file in Data/Weapons is one. A class needs a folder in Art/Classes, see README, and a line in classes.
public sealed class Wardrobe
{
    /// A piece there is, whether found or not. A left and a right one are one piece.
    public sealed record Part(Slot Slot, string Title, string Mesh, string Cloth, Stuff Sounds, bool Earned, bool Rare = false)
    {
        public WeaponType Weapon { get; init; }
        /// Only in admin mode: it is never found.
        public bool Secret { get; init; }
        /// Of another figure: how it is built, a file in Data/Statures. "": like the hero.
        public string Build { get; init; } = "";
        /// A whole body with a folder of its own, brought only when somebody wears it.
        public bool Whole { get; init; }
    }

    const string Materials = "res://Art/Hero/Materials/", Weapons = "res://Data/Weapons/", Classes = "res://Art/Classes/";
    const string GodotHead = "Hood99", Mannequin = "Figure01", Jointed = "Jointed";
    const int Nothing = 255; // in a look: this slot is empty

    // ---------- all there is ----------

    /// The titles are in the saved games: do not rename them. What comes first in a slot is what everybody starts in; everything else has
    /// to be found, unless it says otherwise. A slot where nothing is given stays bare until something is found for it.
    static readonly (string Piece, string Title, Stuff Sounds)[] pieces =
    {
        ("Head00", "Sackcloth", Stuff.Cloth), ("Head01", "Oak", 0), ("Head02", "Porcelain", 0), ("Head03", "Bone", 0), ("Head04", "Leather", Stuff.Leather), ("Head05", "Linen", Stuff.Cloth),
        ("Head06", "Bronze", Stuff.Plate), ("Head07", "Slate", 0), ("Head08", "Horn", 0), ("Head09", "Wicker", 0), ("Head10", "Wax", 0), ("Head11", "Iron", Stuff.Plate),
        ("Hood00", "Sackcloth hood", Stuff.Cloth), ("Hood01", "Hood", Stuff.Cloth),
        ("Neck00", "Rag scarf", Stuff.Cloth), ("Neck01", "Scarf", Stuff.Cloth),
        ("Chest00", "Ragged shirt", Stuff.Cloth), ("Chest01", "Patched plate", Stuff.Plate | Stuff.Leather), ("Chest02", "Scout's gambeson", Stuff.Cloth | Stuff.Leather), ("Chest03", "Layered plate", Stuff.Plate | Stuff.Chain),
        ("Shoulders01", "Single pauldron", Stuff.Plate), ("Shoulders03", "Heavy pauldrons", Stuff.Plate),
        ("Arms00", "Ragged sleeves", Stuff.Cloth), ("Arms01", "Patched sleeves", Stuff.Leather), ("Arms02", "Scout's sleeves", Stuff.Cloth | Stuff.Plate), ("Arms03", "Plated arms", Stuff.Plate),
        ("Hips04", "Surcoat", Stuff.Cloth), ("Hips00", "Ragged trousers", Stuff.Cloth), ("Hips01", "Split skirt", Stuff.Cloth | Stuff.Leather), ("Hips02", "Long coat", Stuff.Cloth | Stuff.Leather), ("Hips03", "Hip plates", Stuff.Leather | Stuff.Plate),
        ("Legs00", "Foot rags", Stuff.Cloth), ("Legs01", "Greaves", Stuff.Cloth | Stuff.Plate), ("Legs02", "Wrapped legs", Stuff.Cloth), ("Legs03", "Plated boots", Stuff.Plate)
    };

    /// The same pieces in other textures. To the player each is a piece of its own. Rare: found less often, with stronger boons.
    static readonly (string Cloth, string Title, bool Rare)[] variants =
    {
        ("Chest00~Charred", "Charred shirt", false), ("Chest00~Bloodsoaked", "Bloodsoaked shirt", false), ("Chest00~Embroidered", "Embroidered shirt", true),
        ("Chest01~Rusted", "Rusted plate", false), ("Chest01~Gilded", "Gilded plate", true),
        ("Chest02~Overgrown", "Overgrown gambeson", false), ("Chest02~Embroidered", "Embroidered gambeson", true),
        ("Hood00~Charred", "Charred sackcloth", false), ("Hood00~Overgrown", "Overgrown sackcloth", false), ("Hood00~Embroidered", "Embroidered sackcloth", true),
        ("Hood01~Embroidered", "Embroidered hood", true),
        ("Neck00~Bloodsoaked", "Bloodsoaked rags", false), ("Neck00~Overgrown", "Overgrown rags", false), ("Neck01~Bloodsoaked", "Bloodsoaked scarf", false),
        ("Hips00~Overgrown", "Overgrown trousers", false), ("Hips00~Bloodsoaked", "Bloodsoaked trousers", false),
        ("Arms00~Charred", "Charred sleeves", false), ("Arms00~Bloodsoaked", "Bloodsoaked sleeves", false),
        ("Legs00~Charred", "Charred foot rags", false), ("Legs00~Overgrown", "Overgrown foot rags", false), ("Legs01~Rusted", "Rusted greaves", false),
        ("Shoulders03~Rusted", "Rusted pauldrons", false), ("Shoulders03~Gilded", "Gilded pauldrons", true),
        ("Head00~Bloodsoaked", "Bloodsoaked sackcloth", false),
        ("Head11~Rusted", "Rusted iron", false), ("Head11~Gilded", "Gilded iron", true)
    };

    /// The jointed doll once more for each class, in its stature. New ones at the end.
    static readonly string[] dolls = { "Greed", "Wrath", "Envy", "Pride", "Gluttony", "Lust", "Sloth" };
    /// The bodies of the classes, by the names of their folders. What they have on is part of them.
    static readonly (string Title, Stuff Sounds)[] classes = { ("Greed", Stuff.Cloth | Stuff.Leather | Stuff.Chain) };

    static Part[] parts;
    /// In the same order on every machine: a look counts them.
    public static IReadOnlyList<Part> Parts => parts ??= All().ToArray();

    static IEnumerable<Part> All()
    {
        var begun = new HashSet<Slot>();
        foreach ((string piece, string title, Stuff sounds) in pieces)
        {
            Slot slot = Enum.Parse<Slot>(piece.TrimEnd("0123456789".ToCharArray()));
            yield return new Part(slot, title, piece, piece, sounds, !begun.Add(slot) || slot == Slot.Shoulders);
            foreach ((string cloth, string its, bool rare) in variants)
                if (cloth.StartsWith(piece + "~")) yield return new Part(slot, its, piece, cloth, sounds, true, rare);
        }
        yield return new Part(Slot.Hood, "Godot head", GodotHead, GodotHead, 0, true) { Secret = true };
        // Whole bodies, worn instead of all pieces and the cloak.
        yield return new Part(Slot.Figure, "Mannequin", Mannequin, Mannequin, 0, true) { Secret = true };
        foreach ((string title, Stuff sounds) in classes) yield return new Part(Slot.Figure, title, title, "", sounds, true) { Secret = true, Whole = true };
        foreach (string build in dolls) yield return new Part(Slot.Figure, $"Mannequin {build}", Jointed + build, Mannequin, 0, true) { Secret = true, Build = build };
        yield return new Part(Slot.Cape, "Cloak", "", "", Stuff.Cloth, false);
        // The one he starts with first.
        var start = GD.Load<PlayerClass>("res://Data/Classes/Wanderer.tres").Weapon;
        yield return new Part(Slot.Weapon, start.Title, "", "", 0, false) { Weapon = start };
        foreach (string file in ResourceLoader.ListDirectory(Weapons).Order(StringComparer.Ordinal))
            if (GD.Load(Weapons + file) is WeaponType weapon && weapon != start) yield return new Part(Slot.Weapon, weapon.Title, "", "", 0, true) { Weapon = weapon };
    }

    /// Under everything else there is nothing: without it he would have a hole. The heads are open at the back, so a hood belongs to it.
    public static bool MayBeBare(Slot slot) => slot is Slot.Neck or Slot.Shoulders or Slot.Cape or Slot.Figure;

    // ---------- looks ----------

    static List<Part> Of(Slot slot) => Parts.Where(p => p.Slot == slot).ToList();

    /// What he looks like with this on.
    public static Look Dress(IEnumerable<Item> worn)
    {
        var look = new Look();
        foreach (Slot slot in Enum.GetValues<Slot>()) if (MayBeBare(slot)) look[slot] = Nothing;
        foreach (Item item in worn)
        {
            int at = Of(item.Slot).FindIndex(p => p.Title == item.Title);
            if (at >= 0) look[item.Slot] = at + 1; // otherwise it is from another version of the game
        }
        return look;
    }

    /// These pieces, by the names of their materials, for whoever does not dress himself. What is not named he does not wear.
    public static Look Of(params string[] cloths)
    {
        var look = new Look();
        foreach (Slot slot in Enum.GetValues<Slot>()) if (slot != Slot.Weapon) look[slot] = Nothing;
        foreach (string cloth in cloths)
            if (Parts.FirstOrDefault(p => p.Cloth == cloth && cloth != "") is { } part) look[part.Slot] = Of(part.Slot).IndexOf(part) + 1;
        return look;
    }

    /// The part in this slot. Null: nothing.
    static Part In(in Look look, Slot slot)
    {
        int at = look[slot];
        if (at == Nothing) return null;
        List<Part> there = Of(slot);
        if (at > 0 && at <= there.Count) return there[at - 1];
        return there.Find(p => !p.Earned) ?? (MayBeBare(slot) ? null : there.FirstOrDefault());
    }

    /// Everything he has on with this look. Another figure wears nothing, and only holds his weapon.
    public static IEnumerable<Part> Worn(Look look)
    {
        IEnumerable<Part> all = Enum.GetValues<Slot>().Select(slot => In(look, slot)).Where(p => p != null);
        return HasFigure(look) ? all.Where(p => p.Slot is Slot.Figure or Slot.Weapon) : all;
    }

    /// He is seen in another body.
    public static bool HasFigure(Look look) => In(look, Slot.Figure) != null;

    /// How he is built with this look. Null: like the hero.
    public static Stature StatureOf(Look look) => Stature.Called(In(look, Slot.Figure)?.Build ?? "");
    /// And no blood stays on that one: it is there to see how it moves.
    public static bool Spotless(Look look) => In(look, Slot.Figure) is { Cloth: Mannequin };

    public static WeaponType WeaponOf(Look look) => In(look, Slot.Weapon)?.Weapon;

    // ---------- on one body ----------

    readonly Figure figure;
    MeshInstance3D[] meshes;
    readonly HashSet<string> brought = new(); // the classes that hang on this body
    readonly Dictionary<string, Material> loaded = new(); // stays in memory only as long as somebody may wear it

    /// What swings on the class he has on. Null: none.
    public Hangings Hangs { get; private set; }

    public Wardrobe(Figure figure, IEnumerable<MeshInstance3D> body) => (this.figure, meshes) = (figure, body.ToArray());

    /// Joints called hold_<what> are where something of his own hangs or is held.
    const string Hold = "hold_";

    /// Hangs a class on the skeleton, with all the joints that skirts and scarves need besides.
    void BringClass(string name)
    {
        if (!brought.Add(name)) return;
        Node model = GD.Load<PackedScene>($"{Classes}{name}/{name}.glb").Instantiate();
        var bones = (Skeleton3D)model.FindChildren("*", "Skeleton3D", true, false)[0];
        figure.Grow(Enumerable.Range(0, bones.GetBoneCount()).Where(i => bones.GetBoneParent(i) >= 0 && (Hangings.Is(bones.GetBoneName(i)) || bones.GetBoneName(i).ToString().StartsWith(Hold)))
            .Select(i => (bones.GetBoneName(i).ToString(), bones.GetBoneName(bones.GetBoneParent(i)).ToString(), bones.GetBoneRest(i))));
        foreach (MeshInstance3D made in model.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>())
        {
            var mesh = new MeshInstance3D { Name = made.Name, Mesh = made.Mesh, Skin = made.Skin, Skeleton = "..", Visible = false, ExtraCullMargin = 2f };
            figure.Skeleton.AddChild(mesh);
            meshes = meshes.Append(mesh).ToArray();
        }
        model.Free();
    }

    /// Each mesh of a class has a material of its own, of the same name.
    Material Skin(Part part, MeshInstance3D mesh) => part.Whole ? GD.Load<Material>($"{Classes}{part.Mesh}/{mesh.Name}.tres") : Woven(part.Cloth);

    /// The Godot head is not in Hero.glb but in a file of its own, made on him as he stands at rest. It hangs on his skull.
    public static void Bring(Figure figure)
    {
        Node model = GD.Load<PackedScene>("res://Art/Training/GodotHead.glb").Instantiate();
        var skin = new Skin();
        skin.AddNamedBind(figure[Bone.Head].Name, figure.Rest[figure.IndexOf(Bone.Head)].AffineInverse());
        Mesh mesh = ((MeshInstance3D)model.FindChildren("*", "MeshInstance3D", true, false)[0]).Mesh;
        figure.Skeleton.AddChild(new MeshInstance3D { Name = GodotHead, Mesh = mesh, Skin = skin, Skeleton = "..", Visible = false });
        model.Free();
    }

    /// A whole body is read the first time somebody wants to be it. It is made on his bones, or on those of its stature, see
    /// Tools/build_mannequin.py: only its mesh is needed.
    void Fetch(string body)
    {
        if (figure.Skeleton.HasNode(body)) return;
        MeshInstance3D mesh = Doll(body == Mannequin ? "Mannequin" : body[Jointed.Length..]);
        mesh.Name = body;
        mesh.Visible = false;
        mesh.ExtraCullMargin = 2f;
        figure.Skeleton.AddChild(mesh);
        meshes = meshes.Append(mesh).ToArray();
    }

    /// The jointed doll, to be hung under a skeleton.
    public static MeshInstance3D Doll(string name)
    {
        Node model = GD.Load<PackedScene>($"res://Art/Mannequin/{name}.glb").Instantiate();
        var body = (MeshInstance3D)model.FindChildren("*", "MeshInstance3D", true, false)[0];
        var mesh = new MeshInstance3D { Mesh = body.Mesh, Skin = body.Skin, Skeleton = "..", MaterialOverride = Cloth(Mannequin) };
        model.Free();
        return mesh;
    }

    static string PieceOf(Node mesh) => mesh.Name.ToString().Split('_')[0];

    public static Material Cloth(string name) => GD.Load<Material>(Materials + name + ".tres");
    /// Has it read on the side, for whoever is going to need it in a moment.
    public static void Fetch(Item item)
    {
        if (Parts.FirstOrDefault(p => p.Slot == item.Slot && p.Title == item.Title) is { Cloth: not "" } part) ResourceLoader.LoadThreadedRequest(Materials + part.Cloth + ".tres");
    }
    Material Woven(string name) => loaded.TryGetValue(name, out Material known) ? known : loaded[name] = Cloth(name);

    /// Puts it on him. True if other meshes are to be seen than before, not only other textures.
    public bool Wear(Look look)
    {
        var on = Worn(look).Where(p => p.Mesh != "").ToDictionary(p => p.Mesh);
        if (In(look, Slot.Figure) is { Cloth: Mannequin } doll) Fetch(doll.Mesh);
        Part whole = on.Values.FirstOrDefault(p => p.Whole);
        if (whole != null) BringClass(whole.Mesh);
        if (Hangs?.Of != whole?.Mesh) Hangs = whole == null ? null : new Hangings(whole.Mesh, figure);
        bool changed = false, other = HasFigure(look), masked = on.ContainsKey(GodotHead); // no other face looks out of it
        foreach (MeshInstance3D mesh in meshes)
        {
            string piece = PieceOf(mesh);
            if (piece == "Under")
            {
                changed |= mesh.Visible == other;
                mesh.Visible = !other;
                continue;
            }
            bool shown = on.TryGetValue(piece, out Part part) && !(masked && part.Slot == Slot.Head);
            changed |= mesh.Visible != shown;
            mesh.Visible = shown;
            mesh.MaterialOverride = shown ? Skin(part, mesh) : null;
        }
        return changed;
    }

    /// What can be seen of him, and one name for all of it together.
    public MeshInstance3D[] Seen => meshes.Where(m => m.Visible).ToArray();
    public string Outline => string.Join(" ", Seen.Select(m => m.Name.ToString()));

    /// Only this one part of him, for a picture of it. Returns its meshes.
    public MeshInstance3D[] ShowOnly(Part part)
    {
        if (part is { Slot: Slot.Figure, Cloth: Mannequin }) Fetch(part.Mesh);
        if (part is { Whole: true }) BringClass(part.Mesh);
        foreach (MeshInstance3D mesh in meshes)
        {
            mesh.Visible = part != null && part.Mesh != "" && PieceOf(mesh) == part.Mesh;
            if (mesh.Visible) mesh.MaterialOverride = Skin(part, mesh);
        }
        return Seen;
    }
}
