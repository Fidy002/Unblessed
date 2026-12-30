"""Gives the Lamb its bones, its other five horns and its seven eyes. Run by Blender, after paint_lamb.py:
  blender -b --factory-startup -P Tools/build_lamb.py -- <workshop> <this project>

The workshop holds lamm1.blend: the body as one closed skin, upright, looking along -Y, 2 m high to the top of its horns, and what
paint_lamb.py says about it. The picture was painted by Z-Image Turbo and made a body by Pixal3D, both on this computer.
Where its joints are was measured on the body and is written down here. BeastRig finds them by their names."""
import bpy, math, os, sys
import numpy as np
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

shop, here = sys.argv[sys.argv.index('--') + 1:][:2]
bpy.ops.wm.open_mainfile(filepath=shop + '/lamm1.blend')
body = next(o for o in bpy.data.objects if o.type == 'MESH'); me = body.data
for o in list(bpy.data.objects):
    if o != body: bpy.data.objects.remove(o)
P = np.array([v.co for v in me.vertices]); x, y, z = P.T
kind = np.load(shop + '/lamm_art.npy'); head = np.load(shop + '/lamm_kopf.npy')
step = lambda t: np.clip(t, 0, 1) ** 2 * (3 - 2 * np.clip(t, 0, 1))

# ---------- bones ----------
TRUNK = [('hips', (0, .58, 1.26), (0, .30, 1.28)), ('spine', (0, .30, 1.28), (0, -.10, 1.26)), ('chest', (0, -.10, 1.26), (0, -.56, 1.34)),
         ('neck', (0, -.56, 1.34), (0, -.74, 1.50)), ('nape', (0, -.74, 1.50), (0, -.86, 1.64)), ('head', (0, -.86, 1.64), (0, -1.16, 1.36))]
LEGS = dict(fore=[(-.60, 1.02), (-.47, .75), (-.585, .46), (-.57, .13), (-.70, .02)], hind=[(.62, 1.10), (.50, .81), (.82, .585), (.70, .15), (.54, .02)])
NAMES = ('upper', 'lower', 'shank', 'hoof')
bones = [(n, None if i == 0 else TRUNK[i - 1][0], a, b) for i, (n, a, b) in enumerate(TRUNK)]
bones += [('tail1', 'hips', (0, .76, 1.41), (0, .84, 1.37)), ('tail2', 'tail1', (0, .84, 1.37), (0, .95, 1.28))]
for side, s in (('L', 1), ('R', -1)):
    bones.append(('flap' + side, 'spine', (s * .27, .03, 1.18), (s * .30, .03, .80)))
    for leg, at in LEGS.items():
        across = []
        for b, c in at:  # the middle of this leg at this height
            on = (np.sign(x) == s) & (np.abs(z - max(c, .06)) < .03) & (np.abs(y - b) < .16) & (kind != 1) & (kind != 2)
            across.append(float((x[on].min() + x[on].max()) / 2) if c < .7 and on.any() else None)
        across[1] = across[1] or across[2]; across[0] = across[0] or .82 * across[1]; print('LEG', leg, side, [round(v, 3) for v in across])
        q = [(across[i], b, c) for i, (b, c) in enumerate(at)]
        for i, n in enumerate(NAMES): bones.append((leg + side + '_' + n, ('chest' if leg == 'fore' else 'hips') if i == 0 else leg + side + '_' + NAMES[i - 1], q[i], q[i + 1]))
frame = bpy.data.objects.new('Lamb', bpy.data.armatures.new('Lamb')); bpy.context.scene.collection.objects.link(frame)
bpy.context.view_layer.objects.active = frame; bpy.ops.object.mode_set(mode='EDIT')
for n, on, a, b in bones:
    e = frame.data.edit_bones.new(n); e.head, e.tail = a, b
    if on: e.parent = frame.data.edit_bones[on]
bpy.ops.object.mode_set(mode='OBJECT')
number = {b[0]: i for i, b in enumerate(bones)}; ends = {b[0]: (np.array(b[2]), np.array(b[3])) for b in bones}

# ---------- which bone moves what ----------
def far(name):
    a, b = ends[name]; e = b - a; t = np.clip((P - a) @ e / (e @ e), 0, 1); return np.linalg.norm(P - a - t[:, None] * e, axis=1)
def shares(names, soft, only=None):
    d = np.stack([far(n) for n in names], 1) ** 2; w = np.exp(-(d - d.min(1, keepdims=True)) / (2 * soft ** 2))
    if only is not None: w *= only
    return w / w.sum(1, keepdims=True)
W = np.zeros((len(P), len(bones)))
trunk = [t[0] for t in TRUNK[:5]]; high = step((z - .85) / .3); W[:, [number[n] for n in trunk]] = shares(trunk, .10, np.stack([np.ones(len(P))] * 3 + [high + 1e-6] * 2, 1))
cloth = np.isin(kind, (1, 2)) & (y > -.42) & (y < .46)
for s, side in ((1, 'L'), (-1, 'R')):
    own = step((x * s - .02) / .06)
    for leg, share in (('fore', step((1.0 - z) / .30) * step((y + .80) / .08) * step((-.32 - y) / .08)), ('hind', step((1.18 - z) / .36) * step((y - .28) / .16))):
        names = [leg + side + '_' + n for n in NAMES]; w = np.where(cloth, 0, share * own)[:, None]; W *= 1 - w; W[:, [number[n] for n in names]] += w * shares(names, .04)
    w = np.where(cloth, .85 * step((1.18 - z) / .40) * own, 0)[:, None]; W *= 1 - w; W[:, number['flap' + side]] += w[:, 0]
w = (step((y - .72) / .06) * step((z - 1.18) / .06) * step((.10 - np.abs(x)) / .04))[:, None]; W *= 1 - w; W[:, [number['tail1'], number['tail2']]] += w * shares(['tail1', 'tail2'], .03)
edges = np.array([e.vertices[:] for e in me.edges]); skull = np.isin(kind, (3, 4))
W[skull] = 0; W[skull, number['head']] = 1; count = np.bincount(edges.ravel(), minlength=len(P))[:, None]
for _ in range(14):
    near = np.zeros_like(W); np.add.at(near, edges[:, 0], W[edges[:, 1]]); np.add.at(near, edges[:, 1], W[edges[:, 0]])
    W = np.where((skull | (z < .12))[:, None], W, .5 * W + .5 * near / np.maximum(count, 1))

# ---------- materials ----------
me.materials.clear()
for n in ('Lamb_Body', 'Lamb_Head', 'Lamb_Horn', 'Lamb_Eye'): me.materials.append(bpy.data.materials.new(n))
assert len(head) == len(me.polygons)
me.polygons.foreach_set('material_index', head.astype(np.int32)); me.polygons.foreach_set('use_smooth', np.ones(len(head), bool))
while len(me.uv_layers) > 1: me.uv_layers.remove(me.uv_layers[1])
me.uv_layers[0].name = 'Paint'
tree = BVHTree.FromPolygons([v.co for v in me.vertices], [tuple(p.vertices) for p in me.polygons])

# ---------- horns and eyes ----------
def add(name, points, faces, uvs, material):
    m = bpy.data.meshes.new(name); m.from_pydata(points, [], faces); m.update(); o = bpy.data.objects.new(name, m); bpy.context.scene.collection.objects.link(o)
    for n in me.materials: m.materials.append(n)
    lay = m.uv_layers.new(name='Paint')
    for p in m.polygons:
        p.material_index = material; p.use_smooth = True
        for l in p.loop_indices: lay.data[l].uv = uvs[m.loops[l].vertex_index]
    return o
def horn(name, base, way, bend, length, thick, turn):
    """A cone that bends all the way up, with the rings of its years. way: as it leaves the skull. bend: the axis it turns about, turn: degrees in all."""
    rows, round_ = 150, 28; at, way, bend = Vector(base), Vector(way).normalized(), Vector(bend).normalized(); at -= way * thick * .9; points, uvs, faces = [], [], []
    side = way.orthogonal().normalized()
    for i in range(rows + 1):
        t = i / rows; taper = (1 - t) ** .72 * (1 - .12 * t); year = (t * 17 * (1 + .5 * t)) % 1; ring = 1 + .085 * (1 - t) * (year ** .6 if year < .82 else (1 - year) / .18)
        q = Matrix.Rotation(math.radians(turn) / rows * (.5 + t), 3, bend); way = (q @ way).normalized(); side = (q @ side); side = (side - way * side.dot(way)).normalized(); other = way.cross(side)
        for k in range(round_): a = k / round_ * math.tau; r = max(thick * taper * ring, .0012); points.append(at + (side * math.cos(a) + other * math.sin(a) * .86) * r); uvs.append((.5, .5))
        at = at + way * (length / rows)
    for i in range(rows):
        for k in range(round_): a, b = i * round_ + k, i * round_ + (k + 1) % round_; faces.append((a, b, b + round_, a + round_))
    faces.append(tuple(range(rows * round_, (rows + 1) * round_))); return add(name, points, faces, uvs, 2)
def down(px, py): return tree.ray_cast(Vector((px, py, 2.4)), Vector((0, 0, -1)))[0]
mid = float(x[(kind == 3) & (z > 1.72)].mean()); print('MID', mid, 'TOP', down(mid, -.93))
more = [horn('Horn1', down(mid, -.915), (0, -.10, 1), (1, 0, 0), .50, .046, -42)]
for s in (1, -1):
    more.append(horn('Horn2' + 'RL'[s > 0], down(mid + s * .052, -.885), (s * .42, .22, 1), (s * .35, 1, 0), .42, .036, -s * 38))
    more.append(horn('Horn3' + 'RL'[s > 0], down(mid + s * .060, -.965), (s * .75, -.60, .75), (.9, s * .5, 0), .25, .027, 62))
def eye(name, hit, n, r):
    points, faces, uvs = [], [], []; at = hit - n * r * .35
    for i in range(13):
        for k in range(20): a, b = math.pi * i / 12, math.tau * k / 20; points.append(at + Vector((math.sin(a) * math.cos(b), math.sin(a) * math.sin(b), math.cos(a))) * r); uvs.append((.5, .5))
    for i in range(12):
        for k in range(20): a, b = i * 20 + k, i * 20 + (k + 1) % 20; faces.append((a, a + 20, b + 20, b))
    return add(name, points, faces, uvs, 3)
for s in (1, -1):
    hit, n, *_ = tree.ray_cast(Vector((mid + s * .20, -.985, 1.655)), Vector((-s, 0, 0))); print('EYE', hit); more.append(eye('Eye' + 'RL'[s > 0], hit, n, .025))
for k, (px, pz) in enumerate([(0, 1.70), (.050, 1.655), (-.050, 1.655), (.034, 1.585), (-.034, 1.585)]):
    hit, n, *_ = tree.ray_cast(Vector((mid + px, -2, pz)), Vector((0, 1, 0))); print('EYE', hit); more.append(eye(f'Eye{k}', hit, n, .0135))

# ---------- together ----------
for n, *_ in bones: body.vertex_groups.new(name=n)
order = np.argsort(-W, 1)[:, :4]; top = np.take_along_axis(W, order, 1); top[top < .01] = 0; top /= top.sum(1, keepdims=True)
for i in range(len(P)):
    for b, w in zip(order[i], top[i]):
        if w > 0: body.vertex_groups[int(b)].add([i], float(w), 'REPLACE')
for o in more: o.vertex_groups.new(name='head').add(range(len(o.data.vertices)), 1, 'REPLACE')
bpy.ops.object.select_all(action='DESELECT')
for o in (*more, body): o.select_set(True)
bpy.context.view_layer.objects.active = body; bpy.ops.object.join(); me = body.data; body.name = me.name = 'Body'
body.parent = frame; body.modifiers.new('Frame', 'ARMATURE').object = frame

# Where every point was at rest, and which way it looked: x, y | z, normal x | normal y, z. See clad.gdshader.
def godot(v): return (v.x, v.z, -v.y)
normals, places = [godot(v.normal) for v in me.vertices], [godot(v.co) for v in me.vertices]; lays = [me.uv_layers.new(name=n, do_init=False) for n in ('RestA', 'RestB', 'RestC')]
a, b, c = (np.empty(len(me.loops) * 2, np.float32) for _ in range(3)); lv = np.empty(len(me.loops), np.int32); me.loops.foreach_get('vertex_index', lv); p, n = np.array(places)[lv], np.array(normals)[lv]
for q, u, v in ((a, p[:, 0], p[:, 1]), (b, p[:, 2], n[:, 0]), (c, n[:, 1], n[:, 2])): q[0::2], q[1::2] = u, 1 - v
for lay, q in zip(('RestA', 'RestB', 'RestC'), (a, b, c)): me.uv_layers[lay].data.foreach_set('uv', q)
print('BODY', len(me.vertices), len(me.polygons), 'BOX', [tuple(round(float(q), 3) for q in v) for v in (np.array(places).min(0), np.array(places).max(0))])
os.makedirs(here + '/Art/Lamb/Models', exist_ok=True)
bpy.ops.export_scene.gltf(filepath=here + '/Art/Lamb/Models/Lamb.glb', export_format='GLB', export_image_format='NONE', export_yup=True, export_animations=False, export_apply=False, export_tangents=False, export_attributes=False)
if len(sys.argv) > sys.argv.index('--') + 3: bpy.ops.wm.save_as_mainfile(filepath=shop + '/lamm_fertig.blend')
