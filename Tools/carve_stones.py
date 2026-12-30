# Gives walls and columns real stones. Godot cuts no triangles on the graphics card, so the faces are cut finely here once, and
# every point is pushed out as far as the height map says; Godot makes the coarser versions for the distance at import.
#   blender -b --factory-startup -P Tools/carve_stones.py -- <this project> [names of models, or pictures]
# Without names it does all of it. Several of them may run side by side with different names.
# First it makes *_Relief.png out of the *_Depth.png of convert_textures.py, if there is one (it can go afterwards): how deep the stone is in red, and in green what is still
# missing once the mesh follows the rounded shape. relief.gdshader pretends that rest, so thin joints need no triangles.
# A model that is already carved (it has vertex colours) is left alone: to carve anew, take the plain one from convert_models.py.
import bpy, json, os, struct, sys, zlib
import numpy as np

here, *only = sys.argv[sys.argv.index('--') + 1:]
here = os.path.abspath(here).replace("\\", "/")
MODELS, PICTURES = here + '/Art/Ruins/Models/', here + '/Art/Ruins/Textures/'
LARGE = 60 / 33  # the arena scales these models up by that much
# For each material: its picture, how often it repeats on the model, and how many metres its stones stand out.
DEEP = {'FortWall': ('Masonry', .11), 'FortTrim': ('FortTrim', .045), 'Masonry': ('Masonry', .07), 'Paving': ('Paving', .05)}
CARVED = {n: LARGE for n in ('WallA', 'WallB', 'WallRuinA', 'WallRuinB', 'WallRuinC', 'Gate', 'Tower', 'Column', 'ColumnBrokenA', 'ColumnBrokenB', 'ColumnDrum')} | {'Rampart': 1., 'RampartHigh': 1.}
CARVED |= {'../../Land/Models/' + n: 1. for n in ('WallRuinA', 'WallRuinB', 'WallRuinC', 'ColumnBrokenA', 'ColumnBrokenB')}  # between the arenas they stand in their own size
PAVED = {'Rampart', 'RampartHigh'}  # elsewhere the paving lies on things too small for it
FINE, COARSE = .075, .2  # metres between two points at eye level and high above
ROUND = 32  # texels by which the mesh's version of the stones is smoother than the picture


def read_png(path):
    image = bpy.data.images.load(path)
    image.colorspace_settings.name = 'Non-Color'
    w, h = image.size
    a = np.empty(w * h * 4, np.float32)
    image.pixels.foreach_get(a)
    bpy.data.images.remove(image)
    return a.reshape(h, w, 4)[::-1, :, 0]


def write_png(path, a):
    h, w, _ = a.shape
    raw = np.concatenate([np.zeros((h, 1), np.uint8), a.reshape(h, w * 3)], 1).tobytes()
    part = lambda kind, data: struct.pack('>I', len(data)) + kind + data + struct.pack('>I', zlib.crc32(kind + data))
    with open(path, 'wb') as f:
        f.write(b'\x89PNG\r\n\x1a\n' + part(b'IHDR', struct.pack('>IIBBBBB', w, h, 8, 2, 0, 0, 0)) + part(b'IDAT', zlib.compress(raw, 6)) + part(b'IEND', b''))


def smooth(low, high, x):
    t = np.clip((x - low) / (high - low), 0, 1)
    return t * t * (3 - 2 * t)


SMOOTHED = {}
SPARE = .2  # how far below the mesh the pretended surface may begin, so that sharp edges can stand above the rounded ones
for name in ('Masonry', 'FortTrim', 'Paving'):
    if os.path.exists(f'{PICTURES}{name}_Depth.png'):
        h = 1 - read_png(f'{PICTURES}{name}_Depth.png')
        h = smooth(.05, .66, h) * .72 + h * .28  # steep joints between flat faces, whatever the scan measured
    else: h = 1 - read_png(f'{PICTURES}{name}_Relief.png')
    f = [np.fft.fftfreq(n)[:, None] if i == 0 else np.fft.rfftfreq(n)[None] for i, n in enumerate(h.shape)]
    soft = np.fft.irfft2(np.fft.rfft2(h) * np.exp(-2 * (np.pi * ROUND) ** 2 * (f[0] ** 2 + f[1] ** 2)), h.shape)
    SMOOTHED[name] = soft, float(soft.mean())
    if only and 'pictures' not in only: continue
    out = np.stack([1 - h, SPARE - (h - soft), h * 0], -1)
    write_png(f'{PICTURES}{name}_Relief.png', (np.clip(out, 0, 1) * 255 + .5).astype(np.uint8))
    print(name, 'mean', round(float(soft.mean()), 3), 'range', round(float(soft.min()), 3), round(float(soft.max()), 3))


def sample(picture, uv):
    a = SMOOTHED[picture][0]
    h, w = a.shape
    x, y = uv[:, 0] * w - .5, uv[:, 1] * h - .5
    i, k = np.floor(x).astype(int), np.floor(y).astype(int)
    u, v = x - i, y - k
    at = lambda dx, dy: a[(k + dy) % h, (i + dx) % w]
    return (at(0, 0) * (1 - u) + at(1, 0) * u) * (1 - v) + (at(0, 1) * (1 - u) + at(1, 1) * u) * v


# ---------- glTF ----------

KIND = {5121: np.uint8, 5123: np.uint16, 5125: np.uint32, 5126: np.float32}
WIDE = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3, 'VEC4': 4}


def load(path):
    data = open(path, 'rb').read()
    size = struct.unpack('<I', data[12:16])[0]
    g = json.loads(data[20:20 + size])
    return g, data[28 + size:]


def values(g, blob, index):
    a = g['accessors'][index]
    view = g['bufferViews'][a['bufferView']]
    n = WIDE[a['type']]
    return np.frombuffer(blob, KIND[a['componentType']], a['count'] * n, view.get('byteOffset', 0) + a.get('byteOffset', 0)).reshape(a['count'], n)


def save(path, old, parts):
    g = {'asset': {'version': '2.0', 'generator': 'carve_stones.py'}, 'scene': 0, 'scenes': [{'nodes': [0]}], 'nodes': old['nodes'], 'materials': old['materials'], 'accessors': [], 'bufferViews': []}
    blob = bytearray()

    def put(a, kind, target, **more):
        while len(blob) % 4: blob.append(0)
        code = next(k for k, v in KIND.items() if v == a.dtype.type)
        g['bufferViews'].append({'buffer': 0, 'byteOffset': len(blob), 'byteLength': a.nbytes, 'target': target})
        g['accessors'].append({'bufferView': len(g['bufferViews']) - 1, 'componentType': code, 'count': len(a), 'type': kind, **more})
        blob.extend(a.tobytes())
        return len(g['accessors']) - 1
    primitives = []
    for p in parts:
        at = p['at'].astype(np.float32)
        primitives.append({'material': p['material'], 'attributes': {
            'POSITION': put(at, 'VEC3', 34962, min=at.min(0).tolist(), max=at.max(0).tolist()), 'NORMAL': put(p['normal'].astype(np.float32), 'VEC3', 34962),
            'TEXCOORD_0': put(p['uv'].astype(np.float32), 'VEC2', 34962), 'COLOR_0': put(p['color'], 'VEC4', 34962, normalized=True)},
            'indices': put(p['faces'].reshape(-1).astype(np.uint32 if len(at) > 65535 else np.uint16), 'SCALAR', 34963)})
    g['meshes'] = [{'name': old['meshes'][0]['name'], 'primitives': primitives}]
    while len(blob) % 4: blob.append(0)
    g['buffers'] = [{'byteLength': len(blob)}]
    text = json.dumps(g, separators=(',', ':')).encode()
    text += b' ' * (-len(text) % 4)
    with open(path, 'wb') as f:
        f.write(struct.pack('<4sII', b'glTF', 2, 28 + len(text) + len(blob)) + struct.pack('<I4s', len(text), b'JSON') + text + struct.pack('<I4s', len(blob), b'BIN\0') + blob)


# ---------- carving ----------


def spots(at):
    """Points in the same place belong together, whatever the file made of them."""
    _, first, spot = np.unique(np.round(at * 5000).astype(np.int64), axis=0, return_index=True, return_inverse=True)
    return spot.reshape(-1), len(first)


def edge_keys(faces, spot):
    a = spot[faces]
    b = np.roll(a, -1, 1)
    return np.minimum(a, b).astype(np.int64) << 32 | np.maximum(a, b)


def carve(name):
    scale = CARVED[name]
    g, blob = load(MODELS + name + '.glb')
    prims = g['meshes'][0]['primitives']
    if 'COLOR_0' in prims[0]['attributes']:
        return print(name, 'is carved already')
    at, normal, uv, faces, of = [], [], [], [], []
    names = [m['name'].replace('Large', '') for m in g['materials']]
    start = 0
    for p in prims:
        a = p['attributes']
        at.append(values(g, blob, a['POSITION'])); normal.append(values(g, blob, a['NORMAL'])); uv.append(values(g, blob, a['TEXCOORD_0']))
        f = values(g, blob, p['indices']).reshape(-1, 3).astype(np.int64)
        faces.append(f + start); of.append(np.full(len(f), p['material']))
        start += len(at[-1])
    at, normal, uv, faces, of = (np.concatenate(x) for x in (at, normal, uv, faces, of))
    at, normal, uv = at.astype(np.float64) * scale, normal.astype(np.float64), uv.astype(np.float64)
    deep = np.array([n in DEEP and (n != 'Paving' or name in PAVED) for n in names])
    wall = os.path.basename(name).startswith('Wall') or name == 'Gate'

    # Always the longest edge of a triangle in two, decided for a place, so that whatever shares an edge cuts it alike.
    for _ in range(60):
        spot, _n = spots(at)
        a = at[faces]
        b = np.roll(a, -1, 1)
        length, middle = np.linalg.norm(a - b, axis=2), (a + b) / 2
        limit = np.interp(middle[..., 1], (5, 16), (FINE, COARSE)) * 1.35
        if name == 'Tower': limit *= 2  # it stands behind the walls
        side = np.cross(a[:, 1] - a[:, 0], a[:, 2] - a[:, 0])
        side /= np.maximum(np.linalg.norm(side, axis=1), 1e-12)[:, None]
        if wall: limit = np.where((side[:, 2] < -.5)[:, None], 1.2, limit)  # nobody ever gets to see the back
        longest = length.argmax(1)
        row = np.arange(len(faces))
        wants = deep[of] & (length[row, longest] > limit[row, longest])
        if not wants.any(): break
        keys = edge_keys(faces, spot)
        cut = np.isin(keys, np.unique(keys[row, longest][wants]))
        # One point for each edge of each face's own corners: two sides of a seam get one each.
        v, w = faces, np.roll(faces, -1, 1)
        own = np.minimum(v, w) << 32 | np.maximum(v, w)
        new, back = np.unique(own[cut], return_inverse=True)
        i, k = new >> 32, new & 0xffffffff
        n = normal[i] + normal[k]
        mid = np.full(faces.shape, -1, np.int64)
        mid[cut] = back.reshape(-1) + len(at)
        at, uv = np.concatenate([at, (at[i] + at[k]) / 2]), np.concatenate([uv, (uv[i] + uv[k]) / 2])
        normal = np.concatenate([normal, n / np.maximum(np.linalg.norm(n, axis=1), 1e-9)[:, None]])
        # Turned until the cut edges come first.
        for _t in range(2):
            turn = ~((mid[:, 0] >= 0) & ((mid[:, 1] >= 0) | (mid[:, 2] < 0))) & (mid >= 0).any(1)
            faces[turn], mid[turn] = np.roll(faces[turn], -1, 1), np.roll(mid[turn], -1, 1)
        count = (mid >= 0).sum(1)
        out, kinds = [faces[count == 0]], [of[count == 0]]

        def add(which, *corners):
            out.append(np.stack(corners, 1)); kinds.append(of[which])
        s = count == 1; (a_, b_, c_), ab = faces[s].T, mid[s, 0]
        add(s, a_, ab, c_); add(s, ab, b_, c_)
        s = count == 2; (a_, b_, c_), ab, bc = faces[s].T, mid[s, 0], mid[s, 1]
        add(s, ab, b_, bc)
        short = np.linalg.norm(at[a_] - at[bc], axis=1) < np.linalg.norm(at[ab] - at[c_], axis=1)
        add(s, a_, ab, np.where(short, bc, c_)); add(s, np.where(short, a_, ab), bc, c_)
        s = count == 3; (a_, b_, c_), (ab, bc, ca) = faces[s].T, mid[s].T
        add(s, a_, ab, ca); add(s, ab, b_, bc); add(s, ca, bc, c_); add(s, ab, bc, ca)
        faces, of = np.concatenate(out), np.concatenate(kinds)

    # Where a surface ends or another material begins nothing moves, and close to it only a little.
    spot, places = spots(at)
    keys = edge_keys(faces, spot)
    each, times = np.unique(keys, return_counts=True)
    ends = each[times != 2]
    still = np.zeros(places, bool)
    still[ends >> 32] = still[ends & 0xffffffff] = True
    still[spot[faces[~deep[of]]].reshape(-1)] = True
    where = np.zeros((places, 3)); where[spot] = at
    from mathutils import kdtree
    tree = kdtree.KDTree(int(still.sum()) or 1)
    for i, p in enumerate(where[still]): tree.insert(p, i)
    tree.balance()
    away = np.array([tree.find(p)[2] for p in where]) if still.any() else np.full(places, 9.)
    free = smooth(0, .14, away)
    free[still] = 0
    free *= smooth(0, .1, where[:, 1])  # it stands firmly on the ground
    if wall: free *= smooth(0, .12, scale * 3.705 - np.abs(where[:, 0]))  # and meets its neighbours

    height, weight, way = np.zeros(places), np.zeros(places), np.zeros((places, 3))
    for i, n in enumerate(names):
        if not deep[i]: continue
        picture, out_ = DEEP[n]
        mine = np.unique(faces[of == i])
        repeat = 2 if name in CARVED and scale > 1 else 1  # uv1_scale of the large materials
        h = (sample(picture, uv[mine] * repeat) - SMOOTHED[picture][1]) * out_
        np.add.at(height, spot[mine], h); np.add.at(weight, spot[mine], 1)
    np.add.at(way, spot, normal)
    way /= np.maximum(np.linalg.norm(way, axis=1), 1e-9)[:, None]
    push = height / np.maximum(weight, 1) * free
    at = (at + (way * push[:, None])[spot]) / scale
    # Red: 0 where the mesh has the shape of the stones, 1 where all of it has to be pretended.
    color = np.full((len(at), 4), 255, np.uint8)
    color[:, 0] = np.round(255 * (1 - free[spot]))

    parts = []
    for p in prims:
        f = faces[of == p['material']]
        used, f = np.unique(f, return_inverse=True)
        parts.append(dict(material=p['material'], at=at[used], normal=normal[used], uv=uv[used], color=color[used], faces=f.reshape(-1, 3)))
    save(MODELS + name + '.glb', g, parts)
    print(name, len(faces), 'triangles,', len(at), 'points, moved', round(float(push.min()), 3), round(float(push.max()), 3), 'open edges', len(ends), 'splinters', int((np.linalg.norm(np.cross(at[faces[:, 1]] - at[faces[:, 0]], at[faces[:, 2]] - at[faces[:, 0]]), axis=1) < 1e-7).sum()), os.path.getsize(MODELS + name + '.glb') // 1024, 'KB')


for name in only or CARVED:
    if name != 'pictures': carve(name)
