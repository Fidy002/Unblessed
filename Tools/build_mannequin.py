"""The white jointed doll to look at poses with: Art/Mannequin/Mannequin.glb.

    blender -b --factory-startup -P Tools/build_mannequin.py -- <this project>

It is made on the hero's own bones as they are at rest, read out of Hero.glb, and every piece hangs on exactly one of them. The pieces
are carved, not put together: each is a smooth field of distances (limbs drawn through cross-sections, ends hollowed around the ball of
their joint and cut aslant where the joint folds), and a net is laid on it whose normals are those of the field.
Everything is in the game's axes: up is Y, ahead is +Z, its left is +X. Only the left half is made, the right one mirrors it.
White and grey are colours of the points, so one material does for all of it.
"""
import json, struct, sys
from pathlib import Path
import bpy
import numpy as np

here = Path(sys.argv[sys.argv.index('--') + 1])
WHITE, GREY = 0.83, 0.36  # linear

# ---------- the bones ----------

raw = (here / 'Art/Hero/Models/Hero.glb').read_bytes()
size = struct.unpack('<I', raw[12:16])[0]
hero, blob = json.loads(raw[20:20 + size]), raw[28 + size:]
skin = hero['skins'][0]
access = hero['accessors'][skin['inverseBindMatrices']]
view = hero['bufferViews'][access['bufferView']]
start = view.get('byteOffset', 0) + access.get('byteOffset', 0)
binds = np.frombuffer(blob, '<f4', access['count'] * 16, start).reshape(-1, 4, 4)
names = [hero['nodes'][n]['name'] for n in skin['joints']]
at = {n: np.linalg.inv(b.T.astype(float))[:3, 3] for n, b in zip(names, binds)}
at = {n: p * [0 if abs(p[0]) < 1e-4 else 1, 1, 1] for n, p in at.items()}

# ---------- fields ----------


def vec(*a): return np.array(a, float)
def far(p): return np.sqrt((p * p).sum(-1))
def unit(a): return a / np.linalg.norm(a)


def both(a, b, k=0.005):
    """What is in both, the edge between them rounded by k."""
    h = np.maximum(k - np.abs(a - b), 0) / k
    return np.maximum(a, b) + h * h * k / 4


def either(a, b, k=0.02): return -both(-a, -b, k)
def without(a, b, k=0.004): return both(a, -b, k)
def ball(p, c, r): return far(p - c) - r


def egg(p, c, r):
    q = (p - c) / r
    k = np.maximum(far(q), 1e-6)
    return k * (k - 1) / np.maximum(far(q / r), 1e-6)


def pill(p, a, b, ra, rb):
    t = np.clip((p - a) @ (b - a) / ((b - a) @ (b - a)), 0, 1)
    return far(p - a - t[:, None] * (b - a)) - (ra + (rb - ra) * t * t * (3 - 2 * t))


def curve(x, knots):
    """Smooth through all knots without swinging over (Fritsch and Carlson)."""
    knots = np.array(knots, float)
    kx, ky = knots[:, 0], knots[:, 1]
    h, d = np.diff(kx), np.diff(ky) / np.diff(kx)
    m = np.zeros(len(kx))
    m[0], m[-1] = d[0], d[-1]
    for i in range(1, len(kx) - 1):
        if d[i - 1] * d[i] > 0:
            a, b = 2 * h[i] + h[i - 1], h[i] + 2 * h[i - 1]
            m[i] = (a + b) / (a / d[i - 1] + b / d[i])
    x = np.clip(x, kx[0], kx[-1])
    i = np.clip(np.searchsorted(kx, x, 'right') - 1, 0, len(h) - 1)
    t = (x - kx[i]) / h[i]
    return ((2 * t**3 - 3 * t**2 + 1) * ky[i] + (t**3 - 2 * t**2 + t) * h[i] * m[i] + (3 * t**2 - 2 * t**3) * ky[i + 1] + (t**3 - t**2) * h[i] * m[i + 1])


def drawn(s, x, y, table, power=2.2):
    """A form drawn along s. table: s, half width on both sides of x, reach towards +y, reach towards -y, and if need be where the
    middle lies in x and y."""
    table = np.array(table, float)
    col = lambda i: curve(s, table[:, (0, i)])
    if table.shape[1] > 4: x, y = x - col(4), y - col(5)
    rx, ry = col(1), np.where(y > 0, col(2), col(3))
    # The two reaches meet without a step in the curvature.
    a, b = np.abs(x) / rx, np.abs(y) / ry
    k = np.maximum((a**power + b**power) ** (1 / power), 1e-6)
    r = np.sqrt(x * x + y * y)
    return np.where(r > 1e-5, r * (1 - 1 / k), -np.minimum(rx, ry))


def end(p, joint, along, fold, start, slope, bow=0.0):
    """The cut at a joint: the piece begins this far from it, and later on the side it folds to. Negative inside."""
    q = p - joint
    f = q @ fold
    return (start + slope * f + bow * np.maximum(f, 0) ** 2 - q @ along) / np.sqrt(1 + slope * slope)


# ---------- nets ----------

pieces = []  # name of the bone, points, normals, triangles, colour


def net(field, low, high, step, ratio=0.08):
    """Lays a net on the field (surface nets), draws it tight onto it and thins it out where it is flat."""
    low, high = np.array(low, float), np.array(high, float)
    n = np.ceil((high - low) / step).astype(int) + 1
    axes = [low[i] + np.arange(n[i]) * step for i in range(3)]
    grid = np.stack(np.meshgrid(*axes, indexing='ij'), -1).reshape(-1, 3)
    v = np.concatenate([field(part) for part in np.array_split(grid, max(1, len(grid) // 400000))]).reshape(n)
    assert (v[0] > 0).all() and (v[-1] > 0).all() and (v[:, 0] > 0).all() and (v[:, -1] > 0).all() and (v[:, :, 0] > 0).all() and (v[:, :, -1] > 0).all(), 'the box is too small'
    inside = v < 0
    corner = [np.array(c) for c in np.ndindex(2, 2, 2)]
    cut = lambda a, o: a[tuple(slice(o[i], n[i] - 1 + o[i]) for i in range(3))]
    count = sum(cut(inside, c).astype(int) for c in corner)
    cell = (count > 0) & (count < 8)
    where = np.argwhere(cell)
    total, hits = np.zeros((len(where), 3)), np.zeros(len(where))
    for a in corner:
        for i in range(3):
            if a[i]: continue
            b = a.copy(); b[i] = 1
            va, vb = v[tuple((where + a).T)], v[tuple((where + b).T)]
            hit = (va < 0) != (vb < 0)
            t = np.where(hit, va / np.where(hit, va - vb, 1), 0)
            total[hit] += (a + (b - a) * t[:, None])[hit]
            hits += hit
    points = low + (where + total / hits[:, None]) * step
    number = -np.ones(n - 1, int)
    number[cell] = np.arange(len(where))
    quads = []
    for i in range(3):
        j, k = (i + 1) % 3, (i + 2) % 3
        first = [slice(None)] * 3; second = [slice(None)] * 3
        first[i], second[i] = slice(0, -1), slice(1, None)
        cross = np.argwhere(inside[tuple(first)] != inside[tuple(second)])
        out = inside[tuple(cross.T)]
        ring = []
        for dj, dk in ((0, 0), (-1, 0), (-1, -1), (0, -1)):
            c = cross.copy(); c[:, j] += dj; c[:, k] += dk
            ring.append(number[tuple(c.T)])
        ring = np.stack(ring, 1)
        ring[~out] = ring[~out][:, ::-1]
        quads.append(ring)
    quads = np.concatenate(quads)

    def slope(p, e=2e-4):
        g = np.stack([field(p + d) - field(p - d) for d in np.eye(3) * e], 1)
        return g / (2 * e)
    for _ in range(4):
        g = slope(points)
        points = points - np.clip(field(points) / np.maximum((g * g).sum(1), 0.05), -step / 2, step / 2)[:, None] * g

    mesh = bpy.data.meshes.new('piece')
    mesh.from_pydata(points.tolist(), [], quads.tolist())
    thing = bpy.data.objects.new('piece', mesh)
    bpy.context.scene.collection.objects.link(thing)
    thin = thing.modifiers.new('thin', 'DECIMATE')
    thin.ratio = ratio
    done = thing.evaluated_get(bpy.context.evaluated_depsgraph_get()).to_mesh()
    done.calc_loop_triangles()
    points = np.array([x.co for x in done.vertices])
    faces = np.array([t.vertices for t in done.loop_triangles])
    thing.to_mesh_clear()
    bpy.data.objects.remove(thing)
    for _ in range(3):
        g = slope(points)
        points = points - np.clip(field(points) / np.maximum((g * g).sum(1), 0.05), -step / 2, step / 2)[:, None] * g
    g = slope(points)
    return points, g / far(g)[:, None], faces


def put(bone, shape, colour, mirror=None):
    """One piece on one bone, and its mirror image on the bone of the other side."""
    points, normals, faces = shape
    a, b, c = (points[faces[:, i]] for i in range(3))
    space = (np.cross(a, b) * c).sum() / 6
    if space < 0: faces = faces[:, ::-1]
    pieces.append((bone, points, normals, faces, colour))
    if bone.endswith('_l'):
        flip = np.array([-1, 1, 1])
        pieces.append((bone[:-2] + '_r', points * flip, normals * flip, faces[:, ::-1], colour))
    print(f'{bone:12} {len(points):6} points', flush=True)


def globe(bone, centre, r, fine=20):
    """The ball of a joint."""
    n = fine
    t, a = np.meshgrid(np.linspace(0, np.pi, n + 1)[1:-1], np.arange(2 * n) * np.pi / n, indexing='ij')
    way = np.stack([np.sin(t) * np.cos(a), np.cos(t), np.sin(t) * np.sin(a)], -1).reshape(-1, 3)
    way = np.concatenate([way, [[0, 1, 0], [0, -1, 0]]])
    m, faces = 2 * n, []
    for i in range(n - 2):
        for j in range(m):
            p, q = i * m + j, i * m + (j + 1) % m
            faces += [(p, q, q + m), (p, q + m, p + m)]
    top = len(way) - 2
    faces += [(top, (j + 1) % m, j) for j in range(m)] + [(top + 1, (n - 2) * m + j, (n - 2) * m + (j + 1) % m) for j in range(m)]
    put(bone, (centre + way * r, way, np.array(faces)), GREY)


UP, AHEAD, LEFT = vec(0, 1, 0), vec(0, 0, 1), vec(1, 0, 0)
GAP = 0.0025  # between a ball and what holds it


def limb(bone, a, b, side, fold, table, cuts, balls, step, power=2.2, more=None, ratio=0.08, soft=None):
    """A piece from joint a to joint b. table: see drawn(), s from 0 to 1, +y is the side fold. cuts: start, slope, bow at both ends,
    and the side each end folds to. balls: radius at both ends."""
    a, b = np.array(a), np.array(b)
    long = np.linalg.norm(b - a)
    along = (b - a) / long
    fold = unit(fold - along * (fold @ along))
    side = np.cross(along, fold) * np.sign(np.cross(along, fold) @ side)
    table = [(row[0] * long, *row[1:]) for row in table]

    def field(p):
        q = p - a
        d = drawn(q @ along, q @ side, q @ fold, table, power)
        for joint, way, (begin, slope, bow, f), r in ((a, along, cuts[0], balls[0]), (b, -along, cuts[1], balls[1])):
            d = both(d, end(p, joint, way, unit(f - along * (f @ along)), begin, slope, bow), soft or 0.003)
            if r: d = without(d, ball(p, joint, r + GAP), 0.003)
        return more(p, d) if more else d
    wide = max(max(row[1:4]) for row in table) + 0.03
    put(bone, net(field, np.minimum(a, b) - wide, np.maximum(a, b) + wide, step, ratio), WHITE)


# ---------- the trunk ----------

J = at
HIP, KNEE, ANKLE, TOES = J['thigh_l'], J['calf_l'], J['foot_l'], J['ball_l']
SHOULDER, ELBOW, WRIST = J['upperarm_l'], J['lowerarm_l'], J['hand_l']
WAIST, BELLY, RIBS, NECK, SKULL = J['spine_01'], J['spine_02'], J['spine_03'], J['neck_01'], J['Head']
R = dict(hip=0.060, knee=0.045, ankle=0.031, shoulder=0.049, elbow=0.034, wrist=0.0225, waist=0.082, ribs=0.088, neck=0.040, skull=0.038)


def pelvis(p):
    d = drawn(p[:, 1], p[:, 0], p[:, 2], [
        # height, half width, ahead, behind, middle
        (0.985, 0.022, 0.030, 0.034, 0, -0.034), (1.010, 0.045, 0.052, 0.062, 0, -0.034), (1.045, 0.100, 0.076, 0.088, 0, -0.034), (1.085, 0.146, 0.090, 0.098, 0, -0.034),
        (1.125, 0.150, 0.094, 0.090, 0, -0.032), (1.170, 0.138, 0.092, 0.080, 0, -0.028), (1.2, 0.128, 0.09, 0.075, 0, -0.026)], 2.3)
    d = both(d, 0.985 - p[:, 1], 0.02)
    # Its brim is lower in front and behind than over the hips.
    brim = 1.134 + 1.5 * p[:, 0] ** 2 + 0.15 * np.maximum(-p[:, 2] - 0.03, 0)
    d = both(d, p[:, 1] - brim, 0.018)
    d = without(d, ball(p, WAIST, R['waist'] + GAP), 0.004)
    q = np.abs(p[:, :1]) * [1, 0, 0] + p * [0, 1, 1]
    d = without(d, pill(q, HIP, HIP + vec(0.08, -0.02, 0), R['hip'] + 0.006, 0.074), 0.008)
    # The fold of the groin: room for the thigh when it comes up.
    return without(d, pill(q, HIP + vec(0.012, -0.03, 0.045), HIP + vec(0.09, -0.012, 0.05), 0.066, 0.078), 0.02)


put('pelvis', net(pelvis, (-0.19, 0.95, -0.18), (0.19, 1.24, 0.12), 0.003), WHITE)
globe('spine_01', WAIST, R['waist'], 32)


def belly(p):
    d = drawn(p[:, 1], p[:, 0], p[:, 2], [
        (1.190, 0.070, 0.055, 0.050, 0, -0.008), (1.215, 0.103, 0.079, 0.070, 0, -0.006), (1.250, 0.120, 0.092, 0.081, 0, -0.003), (1.290, 0.122, 0.095, 0.083, 0, 0.0),
        (1.330, 0.115, 0.091, 0.081, 0, 0.003), (1.365, 0.098, 0.080, 0.073, 0, 0.005), (1.395, 0.075, 0.062, 0.058, 0, 0.007)], 2.25)
    d = both(d, 1.208 + 1.2 * p[:, 0] ** 2 - p[:, 1], 0.030)
    d = both(d, p[:, 1] - 1.368 + 1.6 * p[:, 0] ** 2, 0.030)
    d = without(d, ball(p, WAIST, R['waist'] + GAP), 0.004)
    return without(d, ball(p, RIBS, R['ribs'] + GAP), 0.004)


put('spine_02', net(belly, (-0.15, 1.17, -0.12), (0.15, 1.42, 0.13), 0.003), WHITE)
globe('spine_03', RIBS, R['ribs'], 32)

# What lies on the ribs as the shoulder does, from the breastbone to the ball. It goes along with the collarbone.
YOKE = (vec(0.050, 1.592, -0.028), SHOULDER + vec(0, 0.004, 0))


def yoke(p, more=0.0):
    q = (p - YOKE[0]) * [1, 1, 0.82] + YOKE[0]
    end_at = (YOKE[1] - YOKE[0]) * [1, 1, 0.82] + YOKE[0]
    return pill(q, YOKE[0], end_at, 0.022 + more, 0.043 + more)


def collar(p): return without(yoke(p), ball(p, SHOULDER, R['shoulder'] + GAP), 0.004)


def shoulder_piece(p):
    d = collar(p)
    # It leaves the arm room above, below and to the sides.
    inward = unit(YOKE[0] - SHOULDER)
    return both(d, end(p, SHOULDER, inward, UP, 0.030, 0.0), 0.008)


put('clavicle_l', net(shoulder_piece, (0.0, 1.52, -0.14), (0.26, 1.69, 0.05), 0.0025, 0.16), WHITE)
globe('clavicle_l', SHOULDER, R['shoulder'], 24)


def chest(p):
    d = drawn(p[:, 1], p[:, 0], p[:, 2], [
        (1.330, 0.104, 0.084, 0.084, 0, 0.006), (1.375, 0.133, 0.103, 0.099, 0, 0.004), (1.430, 0.156, 0.116, 0.106, 0, 0.0), (1.490, 0.164, 0.124, 0.107, 0, -0.006),
        (1.545, 0.162, 0.119, 0.105, 0, -0.013), (1.595, 0.146, 0.098, 0.093, 0, -0.022), (1.635, 0.108, 0.070, 0.072, 0, -0.032), (1.665, 0.066, 0.046, 0.05, 0, -0.038), (1.690, 0.03, 0.02, 0.03, 0, -0.04)], 2.35)
    x = np.abs(p[:, 0])
    # The arch of the ribs in front, straight behind.
    arch = 0.5 + 0.5 * np.tanh(p[:, 2] / 0.03)
    brim = 1.392 + arch * 0.026 * np.exp(-(x / 0.062) ** 2) - 0.022 * np.clip(x / 0.15, 0, 1) ** 2
    d = both(d, brim - p[:, 1], 0.028)
    d = both(d, p[:, 1] - 1.668, 0.012)
    d = without(d, ball(p, RIBS, R['ribs'] + 0.005), 0.004)
    d = without(d, ball(p, NECK, R['neck'] + GAP), 0.004)
    q = np.abs(p[:, :1]) * [1, 0, 0] + p * [0, 1, 1]
    d = without(d, yoke(q, 0.003), 0.005)
    return without(d, ball(q, SHOULDER, R['shoulder'] + 0.014), 0.012)


put('spine_03', net(chest, (-0.2, 1.31, -0.15), (0.2, 1.72, 0.15), 0.003), WHITE)

globe('neck_01', NECK, R['neck'], 22)


def neck(p):
    q, along = p - NECK, unit(SKULL - NECK)
    s = q @ along
    d = far(q - s[:, None] * along) - 0.0465
    d = both(d, 0.029 - s, 0.008)
    d = both(d, s - 0.063, 0.008)
    return without(without(d, ball(p, NECK, R['neck'] + GAP), 0.003), ball(p, SKULL, R['skull'] + GAP), 0.003)


put('neck_01', net(neck, NECK - 0.09, SKULL + 0.09, 0.0022, 0.16), WHITE)
globe('Head', SKULL, R['skull'], 22)


def head(p):
    skull = egg(p, vec(0, 1.862, -0.014), vec(0.078, 0.090, 0.099))
    jaw = egg(p, vec(0, 1.792, 0.030), vec(0.052, 0.070, 0.058))
    d = either(skull, jaw, 0.075)
    # The plane of the face, and the ridge down its middle: enough to see where it looks.
    d = either(d, pill(p, vec(0, 1.842, 0.076), vec(0, 1.806, 0.084), 0.008, 0.010), 0.036)
    return without(d, ball(p, SKULL, R['skull'] + 0.005), 0.008)


FACE = net(head, (-0.11, 1.69, -0.15), (0.11, 1.98, 0.13), 0.0026, 0.2)
put('Head', FACE, WHITE)


def inlay(bone, field, line, wide=0.0026):
    """A thin dark grey line let into a surface, as painters draw it on a head to see which way it is turned."""
    line = np.array(line)
    def g(p, e=2e-4): return np.stack([field(p + d) - field(p - d) for d in np.eye(3) * e], 1) / (2 * e)
    for _ in range(12):
        s = g(line)
        line = line - (field(line) / np.maximum((s * s).sum(1), 0.1))[:, None] * s
    out = g(line); out /= far(out)[:, None]
    along = np.gradient(line, axis=0); along /= far(along)[:, None]
    side = np.cross(along, out)
    points, normals, faces, ring = [], [], [], 6
    for k in range(ring):
        a = np.pi * k / (ring - 1)
        way = side * np.cos(a) + out * np.sin(a)
        taper = np.minimum(1, np.minimum(np.arange(len(line)), np.arange(len(line))[::-1]) / 5)[:, None]
        points.append(line + side * np.cos(a) * wide * taper + out * (np.sin(a) * 0.0016 - 0.0002))
        normals.append(unit_all(out * 2 + way * 0.6))
    n = len(line)
    for k in range(ring - 1):
        for i in range(n - 1):
            a, b = k * n + i, (k + 1) * n + i
            faces += [(a, b, b + 1), (a, b + 1, a + 1)]
    points, normals, faces = np.concatenate(points), np.concatenate(normals), np.array(faces)
    turned = np.cross(points[faces[:, 1]] - points[faces[:, 0]], points[faces[:, 2]] - points[faces[:, 0]])
    if (turned * normals[faces[:, 0]]).sum() < 0: faces = faces[:, ::-1]
    pieces.append((bone, points, normals, faces, 0.12))


def unit_all(a): return a / far(a)[:, None]


turn = np.linspace(-0.62, 2.55, 90)  # from under the chin over the face and the crown down to the nape
inlay('Head', head, np.stack([turn * 0, 1.845 + 0.11 * np.sin(turn), 0.11 * np.cos(turn)], 1))
turn = np.linspace(-1.25, 1.25, 60)
inlay('Head', head, np.stack([0.1 * np.sin(turn), turn * 0 + 1.846, 0.1 * np.cos(turn)], 1))

# ---------- arms ----------

DOWN, BACK = -UP, -AHEAD
limb('upperarm_l', SHOULDER, ELBOW, UP, AHEAD, [
    (0.0, 0.040, 0.040, 0.040), (0.10, 0.047, 0.045, 0.045), (0.25, 0.053, 0.049, 0.049), (0.45, 0.049, 0.049, 0.045), (0.7, 0.041, 0.040, 0.041), (0.88, 0.040, 0.031, 0.040), (1.0, 0.0395, 0.027, 0.040)],
    ((0.027, 0.0, 0, AHEAD), (0.020, 0.62, 4, AHEAD)), (R['shoulder'], R['elbow']), 0.0025, soft=0.022)
globe('lowerarm_l', ELBOW, R['elbow'])
limb('lowerarm_l', ELBOW, WRIST, UP, AHEAD, [
    (0.0, 0.0395, 0.027, 0.040), (0.12, 0.042, 0.034, 0.040), (0.3, 0.044, 0.041, 0.038), (0.55, 0.037, 0.035, 0.032), (0.82, 0.025, 0.028, 0.026), (1.0, 0.021, 0.026, 0.025)],
    ((0.020, 0.62, 4, AHEAD), (0.019, 0.0, 0, DOWN)), (R['elbow'], R['wrist']), 0.0025, soft=0.014)
globe('hand_l', WRIST, R['wrist'])

FINGERS = ('index', 'middle', 'ring', 'pinky')
thick = dict(index=0.0092, middle=0.0096, ring=0.0090, pinky=0.0080, thumb=0.0108)


def palm(p):
    q = p - WRIST
    knuckles = [J[f'{f}_01_l'] for f in FINGERS]
    d = drawn(q[:, 0], q[:, 2], q[:, 1], [
        # along, half breadth, back of the hand, palm, middle
        (0.0, 0.020, 0.013, 0.013, 0.000, 0.000), (0.03, 0.030, 0.0145, 0.016, 0.002, -0.001), (0.065, 0.0405, 0.0145, 0.0165, 0.003, -0.003), (0.095, 0.0455, 0.013, 0.0145, 0.003, -0.005), (0.125, 0.046, 0.011, 0.012, 0.003, -0.006)], 2.6)
    # The ball of the thumb.
    thumb = J['thumb_01_l']
    back = unit(thumb - J['thumb_02_l'])
    d = either(d, both(pill(p, WRIST + vec(0.030, -0.006, 0.012), thumb, 0.0125, 0.0128), end(p, thumb, back, UP, 0.0080, 0), 0.003), 0.014)
    d = both(d, 0.017 - q[:, 0], 0.005)
    # In front it follows the row of knuckles.
    z = p[:, 2]
    row = np.interp(z, [k[2] for k in knuckles][::-1], [k[0] for k in knuckles][::-1])
    d = both(d, p[:, 0] - row + 0.0045, 0.005)
    for f, k in zip(FINGERS, knuckles): d = without(d, ball(p, k, thick[f] + 0.0012), 0.002)
    d = without(d, ball(p, thumb, thick['thumb'] + 0.0012), 0.002)
    return without(d, ball(p, WRIST, R['wrist'] + GAP), 0.003)


put('hand_l', net(palm, WRIST + vec(-0.01, -0.065, -0.07), WRIST + vec(0.15, 0.035, 0.07), 0.0014, 0.12), WHITE)

for f in (*FINGERS, 'thumb'):
    r = thick[f]
    way = DOWN if f != 'thumb' else unit(vec(0.3, -0.35, -0.8))
    for n in (1, 2, 3):
        a, b = J[f'{f}_0{n}_l'], J[f'{f}_0{n + 1}{"_leaf" if n == 3 else ""}_l']
        bone = f'{f}_0{n}_l'
        k = r * (1 - 0.07 * (n - 1))
        globe(bone, a, k * 0.96, 10)
        long = np.linalg.norm(b - a)
        last = n == 3
        def tip(p, d, a=a, b=b, k=k):
            along = unit(b - a)
            return both(d, pill(p, a, b - along * k * 0.95, k * 1.08, k * 1.02), 0.004)
        limb(bone, a, b, AHEAD, way, [(0, k * 1.0, k * 0.92, k * 0.98), (0.5, k * 1.02, k * 1.0, k * 0.96), (1, k * 0.94, k * 0.86, k * 0.92)],
             ((k * 0.42, 0.42, 0, way), (0 if last else k * 0.42, 0 if last else 0.42, 0, way)), (k * 0.96 - GAP * 0.6, 0 if last else k * 0.93 - GAP * 0.6), 0.0011, 2.1, tip if last else None, 0.16)

# ---------- legs ----------

limb('thigh_l', HIP, KNEE, LEFT, AHEAD, [
    (0.0, 0.050, 0.050, 0.052), (0.09, 0.064, 0.065, 0.067), (0.20, 0.0745, 0.077, 0.079), (0.38, 0.072, 0.079, 0.077), (0.62, 0.060, 0.067, 0.062), (0.84, 0.050, 0.054, 0.046), (0.93, 0.051, 0.053, 0.039), (1.0, 0.051, 0.053, 0.036)],
    ((0.040, 0.18, 0, AHEAD), (0.024, 0.66, 3, BACK)), (R['hip'], R['knee']), 0.0032, soft=0.024)
globe('thigh_l', HIP, R['hip'], 26)
globe('calf_l', KNEE, R['knee'], 22)
limb('calf_l', KNEE, ANKLE, LEFT, BACK, [
    (0.0, 0.051, 0.035, 0.052), (0.08, 0.051, 0.042, 0.050), (0.27, 0.052, 0.061, 0.044), (0.45, 0.046, 0.054, 0.041), (0.68, 0.035, 0.035, 0.035), (0.88, 0.029, 0.029, 0.029), (1.0, 0.029, 0.030, 0.028)],
    ((0.024, 0.66, 3, BACK), (0.026, 0.25, 0, AHEAD)), (R['knee'], R['ankle']), 0.0032, soft=0.016)
globe('foot_l', ANKLE, R['ankle'], 18)

ROLL = vec(TOES[0], 0.0165, TOES[2])  # what the toes turn on


def roll(p, more=0.0):
    q = p - TOES
    return both(far(q[:, 1:]) - 0.0145 - more, np.abs(q[:, 0] - 0.002) - 0.041 - more, 0.004)


def sole(p, table):
    """The foot and its toes are one form, cut in two."""
    x, y, z = p[:, 0] - ANKLE[0], p[:, 1], p[:, 2]
    top, half, mid = curve(z, np.array(table)[:, (0, 2)]), curve(z, np.array(table)[:, (0, 1)]), curve(z, np.array(table)[:, (0, 3)])
    h = top / 2
    a, b = np.abs(x - mid) / half, np.abs(y - h) / h
    k = np.maximum((a**2.5 + b**2.5) ** (1 / 2.5), 1e-6)
    return (k - 1) * np.minimum(half, h)


FOOT = [  # along, half breadth, height, middle
    (-0.150, 0.014, 0.034, 0.0), (-0.140, 0.0255, 0.052, 0.0), (-0.118, 0.0325, 0.071, 0.0), (-0.085, 0.0345, 0.083, 0.0), (-0.045, 0.0345, 0.079, 0.001), (0.000, 0.0385, 0.059, 0.003), (0.040, 0.0440, 0.0435, 0.004),
    (0.075, 0.0465, 0.0355, 0.004), (0.120, 0.0455, 0.0290, 0.001), (0.160, 0.0390, 0.0240, -0.004), (0.185, 0.0290, 0.0200, -0.008), (0.200, 0.0160, 0.0150, -0.010)]


def foot(p):
    d = sole(p, FOOT)
    d = both(d, -0.1475 - p[:, 2], 0.012)
    d = both(d, 0.0025 - p[:, 1], 0.004)
    # Open upwards, so that the toes can come up.
    d = both(d, p[:, 2] - TOES[2] + 0.004 + 0.75 * np.maximum(p[:, 1] - TOES[1], 0), 0.004)
    d = without(d, roll(p, 0.0015), 0.002)
    d = without(d, ball(p, ANKLE, R['ankle'] + GAP), 0.003)
    # Low enough around the ankle for the shin to lean over it.
    return both(d, p[:, 1] - 0.074 + 0.35 * np.maximum(p[:, 2] - ANKLE[2], 0), 0.010)


def toes(p):
    d = sole(p, FOOT)
    d = both(d, p[:, 2] - 0.197, 0.022)
    d = both(d, 0.0025 - p[:, 1], 0.004)
    d = both(d, TOES[2] + 0.004 + 0.75 * np.maximum(p[:, 1] - TOES[1], 0) - p[:, 2], 0.004)
    return without(d, roll(p, 0.0015), 0.002)


put('foot_l', net(foot, (0.05, -0.02, -0.17), (0.19, 0.12, 0.09), 0.0022), WHITE)
put('ball_l', net(toes, (0.05, -0.02, 0.03), (0.19, 0.07, 0.23), 0.0018), WHITE)
put('ball_l', net(lambda p: both(roll(p), 0.0015 - p[:, 1], 0.002), TOES - vec(0.06, 0.03, 0.03), TOES + vec(0.06, 0.03, 0.03), 0.0016), GREY)

# ---------- its file ----------

points = np.concatenate([p[1] for p in pieces]).astype('<f4')
normals = np.concatenate([p[2] for p in pieces]).astype('<f4')
base = np.cumsum([0] + [len(p[1]) for p in pieces])
index = np.concatenate([p[3] + b for p, b in zip(pieces, base)]).astype('<u4')
colours = np.concatenate([np.tile([c[4]] * 3 + [1], (len(c[1]), 1)) for c in pieces]).astype('<f4')
joints = np.concatenate([np.tile([names.index(p[0]), 0, 0, 0], (len(p[1]), 1)) for p in pieces]).astype('u1')
weights = np.tile([1, 0, 0, 0], (len(points), 1)).astype('<f4')

order = {old: new for new, old in enumerate(skin['joints'])}
nodes = []
for old in skin['joints']:
    node = dict(hero['nodes'][old])
    if 'children' in node: node['children'] = [order[c] for c in node['children']]
    nodes.append(node)
top = [i for i in range(len(nodes)) if not any(i in n.get('children', ()) for n in nodes)]
nodes += [{'name': 'Figure01', 'mesh': 0, 'skin': 0}, {'name': 'MannequinRig', 'children': [*top, len(nodes)]}]
data, views, accessors = b'', [], []


def add(array, kind, code, target=None, ends=False):
    global data
    views.append({'buffer': 0, 'byteOffset': len(data), 'byteLength': array.nbytes, **({'target': target} if target else {})})
    accessors.append({'bufferView': len(views) - 1, 'componentType': code, 'count': array.size if kind == 'SCALAR' else len(array), 'type': kind,
                      **({'min': array.min(0).tolist(), 'max': array.max(0).tolist()} if ends else {})})
    data += array.tobytes() + b'\0' * (-array.nbytes % 4)
    return len(accessors) - 1


laid = {'POSITION': add(points, 'VEC3', 5126, 34962, True), 'NORMAL': add(normals, 'VEC3', 5126, 34962), 'COLOR_0': add(colours, 'VEC4', 5126, 34962),
        'JOINTS_0': add(joints, 'VEC4', 5121, 34962), 'WEIGHTS_0': add(weights, 'VEC4', 5126, 34962)}
faces = add(index.reshape(-1), 'SCALAR', 5125, 34963)
bind = add(binds.reshape(-1, 16), 'MAT4', 5126)
out = {'asset': {'version': '2.0', 'generator': 'Tools/build_mannequin.py'}, 'scene': 0, 'scenes': [{'name': 'Mannequin', 'nodes': [len(nodes) - 1]}], 'nodes': nodes,
       'materials': [{'name': 'Mannequin', 'pbrMetallicRoughness': {'metallicFactor': 0, 'roughnessFactor': 0.7}}],
       'meshes': [{'name': 'Figure01', 'primitives': [{'attributes': laid, 'indices': faces, 'material': 0}]}],
       'skins': [{'name': 'Mannequin', 'joints': list(range(len(names))), 'inverseBindMatrices': bind}],
       'accessors': accessors, 'bufferViews': views, 'buffers': [{'byteLength': len(data)}]}
text = json.dumps(out, separators=(',', ':')).encode()
text += b' ' * (-len(text) % 4)
(here / 'Art/Mannequin/Mannequin.glb').write_bytes(struct.pack('<4sII', b'glTF', 2, 28 + len(text) + len(data)) + struct.pack('<I4s', len(text), b'JSON') + text + struct.pack('<I4s', len(data), b'BIN\0') + data)
print('written Mannequin.glb', len(points), 'points', len(index), 'triangles', points.min(0), points.max(0))
