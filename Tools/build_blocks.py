"""The kit of white building blocks places are put together from until they get their looks: Art/Blocks/<name>.glb, Scenes/Blocks/<name>.tscn.

    blender -b --factory-startup -P Tools/build_blocks.py -- [names]

They belong to the white jointed dolls: matt white, grey joints, every edge taken off. A block is made of pieces with narrow joints between
them, and behind the joints lies a darker core. What bodies touch are plain convex shapes along the very faces that are seen; nothing sticks
out by more than a few centimetres, so whoever climbs finds the edge where he sees it.
To give one of them its final model, put that into its scene; everything that uses the block then has it. This script overwrites scenes
and models, so name only those that are still blocks.

Measures are metres, in the axes of the game: up is Y, ahead +Z. The grid is 4 m, a wall 8 m wide and 10 m high, a step 0.2 m, a storey 3 m.
A wall looks to +Z, its face lies on Z 0 and its foot on the middle of its width.
"""
import bpy, bmesh, json, math, random, struct, sys
from pathlib import Path
import numpy as np
from mathutils import Vector

here = Path(__file__).resolve().parent.parent
asked = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []

# Linear, as in build_mannequin.py, but a good deal darker than the dolls: they have to stand out against it even in full sunlight.
# EDGE: what one can hold on to or stand on at a height. FLOOR is darker than any wall.
WHITE, EDGE, FLOOR, GREY, CORE = 0.50, 0.29, 0.17, 0.13, 0.05
GAP, DEEP = 0.03, 0.05  # of a joint: how wide, how far behind it the core lies
CUT = 0.045             # how much is taken off an edge


class Block:
    def __init__(self, name, pillar=None):
        self.name, self.pillar, self.meshes, self.bodies = name, pillar, [], []

    # ---- what is seen

    def take(self, bm, colour, cut):
        if colour == GREY: cut = cut or .012  # without an edge its caps would bend the light on its sides
        bmesh.ops.dissolve_limit(bm, angle_limit=math.radians(1), verts=bm.verts, edges=bm.edges)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        if cut:
            sharp = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle() > math.radians(25)]
            bmesh.ops.bevel(bm, geom=sharp, offset=cut, offset_type='OFFSET', segments=2, profile=0.5, affect='EDGES', clamp_overlap=True)
        # The large faces stay flat, only what was taken off the edges is round.
        lie = {v: Vector() for v in bm.verts}
        for f in bm.faces:
            for v in f.verts: lie[v] += f.normal * f.calc_area() ** 2
        bmesh.ops.triangulate(bm, faces=bm.faces)
        bm.verts.index_update()
        self.meshes.append((np.array([v.co for v in bm.verts]), np.array([lie[v].normalized() for v in bm.verts]),
                            np.array([[v.index for v in f.verts] for f in bm.faces]), colour))
        bm.free()

    def hull(self, points, colour=WHITE, cut=CUT, body=False):
        bm = bmesh.new()
        for p in points: bm.verts.new(p)
        out = bmesh.ops.convex_hull(bm, input=bm.verts)
        bmesh.ops.delete(bm, geom=list({g for g in out['geom_interior'] + out['geom_unused'] if isinstance(g, bmesh.types.BMVert)}), context='VERTS')
        if body: self.body([tuple(v.co) for v in bm.verts])
        self.take(bm, colour, cut)

    def box(self, x0, x1, y0, y1, z0, z1, colour=WHITE, cut=CUT, body=False):
        self.hull(corners(x0, x1, y0, y1, z0, z1), colour, cut, body)

    def prism(self, outline, z0, z1, colour=WHITE, cut=CUT, flat=False):
        """An outline of X and Y drawn out along Z; flat: of X and Z drawn out along Y. It may have hollows."""
        put = (lambda a, b, c: (a, c, b)) if flat else (lambda a, b, c: (a, b, c))
        bm = bmesh.new()
        rings = [[bm.verts.new(put(a, b, c)) for a, b in outline] for c in (z0, z1)]
        for ring in rings: bm.faces.new(ring)
        for i in range(len(outline)):
            k = (i + 1) % len(outline)
            bm.faces.new((rings[0][i], rings[0][k], rings[1][k], rings[1][i]))
        self.take(bm, colour, cut)

    def drum(self, r0, r1, y0, y1, colour=WHITE, cut=CUT, x=0, z=0, sides=48):
        self.hull([(x + r * math.cos(a), y, z + r * math.sin(a)) for r, y in ((r0, y0), (r1, y1)) for a in np.linspace(0, math.tau, sides, endpoint=False)], colour, cut)

    # ---- what is touched

    def body(self, points): self.bodies.append([tuple(map(float, p)) for p in points])
    def touch(self, x0, x1, y0, y1, z0, z1): self.body(corners(x0, x1, y0, y1, z0, z1))
    def round(self, r0, r1, y0, y1, sides=24):
        self.body([(r * math.cos(a), y, r * math.sin(a)) for r, y in ((r0, y0), (r1, y1)) for a in np.linspace(0, math.tau, sides, endpoint=False)])

    # ---- its files

    def save(self):
        points = np.concatenate([m[0] for m in self.meshes]).astype('<f4')
        normals = np.concatenate([m[1] for m in self.meshes]).astype('<f4')
        base = np.cumsum([0] + [len(m[0]) for m in self.meshes])
        index = np.concatenate([m[2] + b for m, b in zip(self.meshes, base)]).astype('<u4')
        # The normals of glTF and the way round of its triangles have to agree.
        a, b, c = (points[index[:, i]] for i in range(3))
        wrong = (np.cross(b - a, c - a) * (normals[index[:, 0]] + normals[index[:, 1]] + normals[index[:, 2]])).sum(1) < 0
        index[wrong] = index[wrong][:, ::-1]
        colours = np.concatenate([np.tile([m[3]] * 3 + [1], (len(m[0]), 1)) for m in self.meshes]).astype('<f4')
        data, views, accessors = b'', [], []

        def add(array, kind, code, target, ends=False):
            nonlocal data
            views.append({'buffer': 0, 'byteOffset': len(data), 'byteLength': array.nbytes, 'target': target})
            accessors.append({'bufferView': len(views) - 1, 'componentType': code, 'count': array.size if kind == 'SCALAR' else len(array), 'type': kind,
                              **({'min': array.min(0).tolist(), 'max': array.max(0).tolist()} if ends else {})})
            data += array.tobytes()
            return len(accessors) - 1

        laid = {'POSITION': add(points, 'VEC3', 5126, 34962, True), 'NORMAL': add(normals, 'VEC3', 5126, 34962), 'COLOR_0': add(colours, 'VEC4', 5126, 34962)}
        faces = add(index.reshape(-1), 'SCALAR', 5125, 34963)
        out = {'asset': {'version': '2.0', 'generator': 'Tools/build_blocks.py'}, 'scene': 0, 'scenes': [{'name': self.name, 'nodes': [0]}],
               'nodes': [{'name': self.name, 'mesh': 0}], 'materials': [{'name': 'Block', 'pbrMetallicRoughness': {'metallicFactor': 0, 'roughnessFactor': 0.75}}],
               'meshes': [{'name': self.name, 'primitives': [{'attributes': laid, 'indices': faces, 'material': 0}]}],
               'accessors': accessors, 'bufferViews': views, 'buffers': [{'byteLength': len(data)}]}
        text = json.dumps(out, separators=(',', ':')).encode()
        text += b' ' * (-len(text) % 4)
        model = here / f'Art/Blocks/{self.name}.glb'
        model.parent.mkdir(parents=True, exist_ok=True)
        model.write_bytes(struct.pack('<4sII', b'glTF', 2, 28 + len(text) + len(data)) + struct.pack('<I4s', len(text), b'JSON') + text + struct.pack('<I4s', len(data), b'BIN\0') + data)
        ticket = model.with_suffix('.glb.import')
        if not ticket.exists(): ticket.write_text(IMPORT, encoding='utf-8', newline='\n')

        shapes = [f'[sub_resource type="ConvexPolygonShape3D" id="Body{i}"]\npoints = PackedVector3Array({", ".join(number(v) for p in b for v in p)})\n' for i, b in enumerate(self.bodies, 1)]
        nodes = [f'[node name="Shape{i if i > 1 else ""}" type="CollisionShape3D" parent="."]\nshape = SubResource("Body{i}")\n' for i in range(1, len(self.bodies) + 1)]
        kind = 'StaticBody3D' if self.bodies else 'Node3D'
        root = f'[node name="{self.name}" type="{kind}"' + (' groups=["pillar"]' if self.pillar else '') + ']\n' + ('collision_mask = 0\n' if self.bodies else '') + (f'metadata/radius = {number(self.pillar)}\n' if self.pillar else '')
        scene = here / f'Scenes/Blocks/{self.name}.tscn'
        scene.parent.mkdir(parents=True, exist_ok=True)
        scene.write_text('\n'.join(['[gd_scene format=3]\n', f'[ext_resource type="PackedScene" path="res://Art/Blocks/{self.name}.glb" id="1"]\n', *shapes, root,
                                    '[node name="Model" parent="." instance=ExtResource("1")]\n', *nodes]), encoding='utf-8', newline='\n')
        print('BLOCK', self.name, len(index), 'triangles', len(self.bodies), 'bodies', points.min(0).round(2), points.max(0).round(2), flush=True)


IMPORT = '''[remap]

importer="scene"
importer_version=1
type="PackedScene"

[params]

meshes/ensure_tangents=false
meshes/generate_lods=false
meshes/create_shadow_meshes=true
animation/import=false
_subresources={
"materials": {
"Block": {
"use_external/enabled": true,
"use_external/fallback_path": "res://Art/Blocks/Block.tres",
"use_external/path": "res://Art/Blocks/Block.tres"
}
}
}
'''


def number(v): return f'{v:.3f}'.rstrip('0').rstrip('.').replace('-0', '0') if abs(v) < 0.0005 else f'{v:.3f}'.rstrip('0').rstrip('.')
def corners(x0, x1, y0, y1, z0, z1): return [(x, y, z) for x in (x0, x1) for y in (y0, y1) for z in (z0, z1)]


def split(a, b, parts):
    """The stretch from a to b in pieces, with half a joint left at both ends. parts: how wide each is, in any measure."""
    at, whole = a, sum(parts)
    for p in parts:
        to = at + (b - a) * p / whole
        yield at + GAP / 2, to - GAP / 2
        at = to


blocks = {}
def block(make):
    blocks[make.__name__] = make
    return make


# ---------- walls ----------

THICK, HIGH = 2.4, 10.0
COURSES = ((0.0, 1.0, (4, 4)), (1.0, 3.6, (2, 4, 2)), (3.6, 6.2, (4, 4)), (6.2, 8.8, (2, 4, 2)))  # from, to, and how wide its stones are


def courses(b, x0, x1, z0, z1, top=lambda x: 99.0):
    """Large stones as deep as the wall. top: how high it still stands there."""
    for y0, y1, parts in COURSES:
        for a, c in split(x0, x1, parts):
            t = min(y1, top((a + c) / 2))
            if t - y0 < 0.3: continue
            foot = 0.05 if y0 == 0 else 0
            b.box(a, c, y0 + (0 if y0 == 0 else GAP / 2), t - GAP / 2, z0 - foot, z1 + foot)


@block
def Wall():
    b = Block('Wall')
    b.box(-4 + .01, 4 - .01, .1, 9.9, -THICK + DEEP, -DEEP, CORE, 0)
    courses(b, -4, 4, -THICK, 0)
    for a, c in split(-4, 4, (1, 1)): b.box(a, c, 8.8 + GAP * 2.5, HIGH, -THICK, 0, EDGE)
    # A parapet on the far side, with gaps to look through.
    for x in (-2, 2): b.box(x - 1.2, x + 1.2, HIGH + .02, 11.3, -THICK, -THICK + .6)
    b.touch(-4, 4, 0, HIGH, -THICK, 0)
    for x in (-2, 2): b.touch(x - 1.2, x + 1.2, HIGH - .1, 11.3, -THICK, -THICK + .6)
    return b


@block
def WallBroken():
    b = Block('WallBroken', 4.2)
    steps = ((-4, -2, 8.8), (-2, 0, 6.2), (0, 2, 4.4), (2, 4, 2.3))
    top = lambda x: next(h for x0, x1, h in steps if x < x1 + 1e-6)
    for x0, x1, h in steps:
        b.box(x0 + .02, x1 - DEEP, .1, h - .12, -THICK + DEEP, -DEEP, CORE, 0)
        for y0, y1, parts in COURSES:
            t = min(y1, h)
            if t - y0 < 0.3: continue
            foot = .05 if y0 == 0 else 0
            b.box(x0 + GAP / 2, x1 - GAP / 2, y0 + (GAP / 2 if y0 else 0), t - GAP / 2, -THICK - foot, foot, EDGE if t == h and h - y0 < 1 else WHITE)
        b.touch(x0, x1, 0, h - GAP / 2, -THICK, 0)
    return b


@block
def WallLow():
    """Cover for a man: he can look over it, and vault it."""
    b = Block('WallLow', 2.1)
    b.box(-1.95, 1.95, .05, 1.1, -.75, -.05, CORE, 0)
    for a, c in split(-2, 2, (3, 2)): b.box(a, c, 0, .95, -.8, 0)
    b.box(-2, 2, .95 + GAP, 1.25, -.8, 0, EDGE)
    b.touch(-2, 2, 0, 1.25, -.8, 0)
    return b


@block
def Tower():
    """A round corner. Its middle is on the inner edge of the walls that meet there, or anywhere else."""
    b = Block('Tower', 4.0)
    R, top = 4.0, 12.0
    b.drum(R - DEEP * 1.5, R - DEEP * 1.5, .1, top - .1, CORE, 0)
    for y0, y1, colour in ((0, 1.0, WHITE), (1.0, 4.6, WHITE), (4.6, 4.9, GREY), (4.9, 8.5, WHITE), (8.5, 8.8, GREY), (8.8, 10.9, WHITE), (10.9, top, EDGE)):
        r = R + (.05 if y0 == 0 else -.03 if colour == GREY else 0)
        b.drum(r, r, y0 + (GAP / 2 if y0 else 0), y1 - (GAP / 2 if y1 < top else 0), colour, CUT if colour != GREY else 0, sides=64)
    b.round(R, R, 0, top, 32)
    n = 8
    for i in range(n):
        m, h = i * math.tau / n, math.tau / n * .31
        ring = lambda r, a, y: (r * math.cos(a), y, r * math.sin(a))
        ends = [ring(r, m + s, y) for r in (R - .65, R) for s in np.linspace(-h, h, 5) for y in (top + .02, top + 1.3)]
        b.hull(ends)
        b.body([ring(r, m + s, y) for r in (R - .65, R) for s in (-h, 0, h) for y in (top - .1, top + 1.3)])
    return b


@block
def Gatehouse():
    """Two walls wide. Whoever is no taller than 14 metres and no wider than 11 gets through."""
    b = Block('Gatehouse')
    z0, z1, half, spring, top = -THICK - .4, .4, 6.0, 8.8, 17.0
    for s in (-1, 1):
        x0, x1 = sorted((s * half, s * 8))
        b.box(x0 + .05, x1 - .05, .1, top - .3, z0 + DEEP, z1 - DEEP, CORE, 0)
        for y0, y1, _ in COURSES:
            f = .05 if y0 == 0 else 0
            b.box(x0, x1, y0 + (GAP / 2 if y0 else 0), y1 - GAP / 2, z0 - f, z1 + f)
        b.touch(x0, x1, 0, top, z0, z1)
    arc = lambda r, a: (r * math.cos(a), spring + r * math.sin(a))
    n, thick = 11, 1.15
    for i in range(n):
        a0, a1 = math.pi * i / n, math.pi * (i + 1) / n
        gap = GAP / 2 / half
        b.prism([arc(r, a) for r, way in ((half, 1), (half + thick, -1)) for a in np.linspace(a0 + gap, a1 - gap, 6)[::way]], z0 - .05, z1 + .05, EDGE if i == n // 2 else WHITE)
        b.body([(x, y, z) for x, y in [arc(r, a) for r in (half, half + thick) for a in (a0, a1)] for z in (z0, z1)])
    # Between the arch and the crown.
    R = half + thick + GAP
    for s in (-1, 1):
        line = [(s * x, y) for x, y in [arc(R, a) for a in np.linspace(math.acos(min(1, (8 - GAP / 2) / R)) if R > 8 else 0.0, math.pi / 2 - GAP / R, 14)]]
        line = [(s * (8 - GAP / 2), spring + GAP / 2)] * (R < 8) + line
        b.prism(line + [(s * GAP / 2, 16.0 - GAP / 2), (s * (8 - GAP / 2), 16.0 - GAP / 2)], z0, z1)
        at = [arc(half + thick, a) for a in np.linspace(0, math.pi / 2, 7)]
        for (xa, ya), (xb, yb) in zip(at, at[1:]): b.body([(s * x, y, z) for x, y in ((xa, ya), (xb, yb), (xa, 16.1), (xb, 16.1)) for z in (z0, z1)])
    b.prism([(-7.9, 16.0 - .1), (-7.9, 16.2), (7.9, 16.2), (7.9, 16.0 - .1)], z0 + DEEP, z1 - DEEP, CORE, 0)
    for a, c in split(-8, 8, (1, 1, 1, 1)): b.box(a, c, 16.0 + GAP, top, z0, z1, EDGE)
    b.touch(-6, 6, 16.0, top, z0, z1)
    return b


# ---------- pillars ----------

@block
def Pillar():
    b = Block('Pillar', 1.3)
    b.box(-1.3, 1.3, 0, .7, -1.3, 1.3)
    b.drum(.98, .98, .5, 7.6, CORE, 0)
    for y0, y1 in ((.7, 1.0), (4.0, 4.3), (7.0, 7.3)): b.drum(1.02, 1.02, y0 + GAP, y1 - GAP, GREY, .03)
    for y0, y1 in ((1.0, 4.0), (4.3, 7.0)): b.drum(1.08, 1.08, y0, y1)
    b.box(-1.15, 1.15, 7.3, 8.0, -1.15, 1.15, EDGE)
    b.touch(-1.3, 1.3, 0, .7, -1.3, 1.3)
    b.round(1.08, 1.08, .6, 7.4)
    b.touch(-1.15, 1.15, 7.3, 8.0, -1.15, 1.15)
    return b


@block
def PillarBroken():
    b = Block('PillarBroken', 1.3)
    b.box(-1.3, 1.3, 0, .7, -1.3, 1.3)
    b.drum(.98, .98, .5, 1.2, CORE, 0)
    b.drum(1.02, 1.02, .7 + GAP, 1.0 - GAP, GREY, .03)
    ring = [(1.08 * math.cos(a), 1.08 * math.sin(a)) for a in np.linspace(0, math.tau, 48, endpoint=False)]
    b.hull([(x, 1.0, z) for x, z in ring] + [(x, 2.9 + .55 * x + .25 * z, z) for x, z in ring])
    b.touch(-1.3, 1.3, 0, .7, -1.3, 1.3)
    b.body([(x, y, z) for x, z in ring[::2] for y in (.6, 2.9 + .55 * x + .25 * z)])
    return b


@block
def Drum():
    """A piece of a pillar that has come down, on its side."""
    b = Block('Drum', 1.3)
    for x0, x1, r, colour in ((-1.35, 1.0, 1.08, WHITE), (1.0 + GAP, 1.25, 1.02, GREY)):
        b.hull([(x, r * math.cos(a) + 1.02, r * math.sin(a)) for x in (x0, x1) for a in np.linspace(0, math.tau, 48, endpoint=False)], colour)
    b.body([(x, 1.08 * math.cos(a) + 1.02, 1.08 * math.sin(a)) for x in (-1.35, 1.25) for a in np.linspace(0, math.tau, 24, endpoint=False)])
    return b


# ---------- floors and heights ----------

def plates(b, x0, x1, z0, z1, y0, y1, colour, size=4.0, cut=.025):
    nx, nz = round((x1 - x0) / size), round((z1 - z0) / size)
    for ax, cx in split(x0, x1, [1] * nx):
        for az, cz in split(z0, z1, [1] * nz): b.box(ax, cx, y0, y1, az, cz, colour, cut)


@block
def Floor():
    """Only to be seen: it lies with its top on Y 0, on ground that carries bodies."""
    b = Block('Floor')
    b.box(-4, 4, -.3, -.025, -4, 4, CORE, 0)
    plates(b, -4, 4, -4, 4, -.3, 0, FLOOR)
    return b


@block
def Sill():
    """The floor within a gatehouse. Only to be seen."""
    b = Block('Sill')
    b.box(-6, 6, -.3, -.025, -THICK, 0, CORE, 0)
    for a, c in split(-6, 6, (1, 1, 1)): b.box(a, c, -.3, 0, -THICK + GAP / 2, -GAP / 2, EDGE, .025)
    return b


@block
def FloorHeart():
    """The middle of a place, 16 metres wide, with two rings. Only to be seen."""
    b = Block('FloorHeart')
    b.box(-8, 8, -.3, -.025, -8, 8, CORE, 0)
    ring = lambda r, a: (r * math.cos(a), r * math.sin(a))
    g, n = GAP / 2, 24
    for q in range(4):
        a0, a1 = q * math.pi / 2, (q + 1) * math.pi / 2
        sx, sz = (1, -1, -1, 1)[q], (1, 1, -1, -1)[q]
        turn = [ring(7.4, a) for a in np.linspace(a0 + g / 7.4, a1 - g / 7.4, n)]
        first, last = turn[0], turn[-1]
        edge = lambda p: (sx * (8 - g), p[1]) if abs(p[0]) > abs(p[1]) else (p[0], sz * (8 - g))
        b.prism(turn + [edge(last), (sx * (8 - g), sz * (8 - g)), edge(first)], -.3, 0, FLOOR, .025, True)
        for inner, outer, colour in ((3.4, 6.9, FLOOR), (6.9 + GAP, 7.4 - GAP, GREY), (2.9 + GAP, 3.4 - GAP, GREY)):
            b.prism([ring(r, a) for r, way in ((inner, 1), (outer, -1)) for a in np.linspace(a0 + g / r, a1 - g / r, n)[::way]], -.3, 0, colour, .02, True)
    b.drum(2.9, 2.9, -.3, 0, FLOOR, .025, sides=64)
    return b


def deck(name, x, high, deep):
    b = Block(name)
    b.box(-x + DEEP, x - DEEP, .05, high - .1, -deep + DEEP, -DEEP, CORE, 0)
    rows = [0] + [high * k / max(1, round(high / 1.5)) for k in range(1, max(1, round(high / 1.5)))] + [high - .3]
    for k, (y0, y1) in enumerate(zip(rows, rows[1:])):
        parts = [2] * round(x) if k % 2 == 0 else [1] + [2] * (round(x) - 1) + [1]
        for a, c in split(-x, x, parts): b.box(a, c, y0 + (GAP / 2 if y0 else 0), y1 - GAP / 2, -deep, 0)
    # The slab on top: a light edge all around, and the darker ground one walks on within it.
    b.box(-x, x, high - .3 + GAP, high, -deep, 0, EDGE)
    b.touch(-x, x, 0, high, -deep, 0)
    return b


@block
def Deck(): return deck('Deck', 4, 3.0, 8.0)
@block
def DeckSmall(): return deck('DeckSmall', 2, 3.0, 4.0)
@block
def DeckLow(): return deck('DeckLow', 2, 1.5, 4.0)


@block
def Stairs():
    """Up by 3 metres over 6, 4 wide. Its upper end is on Z 0, so it goes before a deck."""
    b = Block('Stairs')
    n, rise, run = 15, .2, .4
    for i in range(n - 1):  # the last step is the deck itself
        y, z = (i + 1) * rise, (n - 1 - i) * run
        b.box(-1.7 + GAP, 1.7 - GAP, max(0, y - .32), y, z - run - .04, z, EDGE if i % 2 else WHITE, .02)
        b.touch(-1.7, 1.7, 0, y, z - run, z)
    long = (n - 1) * run
    side = [(0, 0), (long + .1, 0), (long + .1, .25), (.0, 3.0)]
    for s in (-1, 1):
        b.hull([(x, y, z) for x in (s * 1.7, s * 2.0) for z, y in side], WHITE, .03)
        b.body([(x, y, z) for x in (s * 1.7, s * 2.0) for z, y in side])
    b.hull([(x, y, z) for x in (-1.7, 1.7) for z, y in ((0.02, .02), (long - .5, .02), (0.02, 2.55))], CORE, 0)
    return b


@block
def Ramp():
    """Up by 3 metres over 8, 4 wide, before a deck like the stairs."""
    b = Block('Ramp')
    line = lambda z: 3.0 * (1 - z / 8.0)
    b.hull([(x, y, z) for x in (-1.95, 1.95) for z, y in ((0, 0), (7.6, 0), (0, 2.9))], CORE, 0)
    for z0, z1 in split(0, 7.96, (1, 1, 1, 1)):
        b.hull([(x, y, z) for x in (-2, 2) for z in (z0, z1) for y in (max(0, line(z) - .35), line(z))], EDGE, .03)
    for x0, x1 in ((-2, -1.7), (1.7, 2)): b.hull([(x, y, z) for x in (x0, x1) for z, y in ((0, 0), (7.9, 0), (0, 2.64), (5.97, .39))], WHITE, .02)
    b.body([(x, y, z) for x in (-2, 2) for z, y in ((0, 0), (8.0, 0), (0, 3.0))])
    return b


# ---------- what lies about ----------

def boulder(name, seed, size, count=15):
    dice = random.Random(seed)
    b = Block(name, round(max(size[0], size[2]) * .95, 2))
    points = []
    while len(points) < count:
        v = Vector([dice.gauss(0, 1) for _ in range(3)]).normalized()
        if all((v - w).length > .62 for w in points): points.append(v)
        elif dice.random() < .02: points.append(v)
    laid = [(p.x * size[0], max(-.3, p.y) * size[1] + .3 * size[1] - .12, p.z * size[2]) for p in points]
    b.hull(laid, WHITE, .07, True)
    return b


@block
def BoulderA(): return boulder('BoulderA', 3, (1.5, 1.5, 1.2))
@block
def BoulderB(): return boulder('BoulderB', 8, (2.4, 2.3, 2.0), 17)
@block
def BoulderC(): return boulder('BoulderC', 21, (.8, .75, .9), 12)


@block
def Rubble():
    """Stones that have come out of a wall."""
    b = Block('Rubble', 1.9)
    dice = random.Random(5)
    for x, z, y, sx, sy, sz in ((0, 0, 0, 1.5, .8, .9), (1.45, .5, 0, .9, .6, .8), (-1.35, .55, 0, .8, .55, 1.1), (.3, .1, .8, .9, .55, .8), (.5, 1.25, 0, .7, .45, .5), (-.6, -1.05, 0, 1.0, .5, .6), (1.3, -.8, 0, .5, .35, .5)):
        a = dice.uniform(-.6, .6)
        c, s = math.cos(a), math.sin(a)
        points = [(x + u * c + w * s, y + v, z - u * s + w * c) for u, v, w in corners(-sx / 2, sx / 2, 0, sy, -sz / 2, sz / 2)]
        b.hull(points, EDGE if y else WHITE, .04, True)
    return b


if __name__ == '__main__':
    for name, make in blocks.items():
        if not asked or name in asked: make().save()
