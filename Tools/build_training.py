"""Models of the training ground: the sandbag, the gallows it hangs on, and the Godot head that a hero can wear in admin mode.

    blender -b --factory-startup -P Tools/build_training.py -- <this project>

The head is the outline of the Godot logo (Andrea Calabro, CC BY 4.0) drawn out into a body; the logo itself lies on it as a texture.
Everything is written in the game's axes: up is Y, ahead is +Z. Blender's are (x, -z, y).
"""
import math, re, sys
from pathlib import Path
import bpy

here = Path(sys.argv[sys.argv.index('--') + 1])
art = here / 'Art' / 'Training'


def clear():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def make(name, points, faces, uv, uv2=None, sharp=40, material=None):
    """points in the game's axes. uv: for every point, or for every corner of every face. V runs down, as in the game."""
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata([(x, -z, y) for x, y, z in points], [], faces)
    for title, laid in (('UVMap', uv), ('Second', uv2)):
        if laid is None: continue
        layer = mesh.uv_layers.new(name=title)
        for i, loop in enumerate(mesh.loops):
            u, v = laid[loop.vertex_index] if len(laid) == len(points) else laid[i]
            layer.data[i].uv = (u, 1 - v)
    for p in mesh.polygons: p.use_smooth = True
    mesh.set_sharp_from_angle(angle=math.radians(sharp))
    mesh.materials.append(bpy.data.materials.new(material or name))
    thing = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(thing)
    return thing


def save(path):
    bpy.ops.export_scene.gltf(filepath=str(path), export_format='GLB', export_yup=True, export_animations=False, export_materials='EXPORT')
    print('written', path.name, [(o.name, len(o.data.vertices)) for o in bpy.data.objects if o.type == 'MESH'])


# ---------- the sandbag ----------

LONG, WIDE = 1.2, 0.27  # metres
FACE = 0.42  # metres the face is wide


def sandbag():
    """Hangs down from its origin, which is where it is tied up. Its face looks ahead."""
    clear()
    rings, around = 40, 64
    points, uv, uv2, faces = [], [], [], []
    for r in range(rings + 1):
        t = r / rings  # from the knot down
        low = -t * LONG
        body = min(1, t / 0.16)
        wide = 0.045 + (WIDE - 0.045) * (body * body * (3 - 2 * body)) ** 0.7
        end = max(0, (t - 0.9) / 0.1)
        wide *= math.sqrt(max(0, 1 - end * end * 0.96))
        wide *= 1 + 0.07 * math.sin(math.pi * min(1, t * 1.05)) ** 3 * t  # the sand has sunk
        gather = (1 - body) * 0.2
        for a in range(around + 1):
            turn = a / around * math.tau - math.pi  # the seam is at the back
            out = wide * (1 + gather * math.cos(turn * 11) + 0.012 * math.sin(turn * 3 + t * 9) + 0.01 * math.sin(turn * 2 - t * 15))
            points.append((-math.sin(turn) * out, low, math.cos(turn) * out))
            uv.append((a / around * math.tau * WIDE, t * LONG))
            # Seen from the front its left is at +X, as everything's right hand is at -X.
            uv2.append((0.5 - turn * WIDE / FACE, 0.5 + (t - 0.5) * LONG / FACE))
    for r in range(rings):
        for a in range(around):
            i = r * (around + 1) + a
            faces.append((i, i + 1, i + around + 2, i + around + 1))
    outward(points, faces)
    make('Sack', points, faces, uv, uv2, 60)
    tie = []
    rope(tie, [(0, 0.84, 0), (0, 0.0, 0)], 0.016)
    for k in range(3): rope(tie, [(0.05 * math.cos(i / 20 * math.tau), -0.035 - k * 0.026, 0.05 * math.sin(i / 20 * math.tau)) for i in range(21)], 0.014)
    join('Rope', tie)
    save(art / 'Sandbag.glb')


def outward(points, faces):
    """Turns every face so that its front looks away from the axis, or from the middle of the whole."""
    middle = [sum(p[i] for p in points) / len(points) for i in range(3)]
    for k, f in enumerate(faces):
        a, b, c = (points[f[i]] for i in (0, 1, 2))
        u, v = [b[i] - a[i] for i in range(3)], [c[i] - a[i] for i in range(3)]
        n = (u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0])
        away = [(a[i] + b[i] + c[i]) / 3 - middle[i] for i in range(3)]
        if sum(n[i] * away[i] for i in range(3)) < 0: faces[k] = tuple(reversed(f))


def rope(into, way, thick):
    sides, points, faces, uv, gone = 8, [], [], [], 0
    for i, at in enumerate(way):
        a, b = way[max(0, i - 1)], way[min(len(way) - 1, i + 1)]
        if i: gone += math.dist(at, way[i - 1])
        along = [(b[k] - a[k]) / (math.dist(a, b) or 1) for k in range(3)]
        side = (1, 0, 0) if abs(along[1]) > 0.9 else (0, 1, 0)
        x = cross(along, side)
        size = math.hypot(*x)
        x = [k / size for k in x]
        y = cross(along, x)
        for s in range(sides + 1):
            t = s / sides * math.tau
            points.append(tuple(at[k] + (x[k] * math.cos(t) + y[k] * math.sin(t)) * thick for k in range(3)))
            uv.append((s / sides * 0.1, gone))
    for i in range(len(way) - 1):
        for s in range(sides):
            j = i * (sides + 1) + s
            faces.append((j, j + 1, j + sides + 2, j + sides + 1))
    into.append((points, faces, uv))


def cross(a, b):
    return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])


def join(name, parts, sharp=40):
    points, faces, uv = [], [], []
    for p, f, t in parts:
        first = len(points)
        points += p
        uv += t
        faces += [tuple(first + i for i in face) for face in f]
    make(name, points, faces, uv, None, sharp)


# ---------- the gallows ----------

HIGH, REACH = 2.62, 1.3  # the beam above the ground, and how far beside its post the bag hangs


def beam(into, a, b, thick):
    """A squared timber with worn edges. The grain runs along it."""
    along = [(b[k] - a[k]) / math.dist(a, b) for k in range(3)]
    x = cross(along, (0, 0, 1) if abs(along[2]) < 0.9 else (0, 1, 0))
    size = math.hypot(*x)
    x = [k / size for k in x]
    y = cross(along, x)
    h, e = thick / 2, thick * 0.09
    outline = [(h, -h + e), (h, h - e), (h - e, h), (-h + e, h), (-h, h - e), (-h, -h + e), (-h + e, -h), (h - e, -h)]
    long = math.dist(a, b)
    points, faces, uv = [], [], []
    for at, far, less in ((a, 0, 1 - 0.1), (a, e, 1), (b, long - e, 1), (b, long, 1 - 0.1)):
        start = [a[k] + along[k] * far for k in range(3)]
        for i in range(9):
            p, q = outline[i % 8]
            points.append(tuple(start[k] + (x[k] * p + y[k] * q) * less for k in range(3)))
            uv.append((i / 8 * thick * 4, far))
    for r in range(3):
        for i in range(8): faces.append((r * 9 + i, r * 9 + i + 1, (r + 1) * 9 + i + 1, (r + 1) * 9 + i))
    faces += [tuple(range(8)), tuple(range(27, 35))]
    outward(points, faces)
    into.append((points, faces, uv))


def gallows():
    """Stands on the ground. Its origin is under the bag."""
    clear()
    parts = []
    beam(parts, (REACH, -0.3, 0), (REACH, HIGH + 0.22, 0), 0.17)
    beam(parts, (REACH + 0.3, HIGH, 0), (-0.28, HIGH, 0), 0.14)
    beam(parts, (REACH - 0.02, HIGH - 0.75, 0), (REACH - 0.75, HIGH - 0.02, 0), 0.1)
    beam(parts, (REACH, 0.05, -0.72), (REACH, 0.05, 0.72), 0.14)
    for side in (-1, 1): beam(parts, (REACH, 0.06, side * 0.6), (REACH, 0.68, side * 0.03), 0.09)
    join('Gallows', parts, 30)
    save(art / 'Gallows.glb')


# ---------- the Godot head ----------

MIDDLE, SIDE, DEEP = (0.0, 1.85, 0.005), 0.43, 0.2  # metres on the hero: its middle, how wide, and from there to the front


def flatten(path):
    """All the points along each closed line of an SVG path."""
    words = re.findall(r'[a-zA-Z]|-?(?:\d+\.\d*|\.\d+|\d+)', path)
    lines, at, begun, k, order = [], (0, 0), (0, 0), 0, None
    count = {'m': 2, 'l': 2, 'h': 1, 'v': 1, 'q': 4, 'c': 6, 'z': 0}
    while k < len(words):
        if words[k].isalpha(): order, k = words[k], k + 1
        low = order.lower()
        n = count[low]
        v, k = [float(w) for w in words[k:k + n]], k + n
        if low == 'z':
            at = begun
            continue
        off = at if order.islower() else (0, 0)
        if low == 'h': to = [(v[0] + off[0], at[1])]
        elif low == 'v': to = [(at[0], v[0] + off[1])]
        else: to = [(v[i] + off[0], v[i + 1] + off[1]) for i in range(0, n, 2)]
        if low == 'm':
            at = begun = to[0]
            lines.append([at])
            order = 'l' if order == 'm' else 'L'
            continue
        if low in 'qc':
            net = [at] + to
            steps = 8 if low == 'q' else 48
            for s in range(1, steps + 1):
                p = net
                while len(p) > 1: p = [(a[0] + (b[0] - a[0]) * s / steps, a[1] + (b[1] - a[1]) * s / steps) for a, b in zip(p, p[1:])]
                lines[-1].append(p[0])
        else: lines[-1].append(to[0])
        at = to[-1]
    return lines


def head():
    clear()
    svg = (art / 'GodotHead.svg').read_text(encoding='utf-8')
    blue = re.search(r'<path fill="#478cbf" d="([^"]+)"', svg).group(1)
    crown, jaw = flatten(blue)
    # The crown begins at the left end of the teeth and follows them to the right end; only what comes after that is outline.
    right = max(i for i, p in enumerate(crown) if abs(p[1] - 673) < 2 and p[0] > 900)
    outline = crown[right:] + [crown[0]]
    chin = [p for p in jaw if p[1] > 744][:49]  # left to right
    outline += chin
    # Even steps, so that the sides are not made of long splinters.
    ring, step = [], 12
    for a, b in zip(outline, outline[1:] + outline[:1]):
        n = max(1, round(math.dist(a, b) / step)) if math.dist(a, b) > 0.5 else 0
        ring += [(a[0] + (b[0] - a[0]) * i / n, a[1] + (b[1] - a[1]) * i / n) for i in range(n)]
    xs, ys = [p[0] for p in ring], [p[1] for p in ring]
    middle, scale = ((min(xs) + max(xs)) / 2, (min(ys) + max(ys)) / 2), SIDE / (max(xs) - min(xs))
    print('outline', len(ring), 'points', min(xs), max(xs), min(ys), max(ys))

    points, faces, uv, layers, power = [], [], [], 13, 3.2
    count = len(ring)
    def layer(z, share, front):
        for x, y in ring:
            x, y = middle[0] + (x - middle[0]) * share, middle[1] + (y - middle[1]) * share
            points.append((MIDDLE[0] + (x - middle[0]) * scale, MIDDLE[1] - (y - middle[1]) * scale, MIDDLE[2] + z))
            uv.append((x / 1024, y / 1024) if front else (0.01, 0.01))  # nothing but blue on the back of it
    # Rounded like a cushion: angles in equal steps, from the edge to the front and to the back.
    for front in (True, False):
        first = len(points)
        for l in range(layers):
            t = l / layers * math.pi / 2
            layer((1 if front else -1) * DEEP * math.sin(t) ** (2 / power), math.cos(t) ** (2 / power), front)
        tip = len(points)
        points.append((MIDDLE[0], MIDDLE[1], MIDDLE[2] + (DEEP if front else -DEEP)))
        uv.append((middle[0] / 1024, middle[1] / 1024) if front else (0.01, 0.01))
        for l in range(layers):
            for i in range(count):
                a, b = first + l * count + i, first + l * count + (i + 1) % count
                face = (a, b, b + count, a + count) if l < layers - 1 else (a, b, tip)
                faces.append(face if front else tuple(reversed(face)))
    # The outline runs the one way or the other: the front has to look ahead.
    a, b, c = (points[i] for i in faces[(layers - 1) * count][:3])
    if (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0]) < 0: faces = [tuple(reversed(f)) for f in faces]
    space = sum(points[f[0]][0] * (points[f[1]][1] * points[f[2]][2] - points[f[1]][2] * points[f[2]][1])
                + points[f[0]][1] * (points[f[1]][2] * points[f[2]][0] - points[f[1]][0] * points[f[2]][2])
                + points[f[0]][2] * (points[f[1]][0] * points[f[2]][1] - points[f[1]][1] * points[f[2]][0]) for g in faces for f in ([g[:3]] if len(g) == 3 else [g[:3], (g[0], g[2], g[3])])) / 6
    assert space > 0, 'inside out'
    # Smooth across the edge between front and back, though each has points of its own there for its texture.
    thing = make('GodotHead', points, faces, uv, None, 50)
    bone = bpy.data.armatures.new('Rig')
    rig = bpy.data.objects.new('Rig', bone)
    bpy.context.scene.collection.objects.link(rig)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode='EDIT')
    skull = bone.edit_bones.new('Head')
    skull.head, skull.tail = (0, 0, 1.72), (0, 0, 1.95)
    bpy.ops.object.mode_set(mode='OBJECT')
    thing.vertex_groups.new(name='Head').add(range(len(points)), 1, 'REPLACE')
    thing.parent = rig
    thing.modifiers.new('Rig', 'ARMATURE').object = rig
    save(art / 'GodotHead.glb')


sandbag()
gallows()
head()
