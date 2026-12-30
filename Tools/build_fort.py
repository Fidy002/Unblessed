"""Makes the snowed-in fort out of assets from Poly Haven (CC0, see Art/Fort/CREDITS.md): picks the pieces, turns and sizes them, closes the
backs of the scanned rock, measures what bodies touch, and writes models, pictures, materials and scenes. Needs only numpy.

    python Tools/build_fort.py <folder with the downloads> [all]

The downloads are the glTF versions with 2K pictures, one folder for each asset, and *_disp_2k.jpg of the fort beside its other pictures.
Scenes/Fort/SnowFort.tscn, how it all stands together, is edited by hand: it is only written if it is not there, or with "all".
Every piece looks to +z on its outer side and stands at y = 0.
"""
import json, math, os, re, shutil, struct, sys
import numpy as np
from scene_files import File, color, here, write
from wall_shapes import ARCH, LINTEL, upright

source, everything = sys.argv[1].replace('\\', '/'), 'all' in sys.argv[2:]
KIND = {5121: np.uint8, 5123: np.uint16, 5125: np.uint32, 5126: np.float32}
WIDE = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3, 'VEC4': 4}
FOLDER = 'Art/Fort/'


# ---------- reading ----------

def load(asset):
    """Every node by its name: a list of parts (points, normals, uvs, faces, material), in its own room."""
    g = json.load(open(f'{source}/{asset}/{asset}_2k.gltf', encoding='utf-8'))
    blob = open(f'{source}/{asset}/{asset}.bin', 'rb').read()

    def values(index):
        a = g['accessors'][index]
        view, n = g['bufferViews'][a['bufferView']], WIDE[a['type']]
        return np.frombuffer(blob, KIND[a['componentType']], a['count'] * n, view.get('byteOffset', 0) + a.get('byteOffset', 0)).reshape(a['count'], n)
    out = {}
    for node in g['nodes']:
        out[node['name'].replace(asset + '_', '')] = [
            dict(at=values(p['attributes']['POSITION']).astype(float), normal=values(p['attributes']['NORMAL']).astype(float), uv=values(p['attributes']['TEXCOORD_0']).astype(float),
                 faces=values(p['indices']).reshape(-1, 3).astype(int), material=p['material']) for p in g['meshes'][node['mesh']]['primitives']]
    return out


def moved(parts, turn=np.eye(3), scale=(1, 1, 1), by=(0, 0, 0)):
    """scale before the turn. Never a mirror, or every triangle would be inside out."""
    out = []
    for p in parts:
        n = (p['normal'] / scale) @ turn.T
        out.append(p | dict(at=(p['at'] * scale) @ turn.T + by, normal=n / np.linalg.norm(n, axis=1)[:, None]))
    return out


def about(axis, angle):
    c, s = math.cos(angle), math.sin(angle)
    return np.array([[1, 0, 0], [0, c, -s], [0, s, c]] if axis == 'x' else [[c, 0, s], [0, 1, 0], [-s, 0, c]])


# ---------- writing ----------

def bring(path, materials):
    mats = ',\n'.join(f'"{n}": {{\n"use_external/enabled": true,\n"use_external/path": "res://{FOLDER}Materials/{n}.tres"\n}}' for n in materials)
    keep(path + '.import', f'''[remap]

importer="scene"
importer_version=1
type="PackedScene"

[deps]

source_file="res://{path}"

[params]

nodes/apply_root_scale=true
nodes/root_scale=1.0
meshes/ensure_tangents=true
meshes/generate_lods=true
meshes/create_shadow_meshes=true
meshes/light_baking=0
animation/import=false
_subresources={{
"materials": {{
{mats}
}}
}}
gltf/naming_version=2
gltf/embedded_image_handling=1
''')


def keep(path, text):
    """An .import that is there already has been completed by the engine, with an id others refer to."""
    if not os.path.exists(f'{here}/{path}'): write(path, text)


def glb(name, parts, names):
    """One mesh, one surface for each part. names: the material of each."""
    blob, views, access, made = b'', [], [], []

    def put(a, kind, target, **more):
        nonlocal blob
        a = np.ascontiguousarray(a)
        views.append(dict(buffer=0, byteOffset=len(blob), byteLength=a.nbytes, target=target))
        access.append(dict(bufferView=len(views) - 1, componentType=5125 if a.dtype == np.uint32 else 5126, count=len(a), type=kind, **more))
        blob += a.tobytes() + b'\0' * (-a.nbytes % 4)
        return len(access) - 1
    for k, p in enumerate(parts):
        at = p['at'].astype(np.float32)
        a, b, c = (p['at'][p['faces'][:, i]] for i in range(3))
        looks = np.einsum('ij,ij->i', np.cross(b - a, c - a), p['normal'][p['faces']].sum(1))
        assert (looks > 0).mean() > .9, (name, 'is inside out')
        made.append(dict(attributes=dict(POSITION=put(at, 'VEC3', 34962, min=at.min(0).tolist(), max=at.max(0).tolist()), NORMAL=put(p['normal'].astype(np.float32), 'VEC3', 34962),
                                         TEXCOORD_0=put(p['uv'].astype(np.float32), 'VEC2', 34962)), indices=put(p['faces'].reshape(-1).astype(np.uint32), 'SCALAR', 34963), material=k))
    head = json.dumps(dict(asset=dict(version='2.0'), scene=0, scenes=[dict(nodes=[0])], nodes=[dict(mesh=0, name=name)], meshes=[dict(name=name, primitives=made)],
                           materials=[dict(name=n) for n in names], accessors=access, bufferViews=views, buffers=[dict(byteLength=len(blob))])).encode()
    head += b' ' * (-len(head) % 4)
    path = f'{FOLDER}Models/{name}.glb'
    os.makedirs(os.path.dirname(f'{here}/{path}'), exist_ok=True)
    with open(f'{here}/{path}', 'wb') as out:
        out.write(struct.pack('<III', 0x46546C67, 2, 28 + len(head) + len(blob)) + struct.pack('<II', len(head), 0x4E4F534A) + head + struct.pack('<II', len(blob), 0x004E4942) + blob)
    bring(path, names)


def picture(path, name, kind):
    """kind: Color, Normal, ORM or Height."""
    target = f'{FOLDER}Textures/{name}_{kind}.jpg'
    os.makedirs(f'{here}/{FOLDER}Textures', exist_ok=True)
    shutil.copyfile(f'{source}/{path}', f'{here}/{target}')
    settings = open(f'{here}/Art/Ruins/Textures/Rock_{"Normal" if kind == "Normal" else "Color"}.jpg.import', encoding='utf-8').read()
    keep(target + '.import', '[remap]\n\nimporter="texture"\ntype="CompressedTexture2D"\n\n[deps]\n\nsource_file="res://' + target + '"\n\n' + settings[settings.index('[params]'):])


def stone(name, by, aim, mean, rough_mean, height=False, orm=True, **more):
    f = File()
    tex = lambda path: f.use(path, 'Texture2D')
    own = lambda kind: tex(by + kind if '/' in by else f'{FOLDER}Textures/{by}_{kind}.jpg')
    props = {'resource_name': f'"{name}"', 'shader': f.use('Art/Shaders/snowed.gdshader', 'Shader')}
    maps = dict(colour_map='Color', orm_map='ORM', normal_map='Normal') | (dict(height_map='Height') if height else {})
    if '/' in by: maps = dict(colour_map='Color.jpg', orm_map='ORM.png', normal_map='Normal.jpg')
    params = {k: own(v) for k, v in maps.items()} | dict(grain_map=tex('Art/Land/Textures/Cliff_Normal.jpg'), snow_map=tex('Art/Biomes/Textures/Snow_Normal.png'))
    params |= dict(aim=color(*aim), mean=tuple(mean), rough_mean=rough_mean) | more
    f.resource(f'{FOLDER}Materials/{name}.tres', 'ShaderMaterial', **props, **{'shader_parameter/' + k: v for k, v in params.items()})


# ---------- what bodies touch ----------

def numbers(points): return ', '.join(f'{round(float(c), 3):g}' for p in points for c in p)


def piece(name, models, hulls=(), nets=(), hides=None):
    """hulls: convex pieces. nets: triangles, for what bulges. hides: middle and size of a box nobody sees through."""
    f = File()
    f.node(name, 'StaticBody3D')
    for k, m in enumerate(models): f.node('Model' if k == 0 else m, parent='.', scene=f'{FOLDER}Models/{m}.glb')
    shapes = [f.make('ConvexPolygonShape3D', points=f'PackedVector3Array({numbers(h)})') for h in hulls] + [f.make('ConcavePolygonShape3D', data=f'PackedVector3Array({numbers(n)})') for n in nets]
    for k, s in enumerate(shapes, 1): f.node(f'Shape{k if k > 1 else ""}', 'CollisionShape3D', '.', shape=s)
    if hides: f.node('Hides', 'OccluderInstance3D', '.', transform=f'Transform3D(1, 0, 0, 0, 1, 0, 0, 0, 1, {numbers([hides[0]])})', occluder=f.make('BoxOccluder3D', size=tuple(hides[1])))
    f.scene(f'Scenes/Fort/{name}.tscn')


def outermost(points, count=64):
    """The outermost points in so many directions."""
    i = np.arange(count) + .5
    y, a = 1 - 2 * i / count, i * 2.399963
    r = np.sqrt(1 - y * y)
    ways = np.stack([r * np.cos(a), y, r * np.sin(a)], 1)
    return np.unique(np.round(points[(points @ ways.T).argmax(0)], 3), axis=0)


def slab(a, b, *outline): return [(x, y, z) for x in (a, b) for y, z in outline]


# ---------- the fort ----------

DEEP = 2.549  # how thick a thin wall is on the ground
OUT = about('y', math.pi / 2)  # its outer side was -x, its length along z
fort = load('modular_fort_01')
fort_names = {0: 'Wall', 1: 'Trim'}


def take(name, node):
    parts = moved(fort[node], OUT)
    points = np.concatenate([p['at'] for p in parts])
    parts = moved(parts, by=(-(points[:, 0].min() + points[:, 0].max()) / 2 if 'tower' not in node else 0, 0, 0))
    glb(name, parts, [fort_names[p['material']] for p in parts])
    return np.concatenate([p['at'] for p in parts])


def of_wall(shape):
    """wall_shapes.py measures from the inner face outwards; here the outer foot is at 0."""
    return [(x, y, -DEEP - z) for x, y, z in shape]


def wall(name, node, merlons=()):
    half = take(name, node)[:, 0].max()
    # The outer face leans back until the ledge, on that stands the parapet with its merlons.
    hulls = [slab(-half, half, (0, 0), (7.08, -.932), (7.08, -DEEP), (0, -DEEP)), slab(-half, half, (6.98, -.93), (7.72, -.93), (7.78, -2.139), (6.98, -2.139))]
    hulls += [slab(a - half, b - half, (7.6, -.93), (8.25, -.93), (8.58, -2.03), (7.6, -2.03)) for a, b in merlons]
    piece(name, [name], hulls, hides=((0, 3.5, -1.8), (2 * half - .1, 7., .5)))


wall('WallMerlons', 'wall_thin_straight_04', ((.65, 3.), (4.35, 6.7)))
wall('WallLoopholes', 'wall_thin_straight_02', ((.65, 3.), (4.35, 6.7), (8.05, 10.4), (11.8, 14.1)))

take('Gate', 'wall_thin_gate_01')
half = 3.705
hulls = [of_wall(upright(LINTEL))] + [of_wall(upright(p, side)) for side in (1, -1) for p in ARCH]
hulls += [slab(-half, half, (6.98, -.93), (7.72, -.93), (7.78, -2.139), (6.98, -2.139))] + [slab(a, b, (7.6, -.93), (8.25, -.93), (8.58, -2.03), (7.6, -2.03)) for a, b in ((-3.055, -.705), (.645, 2.995))]
hulls.append(slab(-1.9, 1.9, (-.15, .65), (.26, -.05), (.26, -2.5), (-.15, -3.2)))  # the threshold, with an even way up to it
piece('Gate', ['Gate'], hulls)

take('Tower', 'tower_round')
old = open(f'{here}/Scenes/Modules/Tower.tscn', encoding='utf-8').read()  # the same tower stands behind the fortress of the arena, and has been measured there
hulls = [np.array([float(c) for c in h.split(',')]).reshape(-1, 3) for h in re.findall(r'points = PackedVector3Array\(([^)]*)\)', old)]
piece('Tower', ['Tower'], hulls, hides=((0, 5.6, 0), (8.4, 11., 8.4)))

take('Stairs', 'wall_stairs_straight_01')
half, up = 7.41, lambda x: .63 + .5806 * (x + 7.41) + .06  # the way up over the edges of the steps
top = -7.41 + (7.08 - .69) / .5806
hulls = [[(x, y, z) for z in (0, -3.54) for x, y in ((-8.6, -.02), (top, 7.08), (top, 0), (-8.6, -.3))], slab(top, half, (0, 0), (7.08, 0), (7.08, -3.54), (0, -3.54))]
for a, b in ((0, -.52), (-3.0, -3.54)): hulls.append([(x, y, z) for z in (a, b) for x, y in ((-half, 0), (-half, 1.0), (3.5, 7.36), (3.5, 0))])
hulls += [slab(3.5, half, (7, -3.0), (7.53, -3.0), (7.53, -3.54), (7, -3.54)), slab(6.85, half, (7, 0), (7.53, 0), (7.53, -3.54), (7, -3.54))]
piece('Stairs', ['Stairs'], hulls)

# The door is made as large as the passage. Its leaves turn around their hinges.
door, size = load('large_castle_door'), (1.79, 1.84, 1.79)
glb('DoorFrame', moved(door['frame'], scale=size, by=(.044 * size[0], .03 * size[1], 0)), ['Door'])
piece('DoorFrame', ['DoorFrame'], [slab(a, b, (0, -.15), (4.4, -.15), (4.4, .08), (0, .08)) for a, b in ((-1.8, -1.6), (1.6, 1.8))])
for name, node in (('DoorLeft', 'left'), ('DoorRight', 'right')):
    parts = moved(door[node], scale=size)
    glb(name, parts, ['Door'])
    piece(name, [name], [outermost(parts[0]['at'] * (1, 1, .6))])


# ---------- the rock ----------

def weld(points):
    _, spot = np.unique(np.round(points * 2000).astype(np.int64), axis=0, return_inverse=True)
    return spot.reshape(-1)


def rim(faces, spot):
    """The edges only one triangle has, in the way it goes around."""
    a, b = faces.reshape(-1), np.roll(faces, -1, 1).reshape(-1)
    mine = spot[a] * (spot.max() + 1) + spot[b]
    other = spot[b] * (spot.max() + 1) + spot[a]
    ends = ~np.isin(mine, other) & (spot[a] != spot[b])
    return a[ends], b[ends]


def back(points, faces, to):
    """A side from every edge back to z = to, each with its own corners."""
    a, b = rim(faces, weld(points))
    p, q = points[a], points[b]
    behind = lambda x: x * (1, 1, 0) + (0, 0, to)
    corners = np.stack([q, p, behind(p), behind(q)], 1).reshape(-1, 3)
    first = np.arange(len(a))[:, None] * 4
    return corners, np.concatenate([first + (0, 1, 2), first + (0, 2, 3)])


def flat_normals(corners, faces):
    n = np.zeros_like(corners)
    a, b, c = (corners[faces[:, i]] for i in range(3))
    side = np.cross(b - a, c - a)
    for i in range(3): np.add.at(n, faces[:, i], side)
    return n / np.maximum(np.linalg.norm(n, axis=1), 1e-9)[:, None]


STEP, LEAN = .8, .3  # of the net bodies touch: metres between its points, and how much it may lean out or back, or he could not climb it


def touch(points, to):
    """A coarse, calm surface just at the stone that is seen, closed at the back."""
    low, high = points.min(0), points.max(0)
    nx, ny = (max(2, round((high[i] - low[i]) / STEP)) for i in (0, 1))
    i, k = (np.clip(((points[:, j] - low[j]) / (high[j] - low[j]) * n).astype(int), 0, n - 1) for j, n in ((0, nx), (1, ny)))
    there = np.zeros((nx, ny), int)
    np.add.at(there, (i, k), 1)
    there = there > 12
    # How far out the stone is around every point of the net: a little more than the middle of what is there.
    X, Y = np.linspace(low[0], high[0], nx + 1), np.linspace(low[1], high[1], ny + 1)
    Z = np.full((nx + 1, ny + 1), np.nan)
    for a, x in enumerate(X):
        for b, y in enumerate(Y):
            near = points[(abs(points[:, 0] - x) < STEP * .75) & (abs(points[:, 1] - y) < STEP * .75), 2]
            if len(near) > 12: Z[a, b] = np.percentile(near, 65)
    known = np.argwhere(~np.isnan(Z))
    for a, b in np.argwhere(np.isnan(Z)): Z[a, b] = Z[tuple(known[((known - (a, b)) ** 2).sum(1).argmin()])]
    tall = Y[1] - Y[0]
    for _ in range(200):
        d = np.diff(Z, axis=1)
        over = d - np.clip(d, -LEAN * tall, LEAN * tall)
        if abs(over).max() < .005: break
        Z[:, :-1] += over * .5
        Z[:, 1:] -= over * .5
    # The highest points of each column stand as high as the stone there.
    H = np.repeat(Y[None], nx + 1, 0)
    for a in range(nx + 1):
        beside = [there[c] for c in (a - 1, a) if 0 <= c < nx]
        top = max((np.flatnonzero(c).max() + 1 for c in beside if c.any()), default=0)
        near = points[abs(points[:, 0] - X[a]) < STEP * .5, 1]
        if top and len(near): H[a, top] = np.clip(np.percentile(near, 99.5), Y[top - 1] + .3, Y[top] + .3)
    net = np.stack([np.repeat(X[:, None], ny + 1, 1), H, Z], 2).reshape(-1, 3)
    at = lambda a, b: a * (ny + 1) + b
    faces = np.array([t for a in range(nx) for b in range(ny) if there[a, b] for t in ((at(a, b), at(a + 1, b), at(a + 1, b + 1)), (at(a, b), at(a + 1, b + 1), at(a, b + 1)))])
    corners, sides = back(net, faces, to)
    # The engine wants the corners of a triangle with the clock.
    return np.concatenate([net[faces].reshape(-1, 3), corners[sides].reshape(-1, 3)]).reshape(-1, 3, 3)[:, ::-1].reshape(-1, 3)


BACK = -3.2  # metres behind its middle a rock face ends, inside the cliff
for name, asset, size in (('RockFaceA', 'rock_face_01', 2.), ('RockFaceB', 'rock_face_02', 3.4)):
    part = load(asset)[asset][0]
    p, f = part['at'], part['faces']
    looks = np.cross(p[f[:, 1]] - p[f[:, 0]], p[f[:, 2]] - p[f[:, 0]]).sum(0)
    looks /= np.linalg.norm(looks)
    upright_ = about('x', math.asin(looks[1]) - math.asin(.1)) @ about('y', -math.atan2(looks[0], looks[2]))  # it was scanned lying on a slope
    part = moved([part], upright_, (size,) * 3)[0]
    low, high = part['at'].min(0), part['at'].max(0)
    part = moved([part], by=(-(low[0] + high[0]) / 2, 9.35 - np.percentile(part['at'][:, 1], 99.8), -np.median(part['at'][:, 2])))[0]
    p = part['at']
    corners, sides = back(p, part['faces'], BACK)
    n = flat_normals(corners, sides)
    along = np.where(abs(n[:, 0:1]) > abs(n[:, 1:2]), corners[:, [2, 1]], corners[:, [0, 2]]) / 7. * (1, -1)
    glb(name, [part, dict(at=corners, normal=n, uv=along, faces=sides)], [name, 'Cliff'])
    net = touch(p, BACK)
    piece(name, [name], nets=[net])
    print(name, 'from', p.min(0).round(2), 'to', p.max(0).round(2), len(part['faces']) + len(sides), 'triangles,', len(net) // 3, 'to touch')

boulders = load('rock_moss_set_02')
for name, node, size in (('BoulderA', 'rock10', 1.7), ('BoulderB', 'rock11', 1.6), ('BoulderC', 'rock07', 1.25), ('BoulderD', 'rock09', 1.5), ('BoulderE', 'rock12', 1.5)):
    parts = moved(boulders[node], scale=(size,) * 3)
    parts = moved(parts, by=(0, -parts[0]['at'][:, 1].min(), 0))
    glb(name, parts, ['Boulder'])
    piece(name, [name], [outermost(parts[0]['at'])])

# ---------- pictures and materials ----------

F = 'modular_fort_01/textures/modular_fort_01_'
for name, p in (('Wall', F + 'wall'), ('Trim', F + 'trim'), ('Door', 'large_castle_door/textures/large_castle_door'), ('RockFaceA', 'rock_face_01/textures/rock_face_01'), ('RockFaceB', 'rock_face_02/textures/rock_face_02'), ('Boulder', 'rock_moss_set_02/textures/rock_moss_set_02')):
    for kind, end in (('Color', 'diff'), ('Normal', 'nor_gl'), ('ORM', 'rough' if name == 'Boulder' else 'arm')): picture(f'{p}_{end}_2k.jpg', name, kind)
for name in ('wall', 'trim'): picture(f'{F}{name}_disp_2k.jpg', name.capitalize(), 'Height')

# aim: the palette. The rock lies between CliffSnow and RockSnow, the masonry is a little greyer, its dressed stones lighter.
stone('Wall', 'Wall', (.389, .4, .423), (.183, .149, .103), .764, height=True, depth=.07, bump=1.2, rough=.84, grain=.22, contrast=.95)
stone('Trim', 'Trim', (.455, .465, .482), (.182, .15, .096), .625, height=True, depth=.03, bump=1.1, rough=.78, grain=.22, contrast=.8, snow_line=.55)
stone('RockFaceA', 'RockFaceA', (.377, .407, .461), (.17, .13, .078), .882, rough=.76, shade=.5, grain=.35, bump=1.15)
stone('RockFaceB', 'RockFaceB', (.377, .407, .461), (.19, .143, .071), .841, rough=.76, shade=.6, grain=.35, bump=1.15)
stone('Boulder', 'Boulder', (.42, .445, .485), (.093, .081, .052), .679, rough=.76, shade=0., grain=.3, bump=1.15, contrast=.75, drift=.35)
stone('Door', 'Door', (.3, .262, .232), (.084, .051, .034), .757, rough=.74, hue=.6, metal=1., grain=0., snow_line=.8, drift=.3)
# The rock of all cliffs in the snow, the same picture and the same colour as CliffSnow, but with snow on it.
stone('Cliff', 'Art/Land/Textures/Cliff_', (.362, .396, .464), (.097, .137, .182), .72, rough=.72, hue=1., contrast=1., grain=0., bump=1.25)


# ---------- how it stands together ----------

def fort_scene():
    """x along the wall, +z out to where one comes from. The land rises where Scripts/World/Fort.cs says so."""
    f = File()
    f.node('SnowFort', 'Node3D')

    def put(name, what, x, z, turn=0., y=0., parent='.', scale=1., lean=0.):
        m = about('y', math.radians(turn)) @ about('x', math.radians(lean)) * scale
        f.node(name, parent=parent, scene=f'Scenes/Fort/{what}.tscn', transform=f'Transform3D({numbers([m.reshape(-1)])}, {numbers([(x, y, z)])})')
    f.node('Ground', 'MeshInstance3D', '.', script=f.use('Scripts/World/FortGround.cs', 'Script'))
    for group in ('Walls', 'Cliffs', 'Boulders'): f.node(group, 'Node3D', '.')
    put('Gate', 'Gate', -8, 6, parent='Walls')
    put('DoorFrame', 'DoorFrame', -8, 5.1, y=.26, parent='Walls')
    put('DoorLeft', 'DoorLeft', -8 - .943 * 1.79, 5.14, 74, 2.46, 'Walls')
    put('DoorRight', 'DoorRight', -8 + .94 * 1.79, 5.14, -86, 2.46, 'Walls')
    put('WallToCliff', 'WallMerlons', -15.41, 6, parent='Walls')
    put('WallToTower', 'WallLoopholes', 3.115, 6, parent='Walls')
    put('Stairs', 'Stairs', 3.115, 3.451, parent='Walls')
    put('Tower', 'Tower', 17, 4.7, 11, parent='Walls')
    # The stone stands 1.8 m before the edge of the cliff.
    put('Back1', 'RockFaceA', 1.5, -11.2, parent='Cliffs')
    put('Back2', 'RockFaceB', 13.2, -11.2, -6, parent='Cliffs')
    put('Back3', 'RockFaceB', -9.6, -11, 4, parent='Cliffs')
    put('Side', 'RockFaceA', -15.7, -3.8, 90, parent='Cliffs')
    put('Front', 'RockFaceA', -24.5, 13.8, -4, parent='Cliffs')
    for k, (what, x, z, turn, sunk, size) in enumerate((
            ('BoulderA', 9.4, 8.6, 20, .3, 1.15), ('BoulderD', 7.2, 8.9, 140, .3, .8), ('BoulderB', 25.6, 9.4, 250, .35, 1.2), ('BoulderE', 23.6, 12.6, 75, .3, .9),
            ('BoulderC', -15.8, 12.2, 10, .35, 1.1), ('BoulderE', -13.6, 13.8, 200, .3, .75), ('BoulderA', 20.6, -9.2, 100, .35, 1.3), ('BoulderD', 17.9, -7.6, 310, .3, .9),
            ('BoulderB', -4.3, -8.9, 160, .3, .95), ('BoulderE', -13.2, -8.6, 45, .3, 1.1)), 1):
        put(f'Boulder{k}', what, x, z, turn, -sunk, 'Boulders', size, 5)
    f.scene('Scenes/Fort/SnowFort.tscn')


if everything or not os.path.exists(f'{here}/Scenes/Fort/SnowFort.tscn'): fort_scene()
