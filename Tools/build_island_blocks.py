"""The places of the island made of building blocks, see build_blocks.py: for every scene of Scenes/Modules, Land, Biomes and Fort that is built
of stone, wood or iron there is one of the same name under Scenes/Blocks. Scripts/World/Blocks.cs puts these in place of the finished ones.

    blender -b --factory-startup -P Tools/build_island_blocks.py -- [names, such as Modules/Tower]

Each is made from the finished scene: lights, flames, scripts, markers and movements are taken over as they are, only the model is another one,
and where the new shape differs, what bodies touch. So every place keeps its size, its ways through and its heights.
"""
import math, random, re, struct, json, sys
from pathlib import Path
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
import build_blocks as kit
from build_blocks import Block, WHITE, EDGE, FLOOR, GREY, CORE, GAP, DEEP, CUT, split, corners, number, here

GLOW = 'Glow'  # in place of a tone: what glows
L = 1.818182   # how much larger the arenas are than they were drawn up

made = {}
def island(*names):
    def note(make):
        for name in names: made[name] = make
        return make
    return note


class Island(Block):
    """like: the finished scene, without folder Scenes and ending."""
    def __init__(self, like):
        super().__init__(like)
        self.old = Path(here / f'Scenes/{like}.tscn').read_text(encoding='utf-8')
        self.swap = {}      # other models of the scene: which file, and the block that comes instead (None: nothing)
        self.hides = None   # the box that hides what is behind it: x0, x1, y0, y1, z

    # ---- shapes the kit does not have

    def slab(self, outline, front, back, colour=WHITE, cut=CUT):
        """An outline of X and Y as deep as the wall there: front and back give Z for a height."""
        import bmesh
        bm = bmesh.new()
        rings = [[bm.verts.new((x, y, at(y))) for x, y in outline] for at in (back, front)]
        for ring in rings: bm.faces.new(ring)
        for i in range(len(outline)):
            k = (i + 1) % len(outline)
            bm.faces.new((rings[0][i], rings[0][k], rings[1][k], rings[1][i]))
        self.take(bm, colour, cut)

    def lathe(self, line, colour=WHITE, cut=.03, x=0, z=0, sides=48):
        """line: radius and height, from below to above."""
        import bmesh
        bm = bmesh.new()
        rings = [[bm.verts.new((x + r * math.cos(a), y, z + r * math.sin(a))) for a in np.linspace(0, math.tau, sides, endpoint=False)] for r, y in line]
        bm.faces.new(rings[0]); bm.faces.new(rings[-1])
        for low, high in zip(rings, rings[1:]):
            for i in range(sides): bm.faces.new((low[i], low[(i + 1) % sides], high[(i + 1) % sides], high[i]))
        self.take(bm, colour, cut)

    def beam(self, a, b, wide, colour=GREY, cut=.03, tall=None, sides=0):
        """From one point to another, square or round."""
        a, b = np.array(a, float), np.array(b, float)
        way = (b - a) / np.linalg.norm(b - a)
        side = np.cross(way, (0, 1, 0)) if abs(way[1]) < .98 else np.array((1., 0, 0))
        side /= np.linalg.norm(side)
        up = np.cross(side, way)
        if sides: ring = [side * math.cos(t) * wide / 2 + up * math.sin(t) * wide / 2 for t in np.linspace(0, math.tau, sides, endpoint=False)]
        else: ring = [side * s * wide / 2 + up * u * (tall or wide) / 2 for s, u in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
        points = [tuple(p + r) for p in (a, b) for r in ring]
        self.hull(points, colour, cut)
        return points

    def scale(self, k, flat=False):
        k = np.array((k, 1, k)) if flat else k
        self.meshes = [(m[0] * k, m[1], m[2], m[3]) for m in self.meshes]
        self.bodies = [[tuple(np.array(p) * k) for p in b] for b in self.bodies]
        return self

    # ---- the finished scene

    def shapes(self):
        """What bodies touch in it, as clouds of points. Boxes and round ones too."""
        subs = {m[2]: (m[1], m[3]) for m in re.finditer(r'\[sub_resource type="(\w+)" id="([^"]*)"\]\n((?:[^\[\n][^\n]*\n)*)', self.old)}
        out = []
        for m in re.finditer(r'\[node name="[^"]*" type="CollisionShape3D"[^\n]*\n((?:[^\[\n][^\n]*\n)*)', self.old):
            t = re.search(r'Transform3D\(([^)]*)\)', m[1])
            t = np.array([float(v) for v in t[1].split(',')]) if t else np.array([1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0.])
            kind, text = subs[re.search(r'SubResource\("([^"]*)"', m[1])[1]]
            if 'Convex' in kind: p = np.array([float(v) for v in re.search(r'Array\(([^)]*)\)', text)[1].split(',')]).reshape(-1, 3)
            elif 'Box' in kind:
                x, y, z = (float(v) / 2 for v in re.search(r'Vector3\(([^)]*)\)', text)[1].split(','))
                p = np.array(corners(-x, x, -y, y, -z, z))
            else: continue
            out.append(p @ t[:9].reshape(3, 3).T + t[9:])
        return out

    # ---- its files

    def save(self):
        glb(here / f'Art/Blocks/{self.name}.glb', [(self.name.split('/')[-1], self.meshes)])
        head, *parts = re.split(r'\n(?=\[)', self.old.replace('\r\n', '\n'))
        parts = [p.strip() + '\n' for p in parts]
        ext = {re.search(r' id="([^"]*)"', p)[1]: re.search(r'path="([^"]*)"', p)[1] for p in parts if p.startswith('[ext_resource')}
        out, new = [], []
        main = next(re.search(r'instance=ExtResource\("([^"]*)"', p)[1] for p in parts if re.match(r'\[node name="(Model|Near|FirePit)" parent="(?:\.|Grille)"', p))
        for p in parts:
            if p.startswith('[editable') or p.startswith('[node name="Far"') or re.match(r'\[node [^\n]*index="0"', p): continue
            if self.bodies and re.match(r'\[node [^\n]*type="CollisionShape3D" parent="\."', p): continue
            if self.hides and 'type="OccluderInstance3D"' in p: continue
            it = re.search(r'instance=ExtResource\("([^"]*)"', p)
            if it and it[1] == main and 'transform = ' in p: p = re.sub(r'transform = [^\n]*\n', '', p)
            file = ext[it[1]].split('/')[-1][:-4] if it and ext[it[1]].endswith('.glb') else None
            if file in self.swap:
                if self.swap[file] is None: continue
                p = re.sub(r'transform = Transform3D\(1\.8[^\n]*\n', '', p)
            out.append(p)
        for i, p in enumerate(out):
            if not p.startswith('[ext_resource'): continue
            path = re.search(r'path="([^"]*)"', p)[1]
            file, to = path.split('/')[-1][:-4], None
            if f' id="{main}"' in p: to = f'res://Art/Blocks/{self.name}.glb'
            elif path.endswith('.glb') and self.swap.get(file): to = f'res://Art/Blocks/{self.swap[file]}.glb'
            elif path.startswith('res://Scenes/') and path[13:-5] in made: to = 'res://Scenes/Blocks/' + path[13:]
            if to: out[i] = p.replace(path, to)
        for i, b in enumerate(self.bodies, 1):
            out.append(f'[sub_resource type="ConvexPolygonShape3D" id="Body{i}"]\npoints = PackedVector3Array({", ".join(number(v) for q in b for v in q)})\n')
            out.append(f'[node name="Shape{i if i > 1 else ""}" type="CollisionShape3D" parent="."]\nshape = SubResource("Body{i}")\n')
        if self.hides:
            x0, x1, y0, y1, z = self.hides
            out.append(f'[sub_resource type="BoxOccluder3D" id="Hidden"]\nsize = Vector3({number(x1 - x0)}, {number(y1 - y0)}, 0.6)\n')
            out.append(f'[node name="Hides" type="OccluderInstance3D" parent="."]\ntransform = Transform3D(1, 0, 0, 0, 1, 0, 0, 0, 1, {number((x0 + x1) / 2)}, {number((y0 + y1) / 2)}, {number(z)})\noccluder = SubResource("Hidden")\n')
        while True:  # nothing is left in it that nobody uses
            whole = '\n'.join(out)
            idle = [p for p in out if (m := re.match(r'\[(ext|sub)_resource .*? id="([^"]*)"\]', p)) and f'{"Ext" if m[1] == "ext" else "Sub"}Resource("{m[2]}")' not in whole]
            if not idle: break
            out = [p for p in out if p not in idle]
        out.sort(key=lambda p: 0 if p.startswith('[ext') else 1 if p.startswith('[sub') else 2)
        scene = here / f'Scenes/Blocks/{self.name}.tscn'
        scene.parent.mkdir(parents=True, exist_ok=True)
        scene.write_text('[gd_scene format=3]\n\n' + '\n'.join(out), encoding='utf-8', newline='\n')
        points = np.concatenate([m[0] for m in self.meshes])
        print('BLOCK', self.name, sum(len(m[2]) for m in self.meshes), 'triangles', len(self.bodies), 'bodies', points.min(0).round(2), points.max(0).round(2), flush=True)


def glb(file, things):
    """things: name and meshes of each."""
    data, views, accessors, nodes, meshes = [], [], [], [], []
    size = 0
    def add(array, kind, code, target, ends=False):
        nonlocal size
        views.append({'buffer': 0, 'byteOffset': size, 'byteLength': array.nbytes, 'target': target})
        accessors.append({'bufferView': len(views) - 1, 'componentType': code, 'count': array.size if kind == 'SCALAR' else len(array), 'type': kind,
                          **({'min': array.min(0).tolist(), 'max': array.max(0).tolist()} if ends else {})})
        data.append(array.tobytes()); size += array.nbytes
        return len(accessors) - 1
    for name, parts in things:
        surfaces = []
        for k, some in enumerate(([m for m in parts if m[3] != GLOW], [m for m in parts if m[3] == GLOW])):
            if not some: continue
            points = np.concatenate([m[0] for m in some]).astype('<f4')
            normals = np.concatenate([m[1] for m in some]).astype('<f4')
            base = np.cumsum([0] + [len(m[0]) for m in some])
            index = np.concatenate([m[2] + b for m, b in zip(some, base)]).astype('<u4')
            a, b, c = (points[index[:, i]] for i in range(3))
            wrong = (np.cross(b - a, c - a) * (normals[index[:, 0]] + normals[index[:, 1]] + normals[index[:, 2]])).sum(1) < 0
            index[wrong] = index[wrong][:, ::-1]
            laid = {'POSITION': add(points, 'VEC3', 5126, 34962, True), 'NORMAL': add(normals, 'VEC3', 5126, 34962)}
            if k == 0: laid['COLOR_0'] = add(np.concatenate([np.tile([m[3]] * 3 + [1], (len(m[0]), 1)) for m in some]).astype('<f4'), 'VEC4', 5126, 34962)
            surfaces.append({'attributes': laid, 'indices': add(index.reshape(-1), 'SCALAR', 5125, 34963), 'material': k})
        nodes.append({'name': name, 'mesh': len(meshes)})
        meshes.append({'name': name, 'primitives': surfaces})
    data = b''.join(data)
    out = {'asset': {'version': '2.0', 'generator': 'Tools/build_island_blocks.py'}, 'scene': 0, 'scenes': [{'name': file.stem, 'nodes': list(range(len(nodes)))}],
           'nodes': nodes, 'materials': [{'name': n, 'pbrMetallicRoughness': {'metallicFactor': 0, 'roughnessFactor': .75}} for n in ('Block', 'Glow')],
           'meshes': meshes, 'accessors': accessors, 'bufferViews': views, 'buffers': [{'byteLength': len(data)}]}
    text = json.dumps(out, separators=(',', ':')).encode()
    text += b' ' * (-len(text) % 4)
    file.parent.mkdir(parents=True, exist_ok=True)
    file.write_bytes(struct.pack('<4sII', b'glTF', 2, 28 + len(text) + len(data)) + struct.pack('<I4s', len(text), b'JSON') + text + struct.pack('<I4s', len(data), b'BIN\0') + data)
    ticket = file.with_suffix('.glb.import')
    block = kit.IMPORT[kit.IMPORT.index('"Block"'):kit.IMPORT.index('}\n}\n}')] + '}'
    if not ticket.exists(): ticket.write_text(kit.IMPORT.replace(block, block + ',\n' + block.replace('"Block"', '"Glow"').replace('Block.tres', 'Glow.tres')), encoding='utf-8', newline='\n')


def shards(name, wide, high, deep, parts, seed, colour=WHITE):
    """What it falls to: rough pieces that together fill it."""
    dice, some = random.Random(seed), []
    nx, ny, nz = parts
    for i in range(nx):
        for j in range(ny):
            for k in range(nz):
                b = Block('')
                at = [(-wide / 2 + wide * (i + .5) / nx), high * (j + .5) / ny, (-deep / 2 + deep * (k + .5) / nz)]
                size = (wide / nx, high / ny, deep / nz)
                b.hull([tuple(at[n] + c[n] * size[n] * dice.uniform(.36, .5) for n in range(3)) for c in corners(-1, 1, -1, 1, -1, 1)], colour, .02)
                some.append((f'Piece{len(some)}', b.meshes))
    glb(here / f'Art/Blocks/Modules/{name}.glb', some)


# ---------- walls ----------

LEVELS = [0, 1.0] + [1.0 + 1.48 * k for k in range(1, 8)] + [12.3, 12.87]  # the courses of the fortress; the last one is a slab
X = 6.942  # half as wide as a wall


def bond(b, x0, x1, levels, front, back, stand, low=0, cap=None):
    """Courses of large stones in bond. stand: how many courses still stand in each of the equal pieces of its length. cap: tone of the top one."""
    n = len(stand)
    xs = np.linspace(x0, x1, n + 1)
    g = GAP / 2
    inset = lambda at, s: (lambda y: at(y) + s * DEEP)
    for r in range(low, len(levels) - 1):
        y0, y1 = levels[r], levels[r + 1]
        first = [(i, i + 1) for i in range(0, n, 2)] if (r - low) % 2 == 0 else [(0,)] + [(i, i + 1) for i in range(1, n, 2)]
        for group in first:
            up = [i for i in group if i < n and stand[i] > r]
            if not up: continue
            top = all(stand[i] == r + 1 for i in up)
            tone = cap if cap is not None and top else EDGE if top and stand[up[0]] < len(levels) - 1 else WHITE
            foot = .05 if r == 0 else 0
            a, c, lo, hi = xs[up[0]] + g, xs[up[-1] + 1] - g, y0 + (g if r > low or low else 0), y1 - g
            b.slab([(a, lo), (c, lo), (c, hi), (a, hi)], (lambda y: front(y) + foot), (lambda y: back(y) - foot), tone)
    for i in range(n):
        if stand[i] <= low: continue
        a = xs[i] + (DEEP if i == 0 or stand[i - 1] < stand[i] else -.001)
        c = xs[i + 1] - (DEEP if i == n - 1 or stand[i + 1] < stand[i] else -.001)
        lo, hi = levels[low] + .02, levels[stand[i]] - .1
        b.slab([(a, lo), (c, lo), (c, hi), (a, hi)], inset(front, -1), inset(back, 1), CORE, 0)
    i = 0
    while i < n:
        k = i
        while k + 1 < n and stand[k + 1] == stand[i]: k += 1
        if stand[i] > low:
            y0, y1 = levels[low], levels[stand[i]] - g
            b.body([(x, y, at(y)) for x in (xs[i], xs[k + 1]) for y in (y0, y1) for at in (front, back)])
        i = k + 1


plumb = lambda z: lambda y: z
def lean(y0, z0, y1, z1): return lambda y: z0 + (z1 - z0) * (y - y0) / (y1 - y0)
BACK = lean(0, -4.63, 12.87, -2.94)


def crown(b, merlons):
    """The parapet of the fortress, and what stands on it."""
    for a, c in split(-X, X, (2, 3, 3, 2)): b.box(a, c, 12.87 + GAP, 14.11, -2.95, -.75, EDGE if not merlons else WHITE)
    b.touch(-X, X, 12.7, 14.11, -2.95, -.75)
    if merlons:
        for s in (-1, 1):
            points = [(s * x, y, z) for x in (1.49, 5.40) for y, z in ((14.11 + GAP, -2.95), (14.11 + GAP, -.95), (15.0, -2.95), (15.6, -.95))]
            b.hull(points, EDGE, body=True)


@island('Modules/WallA')
def WallA(b):
    bond(b, -X, X, LEVELS, plumb(0), BACK, [len(LEVELS) - 1] * 8, cap=EDGE)
    crown(b, False)

@island('Modules/WallB')
def WallB(b):
    bond(b, -X, X, LEVELS, plumb(0), BACK, [len(LEVELS) - 1] * 8, cap=EDGE)
    crown(b, True)


@island('Modules/WallRuinA', 'Modules/WallRuinB', 'Modules/WallRuinC', 'Land/WallRuinA', 'Land/WallRuinB', 'Land/WallRuinC')
def WallRuin(b):
    k = 1 if b.name.startswith('Modules') else 1 / L
    half = X if k == 1 else 3.725
    levels = [y * k for y in LEVELS[:-2]] + [12.87 * k]
    olds = b.shapes()
    stand = []
    for x in np.linspace(-half, half, 17)[1::2]:
        tops = [p[:, 1].max() for p in olds if p[:, 0].min() <= x <= p[:, 0].max()]
        stand.append(max(1, int(np.argmin([abs(np.mean(tops) - y) for y in levels]))))
    bond(b, -half, half, levels, plumb(0), lambda y: BACK(y / k) * k, stand)
    best = max(((c - a) * min(stand[a:c]), a, c) for a in range(8) for c in range(a + 1, 9))
    step = half / 4
    b.hides = (-half + best[1] * step + .2, -half + best[2] * step - .2, 0, levels[min(stand[best[1]:best[2]])] - .2, -.45)


def pointed(b, a, spring, rise, thick, z0, z1, n, upto=1.0, sides=(1, -1), bodies=False, key=EDGE):
    """An arch of two bows, or a round one where it rises as high as it is wide on one side. a: half the opening. upto: how much of it still stands."""
    d = (rise * rise - a * a) / (2 * a)
    R, S = a + d, a + d + thick
    ti, to = math.atan2(rise, d), math.acos(d / S)
    for s in sides:
        for i in range(n):
            f0, f1 = i / n, (i + 1) / n
            if f1 > upto + 1e-6: break
            g = GAP / 2 / R
            inner = [(s * (R * math.cos(t) - d), spring + R * math.sin(t)) for t in np.linspace(f0 * ti + g, f1 * ti - g, 6)]
            outer = [(s * (S * math.cos(t) - d), spring + S * math.sin(t)) for t in np.linspace(f0 * to + g, f1 * to - g, 6)]
            b.prism(inner + outer[::-1], z0, z1, key if i == n - 1 and upto == 1 else WHITE)
            if bodies: b.body([(x, y, z) for x, y in (inner[0], inner[-1], outer[0], outer[-1], outer[3]) for z in (z0, z1)])
    return lambda x: spring + math.sqrt(max(0, S * S - (abs(x) + d) ** 2))


def gateway(b, X, levels, front, back, half, foot):
    """A wall with a round arch in it. levels[5] is where the arch begins, levels[8] the course above it."""
    spring, over = levels[5], levels[8]
    thick = over - spring - half
    for s in (-1, 1):
        x0, x1 = sorted((s * half, s * X))
        bond(b, x0, x1, levels[:6], front, back, [5, 5])
        # Between the arch and the next course.
        at = [(s * (half + thick + GAP) * math.cos(t), spring + (half + thick + GAP) * math.sin(t)) for t in np.linspace(0, math.pi / 2 - .01, 14)]
        b.slab([(s * (X - GAP / 2), spring + GAP / 2)] + [(x, max(y, spring + GAP / 2)) for x, y in at] + [(s * GAP / 2, over - GAP / 2), (s * (X - GAP / 2), over - GAP / 2)], front, back)
        rim = [(s * half * math.cos(t), spring + half * math.sin(t)) for t in np.linspace(0, math.pi / 2, 6)]
        for (xa, ya), (xb, yb) in zip(rim, rim[1:]): b.body([(x, y, z(y)) for x, y in ((xa, ya), (xb, yb), (xa, over + .1), (xb, over + .1)) for z in (front, back)])
        b.body([(s * x, y, z(y)) for x in (half, X) for y in (spring - .1, over + .1) for z in (front, back)])
    n = 11
    for i in range(n):
        a0, a1 = math.pi * i / n + GAP / 2 / half, math.pi * (i + 1) / n - GAP / 2 / half
        b.slab([(r * math.cos(t), spring + r * math.sin(t)) for r, way in ((half, 1), (half + thick, -1)) for t in np.linspace(a0, a1, 6)[::way]],
               lambda y: front(y) + .05, lambda y: back(y) - .05, EDGE if i == n // 2 else WHITE)
    bond(b, -X, X, levels, front, back, [len(levels) - 1] * 8, low=8, cap=EDGE)


@island('Modules/Gate')
def Gate(b):
    gateway(b, X, LEVELS, plumb(0), BACK, 3.4, 0)
    crown(b, True)
    for a, c in split(-3.35, 3.35, (1, 1, 1)): b.box(a, c, -.2, .47, -4.71 + GAP, -.01 - GAP, EDGE, .03)
    b.box(-3.3, 3.3, -.2, .44, -4.6, -.1, CORE, 0)


@island('Modules/Portcullis')
def Portcullis(b):
    # The grille. Its feet are pointed.
    for x in np.linspace(-3.15, 3.15, 8): b.hull([(x + s * .11, y, -1.636 + t * .11) for s in (-1, 1) for t in (-1, 1) for y in (.35, 10.15)] + [(x, -.05, -1.636)], GREY, .02)
    for y in np.linspace(.9, 9.6, 7): b.box(-3.42, 3.42, y - .1, y + .1, -1.636 - .16, -1.636 + .16, GREY, .025)
    step = Block('')
    for a, c in split(-3.2, 3.2, (1, 1)): step.box(a, c, -.3, .235, -.3, .3, EDGE, .03)
    glb(here / 'Art/Blocks/Modules/GateStep.glb', [('GateStep', step.meshes)])
    b.swap = {'GateStep': 'Modules/GateStep'}


FORT = [y * 7.08 / 12.87 for y in LEVELS]

def fort(b, half, n):
    bond(b, -half, half, FORT, lean(0, 0, 7.08, -.93), plumb(-2.55), [len(FORT) - 1] * n, cap=EDGE)
    parapet(b, half, n)

def parapet(b, half, n):
    for a, c in split(-half, half, [1] * (n // 2)): b.hull([(x, y, z) for x in (a, c) for y, z in ((7.08 + GAP, -.93), (7.08 + GAP, -2.14), (7.72, -.93), (7.78, -2.14))])
    b.body([(x, y, z) for x in (-half, half) for y, z in ((6.98, -.93), (6.98, -2.14), (7.72, -.93), (7.78, -2.14))])
    for x in ((-1.88, 1.83) if n == 8 else (-5.58, -1.88, 1.83, 5.54)):
        b.hull([(x + s * 1.17, y, z) for s in (-1, 1) for y, z in ((7.78 + GAP, -.93), (7.78 + GAP, -2.03), (8.25, -.93), (8.58, -2.03))], EDGE, body=True)

@island('Fort/WallMerlons')
def WallMerlons(b): fort(b, 3.71, 8)
@island('Fort/WallLoopholes')
def WallLoopholes(b): fort(b, 7.41, 16)

@island('Fort/Gate')
def FortGate(b):
    gateway(b, 3.71, FORT, lean(0, 0, 7.08, -.93), plumb(-2.55), 1.82, 0)
    parapet(b, 3.71, 8)
    sill = next(p for p in b.shapes() if p[:, 1].min() < -.1)
    b.hull([tuple(p) for p in sill], EDGE, .03, True)


@island('Fort/Stairs')
def FortStairs(b):
    # Up from X -8.6 to 3.6, then a landing. The ramp under the feet stays as it was, the steps lie in it.
    for p in b.shapes(): b.body(p)
    n, x0, x1, top = 34, -7.41, 3.5, 7.08
    line = lambda x: -.3 + 7.38 * (x + 8.6) / 12.2
    for i in range(n):
        a, c = x0 + (x1 - x0) * i / n, x0 + (x1 - x0) * (i + 1) / n
        b.box(a, c + .02, max(0, line(a) - .8), line(c), -3.0 + GAP, -.52 - GAP, EDGE if i % 2 else WHITE, .02)
    rows = [0] + [top * k / 5 for k in range(1, 5)] + [top]
    for (y0, y1), odd in zip(zip(rows, rows[1:]), (0, 1, 0, 1, 0)):
        for a, c in split(x0, 7.41, [2] * 4 if odd else [1, 2, 2, 2, 1]):
            for z0, z1 in ((-3.54, -3.0), (-.52, 0)):
                cut = [(x, y) for x, y in ((a, y0 + GAP / 2), (c, y0 + GAP / 2), (c, min(y1 - GAP / 2, line(c) + .3 if c < x1 else 99)), (a, min(y1 - GAP / 2, line(a) + .3 if a < x1 else 99)))]
                if cut[2][1] - y0 < .25: continue
                cut[3] = (a, max(cut[3][1], y0 + GAP / 2 + .01))
                b.hull([(x, y, z) for x, y in cut for z in (z0, z1)], WHITE, .03)
    b.hull([(x, y, z) for z in (-3.5, -.05) for x, y in ((x0 + .1, .02), (x1, .02), (x1, line(x1) - .15), (x0 + .1, .3))], CORE, 0)
    b.box(x1, 7.36, .05, top - .1, -3.5, -.05, CORE, 0)
    b.box(x1 + GAP, 7.41, top - .3, top, -3.0 + GAP, 0, EDGE)
    b.box(x1, 7.41, top + GAP, 7.53, -3.54, -3.0)
    b.box(6.85, 7.41, top + GAP, 7.53, -3.0 + GAP, 0)


@island('Fort/DoorFrame')
def DoorFrame(b):
    for s in (-1, 1): b.box(*sorted((s * 1.6, s * 1.8)), 0, 4.0, -.15, .08, GREY, .02)
    pointed(b, 1.6, 4.0 + GAP, 1.6 * .8, .2, -.15, .08, 4, key=GREY) if False else b.box(-1.8, 1.8, 4.0 + GAP, 4.3, -.15, .08, GREY, .02)

@island('Fort/DoorLeft', 'Fort/DoorRight')
def Door(b):
    left = b.name.endswith('Left')
    p = b.shapes()[0]
    lo, hi = p.min(0), p.max(0)
    # Planks up to a bow, and three bands of iron across them.
    side = 1 if left else -1
    far = max(abs(lo[0]), abs(hi[0]))
    for a, c in split(.02, far, (1, 1, 1, 1)):
        rise = lambda x: 1.95 + 1.12 * math.sqrt(max(0, 1 - ((far - x) / far) ** 2))
        b.hull([(side * x, y, z) for x in (a, c) for y in (-2.07, rise(x)) for z in (-.1, 0)], WHITE, .015)
    for y in (-1.4, .1, 1.6): b.box(*sorted((0, side * far)), y - .09, y + .09, -.125, .025, GREY, .015)


@island('Modules/Tower', 'Fort/Tower')
def Tower(b):
    def ring(r0, r1, y0, y1, tone, cut=CUT): b.drum(r0, r1, y0, y1, tone, cut, sides=72)
    at = lean(1.0, 7.5, 11.5, 6.19)
    ring(7.77, 7.72, 0, 1.0, WHITE)
    b.round(7.77, 7.72, 0, 1.0, 32)
    b.drum(at(1) - .1, at(11.4) - .1, .9, 11.4, CORE, 0)
    for y0, y1, tone in ((1.0, 4.0, WHITE), (4.0, 4.3, GREY), (4.3, 7.3, WHITE), (7.3, 7.6, GREY), (7.6, 10.6, WHITE), (10.6, 11.5, EDGE)):
        off = -.03 if tone == GREY else 0
        ring(at(y0) + off, at(y1) + off, y0 + GAP / 2, y1 - GAP / 2, tone, 0 if tone == GREY else CUT)
    b.round(at(1.0), at(11.5), 1.0, 11.5, 32)
    for i in range(12):
        t = np.linspace(i * math.pi / 6 + .006, (i + 1) * math.pi / 6 - .006, 7)
        high = 13.03 if i % 2 else 12.45
        out = [(r * math.cos(a), r * math.sin(a)) for r, way in ((4.4, 1), (6.12, -1)) for a in t[::way]]
        b.prism(out, 11.5 + GAP, high, EDGE if i % 2 else WHITE, CUT, True)
        b.body([(r * math.cos(a), y, r * math.sin(a)) for r in (4.4, 6.12) for a in t[::3] for y in (11.4, high)])


# ---------- pillars ----------

def shaft(b, r, y0, y1, bands, colour=WHITE):
    """Round, in drums with a joint band between them."""
    b.drum(r - .1, r - .1, y0 - .1, y1 - .1, CORE, 0)
    edge = [y0] + [y0 + (y1 - y0) * k / bands for k in range(1, bands)] + [y1]
    for k, (lo, hi) in enumerate(zip(edge, edge[1:])):
        b.drum(r, r, lo + (.12 if k else 0), hi - (.12 if k < bands - 1 else 0), colour)
        if k: b.drum(r - .06, r - .06, lo - .1, lo + .1, GREY, .02)


@island('Modules/Column')
def Column(b):
    b.box(-1.59, 1.59, 0, .62, -1.59, 1.59)
    b.box(-1.4, 1.4, .62 + GAP, 1.018, -1.4, 1.4, EDGE)
    b.touch(-1.59, 1.59, 0, .63, -1.59, 1.59); b.touch(-1.4, 1.4, .6, 1.018, -1.4, 1.4)
    shaft(b, 1.055, 1.018, 11.3, 4)
    b.round(1.055, 1.055, 1.0, 11.4)
    b.box(-1.3, 1.3, 11.3 + GAP, 11.75, -1.3, 1.3); b.box(-1.45, 1.45, 11.75 + GAP, 12.36, -1.45, 1.45, EDGE)
    b.touch(-1.45, 1.45, 11.3, 12.36, -1.45, 1.45)


@island('Modules/ColumnBrokenA', 'Modules/ColumnBrokenB', 'Land/ColumnBrokenA', 'Land/ColumnBrokenB')
def ColumnBroken(b):
    high = 4.0 if b.name.endswith('A') else 7.6
    b.box(-1.59, 1.59, 0, .62, -1.59, 1.59)
    b.box(-1.4, 1.4, .62 + GAP, 1.018, -1.4, 1.4, EDGE)
    b.touch(-1.59, 1.59, 0, .63, -1.59, 1.59); b.touch(-1.4, 1.4, .6, 1.018, -1.4, 1.4)
    r, low = 1.055, 1.018
    if high > 5: b.drum(r, r, low, 3.8 - .12); b.drum(r - .06, r - .06, 3.68, 3.92, GREY, .02); low = 3.92
    ring = [(r * math.cos(a), r * math.sin(a)) for a in np.linspace(0, math.tau, 48, endpoint=False)]
    top = lambda x, z: high + .6 * x + .3 * z
    b.hull([(x, low, z) for x, z in ring] + [(x, top(x, z), z) for x, z in ring])
    b.body([(x, y, z) for x, z in ring[::2] for y in (.9, top(x, z))])
    if b.name.startswith('Land'): b.scale(1 / L)


@island('Modules/ColumnDrum')
def ColumnDrum(b):
    for x0, x1, r, tone in ((-1.09, .75, .91, WHITE), (.75 + GAP, 1.05, .85, GREY)):
        b.hull([(x, .91 + r * math.cos(a), r * math.sin(a)) for x in (x0, x1) for a in np.linspace(0, math.tau, 48, endpoint=False)], tone)
    b.body([(x, .91 + .91 * math.cos(a), .91 * math.sin(a)) for x in (-1.09, 1.05) for a in np.linspace(0, math.tau, 24, endpoint=False)])


@island('Modules/Pedestal', 'Land/Pedestal')
def Pedestal(b):
    for x, y0, y1, tone in ((1.636, 0, .5, WHITE), (1.45, .5 + GAP, 1.85, WHITE), (1.636, 1.85 + GAP, 2.255, EDGE)):
        b.box(-x, x, y0, y1, -x, x, tone)
        b.touch(-x, x, max(0, y0 - .05), y1, -x, x)
    b.box(-1.4, 1.4, .3, 2.0, -1.4, 1.4, CORE, 0)
    if b.name.startswith('Land'): b.scale(1 / L)


@island('Modules/Rampart', 'Modules/RampartHigh')
def Rampart(b):
    x, high, deep, n = (3.2, 2.2, 3.4, 4) if b.name.endswith('Rampart') else (1.6, 4.1, 2.8, 2)
    rows = [0, .95, 1.8, 2.2] if n == 4 else [0, .95, 2.3, 3.65, 4.1]
    bond(b, -x, x, rows, plumb(0), plumb(-deep), [len(rows) - 1] * n, cap=EDGE)


@island('Modules/Kerb')
def Kerb(b):
    for a, c in split(-6.73, 6.73, (3, 3, 3, 3)): b.box(a, c, -.09, .6, -.45, .45, EDGE)


@island('Modules/Crown')
def Crown(b):
    # A round step, four piers turned to the middle, and from them four ribs that carry the bell.
    ring = lambda r, a: (r * math.cos(a), r * math.sin(a))
    for q in range(8):
        a0, a1 = q * math.pi / 4 + .003, (q + 1) * math.pi / 4 - .003
        b.prism([ring(r, a) for r, way in ((6.2, 1), (10.18, -1)) for a in np.linspace(a0, a1, 12)[::way]], -.18, .36, EDGE, .04, True)
    b.drum(6.15, 6.15, -.18, .33, FLOOR, .03, sides=96); b.drum(3.0, 3.0, -.1, .36, EDGE, .03, sides=64)
    b.round(10.18, 10.18, -.18, .36, 48)
    for q in range(4):
        t = math.pi / 4 + q * math.pi / 2
        put = lambda r, y, s: (r * math.cos(t) - s * math.sin(t), y, r * math.sin(t) + s * math.cos(t))
        block = lambda r0, r1, y0, y1, w, tone: b.hull([put(r, y, s) for r in (r0, r1) for y in (y0, y1) for s in (-w, w)], tone)
        R = 8.909
        block(R - 1.0, R + 1.0, .3, 6.0, 1.0, CORE)
        for y0, y1, w, tone in ((.36, 1.2, 1.09, WHITE), (1.2, 3.5, 1.05, WHITE), (3.5, 5.7, 1.05, WHITE), (5.7, 6.36, 1.09, EDGE)): block(R - w, R + w, y0 + GAP / 2, y1 - GAP / 2, w, tone)
        b.body([put(r, y, s) for r in (R - 1.09, R + 1.09) for y in (.1, 6.36) for s in (-1.09, 1.09)])
        n, mid = 6, 6.36
        for i in range(n):  # a quarter of an ellipse
            f = [math.radians(86) * (i + e) / n for e in (.012, .5, .988)]
            some = [put(1.0 + (R - 1.0 + o) * math.cos(a), mid + (9.6 + o) * math.sin(a), s) for a in f for o in (-.62, .62) for s in (-.6, .6)]
            b.hull(some, WHITE if i % 2 else EDGE)
    b.drum(1.75, 1.75, 15.3, 16.6, WHITE); b.drum(1.3, .5, 16.6 + GAP, 17.8, EDGE)
    b.drum(.35, .35, 14.9, 15.3, GREY)


# ---------- what lies about ----------

@island('Modules/BlockA', 'Modules/BlockB', 'Modules/BlockC')
def Bit(b):
    x, y, z = {'A': (.48, .42, .26), 'B': (.31, .38, .25), 'C': (.21, .28, .18)}[b.name[-1]]
    dice = random.Random(b.name)
    b.hull([(p[0] * dice.uniform(.85, 1), p[1], p[2] * dice.uniform(.85, 1)) for p in corners(-x, x, -.05, y, -z, z)], EDGE if b.name[-1] == 'B' else WHITE, .025)


@island(*(f'Modules/Rock{i}' for i in range(1, 7)))
def Rock(b):
    old = b.shapes()[0]
    lo, hi = old.min(0), old.max(0)
    lo[1] = -.15
    dice, points = random.Random(int(b.name[-1]) * 7), []
    while len(points) < 16:
        v = np.array([dice.gauss(0, 1) for _ in range(3)]); v /= np.linalg.norm(v)
        if all(np.linalg.norm(v - w) > .6 for w in points) or dice.random() < .02: points.append(v)
    points = np.array(points); points[:, 1] = np.maximum(points[:, 1], -.45)
    points = (points - points.min(0)) / (points.max(0) - points.min(0)) * (hi - lo) + lo
    b.hull([tuple(p) for p in points], WHITE, .05, True)


@island('Modules/Crate')
def Crate(b):
    r, h, w = .48, .95, .11
    b.box(-r + .05, r - .05, .04, h - .04, -r + .05, r - .05, WHITE, .01)
    for s in (-1, 1):
        for t in (-1, 1):
            b.box(*sorted((s * r, s * (r - w))), 0, h, *sorted((t * r, t * (r - w))), EDGE, .015)
            y = (0, w) if s < 0 else (h - w, h)
            b.box(-r + w, r - w, *y, *sorted((t * r, t * (r - w))), EDGE, .012); b.box(*sorted((t * r, t * (r - w))), *y, -r + w, r - w, EDGE, .012)
    shards('CrateShards', .96, .95, .96, (3, 2, 3), 1); b.swap = {'CrateShards': 'Modules/CrateShards'}

@island('Modules/Barrel')
def Barrel(b):
    b.lathe([(.34, 0), (.4, .28), (.42, .56), (.4, .84), (.34, 1.12)], WHITE, .02, sides=32)
    for y in (.2, .92): b.lathe([(.4, y - .045), (.4, y + .045)], GREY, .01, sides=32)
    shards('BarrelShards', .8, 1.12, .8, (3, 2, 3), 2); b.swap = {'BarrelShards': 'Modules/BarrelShards'}

@island('Modules/Urn')
def Urn(b):
    b.lathe([(.17, 0), (.18, .06), (.31, .38), (.33, .55), (.26, .72), (.15, .79), (.15, .83)], WHITE, .012, sides=32)
    b.lathe([(.2, .83), (.21, .9)], EDGE, .01, sides=32)
    shards('UrnShards', .6, .9, .6, (2, 3, 2), 3); b.swap = {'UrnShards': 'Modules/UrnShards'}


def robed(b, high, base, z=0, bow=0.0, tone=WHITE):
    """A figure in a cowl, without a face: only what one needs to know that it is one. bow: how far the head is bent."""
    ring = lambda rx, rz, y, off=0.: [(rx * math.cos(a), y, z + off + rz * math.sin(a)) for a in np.linspace(0, math.tau, 24, endpoint=False)]
    h = high
    b.hull(ring(base, base * .92, 0) + ring(base * .74, base * .66, h * .34), tone, .03)
    b.hull(ring(base * .7, base * .62, h * .34 + .015) + ring(base * .62, base * .42, h * .68, bow * .5) + ring(base * .34, base * .3, h * .77, bow * .8), tone, .03)
    head = [(base * .3 * math.cos(p) * math.cos(a), h * .86 + h * .125 * math.sin(p), z + bow + base * .36 * math.cos(p) * math.sin(a)) for p in np.linspace(-1.2, 1.57, 7) for a in np.linspace(0, math.tau, 16, endpoint=False)]
    b.hull(head, EDGE, 0)


@island('Modules/Statue')
def Statue(b):
    b.box(-.75, .75, 0, .22, -1.05, .45, EDGE)
    n = len(b.meshes)
    robed(b, 2.88, .68, -.3, .12)
    b.meshes[n:] = [(m[0] + np.array((0, .23, 0)), *m[1:]) for m in b.meshes[n:]]
    b.touch(-.75, .75, 0, .22, -1.05, .45)
    b.body([(r * math.cos(a), y, -.3 + r * math.sin(a)) for r, y in ((.67, .2), (.5, 1.2), (.42, 2.2), (.2, 3.05)) for a in np.linspace(0, math.tau, 16, endpoint=False)])
    shards('StatueShards', 1.2, 3.0, 1.1, (2, 5, 2), 4); b.swap = {'StatueShards': 'Modules/StatueShards'}


@island('Modules/Banner')
def Banner(b):
    b.beam((-1.2, 0, .1), (1.2, 0, .1), .11, GREY, .015, sides=16)
    n = 6
    for i, (a, c) in enumerate(split(-1.1, 1.1, [1] * n)):
        d = lambda x: 4.35 + .6 * abs(x) / 1.1
        z = .05 + (.045 if i % 2 else 0)
        b.hull([(x, y, z + t) for x in (a - .02, c + .02) for y in (-d(x), -.02) for t in (0, .05)], EDGE, .012)


@island('Modules/FirePit', 'Land/CampFire')
def FirePit(b):
    n = 11
    for i in range(n):
        t = np.linspace(i * math.tau / n + .02, (i + 1) * math.tau / n - .02, 4)
        b.prism([(r * math.cos(a), r * math.sin(a)) for r, way in ((1.55, 1), (2.2, -1)) for a in t[::way]], -.05, .62 + .08 * (i % 3), EDGE if i % 2 else WHITE, .05, True)
    b.drum(1.6, 1.6, -.05, .12, CORE, .02)
    if b.name.startswith('Land'): b.scale(1 / L)


# ---------- the chapel ----------

@island('Modules/Chapel/Pier')
def Pier(b):
    b.box(-.8, .8, 0, .7, -.8, .8); b.box(-.68, .68, .5, 12, -.68, .68, CORE, 0)
    for y0, y1 in ((.7, 2.7), (2.7, 4.7), (4.7, 6.7)): b.box(-.76, .76, y0 + GAP, y1, -.76, .76, WHITE, .06)
    b.box(-.8, .8, 6.7 + GAP, 7.25, -.8, .8, EDGE)
    for y0, y1 in ((7.25, 9.5), (9.5, 11.7)): b.box(-.7, .7, y0 + GAP, y1, -.7, .7, WHITE, .05)
    b.box(-.8, .8, 11.7 + GAP, 12.17, -.8, .8, EDGE)

@island('Modules/Chapel/PierBroken')
def PierBroken(b):
    b.box(-.8, .8, 0, .7, -.8, .8); b.box(-.68, .68, .5, 4.2, -.68, .68, CORE, 0)
    for y0, y1 in ((.7, 2.7), (2.7, 4.0)): b.box(-.76, .76, y0 + GAP, y1, -.76, .76, WHITE, .06)
    top = lambda x, z: 4.75 + .3 * x + .15 * z
    b.hull([(x, y, z) for x in (-.76, .76) for z in (-.76, .76) for y in (4.0 + GAP, top(x, z))], EDGE, .06)
    b.touch(-.8, .8, 0, .7, -.8, .8)
    b.body([(x, y, z) for x in (-.76, .76) for z in (-.76, .76) for y in (.6, top(x, z))])

@island('Modules/Chapel/PierChoir')
def PierChoir(b):
    b.box(-.472, .472, 0, .6, -.472, .472); b.box(-.38, .38, .5, 9.4, -.38, .38, CORE, 0)
    for y0, y1 in ((.6, 3.3), (3.3, 6.0)): b.box(-.45, .45, y0 + GAP, y1, -.45, .45, WHITE, .05)
    b.box(-.472, .472, 6.0 + GAP, 6.5, -.472, .472, EDGE)
    b.box(-.42, .42, 6.5 + GAP, 9.1, -.42, .42, WHITE, .05); b.box(-.472, .472, 9.1 + GAP, 9.52, -.472, .472, EDGE)

@island('Modules/Chapel/ArchWhole', 'Modules/Chapel/ArchWaxed')
def ArchWhole(b): pointed(b, 3.15, 7.25, 4.9, .85, -.5, .5, 6)
@island('Modules/Chapel/ArchStump')
def ArchStump(b): pointed(b, 3.15, 7.25, 4.9, .85, -.5, .5, 6, 4 / 6, (1,))
@island('Modules/Chapel/ArchChoir')
def ArchChoir(b): pointed(b, 1.8, 6.5, 2.75, .5, -.36, .36, 5)


@island('Modules/Chapel/BellArch', 'Modules/Foundry/BellArch')
def BellArch(b):
    ring = lambda r, a: (r * math.cos(a), r * math.sin(a))
    for q in range(8):
        a0, a1 = q * math.pi / 4 + .004, (q + 1) * math.pi / 4 - .004
        b.prism([ring(r, a) for r, way in ((3.6, 1), (6.3, -1)) for a in np.linspace(a0, a1, 12)[::way]], -.1, .2, EDGE, .03, True)
    b.drum(3.57, 3.57, -.1, .185, FLOOR, .02, sides=72)
    for s in (-1, 1):
        x = s * 5.2
        b.box(x - .98, x + .98, .1, 6, -.98, .98, CORE, 0)
        for y0, y1, w, tone in ((.2, .9, 1.05, WHITE), (.9, 3.2, 1.02, WHITE), (3.2, 5.5, 1.02, WHITE), (5.5, 6.1, 1.05, EDGE)): b.box(x - w, x + w, y0 + GAP / 2, y1 - GAP / 2, -w, w, tone)
        b.box(x - .3 + s * .35, x + .3 + s * .35, 6.1, 8.6, -.5, .5); b.hull([(x + s * .35 + u * .3, 8.6 + GAP, v * .5) for u in (-1, 1) for v in (-1, 1)] + [(x + s * .35, 9.6, 0)], EDGE, .03)
    pointed(b, 4.15, 6.1 + GAP, 6.6, 1.35, -.8, .8, 7)
    b.box(-3.55, 3.55, 8.35, 9.0, -.3, .3, GREY)  # the beam the bell hangs from
    b.hull([(u * .5, 14.0, v * .5) for u in (-1, 1) for v in (-1, 1)] + [(0, 15.3, 0)], EDGE, .03)


@island('Modules/Chapel/Portal')
def Portal(b):
    for s in (-1, 1):
        x = s * 5.5
        b.box(x - 1.75, x + 1.75, .1, 13.8, -1.75, 1.75, CORE, 0)
        rows = [0, 1.2, 3.9, 6.6, 9.3, 12.0, 13.1, 14.0]
        for k, (y0, y1) in enumerate(zip(rows, rows[1:])):
            w, tone = (1.85 if k in (0, 6) else 1.8), EDGE if k in (0, 6) else WHITE
            for a, c in split(x - w, x + w, (1, 1) if k % 2 else (1,)): b.box(a, c, y0 + (GAP / 2 if y0 else 0), y1 - GAP / 2, -w, w, tone, .06)
        X1 = x + s * .85
        b.box(X1 - .85, X1 + .85, 14.0 + GAP, 17.2, -.95, .95); b.hull([(X1 + u * .95, 17.2 + GAP, v * 1.05) for u in (-1, 1) for v in (-1, 1)] + [(X1, 20.2, 0)], EDGE, .05)
    pointed(b, 3.65, 14.0 + GAP, 5.2, 1.5, -1.3, 1.3, 7)
    b.hull([(u * .6, 20.55, v * .7) for u in (-1, 1) for v in (-1, 1)] + [(0, 22.25, 0)], EDGE, .05)


@island('Modules/Chapel/Window', 'Modules/Chapel/WindowBroken')
def Window(b):
    broken = b.name.endswith('Broken')
    for s in (-1, 1):
        x, low = s * 1.8, broken and s < 0
        z0, z1, high = (-.55, .55, 3.2) if low else (-1.05, .55, 6.2)
        rows = [0, .8, 3.2] if low else [0, .8, 3.2, 5.6, 6.2]
        b.box(x - .4, x + .4, .1, high - .1, z0 + .05, z1 - .05, CORE, 0)
        for k, (y0, y1) in enumerate(zip(rows, rows[1:])): b.box(x - .45, x + .45, y0 + (GAP / 2 if y0 else 0), y1 - GAP / 2, z0, z1, EDGE if y1 == high else WHITE)
    pointed(b, 1.35, 6.2, 2.3, .9, -.55, .35, 5, .6 if broken else 1, (1,) if broken else (1, -1))


@island('Modules/Chapel/Tomb', 'Modules/Chapel/TombOpen')
def Tomb(b):
    b.box(-1.05, 1.05, 0, .3, -2, 2, EDGE)
    b.box(-.92, .92, .3 + GAP, 1.15, -1.87, 1.87)
    if b.name.endswith('Open'):
        for x0, x1, z0, z1 in ((-1.05, -.75, -2, 2), (.75, 1.05, -2, 2), (-.75 + GAP, .75 - GAP, -2, -1.7), (-.75 + GAP, .75 - GAP, 1.7, 2)): b.box(x0, x1, 1.15 + GAP, 1.48, z0, z1, EDGE)
        b.box(-.8, .8, 1.0, 1.2, -1.8, 1.8, CORE, 0)
        n = len(b.bodies)
        b.hull([(x, y, z) for x, y in ((-1.95, 0), (-1.75, 0), (-1.08, 1.5), (-1.25, 1.55)) for z in (-1.5, 2.1)], EDGE, .04, True)
        b.touch(-1.05, 1.05, 0, 1.48, -2, 2)
    else: b.box(-1.05, 1.05, 1.15 + GAP, 1.48, -2, 2, EDGE); b.box(-.35, .35, 1.48, 1.56, -1.5, 1.5, WHITE, .03)


def candle(b, x, z, r, y0, y1, tone=WHITE):
    b.drum(r, r * .94, y0, y1, tone, min(.03, r * .25), x, z, sides=20)
    b.lathe([(r * .1, y1 + .01), (r * .34, y1 + r * .8), (r * .03, y1 + r * 2.4)], GLOW, 0, x, z, sides=10)

@island('Modules/Chapel/CandleOrgan')
def CandleOrgan(b):
    # Like the pipes of an organ: candles as thick as trees, side by side, in the steps they always had.
    for p in b.shapes(): b.body(p)
    dice = random.Random(11)
    for p in b.shapes():
        (x0, y0, z0), (x1, y1, z1) = p.min(0), p.max(0)
        deep = z1 - z0
        rows = 2 if deep > 1.6 else 1
        d = deep / rows
        n = max(1, round((x1 - x0) / d))
        for k in range(rows):
            for a, c in split(x0, x1, [1] * n):
                r = max(d, c - a) / 2 * 1.02
                candle(b, (a + c) / 2, z0 + d * (k + .5), r, -.99, y1 - dice.choice((0, .25, .6, .9)) * min(1, y1 / 6), dice.choice((WHITE, WHITE, EDGE)))

@island('Modules/Chapel/CandleWheel')
def CandleWheel(b):
    ring = lambda r, a: (r * math.cos(a), r * math.sin(a))
    for q in range(8): b.prism([ring(r, a) for r, way in ((1.42, 1), (1.68, -1)) for a in np.linspace(q * math.pi / 4 + .01, (q + 1) * math.pi / 4 - .01, 6)[::way]], -.07, .1, GREY, .02, True)
    for q in range(4):
        a = q * math.pi / 2 + math.pi / 8
        b.beam((1.5 * math.cos(a), .02, 1.5 * math.sin(a)), (.1 * math.cos(a), .02, .1 * math.sin(a)), .1, GREY, .015)
        b.beam((1.5 * math.cos(a), .1, 1.5 * math.sin(a)), (0, 1.5, 0), .045, GREY, 0)
    b.drum(.2, .2, -.07, .12, GREY, .02)
    for i in range(12):
        a = i * math.tau / 12
        candle(b, 1.55 * math.cos(a), 1.55 * math.sin(a), .07, .1, .42 + .08 * (i % 3))

@island(*(f'Modules/Chapel/Candles{c}{l}' for c in 'ABC' for l in ('', 'Large')))
def Candles(b):
    which = 'ABC'.index(b.name.split('Candles')[1][0])
    dice, some = random.Random(which + 20), []
    n, wide, high = ((8, .5, .82), (10, .62, .76), (13, .85, 1.02))[which]
    while len(some) < n:
        r = dice.uniform(.07, .13)
        a, d = dice.uniform(0, math.tau), wide * math.sqrt(dice.random())
        x, z = d * math.cos(a), d * math.sin(a)
        if any(math.hypot(x - u, z - v) < r + w + .02 for u, v, w in some): continue
        some.append((x, z, r))
        candle(b, x, z, r, -.1, max(.15, high * (1 - .75 * d / wide) * dice.uniform(.8, 1)), EDGE if len(some) % 4 == 0 else WHITE)


# ---------- the foundry ----------

@island('Modules/Foundry/Gantry')
def Gantry(b):
    ring = lambda r, a: (r * math.cos(a), r * math.sin(a))
    for q in range(8): b.prism([ring(r, a) for r, way in ((3.0, 1), (6.3, -1)) for a in np.linspace(q * math.pi / 4 + .004, (q + 1) * math.pi / 4 - .004, 12)[::way]], -.1, .2, EDGE, .03, True)
    b.drum(2.98, 2.98, -.1, .1, GLOW, 0, sides=48)
    at = lambda y: 4.03 - .32 * y
    legs = []
    for sx in (-1, 1):
        for sz in (-1, 1):
            b.box(sx * 4.03 - .5, sx * 4.03 + .5, .1, .5, sz * 4.03 - .5, sz * 4.03 + .5)
            b.beam((sx * at(.4), .4, sz * at(.4)), (sx * at(11.0), 11.0, sz * at(11.0)), .6, GREY, .04)
    h = 9.2
    for s in (-1, 1): b.beam((s * at(h), h, -at(h)), (s * at(h), h, at(h)), .35, GREY, .03); b.beam((-at(h), h, s * at(h)), (at(h), h, s * at(h)), .35, GREY, .03)
    b.box(-1.0, 1.0, 10.9, 11.65, -1.0, 1.0, EDGE)
    b.beam((0, 10.95, 0), (0, 8.35, 0), .3, GREY, .03, sides=16)


@island('Modules/Foundry/Furnace')
def Furnace(b):
    # Two storeys and a head, two chimneys, a pipe on either side, and the mouth.
    def body(x, z0, z1, k, y0, y1, tone=WHITE): b.hull([(s * x * f, y, z) for y, f, a in ((y0, 1, 0), (y1, k, .12)) for s in (-1, 1) for z in (z0 + a, z1 - a)], tone, .08)
    b.box(-5.0, 5.0, 0, 8.3, -3.0, 2.6, CORE, 0)
    body(5.31, -3.46, 2.9, 1, -.2, 1.0, EDGE); body(5.25, -3.4, 2.84, .99, 1.0 + GAP, 4.7); body(5.18, -3.25, 2.7, .985, 4.7 + GAP, 8.45)
    body(5.24, -2.75, 2.2, 1, 8.45 + GAP, 10.2, EDGE); body(3.9, -2.45, 1.7, .9, 10.2 + GAP, 11.4); body(3.0, -2.1, 1.42, .94, 11.4 + GAP, 14.05)
    for x, z, r, top in ((-1.3, -.4, .98, 19.7), (1.35, -.4, 1.1, 21.9)):
        mid = (14.05 + top) / 2
        b.drum(r, r * .97, 14.05 + GAP, mid - .15, WHITE, .04, x, z); b.drum(r * .92, r * .92, mid - .15, mid + .15, GREY, 0, x, z); b.drum(r * .97, r * .94, mid + .15, top - .6, WHITE, .04, x, z); b.drum(r, r, top - .6 + GAP, top, EDGE, .05, x, z)
    for s in (-1, 1):
        b.drum(.62, .62, -.4, 1.05, EDGE, .04, s * 7.0, 1.3); b.drum(.5, .5, 1.05, 8.4, GREY, .03, s * 6.95, 1.35)
        b.beam((s * 6.95, 8.35, 1.4), (s * 5.2, 10.0, 1.45), .95, GREY, .03, sides=24)
        for y in (3.4, 6.0): b.beam((s * 6.95, y, 1.35), (s * 5.1, y, 1.35), .4, GREY, .03)
    for s in (-1, 1): b.box(*sorted((s * 1.9, s * 3.15)), -.2, 2.6, 2.9, 4.1)
    b.prism([(x, y) for x, y in [(3.15 * math.cos(a), 2.6 + GAP + 1.85 * math.sin(a)) for a in np.linspace(0, math.pi, 17)] + [(1.9 * math.cos(a), 2.6 + GAP + 1.05 * math.sin(a)) for a in np.linspace(math.pi, 0, 17)]], 2.9, 4.1, EDGE)
    b.prism([(-1.95, .3), (1.95, .3)] + [(1.95 * math.cos(a), 2.6 + 1.1 * math.sin(a)) for a in np.linspace(0, math.pi, 13)], 2.8, 3.3, GLOW, 0)
    b.box(-1.9, 1.9, -.2, .3, 2.9, 4.1, CORE, .02)


@island('Modules/Foundry/Kiln', 'Modules/Foundry/KilnBroken')
def Kiln(b):
    broken = b.name.endswith('Broken')
    if broken:
        at = lean(-.1, 4.52, 3.55, 4.13)
        b.drum(4.2, 4.0, 0, 3.4, CORE, 0)
        for y0, y1, tone in ((-.1, .9, EDGE), (.9, 2.2, WHITE), (2.2, 3.55, WHITE)): b.drum(at(y0), at(y1), y0 + GAP / 2, y1 - GAP / 2, tone, .05, sides=72)
        for i, p in enumerate(b.shapes()[1:]):
            top = p[:, 1].max()
            c = p[:, [0, 2]].mean(0); t = math.atan2(c[1], c[0])
            some = [(r * math.cos(a), y, r * math.sin(a)) for y, r1 in ((3.55 + GAP / 2, 4.1), (top, 4.1 - (top - 3.55) * .22)) for r in (r1 - 1.0, r1) for a in np.linspace(t - math.pi / 12 + .008, t + math.pi / 12 - .008, 5)]
            b.hull(some, EDGE if i % 3 == 0 else WHITE, .05, True)
        b.round(4.52, 4.13, -.1, 3.55)
        return
    line = [(4.57, -.1), (4.35, 1.0), (3.6, 4.4), (2.95, 7.0), (2.56, 8.6), (1.57, 10.5), (1.47, 12.8), (1.6, 13.4)]
    b.lathe([(r - .12, y) for r, y in line[:-1]] + [(1.3, 13.2)], CORE, 0)
    for k, ((r0, y0), (r1, y1)) in enumerate(zip(line, line[1:])): b.drum(r0, r1, y0 + GAP / 2, y1 - GAP / 2, (EDGE, WHITE, WHITE, WHITE, EDGE, WHITE, EDGE)[k], .05, sides=72)
    for s in (-1, 1): b.box(*sorted((s * 1.0, s * 1.6)), -.1, 1.9, 3.4, 4.95)
    b.box(-1.6, 1.6, 1.9 + GAP, 2.5, 3.2, 4.95, EDGE); b.box(-1.02, 1.02, .1, 1.92, 3.8, 4.45, GLOW, 0)
    olds = b.shapes()
    for p in olds: b.body(p)
    b.touch(-1.6, 1.6, -.1, 2.5, 3.2, 4.95)


@island(*(f'Modules/Foundry/DeadBell{k}' for k in ('', 'Large', 'Open', 'OpenLarge')))
def DeadBell(b):
    line = [(1.6, 0), (1.62, .14), (1.42, .5), (1.18, 1.1), (1.05, 1.8), (.92, 2.15), (.55, 2.35), (.3, 2.38)]
    b.lathe(line, WHITE, .02)
    b.lathe([(1.35, .62), (1.35, .72)], GREY, 0); b.lathe([(1.13, 1.62), (1.12, 1.7)], GREY, 0)
    top = 3.06 if 'Open' in b.name else 2.62
    b.box(-.45, .45, 2.3, top, -.12, .12, GREY, .04)


@island('Modules/Foundry/Ladle')
def Ladle(b):
    b.lathe([(.8, 0), (.9, .15), (1.02, 1.5)], GREY, .03); b.lathe([(1.06, 1.45), (1.06, 1.62)], EDGE, .02)
    b.drum(.94, .94, 1.55, 1.64, GLOW, 0)
    for s in (-1, 1): b.beam((s * 1.0, 1.4, 0), (s * .75, 2.5, 0), .13, GREY, .02)
    b.beam((-.8, 2.52, 0), (.8, 2.52, 0), .17, GREY, .02)

@island('Modules/Foundry/Ingots')
def Ingots(b):
    for y, n in ((0, 3), (.4, 2)):
        for i in range(n):
            z = .05 + (i - (n - 1) / 2) * .53
            b.hull([(s * x, y + h, z + t * w) for h, x, w in ((0, 1.02, .25), (.38, .94, .17)) for s in (-1, 1) for t in (-1, 1)], EDGE if y else WHITE, .025)

@island('Modules/Foundry/YardWall', 'Modules/Foundry/YardWallLow', 'Modules/Foundry/YardWallRuin')
def YardWall(b):
    rows = [0, .8, 1.6, 2.4, 3.2, 4.0, 4.8, 5.6]
    stand = {'Wall': [7] * 6, 'Low': [4, 4, 4, 7, 7, 7], 'uin': [5, 5, 4, 3, 3, 3]}[b.name[-4:] if b.name.endswith('Wall') else b.name[-3:]]
    bond(b, -3.8, 3.8, rows, plumb(.05), plumb(-1.35), stand, cap=EDGE)

@island('Modules/Foundry/ChannelLong', 'Modules/Foundry/ChannelShort')
def Channel(b):
    end = 29.6 if b.name.endswith('Long') else 23.7
    n = round((end - 6.2) / 2.9)
    for s in (-1, 1):
        for a, c in split(6.2, end, [1] * n): b.box(*sorted((s * .5, s * .84)), -.14, .09, a, c, EDGE, .02)
    b.box(-.52, .52, -.14, .03, 6.2, end, GLOW, 0)


# ---------- the ground of the arenas ----------

@island('Modules/Paving', 'Modules/Chapel/Paving', 'Modules/Foundry/Paving')
def Paving(b):
    # Plates in a grid of five metres, round at the rim, with a light ring to judge the distance by.
    R, size = 62.2, 5.0
    ring = [(R * math.cos(a), R * math.sin(a)) for a in np.linspace(0, math.tau, 144, endpoint=False)]
    b.hull([(x, y, z) for x, z in ring for y in (-.4, -.03)], CORE, 0)
    def clip(poly, inside, meet):
        out = []
        for p, q in zip(poly, poly[1:] + poly[:1]):
            if inside(p): out.append(p)
            if inside(p) != inside(q): out.append(meet(p, q))
        return out
    n = math.ceil(R / size)
    for i in range(-n, n):
        for k in range(-n, n):
            g = GAP / 2
            poly = [((i + u) * size + (g if u == 0 else -g), (k + v) * size + (g if v == 0 else -g)) for u, v in ((0, 0), (1, 0), (1, 1), (0, 1))]
            mid = ((i + .5) * size, (k + .5) * size)
            if math.hypot(*mid) > R + size * .75: continue
            if max(math.hypot(*p) for p in poly) > R:
                for t in range(144):
                    nx, nz = math.cos((t + .5) * math.tau / 144), math.sin((t + .5) * math.tau / 144)
                    far = R * math.cos(math.pi / 144)
                    if nx * mid[0] + nz * mid[1] < far - size: continue
                    d = lambda p: far - p[0] * nx - p[1] * nz
                    poly = clip(poly, lambda p: d(p) >= 0, lambda p, q: tuple(np.array(p) + (np.array(q) - np.array(p)) * d(p) / (d(p) - d(q))))
                    if len(poly) < 3: break
            if len(poly) < 3: continue
            tone = FLOOR if (i + k) % 2 else FLOOR * 1.12
            b.hull([(x, y, z) for x, z in poly for y in (-.4, 0)], tone, .02)
    if b.name != 'Modules/Paving': b.scale(1 / L, True)

@island('Modules/Mud', 'Modules/Chapel/Soil', 'Modules/Foundry/Soil')
def Under(b):
    # The plates lie where it was. Only a stone deep beneath them is left of it.
    b.box(-1, 1, -.9, -.6, -1, 1, CORE, 0)


# ---------- the biomes ----------

@island('Biomes/MenhirA', 'Biomes/MenhirB', 'Biomes/MenhirC')
def Menhir(b):
    p = b.shapes()[0]
    lo, hi = p.min(0), p.max(0)
    lo[1] = -.6
    k = {'A': .72, 'B': .8, 'C': .6}[b.name[-1]]
    points = [(x * f, y, z * f) for y, f in ((lo[1], 1), (hi[1] * .55, .97), (hi[1] * .93, k)) for x in (lo[0], hi[0]) for z in (lo[2], hi[2])] + [(hi[0] * .15, hi[1], 0), (lo[0] * .3, hi[1] * .985, .05)]
    b.hull(points, WHITE, .05, True)

@island('Biomes/Grave')
def Grave(b):
    b.box(-.09, .09, -.4, 1.35, -.06, .06, WHITE, .015); b.box(-.42, .42, .82, 1.0, -.065, .065, EDGE, .015)
    b.hull([(x * f, y, .95 + z * f) for y, f in ((-.05, 1), (.2, .6)) for x in (-.4, .4) for z in (-.8, .8)], FLOOR, .05)

@island('Biomes/Shrine')
def Shrine(b):
    b.box(-.3, .3, -.3, .35, -.3, .3); b.box(-.13, .13, .35, 1.6, -.13, .13, GREY, .02)
    b.box(-.36, .36, 1.6, 1.75, -.3, .3, EDGE, .02); b.box(-.36, .36, 1.75, 2.45, -.3, -.2, WHITE, .015)
    for s in (-1, 1): b.box(*sorted((s * .36, s * .26)), 1.75, 2.45, -.3 + .1, .28, WHITE, .015)
    b.hull([(x, y, z) for z in (-.35, .34) for x, y in ((-.5, 2.45), (.5, 2.45), (0, 2.95))], EDGE, .02)
    b.box(-.04, .04, 2.85, 3.16, -.03, .03, GREY, .01); candle(b, 0, .02, .06, 1.75, 1.95)

@island('Biomes/PenitentA', 'Biomes/PenitentB', 'Biomes/PenitentC')
def Penitent(b):
    if b.name.endswith('A'): robed(b, 2.05, .5, 0, .1)
    else: robed(b, 1.36, .5, 0, .2 if b.name.endswith('B') else .08)

@island('Biomes/Scarecrow')
def Scarecrow(b):
    b.box(-.07, .07, -.4, 2.7, -.07, .07, GREY, .015); b.box(-1.3, 1.3, 2.02, 2.14, -.06, .06, GREY, .015)
    b.hull([(x, y, z) for x, y, d in ((.72, 2.2, .1), (-.72, 2.2, .1), (.5, 1.0, .22), (-.5, 1.0, .22)) for z in (-d, d)], WHITE, .03)
    b.hull([(.2 * math.cos(p) * math.cos(a), 2.62 + .24 * math.sin(p), .2 * math.cos(p) * math.sin(a)) for p in np.linspace(-1.4, 1.4, 6) for a in np.linspace(0, math.tau, 14, endpoint=False)], EDGE, 0)
    b.lathe([(.4, 2.76), (.4, 2.8), (.2, 2.84), (.14, 3.16)], GREY, 0, sides=20)

@island('Biomes/Stook')
def Stook(b):
    b.lathe([(.66, -.15), (.24, 1.35), (.24, 1.45), (.46, 2.15), (.2, 2.24)], WHITE, .03, sides=14); b.lathe([(.29, 1.32), (.29, 1.48)], GREY, .01, sides=20)

@island('Biomes/CoalKiln')
def CoalKiln(b):
    p = b.shapes()[0]
    b.hull([tuple(q) for q in p], WHITE, .08, True)
    b.drum(.55, .45, 2.2, 2.6, GREY, .03); b.box(-.45, .45, .1, .75, 2.55, 3.05, GLOW, 0)
    for s in (-1, 1): b.box(*sorted((s * .45, s * .75)), -.1, .85, 2.4, 3.15, EDGE)
    b.box(-.75, .75, .85 + GAP, 1.1, 2.3, 3.15, EDGE)

@island('Biomes/Wreck')
def Wreck(b):
    p, *rest = b.shapes()
    b.hull([tuple(q) for q in p], WHITE, .06, True)
    for q in rest: b.hull([tuple(v) for v in q], GREY, .04, True)
    lo, hi = p.min(0), p.max(0)
    for z in np.linspace(lo[2] * .7, hi[2] * .7, 5):  # its ribs stand out over what the sand has left
        near = p[np.abs(p[:, 2] - z) < 2.2]
        if len(near) < 3: continue
        x0, x1 = near[:, 0].min() * .8, near[:, 0].max() * .8
        y = near[:, 1].max()
        for x, s in ((x0, -1), (x1, 1)): b.beam((x, y - .6, z), (x + s * .18, y + .55, z), .2, GREY, .02)

@island('Biomes/Votive')
def Votive(b):
    for r, y0, y1, tone in ((4.4, -1.5, .5, EDGE), (3.6, .5, 1.2, WHITE), (2.9, 1.2, 1.9, EDGE)):
        b.drum(r, r, y0, y1 - GAP, tone, .06, sides=72); b.round(r, r, y0, y1 - GAP, 32)
    b.drum(2.3, 2.1, 1.8, 20.2, CORE, 0)
    edge = [1.9, 6.5, 11.1, 15.7, 20.3]
    at = lean(1.9, 2.42, 20.3, 2.3)
    for k, (y0, y1) in enumerate(zip(edge, edge[1:])):
        b.drum(at(y0), at(y1), y0 + .1, y1 - .1, WHITE, .06, sides=64)
        if k: b.drum(at(y0) - .07, at(y0) - .07, y0 - .12, y0 + .12, GREY, 0, sides=64)
    b.lathe([(2.0, 20.2), (1.0, 20.42), (.12, 20.45), (.1, 21.0)], EDGE, .02)
    b.round(2.42, 2.3, 1.8, 20.25, 32)


# ---------- what keeps its shape, and only turns white ----------

def painted(like, changes, swap=None):
    """changes: where the model hangs, the name of its mesh, and what each of its surfaces gets."""
    text = (here / f'Scenes/{like}.tscn').read_text(encoding='utf-8').replace('\r\n', '\n').rstrip('\n') + '\n'
    tones = sorted({t for *_, some in changes for t in some if t})
    text = re.sub(r'(\n\[ext_resource)', ''.join(f'\n[ext_resource type="Material" path="res://Art/Blocks/{t}.tres" id="{t}"]' for t in tones) + r'\1', text, count=1)
    where = len(text)
    tail = ''
    for path, mesh, some in changes:
        node = f'\n[node name="{mesh}" parent="{path}" index="0"]\n' + ''.join(f'surface_material_override/{i} = ExtResource("{t}")\n' for i, t in enumerate(some) if t)
        text += node
        tail += f'\n[editable path="{path}"]\n'
    out = here / f'Scenes/Blocks/{like}.tscn'
    out.parent.mkdir(parents=True, exist_ok=True)
    out.write_text(text + tail, encoding='utf-8', newline='\n')
    print('PAINTED', like, flush=True)

paint = {
    'Modules/Bell': [('Swing/Model', 'Bell', ['Bell', 'Grey'])],
    'Land/JumpPad': [('Cup/Bell', 'Bell', ['Bell', 'Grey'])],
    'Modules/Lever': [('Model', 'LeverFoot', ['White', 'Grey']), ('Arm/Model', 'LeverArm', ['Grey', 'Edge'])],
    'Modules/Torch': [('Model', 'Torch', ['Grey', 'Grey'])],
    'Modules/GreatChain': [('Model', 'GreatChain', ['Grey'])],
    'Modules/GreatChainFallen': [('Model', 'GreatChainFallen', ['Grey'])],
}
for name in paint: made[name] = None


if __name__ == '__main__':
    for name, make in made.items():
        if kit.asked and name not in kit.asked: continue
        if make is None: painted(name, paint[name]); continue
        b = Island(name)
        make(b)
        b.save()
