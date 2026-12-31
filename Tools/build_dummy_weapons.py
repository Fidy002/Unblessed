"""White stand-ins for all weapons, to go with the white jointed doll: Art/Mannequin/Weapons/*.glb, each named like the model it stands for.

    blender -b --factory-startup -P Tools/build_dummy_weapons.py -- <this project>              all of them
    blender -b --factory-startup -P Tools/build_dummy_weapons.py -- <this project> Coin Book    only these

Measures, grip and point are those of the real ones, in the game's axes, so poses and hits stay true. Those for the hand lie along +Z with an edge
to both sides (X), those of the foes stand along +Y as theirs do. What is held is grey, what strikes a lighter grey, and an edge has its bevel.
The hammer stands for nothing yet: its holds are nodes in the file, GripRight, GripLeft and Tip. Staff, Katana and Dagger are the only models of
those weapons there are: Art/Weapons/<name>.tscn has them in the colours of Art/Props/Carried.
Behind them comes what the classes have with them where one is chosen, see Scenes/ClassChoice.tscn.
"""
import sys
from math import cos, pi, sin
from pathlib import Path
import bpy
import numpy as np

here = Path(sys.argv[sys.argv.index('--') + 1]) / 'Art/Mannequin/Weapons'
asked = sys.argv[sys.argv.index('--') + 2:]
WHITE, STRIKE, EDGE, GRIP, DARK = 0.83, 0.60, 0.42, 0.24, 0.12  # linear
points, faces, colours = [], [], []


def vec(*a): return np.array(a, float)


def loft(rings, colour, side=None, caps=True):
    """A skin over rings of as many points each. colour: of all of it, or for a stretch between two rings. side: colour by its place in the ring."""
    n, base = len(rings[0]), sum(map(len, points))
    rings = np.array(rings, float)
    made = [((i * n + j, i * n + (j + 1) % n, (i + 1) * n + (j + 1) % n, (i + 1) * n + j), side[j] if side else colour(i) if callable(colour) else colour) for i in range(len(rings) - 1) for j in range(n)]
    if caps: made += [(tuple(range(n))[::-1], colour(0) if callable(colour) else colour), (tuple((len(rings) - 1) * n + j for j in range(n)), colour(len(rings) - 2) if callable(colour) else colour)]
    # Outwards, however it was wound.
    flat, space, middle = rings.reshape(-1, 3), 0, rings.reshape(-1, 3).mean(0)
    for f, _ in made:
        for k in range(1, len(f) - 1): space += np.dot(np.cross(flat[f[0]] - middle, flat[f[k]] - middle), flat[f[k + 1]] - middle)
    points.append(flat)
    for f, c in made:
        faces.append([base + i for i in (f if space > 0 else f[::-1])]); colours.append(c)


AXES = dict(x=(vec(1, 0, 0), vec(0, 1, 0), vec(0, 0, 1)), y=(vec(0, 1, 0), vec(1, 0, 0), vec(0, 0, 1)), z=(vec(0, 0, 1), vec(1, 0, 0), vec(0, 1, 0)))


def turned(axis, table, colour, at=(0, 0, 0), n=32):
    """Turned on a lathe. table: along the axis, radius, and the radius the other way if it is not round."""
    a, u, v = AXES[axis]
    loft([[vec(*at) + a * r[0] + u * r[1] * cos(t) + v * (r[2] if len(r) > 2 else r[1]) * sin(t) for t in np.arange(n) * 2 * pi / n] for r in table], colour)


def rod(way, thick, colour, n=16, flat=1.0):
    """A round bar along a way of points. thick: one radius, or one for each point."""
    way = np.array(way, float)
    thick = np.full(len(way), thick) if np.isscalar(thick) else np.array(thick, float)
    runs = np.gradient(way, axis=0); runs /= np.linalg.norm(runs, axis=1)[:, None]
    up = vec(0, 1, 0) if abs(runs[0][1]) < 0.9 else vec(1, 0, 0)
    rings = []
    for p, d, r in zip(way, runs, thick):
        side = np.cross(d, up); side /= np.linalg.norm(side)
        up = np.cross(side, d)
        rings.append([p + side * r * cos(t) + up * r * flat * sin(t) for t in np.arange(n) * 2 * pi / n])
    loft(rings, colour)


def ring(centre, a, b, r, thick, colour, n=32, m=12):
    """A ring in the plane of a and b."""
    a, b, centre = vec(*a), vec(*b), vec(*centre)
    c, base, made = np.cross(a, b), sum(map(len, points)), []
    r = (r, r) if np.isscalar(r) else r
    for i in range(n):
        s = 2 * pi * i / n
        out = a * cos(s) + b * sin(s)
        for j in range(m): made.append(centre + a * r[0] * cos(s) + b * r[1] * sin(s) + (out * cos(2 * pi * j / m) + c * sin(2 * pi * j / m)) * thick)
    points.append(np.array(made))
    for i in range(n):
        for j in range(m):
            k, l = (i + 1) % n, (j + 1) % m
            faces.append([base + i * m + j, base + k * m + j, base + k * m + l, base + i * m + l]); colours.append(colour)


def blade(axis, table, thick, colour=WHITE, bevel=0.3, edges=(True, True)):
    """Flat steel along the axis. table: along, the edge on one side, the edge on the other (both in X). Its bevels are the darker part.
    edges: which sides cut, the one towards -X first. The other stays as thick as its back."""
    a, w, t = (vec(0, 0, 1), vec(1, 0, 0), vec(0, 1, 0)) if axis == 'z' else (vec(0, 1, 0), vec(1, 0, 0), vec(0, 0, 1))
    rings = []
    for s, low, high in table:
        wide = high - low
        h = min(thick, wide * 0.45 + 0.0006)
        lo, hi = low + wide * bevel * edges[0], high - wide * bevel * edges[1]
        thin = 0.0006
        rings.append([a * s + w * x + t * y for x, y in ((low, thin if edges[0] else h), (lo + 1e-5, h), (hi - 1e-5, h), (high, thin if edges[1] else h), (high, -thin if edges[1] else -h), (hi - 1e-5, -h), (lo + 1e-5, -h), (low, -thin if edges[0] else -h))])
    left, right = (EDGE if edges[0] else colour), (EDGE if edges[1] else colour)
    loft(rings, colour, [left, colour, right, right, right, colour, left, left])


def block(low, high, colour):
    low, high = vec(*low), vec(*high)
    loft([[(x, y, z) for x, y in ((low[0], low[1]), (high[0], low[1]), (high[0], high[1]), (low[0], high[1]))] for z in (low[2], high[2])], colour)


def smooth(x, table, col=1):
    """Through the points of a table without corners."""
    t = np.array(table, float)
    m = np.gradient(t[:, col], t[:, 0])
    i = min(max(np.searchsorted(t[:, 0], x) - 1, 0), len(t) - 2)
    h = t[i + 1, 0] - t[i, 0]; s = (x - t[i, 0]) / h
    return (2 * s**3 - 3 * s**2 + 1) * t[i, col] + (s**3 - 2 * s**2 + s) * h * m[i] + (3 * s**2 - 2 * s**3) * t[i + 1, col] + (s**3 - s**2) * h * m[i + 1]


def save(name, bevel=0.0025, marks=None):
    global points, faces, colours
    if asked and name not in asked:
        points, faces, colours = [], [], []
        return
    bpy.ops.wm.read_factory_settings(use_empty=True)
    p = np.concatenate(points)
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(np.stack([p[:, 0], -p[:, 2], p[:, 1]], 1).tolist(), [], faces)
    paint = mesh.color_attributes.new('Col', 'FLOAT_COLOR', 'CORNER')
    for f in mesh.polygons:
        for l in f.loop_indices: paint.data[l].color = (*[colours[f.index]] * 3, 1)
    mesh.color_attributes.active_color = paint
    material = bpy.data.materials.new('Mannequin'); material.use_nodes = True
    material.node_tree.nodes['Principled BSDF'].inputs['Roughness'].default_value = 0.7
    mesh.materials.append(material)
    thing = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(thing)
    bpy.context.view_layer.objects.active = thing; thing.select_set(True)
    for f in mesh.polygons: f.use_smooth = True
    if bevel:
        b = thing.modifiers.new('b', 'BEVEL'); b.width = bevel; b.segments = 2; b.limit_method = 'ANGLE'; b.angle_limit = 0.65; b.use_clamp_overlap = True
        bpy.ops.object.modifier_apply(modifier='b')
    mesh.set_sharp_from_angle(angle=0.65)
    for mark, at in (marks or {}).items():
        spot = bpy.data.objects.new(mark, None); spot.location = (at[0], -at[2], at[1])
        bpy.context.scene.collection.objects.link(spot)
    bpy.ops.export_scene.gltf(filepath=str(here / f'{name}.glb'), export_vertex_color='ACTIVE', export_yup=True, export_animations=False)
    print(f'{name:12} {len(mesh.vertices):6} points  {p.min(0).round(3)} {p.max(0).round(3)}', flush=True)
    points, faces, colours = [], [], []


def ends(a, b, r, *more):
    """A bar with rounded ends."""
    return [(a, r * 0.55), (a + r * 0.18, r * 0.85), (a + r * 0.5, r), *more, (b - r * 0.5, r), (b - r * 0.18, r * 0.85), (b, r * 0.55)]


# ---------- of the players ----------

# Sword: the grip in the hand, point at +0.934.
turned('z', [(-0.346, 0.016), (-0.341, 0.028), (-0.325, 0.040, 0.026), (-0.305, 0.043, 0.029), (-0.285, 0.036, 0.026), (-0.270, 0.022)], WHITE)
turned('z', [(-0.272, 0.0205), (-0.20, 0.0235), (-0.10, 0.0255, 0.0235), (0.015, 0.0225)], GRIP)
rod([(x, 0, 0.040 - 0.022 * abs(x / 0.183) ** 2) for x in np.linspace(-0.183, 0.183, 13)], [0.017 - 0.004 * sin(pi * k / 12) if 0 < k < 12 else 0.012 for k in range(13)], WHITE)
turned('z', [(0.012, 0.030, 0.026), (0.03, 0.034, 0.030), (0.06, 0.036, 0.026), (0.075, 0.034, 0.016)], WHITE)
blade('z', [(0.07, -0.037, 0.037), (0.3, -0.0355, 0.0355), (0.55, -0.0325, 0.0325), (0.80, -0.0285, 0.0285), (0.87, -0.021, 0.021), (0.915, -0.0095, 0.0095), (0.934, -0.0012, 0.0012)], 0.008)
save('Sword', 0)

# Shield: its face towards -Y, the arm behind it.
turned('y', [(0.012, 0.30), (0.028, 0.322), (0.030, 0.338), (0.018, 0.347), (-0.002, 0.340)], GRIP, n=64)
turned('y', [(0.012, 0.30), (0.006, 0.325), (-0.014, 0.325), (-0.030, 0.29), (-0.044, 0.22), (-0.054, 0.12), (-0.057, 0.02)], WHITE, n=64)
turned('y', [(-0.050, 0.098), (-0.066, 0.094), (-0.095, 0.080), (-0.122, 0.055), (-0.137, 0.028), (-0.143, 0.006)], STRIKE, n=48)
rod([(x, 0.012 + 0.020 * (1 - (x / 0.09) ** 2), 0.0) for x in np.linspace(-0.09, 0.09, 9)], 0.010, GRIP)
save('Shield', 0.0015)

# Bow: held at the origin, it shoots towards +Z.
BOW = [(0, 0.014), (0.13, 0.026), (0.25, 0.034), (0.34, 0.012), (0.45, -0.075), (0.55, -0.165), (0.65, -0.245), (0.7506, -0.284), (0.785, -0.268), (0.80, -0.235)]
way = np.linspace(-0.80, 0.80, 65)
# The tips turn over at their ends: along the way, not along the height.
half = [(y, smooth(y, BOW)) for y in np.linspace(0, 0.7506, 30)] + [(0.772, -0.284), (0.790, -0.272), (0.798, -0.252), (0.792, -0.232), (0.778, -0.222)]
line = [(0, -y, z) for y, z in half[:0:-1]] + [(0, y, z) for y, z in half]
grows = [0.0205 if y < 0.12 else max(0.0085, 0.024 - 0.019 * (y - 0.12)) for y, _ in half]
rod(line, grows[:0:-1] + grows, WHITE)
rod([(0, y, smooth(abs(y), BOW)) for y in np.linspace(-0.085, 0.085, 9)], 0.0245, GRIP)
for s in (-1, 1):
    turned('y', [(s * 0.088, 0.030), (s * 0.096, 0.033), (s * 0.108, 0.030)], WHITE, (0, 0, 0.019))
    turned('y', [(s * 0.735, 0.0165), (s * 0.75, 0.018), (s * 0.765, 0.0165)], EDGE, (0, 0, -0.281), 20)
# In front, so that one sees where it shoots.
rod([(0, y, smooth(abs(y), BOW) + 0.0205) for y in np.linspace(-0.30, 0.30, 25)], 0.006, EDGE, 10)
save('Bow', 0)

# Arrow and bolt: the end at the string, the point ahead.
turned('z', [(0.0, 0.006), (0.004, 0.0085), (0.03, 0.0085), (0.036, 0.0075), (0.735, 0.0075)], WHITE, n=16)
for k in range(3):
    a = pi / 2 + k * 2 * pi / 3
    out, side = vec(cos(a), sin(a), 0), vec(-sin(a), cos(a), 0) * 0.0012
    loft([[out * r + side + vec(0, 0, z) for r, z in ((0.006, 0.02), (0.030, 0.025), (0.030, 0.085), (0.006, 0.13))], [out * r - side + vec(0, 0, z) for r, z in ((0.006, 0.02), (0.030, 0.025), (0.030, 0.085), (0.006, 0.13))]], GRIP if k else EDGE)
blade('z', [(0.715, -0.008, 0.008), (0.725, -0.021, 0.021), (0.755, -0.015, 0.015), (0.80, -0.0008, 0.0008)], 0.0065, STRIKE, 0.35)
save('Arrow', 0)
turned('z', [(0.0, 0.007), (0.004, 0.0105), (0.03, 0.0105), (0.036, 0.0095), (0.335, 0.0095)], WHITE, n=16)
for k in range(3):
    a = pi / 2 + k * 2 * pi / 3
    if k == 0: continue  # it lies in its groove with the free side up
    out, side = vec(cos(a), abs(sin(a)) * 0.35, 0), vec(0, 0.0013, 0)
    loft([[out * r + side + vec(0, 0, z) for r, z in ((0.008, 0.015), (0.036, 0.02), (0.036, 0.075), (0.008, 0.11))], [out * r - side + vec(0, 0, z) for r, z in ((0.008, 0.015), (0.036, 0.02), (0.036, 0.075), (0.008, 0.11))]], GRIP)
turned('z', [(0.318, 0.0105), (0.330, 0.0185), (0.352, 0.0165), (0.40, 0.0010)], STRIKE, n=4)
save('Bolt', 0)

# Crossbow: the right hand at the origin, the left one under the stock at 0.294, the catch at 0.254.
def stock(z, w, low, high): return [(x, y, z) for x, y in ((-w * 0.75, low), (w * 0.75, low), (w, low + 0.012), (w, high), (-w, high), (-w, low + 0.012))]
loft([stock(-0.216, 0.026, -0.004, 0.034), stock(-0.205, 0.032, -0.022, 0.048), stock(-0.14, 0.033, -0.032, 0.060), stock(-0.09, 0.028, -0.020, 0.060)], WHITE)
loft([stock(-0.09, 0.027, -0.019, 0.058), stock(-0.05, 0.024, -0.016, 0.054), stock(0.05, 0.024, -0.016, 0.054), stock(0.09, 0.027, -0.019, 0.060)], GRIP)
loft([stock(0.09, 0.028, -0.020, 0.064), stock(0.21, 0.030, -0.021, 0.074)], WHITE)
loft([stock(0.21, 0.0305, -0.0215, 0.072), stock(0.38, 0.0295, -0.0215, 0.072)], GRIP)
loft([stock(0.38, 0.029, -0.022, 0.074), stock(0.60, 0.027, -0.020, 0.074), stock(0.66, 0.026, -0.018, 0.070), stock(0.684, 0.020, -0.008, 0.060)], WHITE)
for s in (-1, 1): block((s * 0.017 - 0.006, 0.066, 0.262), (s * 0.017 + 0.006, 0.082, 0.655), WHITE)  # the groove the bolt lies in
turned('x', [(-0.020, 0.012), (-0.016, 0.015), (0.016, 0.015), (0.020, 0.012)], EDGE, (0, 0.0735, 0.250), 20)
arch = [(x, 0.050 + 0.0376 * abs(x / 0.2605) ** 1.5, 0.604 - 0.1355 * abs(x / 0.2605) ** 1.8) for x in np.linspace(-0.274, 0.274, 33)]
rod(arch, [0.013 + 0.009 * (1 - abs(p[0]) / 0.274) for p in arch], STRIKE)
turned('x', [(0.028, 0.026), (0.034, 0.029), (0.050, 0.029), (0.056, 0.026)], WHITE, (0, 0.040, 0.185))
turned('x', [(-0.056, 0.026), (-0.050, 0.029), (-0.034, 0.029), (-0.028, 0.026)], WHITE, (0, 0.040, 0.185))
rod([(-0.050, 0.040, 0.185), (-0.085, 0.040, 0.185), (-0.098, 0.052, 0.187), (-0.102, 0.10, 0.192), (-0.104, 0.18, 0.197), (-0.106, 0.215, 0.199)], 0.008, WHITE)
turned('y', ends(0.205, 0.29, 0.0135), GRIP, (-0.106, 0, 0.2), 20)
rod([(0, -0.012, 0.02), (0, -0.030, 0.028), (0, -0.034, 0.042)], [0.006, 0.005, 0.004], EDGE, 10)
save('Crossbow', 0.002)

# Morning star: the haft, its ball and one link. The chain is tied at 0.426.
turned('z', [(-0.162, 0.018), (-0.156, 0.029), (-0.143, 0.034), (-0.125, 0.034), (-0.112, 0.026)], WHITE)
turned('z', [(-0.115, 0.0215), (0.0, 0.0235), (0.125, 0.0215)], GRIP)
turned('z', [(0.12, 0.0225), (0.13, 0.026), (0.142, 0.0225), (0.335, 0.0225), (0.345, 0.032), (0.375, 0.035), (0.395, 0.030), (0.405, 0.018)], WHITE)
ring((0, 0, 0.418), (1, 0, 0), (0, 0, 1), 0.0145, 0.0055, EDGE)
save('Morningstar', 0.0015)
middle, r = vec(0, 0, -0.2182), 0.103
turned('z', [(r * -cos(t), max(r * sin(t), 0.002)) for t in np.linspace(0, pi, 25)], WHITE, middle, 48)
turned('z', [(-0.006, r + 0.0005), (-0.005, r + 0.004), (0.005, r + 0.004), (0.006, r + 0.0005)], EDGE, middle, 48)
for t, count, off in ((0.0, 1, 0), (0.95, 5, 0), (pi / 2, 7, 0.3), (pi - 0.95, 5, 0.6)):
    for k in range(count):
        a = off + k * 2 * pi / count
        d = vec(sin(t) * cos(a), sin(t) * sin(a), -cos(t))
        rod([middle + d * s for s in (r - 0.012, r + 0.004, r + 0.012, 0.1605)], [0.0215, 0.0205, 0.0165, 0.0010], STRIKE, 14)
turned('z', [(-0.125, 0.028), (-0.108, 0.030), (-0.100, 0.022), (-0.045, 0.014), (-0.036, 0.008)], WHITE)
ring((0, 0, -0.020), (1, 0, 0), (0, 0, 1), (0.018, 0.024), 0.007, EDGE)
save('Ball', 0)
ring((0, 0, 0), (1, 0, 0), (0, 0, 1), (0.024, 0.013), 0.005, STRIKE, 24, 8)
save('Link', 0)

# Club: both hands on it, its head from 0.55 to 1.12.
turned('z', [(-0.28, 0.018), (-0.274, 0.028), (-0.255, 0.031), (-0.235, 0.026)], WHITE)
turned('z', [(-0.24, 0.0215), (0.0, 0.0235), (0.33, 0.0220)], GRIP)
turned('z', [(0.325, 0.0225), (0.54, 0.0240), (0.555, 0.034), (0.58, 0.040)], WHITE)
turned('z', [(0.565, 0.036), (0.60, 0.058), (0.66, 0.084), (0.78, 0.112), (0.90, 0.133), (1.0, 0.140), (1.07, 0.134), (1.105, 0.110), (1.12, 0.070)], STRIKE, n=48)
for z, r in ((0.70, 0.100), (0.96, 0.143)): turned('z', [(z - 0.020, r - 0.010), (z - 0.018, r + 0.005), (z + 0.018, r + 0.008), (z + 0.020, r - 0.004)], EDGE, n=48)
for k in range(8):
    a = k * pi / 4
    d = vec(cos(a), sin(a), 0)
    rod([vec(0, 0, 0.96) + d * s for s in (0.140, 0.153, 0.160)], [0.013, 0.012, 0.007], WHITE, 14)
save('Club', 0.002)

# ---------- of the foes ----------

turned('y', [(-0.254, 0.010), (-0.245, 0.024), (-0.222, 0.034), (-0.20, 0.028), (-0.188, 0.018)], WHITE)
turned('y', [(-0.192, 0.0185), (0.0, 0.0205), (0.15, 0.0185)], GRIP)
turned('y', [(0.145, 0.020), (0.16, 0.030), (0.20, 0.032), (0.235, 0.040, 0.030), (0.25, 0.036, 0.022)], WHITE)
blade('y', [(0.235, -0.050, 0.070), (0.32, -0.058, 0.140), (0.48, -0.055, 0.180), (0.70, -0.050, 0.205), (0.90, -0.062, 0.215), (1.00, -0.075, 0.170), (1.07, -0.045, 0.115), (1.10, -0.010, 0.060)], 0.013, bevel=0.30, edges=(False, True))
save('Cleaver', 0.0015)

turned('y', [(-0.55, 0.012), (-0.543, 0.023), (-0.50, 0.023), (-0.2, 0.0235), (-0.13, 0.0235)], WHITE)
turned('y', [(-0.135, 0.0275), (0.0, 0.029), (0.285, 0.0275)], GRIP)
turned('y', [(0.28, 0.0225), (0.70, 0.0235), (0.71, 0.045), (0.74, 0.050)], WHITE)
turned('y', [(0.725, 0.048), (0.78, 0.078), (0.88, 0.130), (0.98, 0.160), (1.10, 0.170), (1.20, 0.160), (1.28, 0.125), (1.30, 0.105)], STRIKE, n=48)
for y, r in ((0.96, 0.158), (1.085, 0.170)): turned('y', [(y - 0.012, r - 0.006), (y - 0.008, r + 0.010), (y, r + 0.014), (y + 0.008, r + 0.010), (y + 0.012, r - 0.004)], EDGE, n=48)
turned('y', [(1.29, 0.066), (1.30, 0.065), (1.42, 0.052), (1.445, 0.040), (1.46, 0.020)], WHITE)
save('Maul', 0.002)

turned('y', [(-0.92, 0.0015), (-0.86, 0.017), (-0.80, 0.024), (-0.775, 0.018)], STRIKE)
turned('y', [(-0.78, 0.0175), (-0.09, 0.0185)], WHITE)
turned('y', [(-0.095, 0.0215), (0.10, 0.0225), (0.33, 0.0215)], GRIP)
turned('y', [(0.325, 0.0185), (1.04, 0.0185), (1.055, 0.024), (1.12, 0.030), (1.20, 0.025), (1.245, 0.012)], WHITE)
blade('y', [(1.17, -0.022, 0.022), (1.24, -0.062, 0.062), (1.32, -0.068, 0.068), (1.45, -0.050, 0.050), (1.60, -0.024, 0.024), (1.72, -0.0010, 0.0010)], 0.011)
for s in (-1, 1):
    rod([(s * x, y, 0) for x, y in ((0.012, 1.115), (0.050, 1.135), (0.090, 1.185), (0.112, 1.25), (0.122, 1.34))], [0.014, 0.016, 0.015, 0.011, 0.001], STRIKE, 14, 0.6)
save('Spear', 0)

turned('y', [(-0.168, 0.010), (-0.160, 0.022), (-0.140, 0.028), (-0.118, 0.022), (-0.110, 0.017)], WHITE)
turned('y', [(-0.113, 0.0175), (0.0, 0.0195), (0.080, 0.0175)], GRIP)
turned('y', [(0.074, 0.050), (0.078, 0.060), (0.092, 0.060), (0.096, 0.050)], WHITE)
CURVE = [(0.095, -0.032, 0.034), (0.20, -0.030, 0.038), (0.30, -0.036, 0.0405), (0.42, -0.054, 0.032), (0.54, -0.078, 0.014), (0.66, -0.105, -0.012), (0.76, -0.130, -0.048), (0.85, -0.155, -0.100), (0.93, -0.185, -0.1835)]
blade('y', [(y, smooth(y, CURVE), smooth(y, CURVE, 2)) for y in np.linspace(0.095, 0.93, 26)], 0.009, bevel=0.35, edges=(False, True))
save('Blade', 0)

# ---------- of the classes ----------

# The great hammer of Wrath: as long as he is high to the belt, a block of iron at its end.
turned('z', [(-0.42, 0.012), (-0.412, 0.032), (-0.385, 0.043), (-0.355, 0.040), (-0.335, 0.027)], WHITE)
turned('z', [(-0.34, 0.0255), (0.0, 0.0270), (0.40, 0.0255)], GRIP)
turned('z', [(0.395, 0.0275), (0.60, 0.0275), (0.605, 0.036), (0.66, 0.042)], WHITE)
head = lambda x, w, h: [(x, y, 0.82 + z) for y, z in ((-w, -h), (w, -h), (w, h), (-w, h))]
loft([head(x, w, h) for x, w, h in ((-0.195, 0.104, 0.120), (-0.145, 0.122, 0.140), (0.145, 0.122, 0.140), (0.195, 0.104, 0.120))], lambda i: WHITE if i == 1 else STRIKE)
save('Hammer', 0.007, dict(GripRight=(0, 0, 0), GripLeft=(0, 0, -0.27), Tip=(0, 0, 0.96)))

# One of the two daggers of Lust, out of its sheath: the same hilt as DaggerSheathed below, the hand in the middle of the grip.
def hilt(z): return 0.050 - z
turned('z', [(hilt(y), r) for y, r in ((0.126, 0.0063), (0.1218, 0.0126), (0.112, 0.014), (0.1022, 0.0126), (0.098, 0.0063))], WHITE)
turned('z', [(hilt(y), r) for y, r in ((0.102, 0.0090), (0.049, 0.0125), (0.0, 0.0100))], GRIP)
for k in range(1, 5): ring((0, 0, hilt(0.098 * k / 5)), (1, 0, 0), (0, 1, 0), 0.0116, 0.0020, EDGE, 24, 8)
rod([(x, 0, hilt(-0.0052 * (x / 0.052) ** 2)) for x in np.linspace(-0.052, 0.052, 13)], [0.0125 * (0.75 if k in (0, 12) else 0.62 if k in (1, 11) else 0.5) for k in range(13)], WHITE)
blade('z', [(0.052, -0.0185, 0.0185), (0.12, -0.0180, 0.0180), (0.22, -0.0150, 0.0150), (0.285, -0.0090, 0.0090), (0.325, -0.0006, 0.0006)], 0.0050)
save('Dagger', 0, dict(Grip=(0, 0, 0), Tip=(0, 0, 0.325)))

# One of the two katanas of Sloth, out of its sheath: the same hilt as KatanaSheathed below, the hand on it right behind the guard. The edge is
# towards +X, the back towards -X, and it bends no more than its sheath lets it.
def drawn(y): return 1.085 - y
bend = lambda z: -0.022 * max(0.0, (z - 0.10) / 0.88) ** 2
turned('z', [(drawn(y), r) for y, r in ((1.262, 0.006), (1.258, 0.019), (1.246, 0.0270), (1.228, 0.0275), (1.220, 0.024))], WHITE)
turned('z', [(drawn(y), r) for y, r in ((1.225, 0.0225), (1.12, 0.0205), (1.008, 0.0215))], GRIP)
for k in range(5): ring((0, 0, drawn(1.035 + 0.038 * k)), (1, 0, 0), (0, 1, 0), 0.0205, 0.0032, EDGE, 24, 8)
turned('z', [(drawn(y), r) for y, r in ((1.010, 0.026), (1.004, 0.046), (0.985, 0.046), (0.980, 0.026))], WHITE, n=40)
turned('z', [(0.100, 0.0200, 0.0085), (0.132, 0.0190, 0.0078)], WHITE)
blade('z', [(z, bend(z) - 0.0175 + 0.003 * z, bend(z) + 0.0175 - 0.004 * z) for z in np.linspace(0.125, 0.93, 24)] + [(0.955, bend(0.955) - 0.0145, bend(0.955) + 0.004), (0.98, bend(0.98) - 0.0144, bend(0.98) - 0.0134)], 0.0045, STRIKE, bevel=0.40, edges=(False, True))
save('Katana', 0, dict(Grip=(0, 0, 0), Tip=(-0.036, 0, 0.98)))

# The staff of Pride: one piece of wood as it has grown, thicker towards its head, where the root was. The hand is at the origin.
def grown(z): return 0.010 * sin(3.1 * z + 0.7) + 0.004 * sin(8.3 * z), 0.008 * sin(2.6 * z + 2.0) + 0.003 * sin(9.1 * z + 1.0)
off = grown(0.0)
def wood(z): x, y = grown(z); s = min(1.0, abs(z) / 0.25); return vec((x - off[0]) * s, (y - off[1]) * s, z)
def gnarled(z, r, deep, n=28):
    lumps = [1 + deep * (0.55 * cos(3 * t + 5 * z) + 0.45 * cos(5 * t - 9 * z + 1.0)) for t in np.arange(n) * 2 * pi / n]
    return [wood(z) + vec(cos(t), sin(t), 0) * r * k for t, k in zip(np.arange(n) * 2 * pi / n, lumps)]
SHAFT = [(-1.00, 0.0150), (-0.60, 0.0165), (-0.30, 0.0180), (0.0, 0.0195), (0.30, 0.0200), (0.52, 0.0225), (0.62, 0.0290), (0.68, 0.0390), (0.735, 0.0465), (0.785, 0.0440), (0.82, 0.0330), (0.838, 0.0180)]
loft([gnarled(z, smooth(z, SHAFT), 0.05 + 0.13 * max(0.0, min(1.0, (z - 0.45) / 0.25))) for z in np.linspace(-1.0, 0.838, 96)], WHITE)
# Where branches were cut off.
for z, a, long in ((-0.42, 0.6, 0.011), (0.41, 2.6, 0.014), (0.55, 5.1, 0.017)):
    out, r = vec(cos(a), sin(a), 0.35), smooth(z, SHAFT)
    rod([wood(z) + out * s for s in (r * 0.3, r * 0.9, r + long * 0.8, r + long)], [0.016, 0.0125, 0.0095, 0.006], WHITE, 14)
# Leather where he holds it, wound round and round, and iron at its foot.
wound = np.linspace(-0.17, 0.12, 170)
loft([[wood(z) + vec(cos(t), sin(t), 0) * (0.0225 + 0.0016 * abs(sin((z * 34 + t / (2 * pi)) * pi))) for t in np.arange(24) * 2 * pi / 24] for z in wound], GRIP)
turned('z', [(-1.025, 0.008), (-1.015, 0.0165), (-0.96, 0.0190), (-0.955, 0.0165)], STRIKE, tuple(wood(-0.99) * vec(1, 1, 0)), 24)
save('Staff', 0, dict(Grip=(0, 0, 0), Tip=(0, 0, 0.838)))

# ---------- what the classes have with them ----------

# Coin: flat along Z, its middle at the origin.
turned('z', [(-0.0022, 0.0195), (-0.0014, 0.0212), (0.0014, 0.0212), (0.0022, 0.0195)], STRIKE, n=48)
for s in (-1, 1):
    ring((0, 0, s * 0.0020), (1, 0, 0), (0, 1, 0), 0.0182, 0.0011, WHITE, 48, 8)
    turned('z', sorted([(s * 0.0015, 0.0105), (s * 0.0032, 0.0090)]), WHITE, n=6)
save('Coin', 0)

# Purse: tied at the origin, it hangs down from there. Its folds run together at the string.
def folded(y, r, deep, n=72, count=12): return [vec(r * (1 + deep * cos(count * t)) * cos(t), y, 0.86 * r * (1 + deep * cos(count * t)) * sin(t)) for t in np.arange(n) * 2 * pi / n]
loft([folded(*r) for r in ((-0.206, 0.012, 0), (-0.203, 0.040, 0), (-0.190, 0.070, 0.004), (-0.165, 0.093, 0.010), (-0.130, 0.104, 0.016), (-0.095, 0.100, 0.028), (-0.060, 0.082, 0.050), (-0.030, 0.055, 0.090), (-0.008, 0.032, 0.130), (0.004, 0.028, 0.140), (0.018, 0.036, 0.150), (0.036, 0.055, 0.170), (0.048, 0.062, 0.180), (0.046, 0.050, 0.180), (0.030, 0.026, 0.15))], WHITE)
for y in (-0.003, 0.008): ring((0, y, 0), (1, 0, 0), (0, 0, 1), (0.034, 0.030), 0.0048, GRIP)
for s, low in ((-1, -0.115), (1, -0.125)):
    rod([(s * 0.006, 0.002, 0.034), (s * 0.014, -0.020, 0.052), (s * 0.020, -0.055, 0.082), (s * 0.022, low, 0.096)], 0.0038, GRIP, 10)
    turned('y', [(low - 0.016, 0.004), (low - 0.010, 0.010), (low, 0.011), (low + 0.008, 0.006)], STRIKE, (s * 0.022, 0, 0.098), 16)
save('Purse', 0)


def sheathed(name, pommel, grip, guard, mouth, end, wide, flat, cross):
    """A blade in its sheath, along -Y from the guard at the origin. cross: half of what the guard measures."""
    turned('y', [(grip, pommel * 0.5), (grip + pommel * 0.3, pommel * 0.9), (grip + pommel, pommel), (grip + pommel * 1.7, pommel * 0.9), (grip + pommel * 2, pommel * 0.45)], WHITE)
    turned('y', [(0.0, guard * 0.80), (grip * 0.5, guard), (grip + 0.004, guard * 0.72)], GRIP)
    for k in range(1, 5): ring((0, grip * k / 5, 0), (1, 0, 0), (0, 0, 1), guard * 0.93, guard * 0.16, EDGE, 24, 8)
    rod([(x, -0.10 * cross * (x / cross) ** 2, 0) for x in np.linspace(-cross, cross, 13)], [guard * (0.75 if k in (0, 12) else 0.62 if k in (1, 11) else 0.5) for k in range(13)], WHITE)
    def shell(y, w, f): return [vec(w * cos(t), y, f * sin(t) * (0.72 + 0.28 * abs(sin(t)))) for t in np.arange(32) * 2 * pi / 32]
    loft([shell(-0.004, wide * 1.12, flat * 1.2), shell(mouth, wide * 1.10, flat * 1.2)], WHITE)
    loft([shell(mouth, wide, flat), shell(end * 0.8, wide * 0.80, flat * 0.9)], GRIP)
    loft([shell(end * 0.8, wide * 0.90, flat * 1.1), shell(end * 0.93, wide * 0.72, flat), shell(end, 0.004, 0.004)], WHITE)


sheathed('SwordSheathed', 0.027, 0.165, 0.020, -0.075, -0.60, 0.034, 0.017, 0.105)
save('SwordSheathed', 0)
sheathed('DaggerSheathed', 0.014, 0.098, 0.0125, -0.050, -0.285, 0.024, 0.0125, 0.052)
save('DaggerSheathed', 0)

# Katana in its sheath, as Sloth leans on it: from the ground at the origin up along Y, 1.26 m.
turned('y', [(0.0, 0.026), (0.004, 0.033), (0.058, 0.0325), (0.062, 0.029)], WHITE)
turned('y', [(0.060, 0.0285), (0.86, 0.0270)], GRIP)
for y in (0.30, 0.58): turned('y', [(y - 0.012, 0.0275), (y - 0.009, 0.0305), (y + 0.009, 0.0305), (y + 0.012, 0.0275)], EDGE)
turned('y', [(0.855, 0.027), (0.862, 0.037), (0.888, 0.037), (0.895, 0.027)], WHITE)
turned('y', [(0.893, 0.0255), (0.985, 0.0255)], GRIP)
turned('y', [(0.980, 0.026), (0.985, 0.046), (1.004, 0.046), (1.010, 0.026)], WHITE, n=40)
turned('y', [(1.008, 0.0215), (1.12, 0.0205), (1.225, 0.0225)], GRIP)
for k in range(5): ring((0, 1.035 + 0.038 * k, 0), (1, 0, 0), (0, 0, 1), 0.0205, 0.0032, EDGE, 24, 8)
turned('y', [(1.220, 0.024), (1.228, 0.0275), (1.246, 0.0270), (1.258, 0.019), (1.262, 0.006)], WHITE)
save('KatanaSheathed', 0)

# Book: closed, its middle at the origin, the back of it towards -X.
for s in (-1, 1): block((-0.078, -0.128, min(s * 0.0165, s * 0.0215)), (0.082, 0.128, max(s * 0.0165, s * 0.0215)), WHITE)
block((-0.074, -0.121, -0.0168), (0.074, 0.121, 0.0168), GRIP)
loft([[(-0.076 - 0.013 * cos(t), y, 0.0212 * sin(t)) for t in np.linspace(-pi / 2, pi / 2, 9)] for y in (-0.128, 0.128)], WHITE)
for y in (-0.075, 0.0, 0.075): loft([[(-0.077 - 0.0155 * cos(t), y + d, 0.0225 * sin(t)) for t in np.linspace(-pi / 2, pi / 2, 9)] for d in (-0.007, 0.007)], EDGE)
for s in (-1, 1):
    for a, b in (((-0.060, -0.112), (0.066, -0.106)), ((-0.060, 0.106), (0.066, 0.112)), ((-0.060, -0.112), (-0.054, 0.112)), ((0.060, -0.112), (0.066, 0.112))): block((a[0], a[1], min(s * 0.0212, s * 0.0230)), (b[0], b[1], max(s * 0.0212, s * 0.0230)), EDGE)
save('Book', 0.0015)

# Drinking horn, full: the middle of its rim at the origin, open to +Y, its point goes over to +X.
HORN = [(0.0, 0.0, 0.066), (0.002, -0.05, 0.063), (0.012, -0.11, 0.056), (0.036, -0.17, 0.047), (0.078, -0.225, 0.037), (0.135, -0.264, 0.027), (0.200, -0.284, 0.018), (0.262, -0.288, 0.009)]
fine = np.linspace(0, len(HORN) - 1, 43)
bent = [tuple(smooth(u, [(i, *h) for i, h in enumerate(HORN)], c) for c in (1, 2, 3)) for u in fine]
rod([(x, y, 0) for x, y, _ in bent], [r for _, _, r in bent], WHITE, 32)
turned('y', [(-0.050, 0.0640), (-0.046, 0.0700), (-0.010, 0.0720), (0.004, 0.0750), (0.010, 0.0735), (0.010, 0.0600), (0.002, 0.0585)], STRIKE, n=48)
turned('y', [(0.0015, 0.0600), (0.0025, 0.0590)], DARK, n=48)
for u in (4.9, 5.15, 6.75):
    x, y, r = (np.interp(u, fine, [b[c] for b in bent]) for c in range(3))
    x2, y2 = (np.interp(u + 0.05, fine, [b[c] for b in bent]) for c in range(2))
    d = vec(x2 - x, y2 - y, 0); d /= np.linalg.norm(d)
    ring((x, y, 0), (-d[1], d[0], 0), (0, 0, 1), r, 0.0055, STRIKE, 28, 10)
save('Horn', 0)

# Quiver: its mouth at the origin, open to +Y, with arrows in it.
turned('y', [(-0.46, 0.030), (-0.455, 0.040), (-0.43, 0.043), (-0.02, 0.056)], WHITE, n=40)
for y, r in ((-0.415, 0.0445), (-0.16, 0.0530), (-0.012, 0.0575)): turned('y', [(y - 0.020, r - 0.004), (y - 0.017, r + 0.003), (y + 0.012, r + 0.004), (y + 0.015, r - 0.004)], GRIP, n=40)
turned('y', [(-0.004, 0.0545), (-0.002, 0.0540)], DARK, n=40)
rod([(0.050, -0.10, 0.012), (0.066, -0.13, 0.012), (0.066, -0.30, 0.012), (0.046, -0.33, 0.012)], 0.006, GRIP, 10)
for k, (x, z, high) in enumerate(((0, 0, 0.265), (0.030, 0.008, 0.225), (0.012, 0.031, 0.240), (-0.022, 0.024, 0.215), (-0.032, -0.008, 0.245), (-0.010, -0.032, 0.230), (0.022, -0.026, 0.255))):
    foot, way = vec(x, -0.03, z), vec(x * 0.55, 1, z * 0.55); way /= np.linalg.norm(way)
    rod([foot, foot + way * high], 0.0052, WHITE, 12)
    turn = k * 0.8
    for j in range(3):
        a = turn + j * 2 * pi / 3
        out = np.cross(way, vec(cos(a), 0, sin(a))); out /= np.linalg.norm(out)
        side = np.cross(out, way) * 0.0011
        shape = [foot + way * (high - s) + out * r for r, s in ((0.004, 0.012), (0.021, 0.016), (0.021, 0.070), (0.004, 0.100))]
        loft([[p + side for p in shape], [p - side for p in shape]], EDGE if j else GRIP)
save('Quiver', 0)
