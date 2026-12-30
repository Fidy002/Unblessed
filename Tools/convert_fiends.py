# The bodies of all warlords, what grows on them, and where on them it can. Run by Blender:
#   blender -b --factory-startup -P Tools/convert_fiends.py -- <unity Assets> <this project>
# Writes the models into Art/<kind>/Models and the maps of their skins into Data/Bodies. Axes: see convert_models.py.
import bpy, json, math, os, random, sys
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree
from mathutils.kdtree import KDTree

unity, here = sys.argv[sys.argv.index('--') + 1:][:2]
A = unity + '/Art/Fiends/'
KINDS = ('Bell', 'Saint', 'Root', 'Wax', 'Veil', 'Koloss')
APART = .055  # metres between two spots
HEAD, SHOULDERS, CHEST, BACK, BELLY, ARMS, LEGS = range(7)  # as in BodyMap.cs
FLESH = dict(Bell=(.21973795, .18859628, .17345296), Koloss=(.46433872, .38966703, .34946927), Root=(.18360318, .15636088, .12940578),
             Saint=(.40653184, .40146017, .39305717), Veil=(.25056756, .25082925, .2669305), Wax=(.577657, .5000462, .39335492))


def godot(v): return Vector((v.x, v.z, -v.y))


def load(path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=path)
    for m in bpy.data.materials: m.name = m.name.split('.')[0]
    return [o for o in bpy.data.objects if o.type == 'MESH']


def save(path, **more):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.export_scene.gltf(filepath=path, export_format='GLB', export_image_format='NONE', export_yup=True, export_animations=False, export_apply=False, export_tangents=False, export_attributes=False, **more)


def still(source, target, name, raw=False):
    """raw: whoever lays out hundreds of them wants it lying as it does in its file."""
    o, = load(source)
    m = o.matrix_world.copy()
    if raw: m = Matrix(((1, 0, 0, 0), (0, 0, -1, 0), (0, 1, 0, 0), (0, 0, 0, 1))) @ m
    o.parent = None
    o.data.transform(m)
    o.matrix_world.identity()
    if m.determinant() < 0: o.data.flip_normals()
    for other in list(bpy.data.objects):
        if other != o: bpy.data.objects.remove(other)
    o.name = o.data.name = name
    save(target)


def lay(meshes):
    """Where every point was while the body stood at rest, and which way it looked: x, y | z, normal x | normal y, z"""
    for o in meshes:
        me, m = o.data, o.matrix_world
        while len(me.uv_layers) > 1: me.uv_layers.remove(me.uv_layers[1])
        a, b, c = (me.uv_layers.new(name=n, do_init=False) for n in ('RestA', 'RestB', 'RestC'))
        normals, places = [godot((m.to_3x3() @ v.normal).normalized()) for v in me.vertices], [godot(m @ v.co) for v in me.vertices]
        for l in me.loops:
            p, n = places[l.vertex_index], normals[l.vertex_index]
            a.data[l.index].uv, b.data[l.index].uv, c.data[l.index].uv = (p[0], 1 - p[1]), (p[2], 1 - n[0]), (n[1], 1 - n[2])


# ---------- where something can sit ----------

def zone(bone, n):
    bone = bone.lower()
    at = bone.startswith
    if at(('head', 'neck')): return HEAD
    if at('clavicle'): return SHOULDERS
    if at(('upperarm', 'lowerarm')): return ARMS
    if at(('thigh', 'calf')): return LEGS
    if at(('spine_03', 'spine_02')): return SHOULDERS if n.y > .6 else BACK if n.z < 0 else CHEST
    if at(('spine', 'pelvis')): return BACK if n.z < -.2 else BELLY
    return None  # hands, feet, eyes


def solid(o):
    m = o.matrix_world
    return BVHTree.FromPolygons([godot(m @ v.co) for v in o.data.vertices], [tuple(p.vertices) for p in o.data.polygons])


def outline(points):
    p = sorted(set(points))
    assert len(p) > 2, 'nothing to lay a chain around'
    turn = lambda a, b, c: (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0])
    out = []
    for way in (p, p[::-1]):
        start = len(out)
        for q in way:
            while len(out) - start >= 2 and turn(out[-2], out[-1], q) <= 0: out.pop()
            out.append(q)
        out.pop()
    return [Vector(q) for q in out]


def chart(kind, meshes):
    body = next(o for o in meshes if o.name == 'Body')
    frame = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
    bone = lambda name: godot(frame.matrix_world @ frame.data.bones[name].head_local)
    covers = [o for o in meshes if o.name != 'Body' and not o.name.startswith('Arms')]
    over, skin = [solid(o) for o in covers], solid(body)
    m, me = body.matrix_world, body.data
    points, normals = [godot(m @ v.co) for v in me.vertices], [godot((m.to_3x3() @ v.normal).normalized()) for v in me.vertices]
    names, shares = [g.name for g in body.vertex_groups], []
    for v in me.vertices:
        g = sorted(((g.weight, names[g.group]) for g in v.groups if names[g.group] in frame.data.bones), reverse=True)[:2]
        two = len(g) > 1 and g[1][0] > .02
        shares.append((g[0][1], g[1][1] if two else g[0][1], g[0][0] / (g[0][0] + g[1][0]) if two else 1.))
    zones = [zone(shares[i][0], normals[i]) for i in range(len(points))]
    used = []

    def spot(i, p, n):
        a, b, share = shares[i]
        for x in (a, b):
            if x not in used: used.append(x)
        return [used.index(a), used.index(b), round(share, 4), *(round(x, 5) for x in p), *(round(x, 4) for x in n)]

    order = [i for i in range(len(points)) if zones[i] is not None]
    random.Random(1).shuffle(order)
    grid, chosen = {}, []
    cell = lambda p: tuple(math.floor(x / APART) for x in p)
    def around(p, reach):
        c = cell(p)
        for x in range(-reach, reach + 1):
            for y in range(-reach, reach + 1):
                for z in range(-reach, reach + 1): yield from grid.get((c[0] + x, c[1] + y, c[2] + z), ())
    for i in order:
        if any((points[o] - points[i]).length < APART for o in around(points[i], 1)): continue
        grid.setdefault(cell(points[i]), []).append(i)
        chosen.append(i)
    number = {v: k for k, v in enumerate(chosen)}
    spots = []
    for i in chosen:
        p, n = points[i], normals[i]
        lies = sum(1 << c for c, tree in enumerate(over) if tree.ray_cast(p + n * .3, -n, .31)[0] is not None)
        near = sorted((o for o in around(p, 2) if o != i and (points[o] - p).length < APART * 1.75 and normals[o].dot(n) > .3), key=lambda o: (points[o] - p).length)[:6]
        spots.append(spot(i, p, n) + [zones[i], lies, [number[o] for o in near]])

    def ring(name, plated, solids, centre, u, v, reach, count, allowed):
        hits = []
        for i in range(180):
            t, far = i / 180 * math.tau, 0.
            away = u * math.cos(t) + v * math.sin(t)
            for tree in solids:
                hit = tree.ray_cast(centre + away * reach, -away, reach)
                if hit[0] is not None: far = max(far, reach - hit[3])
            if far > 0: hits.append((math.cos(t) * (far + .012), math.sin(t) * (far + .012)))
        hull = outline(hits)
        length = sum((hull[i] - hull[(i + 1) % len(hull)]).length for i in range(len(hull)))
        own = [i for i in range(len(points)) if zones[i] is not None and allowed(shares[i][0])]
        tree = KDTree(len(own))
        for k, i in enumerate(own): tree.insert(points[i], k)
        tree.balance()
        out = []
        for k in range(count):
            need, i = length * k / count, 0
            while need > (piece := (hull[(i + 1) % len(hull)] - hull[i]).length) and i < len(hull) - 1: need -= piece; i += 1
            a, b = hull[i], hull[(i + 1) % len(hull)]
            flat = a + (b - a).normalized() * min(need, (b - a).length)
            p, n = centre + u * flat.x + v * flat.y, (u * flat.x + v * flat.y).normalized()
            out.append(spot(own[tree.find(p)[1]], p, n))
        rings.append(dict(name=name, plated=plated, spots=out))

    rings, cover = [], {o.name: t for o, t in zip(covers, over)}
    ahead, up = Vector((0, 0, 1)), Vector((0, 1, 0))
    neck, pelvis, spine = bone('neck_01'), bone('pelvis'), bone('spine_02')
    for plated in (False, True):
        for name, side in (('SlingL', 1), ('SlingR', -1)):  # its left is +X
            high, low = Vector((side * .1, neck.y, spine.z)), Vector((-side * .15, pelvis.y + .02, spine.z))
            solids = [skin] + [cover[n] for n in (('Skirt', 'Plate') if plated else ('Skirt',)) if n in cover]
            ring(name, plated, solids, (high + low) / 2, (high - low).normalized(), ahead, .55, 44, lambda b: 'arm' not in b)
    for name, start, end, at, reach in (('WristL', 'lowerarm_l', 'hand_l', .82, .16), ('WristR', 'lowerarm_r', 'hand_r', .82, .16),
                                        ('AnkleL', 'calf_l', 'foot_l', .8, .2), ('AnkleR', 'calf_r', 'foot_r', .8, .2), ('Neck', 'neck_01', 'Head', .35, .17)):
        a, b = bone(start), bone(end)
        along = (b - a).normalized()
        u = along.cross(ahead if abs(along.y) > .6 else up).normalized()
        ring(name, False, [skin], a.lerp(b, at), u, along.cross(u), reach, 20, lambda b: True)

    os.makedirs(here + '/Data/Bodies', exist_ok=True)
    json.dump(dict(flesh=FLESH[kind], bones=used, coverings=[o.name for o in covers], skin=spots, rings=rings), open(f'{here}/Data/Bodies/{kind}.json', 'w', newline='\n'), separators=(',', ':'))
    print('BODY', kind, len(spots), 'spots', [sum(s[9] == z for s in spots) for z in range(7)], [(r['name'], r['plated']) for r in rings])


for kind in KINDS:
    meshes = load(f'{A}{kind}/{kind}.fbx')
    for o in meshes: o.name = o.name.split('.')[0]
    chart(kind, meshes)
    if kind == 'Koloss': continue  # convert_models.py
    lay(meshes)
    save(f'{here}/Art/{kind}/Models/{kind}.glb', export_skins=True, export_def_bones=False, export_rest_position_armature=True)
for n in ('Blade', 'Cleaver', 'Maul', 'Spear'): still(f'{A}Arms/{n}.fbx', f'{here}/Art/Arms/Models/{n}.glb', n)
for n in ('CandleA', 'CandleB', 'CandleC', 'Link', 'Maggot'): still(f'{A}Growths/{n}.fbx', f'{here}/Art/Growths/Models/{n}.glb', n, raw=n in ('Link', 'Maggot'))
for n in ('ArmL', 'ArmR'):
    lay(load(f'{A}Growths/{n}.fbx'))
    save(f'{here}/Art/Growths/Models/{n}.glb', export_skins=True, export_def_bones=False, export_rest_position_armature=True)
