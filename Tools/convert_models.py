# Turns the Unity project's FBX models into .glb. Run by Blender:
#   blender -b --factory-startup -P Tools/convert_models.py -- <unity Assets> <this project> [part of a name, or several whole ones with commas]
# Godot's X is the mirrored X of Unity, up is Y and +Z is ahead in both, which is exactly what glTF makes of the files.
import bpy, sys, os, json
from mathutils import Vector

unity, here, *only = sys.argv[sys.argv.index('--') + 1:]
only = only[0] if only else ''
ROOM = 7.41 / 3  # metres until the masonry repeats

LARGE = {'Column', 'ColumnBrokenA', 'ColumnBrokenB', 'ColumnDrum', 'Crown', 'Gate', 'Kerb', 'Mud', 'Paving', 'Pedestal', 'Tower', 'WallA', 'WallB', 'WallRuinA', 'WallRuinB', 'WallRuinC'}
HAS_LARGE = {'FortTrim', 'FortWall', 'Lip', 'Masonry', 'Mud', 'Paving'}
report = {}


def clear():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def load(path):
    clear()
    bpy.ops.import_scene.fbx(filepath=path)
    return [o for o in bpy.data.objects if o.type == 'MESH']


def apply(o):
    m = o.matrix_world.copy()
    o.parent = None
    o.data.transform(m)
    o.matrix_world.identity()
    if m.determinant() < 0:
        o.data.flip_normals()


def godot(v):
    return (v.x, v.z, -v.y)


def lay(mesh):
    """The walls get masonry in the size of real blocks, laid on from the front, the side or above."""
    uv = mesh.uv_layers[0].data
    for p in mesh.polygons:
        m = mesh.materials[p.material_index]
        if not m or not m.name.startswith('FortWall'):
            continue
        n = [abs(x) for x in godot(p.normal)]
        for l in p.loop_indices:
            x, y, z = godot(mesh.vertices[mesh.loops[l].vertex_index].co)
            x = -x  # as Unity saw it
            at = (x, z) if n[1] > n[0] and n[1] > n[2] else (z, y) if n[0] > n[2] else (x, y)
            uv[l].uv = (at[0] / ROOM, at[1] / ROOM)


def hull(points):
    """The outermost points in 64 directions: enough for something to stand in the way."""
    import math
    out = {}
    for i in range(64):
        y = 1 - 2 * (i + .5) / 64
        r, a = math.sqrt(1 - y * y), i * 2.399963
        d = (r * math.cos(a), y, r * math.sin(a))
        p = max(points, key=lambda q: q[0] * d[0] + q[1] * d[1] + q[2] * d[2])
        out[tuple(round(c, 3) for c in p)] = 1
    return [list(p) for p in out]


def save(path, **more):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.export_scene.gltf(filepath=path, export_format='GLB', export_image_format='NONE', export_yup=True, export_animations=False, export_apply=False, export_tangents=False, export_attributes=False, **more)


def note(name, meshes):
    pts = [godot(o.matrix_world @ v.co) for o in meshes for v in o.data.vertices]
    low = [round(min(p[i] for p in pts), 3) for i in range(3)]
    high = [round(max(p[i] for p in pts), 3) for i in range(3)]
    report[name] = {'low': low, 'high': high, 'materials': sorted({m.name for o in meshes for m in o.data.materials if m}), 'triangles': sum(len(p.vertices) - 2 for o in meshes for p in o.data.polygons)}
    return pts


def still(source, target, name, part='', small=False):
    """part: only what is called like that. Pieces stay single. small: it stands in the open in its own size."""
    if only and name not in only.split(',') and only not in name and only not in target:
        return
    meshes = load(source)
    for o in list(meshes):
        if not o.name.startswith(part):
            meshes.remove(o)
            bpy.data.objects.remove(o)
    for o in meshes:
        apply(o)
    for o in list(bpy.data.objects):
        if o.type != 'MESH':
            bpy.data.objects.remove(o)
    for m in bpy.data.materials:
        m.name = m.name.split('.')[0]
        if name in LARGE and not small and m.name in HAS_LARGE:
            m.name += 'Large'
    for o in meshes:
        lay(o.data)
    if part == 'Piece':
        note(name, meshes)
        return save(target)
    if len(meshes) > 1:
        bpy.ops.object.select_all(action='DESELECT')
        for o in meshes:
            o.select_set(True)
        bpy.context.view_layer.objects.active = meshes[0]
        bpy.ops.object.join()
        meshes = [bpy.context.view_layer.objects.active]
    meshes[0].name = meshes[0].data.name = name
    pts = note(name, meshes) if not small else None
    if not small and (name.startswith('Rock') or name == 'Tower'):
        report[name]['hull'] = hull(pts)
    save(target)


def body(source, target, name, keep=None, rest=False):
    if only and name not in only.split(',') and only not in name:
        return
    meshes = load(source)
    for o in list(meshes):
        if keep and o.name not in keep:
            bpy.data.objects.remove(o)
            meshes.remove(o)
    for m in bpy.data.materials:
        m.name = m.name.split('.')[0]
    if rest:
        # Where every point was while the body stood at rest, and which way it looked: x, y | z, normal x | normal y, z
        for o in meshes:
            me = o.data
            m = o.matrix_world
            while len(me.uv_layers) > 1:
                me.uv_layers.remove(me.uv_layers[1])
            a, b, c = (me.uv_layers.new(name=n, do_init=False) for n in ('RestA', 'RestB', 'RestC'))
            normals = [godot((m.to_3x3() @ v.normal).normalized()) for v in me.vertices]
            places = [godot(m @ v.co) for v in me.vertices]
            for l in me.loops:
                p, n = places[l.vertex_index], normals[l.vertex_index]
                a.data[l.index].uv = (p[0], 1 - p[1])
                b.data[l.index].uv = (p[2], 1 - n[0])
                c.data[l.index].uv = (n[1], 1 - n[2])
    note(name, meshes)
    save(target, export_skins=True, export_def_bones=False, export_rest_position_armature=True)


R = unity + '/Art/Ruins/Models/'
for f in sorted(os.listdir(R)):
    if f.endswith('.fbx') and f != 'Statue.fbx':  # that one breaks, see below
        still(R + f, f'{here}/Art/Ruins/Models/{f[:-4]}.glb', f[:-4])
for n in ('WallRuinA', 'WallRuinB', 'WallRuinC', 'ColumnBrokenA', 'ColumnBrokenB', 'Pedestal'):
    still(f'{R}{n}.fbx', f'{here}/Art/Land/Models/{n}.glb', n, small=True)
for n, f in dict(Barrel='Barrel', Crate='Crate', Urn='Urn', Statue='StatueBroken').items():
    still(f'{unity}/Art/Props/{f}.fbx', f'{here}/Art/Props/{n}.glb', n, 'Whole')
    still(f'{unity}/Art/Props/{f}.fbx', f'{here}/Art/Props/{n}Shards.glb', n + 'Shards', 'Piece')
for n in ('TreeA', 'TreeB', 'TreeC'):
    still(f'{unity}/Art/Props/{n}.fbx', f'{here}/Art/Props/{n}.glb', n)
still(f'{unity}/Art/Fiends/Growths/Link.fbx', f'{here}/Art/Props/ChainLink.glb', 'ChainLink')
for n in ('Sword', 'Shield', 'Club', 'Morningstar', 'Ball', 'Bow', 'Arrow', 'Crossbow', 'Bolt'):
    still(f'{unity}/Art/Weapons/{n}.fbx', f'{here}/Art/Weapons/{n}.glb', n)
still(f'{unity}/Art/Fiends/Growths/Link.fbx', f'{here}/Art/Weapons/Link.glb', 'Link')
for n in ('Stump', 'ScrapA', 'ScrapB'):
    still(f'{unity}/Art/Fiends/Gore/{n}.fbx', f'{here}/Art/Gore/{n}.glb', n)
for n in ('Maul', 'Cleaver', 'Spear'):
    body(f'{unity}/Art/Fiends/Koloss/{n}.fbx', f'{here}/Art/Koloss/Models/{n}.glb', n, rest=True)
body(f'{unity}/Art/Fiends/Koloss/Koloss.fbx', f'{here}/Art/Koloss/Models/Koloss.glb', 'Koloss', rest=True)  # afterwards Tools/fit_robe.py
# Everything he can wear, see Scripts/Items/Wardrobe.cs. The game shows one piece of each kind.
body('C:/ComfyUI/teile/entwurf_waffenrock/Unblessed_mit_Waffenrock.fbx', f'{here}/Art/Hero/Models/Hero.glb', 'Hero')
body(f'{unity}/Art/UI/Title/Title.fbx', f'{here}/Art/Interface/Title/Title.glb', 'Title')
json.dump(report, open(f'{here}/Tools/models{"_" + os.path.basename(only.split(",")[0]) if only else ""}.json', 'w'), indent=1)
