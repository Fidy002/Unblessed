"""What grows and stands in the biomes, made of nothing but numbers. Called by build_biomes.py models.
Metres, y up. Its colours lie in its points; in their alpha how far the wind moves them.
A plant has two models: Near, and Far for whoever is more than some fifty metres away. Far has the same boughs in the same places, only
made of fewer triangles. Each point of Near knows the way to where it lies in Far, and both know when their bough changes places, from
0 to 1 (melt). So flora.gdshader lets one flow into the other, bough after bough, and nobody sees it. They must be imported without the
levels of detail the engine makes itself: those jump for a whole square of trees at once."""
import json, os, struct
import numpy as np
from scene_files import *

OUT = 'Art/Biomes/'
where.update({n: f'{OUT}{n}.tres' for n in ('Leaves', 'RockHeath', 'RockForest', 'RockAsh', 'SaltStone', 'AshStone', 'SandStone', 'BarkShore', 'Tallow', 'Coal')})
where.update(Wood='Art/Props/Wood.tres', Iron='Art/Ruins/Materials/Iron.tres', CandleFlame='Art/Arenas/Materials/CandleFlame.tres', Molten='Art/Arenas/Materials/Molten.tres', Masonry='Art/Ruins/Materials/Masonry.tres')
rng = np.random.default_rng(20)
linear = lambda c: np.where(np.asarray(c, float) <= .04045, np.asarray(c, float) / 12.92, ((np.asarray(c, float) + .055) / 1.055) ** 2.4)
printed = lambda c: np.where(np.asarray(c, float) <= .0031308, np.asarray(c, float) * 12.92, 1.055 * np.maximum(c, 1e-9) ** (1 / 2.4) - .055)  # what linear undoes
unit = lambda v: v / np.maximum(np.linalg.norm(v, axis=-1, keepdims=True), 1e-9)


class Model:
    def __init__(self): self.parts, self.melts = {}, False

    def add(self, material, points, faces, normals=None, uv=None, colour=(1, 1, 1), sway=0., melt=None):
        points, faces = np.asarray(points, float), np.asarray(faces, int).reshape(-1, 3)
        if normals is None:
            flat = np.cross(points[faces[:, 1]] - points[faces[:, 0]], points[faces[:, 2]] - points[faces[:, 0]])
            normals = np.zeros_like(points)
            for k in range(3): np.add.at(normals, faces[:, k], flat)
        colour = np.broadcast_to(linear(colour), (len(points), 3))
        colour = np.concatenate([colour, np.broadcast_to(np.asarray(sway, float), (len(points),))[:, None]], 1)
        uv = np.full((len(points), 2), -1.) if uv is None else np.asarray(uv, float)
        if melt is not None: self.melts = True
        melt = np.broadcast_to((0, 0, 0, .5) if melt is None else np.asarray(melt, float), (len(points), 4))
        self.parts.setdefault(material, []).append((points, faces, unit(np.asarray(normals, float)), uv, colour, melt))

    def save(self, path):
        blob, views, access, parts = b'', [], [], []
        def put(a, kind, target, **more):
            nonlocal blob
            views.append(dict(buffer=0, byteOffset=len(blob), byteLength=a.nbytes, target=target))
            access.append(dict(bufferView=len(views) - 1, componentType=5125 if a.dtype == np.uint32 else 5126, count=len(a), type=kind, **more))
            blob += a.tobytes() + b'\0' * (-a.nbytes % 4)
            return len(access) - 1
        count = 0
        for k, some in enumerate(self.parts.values()):
            start = np.cumsum([0] + [len(s[0]) for s in some])
            p, n, uv, c, melt = (np.concatenate([s[i] for s in some]).astype(np.float32) for i in (0, 2, 3, 4, 5))
            f = np.concatenate([s[1] + o for s, o in zip(some, start)]).astype(np.uint32).reshape(-1)
            count += len(f) // 3
            parts.append(dict(attributes=dict(POSITION=put(p, 'VEC3', 34962, min=p.min(0).tolist(), max=p.max(0).tolist()), NORMAL=put(n, 'VEC3', 34962), TEXCOORD_0=put(uv, 'VEC2', 34962), COLOR_0=put(c, 'VEC4', 34962), **(dict(TEXCOORD_2=put(melt[:, :2], 'VEC2', 34962), TEXCOORD_3=put(melt[:, 2:], 'VEC2', 34962)) if self.melts else {})), indices=put(f, 'SCALAR', 34963), material=k))
        name = os.path.basename(path)[:-4]
        head = json.dumps(dict(asset=dict(version='2.0'), scene=0, scenes=[dict(nodes=[0])], nodes=[dict(mesh=0, name=name)], meshes=[dict(name=name, primitives=parts)], materials=[dict(name=n) for n in self.parts], accessors=access, bufferViews=views, buffers=[dict(byteLength=len(blob))])).encode()
        head += b' ' * (-len(head) % 4)
        os.makedirs(os.path.dirname(f'{here}/{path}'), exist_ok=True)
        with open(f'{here}/{path}', 'wb') as out:
            out.write(struct.pack('<III', 0x46546C67, 2, 28 + len(head) + len(blob)) + struct.pack('<II', len(head), 0x4E4F534A) + head + struct.pack('<II', len(blob), 0x004E4942) + blob)
        mats = ',\n'.join(f'"{n}": {{\n"use_external/enabled": true,\n"use_external/path": "res://{where[n]}"\n}}' for n in self.parts)
        if not os.path.exists(f'{here}/{path}.import'): write(path + '.import', f'[remap]\n\nimporter="scene"\nimporter_version=1\ntype="PackedScene"\n\n[deps]\n\nsource_file="res://{path}"\n\n[params]\n\nmeshes/ensure_tangents={str(not self.melts).lower()}\nmeshes/generate_lods={str(not self.melts).lower()}\nmeshes/create_shadow_meshes=true\nmeshes/light_baking=0\nanimation/import=false\n_subresources={{\n"materials": {{\n{mats}\n}}\n}}\n')
        print(name, count, 'triangles')


# ---------- shapes ----------

def grid(rows, around, closed=True):
    """Triangles of a skin: so many rings of so many points, each ring's last point lying on its first."""
    f = []
    for r in range(rows - 1):
        for i in range(around):
            a, b = r * (around + 1) + i, r * (around + 1) + i + 1
            c, d = a + around + 1, b + around + 1
            f += [(a, c, b), (b, c, d)]
    return f


def tube(m, material, line, radii, sides=8, colour=(1, 1, 1), sway=0., repeat=1., rough=0., cap=True, melt=None, dice=True):
    """Along a line. colour, sway: for all, or one for each ring, or colour for each point.
    dice: rough or not, it takes its share of the random numbers. What is made for Far does not, or it would change Near."""
    line, radii = np.asarray(line, float), np.asarray(radii, float)
    along = unit(np.gradient(line, axis=0))
    side = unit(np.cross(along, [0, 0, 1.] if abs(along[0][2]) < .9 else [1., 0, 0]))
    other = np.cross(along, side)
    a = np.linspace(0, 2 * np.pi, sides + 1)
    out = side[:, None] * np.cos(a)[None, :, None] + other[:, None] * np.sin(a)[None, :, None]
    wide = np.repeat(radii[:, None], sides + 1, 1)
    if dice: wide = wide * (1 + rough * (lambda r: np.concatenate([r, r[:, :1]], 1))(rng.normal(size=(len(line), sides))))
    p = line[:, None] + out * wide[..., None]
    far = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(line, axis=0), axis=1))])
    uv = np.stack([np.broadcast_to(np.linspace(0, max(1, round(2 * np.pi * radii.max() / repeat)), sides + 1), p.shape[:2]), np.broadcast_to(far[:, None] / repeat, p.shape[:2])], -1)
    colour = np.asarray(colour, float)
    if colour.ndim == 2: colour = np.repeat(colour, sides + 1, 0)
    elif colour.ndim == 3: colour = colour.reshape(-1, 3)
    sway = np.repeat(np.broadcast_to(np.asarray(sway, float), (len(line),)), sides + 1)
    f = np.asarray(grid(len(line), sides))
    if np.dot(np.cross(p.reshape(-1, 3)[f[0][1]] - p.reshape(-1, 3)[f[0][0]], p.reshape(-1, 3)[f[0][2]] - p.reshape(-1, 3)[f[0][0]]), out[0, 0]) < 0: f = f[:, ::-1]
    m.add(material, p.reshape(-1, 3), f, out.reshape(-1, 3), uv.reshape(-1, 2), colour, sway, melt)
    if cap:
        end = np.concatenate([p[-1], line[-1:]])
        m.add(material, end, [(i + 1, i, sides + 1) for i in range(sides)] if np.dot(np.cross(p[-1][0] - p[-1][1], line[-1] - p[-1][1]), along[-1]) > 0 else [(i, i + 1, sides + 1) for i in range(sides)], np.tile(along[-1], (sides + 2, 1)), end[:, [0, 2]] / repeat, (1, 1, 1) if colour.ndim > 1 else colour, sway[-1], melt)


def skin(m, material, radius, low, high, rows=40, around=40, repeat=1., colour=(1, 1, 1), sway=0., top=True):
    """Something round and closed: radius(angle, height) in metres."""
    a, y = np.meshgrid(np.linspace(0, 2 * np.pi, around + 1), np.linspace(low, high, rows))
    r = radius(a, y)
    r[:, -1] = r[:, 0]
    if top: r[-1] = 0
    p = np.stack([np.sin(a) * r, y, np.cos(a) * r], -1).reshape(-1, 3)
    f = np.asarray(grid(rows, around))[:, ::-1]
    n = np.zeros_like(p)
    flat = np.cross(p[f[:, 1]] - p[f[:, 0]], p[f[:, 2]] - p[f[:, 0]])
    if (flat * p[f[:, 0]] * [1, 0, 1]).sum() < 0: f, flat = f[:, ::-1], -flat
    for k in range(3): np.add.at(n, f[:, k], flat)
    n = n.reshape(rows, around + 1, 3)
    n[:, 0] = n[:, -1] = n[:, 0] + n[:, -1]
    n[-1] = n[-1].sum(0) if top else n[-1]
    uv = np.stack([a / (2 * np.pi) * max(1, round(2 * np.pi * r.max() / repeat)), -y / repeat], -1).reshape(-1, 2)
    m.add(material, p, f, n.reshape(-1, 3), uv, colour, sway)


def box(m, material, middle, size, turn=0., tilt=0., repeat=1., colour=(1, 1, 1)):
    s = np.asarray(size, float) / 2
    ct, st, cl, sl = np.cos(turn), np.sin(turn), np.cos(tilt), np.sin(tilt)
    spin = np.array([[ct, 0, st], [0, 1, 0], [-st, 0, ct]]) @ np.array([[cl, -sl, 0], [sl, cl, 0], [0, 0, 1]])
    for axis in range(3):
        for sign in (-1, 1):
            u, v = (axis + 1) % 3, (axis + 2) % 3
            c = np.zeros((4, 3)); c[:, axis] = sign * s[axis]
            c[:, u] = np.array([-1, 1, 1, -1]) * s[u]; c[:, v] = np.array([-1, -1, 1, 1]) * s[v]
            n = np.zeros(3); n[axis] = sign
            long_ = u if s[u] > s[v] else v
            uv = np.stack([c[:, v if long_ == u else u], c[:, long_]], 1) / repeat
            f = [(0, 1, 2), (0, 2, 3)] if sign > 0 else [(0, 2, 1), (0, 3, 2)]
            m.add(material, c @ spin.T + middle, f, np.tile(spin @ n, (4, 1)), uv, colour)


def waves(seed, strength, sharp=1.):
    """Uneven, but the same at the end of the circle as at its beginning."""
    r = np.random.default_rng(seed)
    terms = [(int(k), f, r.uniform(0, 6.28), 1 / (k + f) ** sharp) for k, f in zip(r.integers(1, 8, 14), r.uniform(.3, 5, 14))]
    whole = np.sqrt(sum(t[3] ** 2 for t in terms))
    return lambda a, y: strength * sum(w * np.sin(k * a + f * y + s) for k, f, s, w in terms) / whole


# ---------- plants ----------

def mean(points, faces, colours):
    """The colour of all of it together."""
    points, faces = np.asarray(points), np.asarray(faces)
    size = np.linalg.norm(np.cross(points[faces[:, 1]] - points[faces[:, 0]], points[faces[:, 2]] - points[faces[:, 0]]), axis=1)
    return (colours[faces].mean(1) * size[:, None]).sum(0) / size.sum()


def fir(name, high, wide, seed, bare=1.5, broken=False, snow=False):
    global rng
    rng = np.random.default_rng(seed)
    near, far, own = Model(), Model(), np.random.default_rng(seed + 1000)
    bark, dark, light = (.20, .165, .14), np.array([.055, .10, .06]), np.array([.15, .23, .10])
    if snow: dark, light = np.array([.13, .18, .16]), np.array([1.1, 1.14, 1.18])
    top = high * (.8 if broken else 1)
    ys = np.linspace(-.4, top, 9)
    lean = lambda y: np.array([np.sin(y * .5 + seed) * .06, y, np.cos(y * .4 + seed) * .06])
    line = np.array([lean(y) for y in ys])
    thick = np.maximum(.24 * high / 10 * (1 - ys / high), .03)
    tube(near, 'Leaves', line, thick, 8, bark, np.clip(ys / high, 0, 1) ** 2 * .35, .7, .05)
    tube(far, 'Leaves', line[::2], thick[::2] * 1.08, 4, bark, np.clip(ys[::2] / high, 0, 1) ** 2 * .35, .7, melt=(0, 0, 0, .5), dice=False)
    rng.normal(size=(3, 4))  # Near shall stay what it was
    rows = int(high * 1.9)
    for r in range(rows):
        t = np.clip((r + rng.uniform(-.2, .2)) / (rows - 1), 0, 1)
        y = bare + (high - bare - .1) * t ** .92
        if y > top: break
        reach = wide * (1 - t) ** .85 * (.5 + .5 * min(1, t * 6 + .45)) + .14
        n = max(5, int(9 - 4 * t))
        for b in range(n):
            if rng.random() < (.16 if t < .3 else .05): continue
            turn, l = (b + rng.uniform(-.3, .3)) / n * 2 * np.pi + r * 2.4, reach * rng.uniform(.75, 1.12)
            way, side, foot = np.array([np.sin(turn), 0, np.cos(turn)]), np.array([np.cos(turn), 0, -np.sin(turn)]), lean(y)
            droop = rng.uniform(.28, .5) * (1.2 - .6 * t)
            s = np.linspace(0, 1, 5)
            spine = foot + way * (s * l)[:, None] + np.array([0, 1, 0]) * (-droop * l * (s ** 1.2 - .45 * s ** 3))[:, None]
            half = np.array([.05, .2, .22, .15, 0]) * l * .85 + np.array([.02, .03, .03, .02, 0])
            sag = np.array([0, .07, .1, .08, 0]) * l
            p = np.concatenate([spine, spine + side * half[:, None] - [0, 1, 0] * sag[:, None], spine - side * half[:, None] - [0, 1, 0] * sag[:, None]])
            f = [t_ for i in range(4) for t_ in ((i, i + 1, 5 + i), (5 + i, i + 1, 6 + i), (i, 10 + i, i + 1), (10 + i, 11 + i, i + 1))]
            # Twigs that hang down at both sides make its edge ragged.
            # From afar it is a kite with a fold: foot, tip, and a corner on each side.
            corner = lambda sign: spine[2] + side * sign * .31 * l - [0, .12 * l, 0]
            edge = lambda s_, sign: spine[0] + (corner(sign) - spine[0]) * 2 * s_ if s_ < .5 else corner(sign) + (spine[4] - corner(sign)) * (2 * s_ - 1)
            goal = [spine[0] + (spine[4] - spine[0]) * s_ for s_ in s] + [edge(s_, 1) for s_ in s] + [edge(s_, -1) for s_ in s]
            more, extra = [], []
            for i in range(1, 5):
                for sign in (-1, 1):
                    at = spine[i - 1] * .4 + spine[i] * .6
                    w = half[i - 1] * .4 + half[i] * .6
                    k = 15 + len(more)
                    out_ = side * sign * w
                    more += [at + out_ * .3 - way * l * .06, at + out_ * .3 + way * l * .09, at + out_ * 1.7 + way * l * .13 - [0, l * rng.uniform(.1, .2), 0]]
                    extra += [(k, k + 1, k + 2)]
                    goal += [edge(s[i] - .1, sign)] * 3
            p = np.concatenate([p, more])
            facing = lambda p: unit(way * .75 + np.array([0, .75, 0]) + (p - foot) * .25)
            swing = lambda p, fresh: np.clip(p[:, 1] / high, 0, 1) ** 2 * .35 + fresh * .10
            when = own.random()
            fresh = np.concatenate([s, s, s, np.tile([.4, .5, 1.], len(more) // 3)])
            shade = np.minimum((dark + (light - dark) * (np.sqrt(fresh) * rng.uniform(.6, .9) if snow else fresh * rng.uniform(.5, 1.))[:, None]) * rng.uniform(.85, 1.15), .95)
            near.add('Leaves', p, f + extra, facing(p), None, shade, swing(p, fresh), np.concatenate([goal - p, np.full((len(p), 1), when)], 1))
            kite, folds, ages = np.array([spine[0], spine[4], corner(1), corner(-1)]), [(0, 1, 2), (0, 3, 1)], np.array([0, 1, .5, .5])
            plain = linear(shade[[0, 4, 7, 12]])
            plain *= mean(p, f + extra, linear(shade)) / mean(kite, folds, plain)
            far.add('Leaves', kite, folds, facing(kite), None, printed(plain), swing(kite, ages), (0, 0, 0, when))
    levels = 7
    for k in range(levels):
        t = k / levels
        y = bare + (high - bare) * t ** .92
        if y > top: break
        r = wide * (1 - t) ** .85 * (.72 if k == 0 else 1.) + .2
        sides, tall = 9, (high - bare) / levels * 1.75
        a = np.arange(sides * 2) / (sides * 2) * 2 * np.pi + k
        reach = r * np.where(np.arange(sides * 2) % 2, .62, 1.05)
        edge = np.stack([np.sin(a) * reach, y - .42 * reach + np.where(np.arange(sides * 2) % 2, .25, 0), np.cos(a) * reach], -1)
        tip = np.array([[0, min(y + tall, top + .3), 0]])
        p = np.concatenate([edge, tip]) + lean(y) * [1, 0, 1]
        far.add('Leaves', p, [(i, (i + 1) % (sides * 2), sides * 2) for i in range(sides * 2)], unit(np.concatenate([edge * [1, 0, 1] + [0, r * .8, 0], [[0, 1, 0]]])), None, np.concatenate([np.tile((dark + light) * .47, (sides * 2, 1)), [dark * .8]]), 0.)
    near.save(f'{OUT}Models/{name}.glb'); far.save(f'{OUT}Models/{name}Far.glb')
    plant(name, .3 * high / 10, high * .4, True)


def birch(name, high, seed):
    global rng
    rng = np.random.default_rng(seed)
    near, far, own = Model(), Model(), np.random.default_rng(seed + 1000)
    ys = np.linspace(-.3, high, 34)
    curve = lambda y: np.array([np.sin(y * .33 + seed) * .22 + y * .03, y, np.cos(y * .27 + seed * 2) * .2]) - np.array([np.sin(seed) * .22, 0, np.cos(seed * 2) * .2])
    line = np.array([curve(y) for y in ys])
    thick = np.maximum(.13 * high / 8 * (1 - ys / high * .92), .012)
    white, black = np.array([.80, .775, .72]), np.array([.09, .08, .075])
    marks = rng.random((34, 9)) < np.where(ys < .9, .75, .14)[:, None]
    marks[:, -1] = marks[:, 0]
    tint = np.where(marks[..., None], black, white * rng.uniform(.9, 1.05, (34, 9, 1)))
    tint[:, -1] = tint[:, 0]
    tube(near, 'Leaves', line, thick, 8, tint, np.clip(ys / high, 0, 1) ** 2 * .5, .5, .04)
    whole = printed(np.array([linear(tint[max(0, k - 1):k + 2]).mean((0, 1)) for k in range(0, 34, 3)]))
    tube(far, 'Leaves', line[::3], thick[::3] * 1.08, 4, whole, np.clip(ys[::3] / high, 0, 1) ** 2 * .5, .5, melt=(0, 0, 0, .5), dice=False)
    rng.normal(size=(5, 4))  # Near shall stay what it was
    gold, green = np.array([.70, .56, .20]), np.array([.42, .47, .17])
    leaves = []
    for b in range(15):
        y = high * (.32 + .62 * b / 14)
        turn, l = b * 2.4 + rng.uniform(-.4, .4), high * .29 * (1.15 - .75 * b / 14) * rng.uniform(.8, 1.1)
        way, s = np.array([np.sin(turn), 0, np.cos(turn)]), np.linspace(0, 1, 6)
        arm = curve(y) + way * (l * s)[:, None] + np.array([0, 1, 0]) * (l * (1.1 * s - 1.25 * s ** 2.4))[:, None]
        tube(near, 'Leaves', arm, .032 * high / 8 * (1 - s * .9), 4, (.24, .2, .18), y / high * .4 + s * .2, .5, cap=False, melt=(0, 0, 0, when := own.random()))
        few = [0, 2, 3, 5]
        tube(far, 'Leaves', arm[few], .036 * high / 8 * (1 - s[few] * .9), 3, (.24, .2, .18), y / high * .4 + s[few] * .2, .5, cap=False, melt=(0, 0, 0, when), dice=False)
        for k in range(46):
            at = rng.uniform(.3, 1)
            c = arm[int(at * 5)] * (1 - at * 5 % 1) + arm[min(5, int(at * 5) + 1)] * (at * 5 % 1)
            leaves.append((c + rng.normal(size=3) * [.17, .1, .17] - [0, abs(rng.normal()) * .42 * at, 0], y))
    middle = curve(high * .7)
    # Of every five leaves one grows until it covers as much as all of them, while the others shrink away.
    group = 5
    for i, (c, y) in enumerate(leaves):
        if i % group == 0: when = own.random()
        u, v = unit(rng.normal(size=3)), rng.normal(size=3)
        v = unit(np.cross(u, v))
        p = np.array([-u, v * .55, u, -v * .55]) * .085
        look = dict(faces=[(0, 1, 2), (0, 2, 3)], normals=np.tile(unit(c - middle) + [0, .7, 0], (4, 1)), colour=gold + (green - gold) * rng.random() * .9, sway=y / high * .4 + .28)
        grown = p * (group ** .5 if i % group == 0 else 0)
        near.add('Leaves', c + p, **look, melt=np.concatenate([grown - p, np.full((4, 1), when)], 1))
        if i % group == 0: far.add('Leaves', c + grown, **look, melt=(0, 0, 0, when))
    near.save(f'{OUT}Models/{name}.glb'); far.save(f'{OUT}Models/{name}Far.glb')
    plant(name, .2, high * .4, True)


def plant(name, radius, high, far=False, shape=None, groups=True, extra=None):
    f = File()
    f.node(name, 'StaticBody3D', groups=['pillar'] if groups else None, **({'metadata/radius': round(radius + .2, 2)} if groups else {}))
    f.node('Near', None, '.', scene=f'{OUT}Models/{name}.glb')
    if far: f.node('Far', None, '.', scene=f'{OUT}Models/{name}Far.glb')
    made = shape(f) if shape else f.make('CapsuleShape3D', radius=radius, height=max(high, radius * 2.1))
    f.node('Shape', 'CollisionShape3D', '.', transform=f'Transform3D(1, 0, 0, 0, 1, 0, 0, 0, 1, 0, {num(high / 2 - .1)}, 0)', shape=made)
    if extra: extra(f)
    f.scene(f'Scenes/Biomes/{name}.tscn')


# ---------- what people have left ----------

STRAW, OLD = np.array([.72, .58, .29]), np.array([.46, .35, .18])


def straw(m, foot, tip, count, spread, long_, far=None, own=None):
    """Single stalks that stand out at the end of a bundle. In far one stands for four."""
    foot, tip = np.asarray(foot, float), np.asarray(tip, float)
    way = unit(tip - foot)
    for k in range(count):
        a = foot + rng.normal(size=3) * spread * .5
        b = a + unit(way + rng.normal(size=3) * .28) * long_ * rng.uniform(.6, 1.2)
        side = unit(np.cross(b - a, rng.normal(size=3))) * .012
        look = dict(faces=[(0, 1, 2)], normals=np.tile(unit(way * .4 + [0, .8, 0]), (3, 1)), colour=OLD + (STRAW - OLD) * rng.uniform(.4, 1.15), sway=[0, 0, .12])
        p = np.array([a - side, a + side, b])
        if far is None: m.add('Leaves', p, **look); continue
        if k % 4 == 0: when = own.random()
        goal = np.array([a - side * 4, a + side * 4, b]) if k % 4 == 0 else np.array([a, a, a])
        m.add('Leaves', p, **look, melt=np.concatenate([goal - p, np.full((3, 1), when)], 1))
        if k % 4 == 0: far.add('Leaves', goal, **look, melt=(0, 0, 0, when))


def stook():
    """Sheaves of rye that lean against each other, as if somebody would still come for them."""
    global rng
    rng = np.random.default_rng(31)
    near, far, own = Model(), Model(), np.random.default_rng(1031)
    for k in range(7):
        a = k / 7 * 2 * np.pi
        out_ = np.array([np.sin(a), 0, np.cos(a)]) * [.62, 1, .85]
        s = np.array([0, .25, .5, .62, .8, 1.])
        line = out_ * (.62 - .52 * s)[:, None] + np.array([0, 1, 0]) * (1.62 * s)[:, None]
        tint = STRAW * np.array([.72, .85, .92, .5, 1., 1.06])[:, None]
        tube(near, 'Leaves', line, np.array([.22, .19, .145, .125, .19, .23]), 9, tint, s * .03, 9., .07, cap=True, melt=(0, 0, 0, when := own.random()))
        few = [0, 2, 3, 5]
        tube(far, 'Leaves', line[few], [.225, .15, .13, .235], 5, tint[few], s[few] * .03, 9., cap=True, melt=(0, 0, 0, when), dice=False)
        rng.normal(size=(3, 5))  # Near shall stay what it was
        straw(near, line[-1], line[-1] + [out_[0] * -.1, 1, out_[2] * -.1], 26, .22, .3, far, own)
        straw(near, line[0] + [0, .05, 0], line[0] + out_ + [0, .25, 0], 8, .2, .24, far, own)
    near.save(f'{OUT}Models/Stook.glb'); far.save(f'{OUT}Models/StookFar.glb')
    plant('Stook', .7, 1.6, True)


def scarecrow():
    """Bound to a cross, with a sack for a head."""
    global rng
    rng = np.random.default_rng(32)
    m = Model()
    tube(m, 'Wood', [(0, -.4, 0), (0, 1.4, .01), (.02, 3.1, 0)], [.075, .07, .06], 7, repeat=.8, rough=.05)
    tube(m, 'Wood', [(-1.05, 2.3, .06), (0, 2.38, .07), (1.08, 2.3, .06)], [.05, .055, .045], 6, repeat=.8, rough=.05)
    cloth, dirt = np.array([.30, .10, .085]), np.array([.13, .10, .09])
    hang = waves(5, .07)
    skin(m, 'Leaves', lambda a, y: np.interp(y, [.75, 1.3, 1.95, 2.35, 2.5], [.46, .34, .25, .24, .08]) * (1 + .13 * np.sin(a * 7 + y) * np.interp(y, [.75, 2.2], [1, .1])) + hang(a, y) * .5, .75, 2.5, 18, 28, 9., cloth, np.repeat(np.linspace(.12, 0, 18), 29), top=False)
    for sign in (-1, 1):
        line = np.array([[sign * .16, 2.36, .06], [sign * .6, 2.33, .07], [sign * .92, 2.28, .07]])
        tube(m, 'Leaves', line, [.17, .13, .16], 9, cloth * .92, 0., 9., .06)
        straw(m, line[-1], line[-1] + [sign, -.25, 0], 34, .12, .3)
    straw(m, (0, .8, 0), (0, 0, 0), 60, .34, .42)
    sack = waves(6, .02)
    skin(m, 'Leaves', lambda a, y: np.sqrt(np.maximum(0, 1 - ((y - 2.74) / .235) ** 2)) * .175 + sack(a, y) + .012, 2.52, 2.97, 14, 16, 9., (.52, .44, .31))
    tube(m, 'Leaves', [(0, 2.5, 0), (0, 2.55, 0)], [.1, .1], 10, dirt, 0., 9.)
    straw(m, (0, 2.95, 0), (0, 3.2, 0), 26, .07, .2)
    m.save(f'{OUT}Models/Scarecrow.glb')
    plant('Scarecrow', .22, 2.9)


def shrine():
    """A box on a post at the wayside, with a light in it that somebody still tends."""
    global rng
    rng = np.random.default_rng(33)
    m = Model()
    rough = waves(7, .03)
    skin(m, 'RockForest', lambda a, y: .34 - .1 * np.clip(y, 0, 1) + rough(a, y), -.3, .32, 7, 14, 1.4)
    box(m, 'Wood', (0, .95, 0), (.19, 1.6, .19), repeat=.8)
    box(m, 'Wood', (0, 1.77, 0), (.62, .07, .5), repeat=.8)
    box(m, 'Wood', (0, 2.12, -.2), (.54, .64, .04), repeat=.8)
    for s in (-1, 1):
        box(m, 'Wood', (s * .25, 2.12, 0), (.04, .64, .4), repeat=.8)
        box(m, 'Wood', (s * .24, 2.62, 0), (.68, .05, .66), tilt=-s * .78, repeat=.8)
        box(m, 'Wood', (s * .13, 1.83, .19), (.018, .06, .018), repeat=.8)
    box(m, 'Wood', (0, 2.98, .24), (.05, .36, .04), repeat=.8)
    box(m, 'Wood', (0, 3.03, .24), (.22, .045, .04), repeat=.8)
    for x, z, h in ((-.12, .04, .17), (.02, -.04, .26), (.13, .06, .12)):
        tube(m, 'Tallow', [(x, 1.8, z), (x, 1.8 + h, z)], [.034, .03], 9, repeat=1.)
        skin_at(m, 'CandleFlame', (x, 1.81 + h, z), .016, .075)
    m.save(f'{OUT}Models/Shrine.glb')
    plant('Shrine', .32, 2.6, extra=lambda f: f.node('Light', 'OmniLight3D', '.', transform='Transform3D(1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 2.1, 0.12)', light_color=color(1, .62, .3), light_energy=1.6, omni_range=6., distance_fade_enabled=True, distance_fade_begin=45., distance_fade_length=15.))


def skin_at(m, material, at, wide, high):
    """A flame."""
    y = np.linspace(0, 1, 9)
    line = np.asarray(at, float) + np.stack([y * 0, y * high, y * 0], 1)
    tube(m, material, line, np.maximum(wide * np.sin(np.pi * y ** .62) ** .8, wide * .02), 9, repeat=1., cap=False)


def menhir(name, seed, high, wide, deep):
    m = Model()
    lumps, cuts = waves(seed, .16, .8), waves(seed + 9, .06, .3)
    def radius(a, y):
        t = np.clip(y / high, 0, 1)
        slab = 1 / (np.abs(np.sin(a) / wide) ** 3.2 + np.abs(np.cos(a) / deep) ** 3.2) ** (1 / 3.2)
        return np.maximum(slab * (1 - .32 * t ** 1.6) * np.sqrt(np.maximum(0, 1 - np.clip((t - .86 + .06 * np.sin(a + seed)) / .16, 0, 1) ** 2)) * (1 + lumps(a, y) * .8) + cuts(a, y) * .5, .02)
    skin(m, 'RockHeath', radius, -.6, high, 34, 30, 2.6)
    m.save(f'{OUT}Models/{name}.glb')
    plant(name, wide, high, shape=lambda f: f.make('BoxShape3D', size=(wide * 1.7, high, deep * 1.7)))


def penitent(name, seed, kneels):
    """Somebody in a cloak who looked back, and is salt since. Found from outside to inside, ring by ring."""
    r = np.random.default_rng(seed)
    high = 1.35 if kneels else 2.05
    lump, crust = waves(seed, .035), waves(seed + 3, .02, .2)
    bow = r.uniform(.16, .26) if not kneels else r.uniform(.3, .38)
    def inside(p):
        x, y, z = p[..., 0], p[..., 1] / high, p[..., 2]
        fold = 1 + .06 * np.sin(np.arctan2(x, z) * 9 + seed) * np.clip(1 - y, 0, 1)
        lean = bow * np.clip(y, 0, 1) ** 2
        body = np.hypot(x / (np.interp(y, [0, .12, .5, .76, .84, .9], [.52, .46, .33, .31, .19, 0]) * fold + 1e-6), (z - lean * .8) / (np.interp(y, [0, .12, .5, .76, .84, .9], [.62 if kneels else .5, .56 if kneels else .42, .3, .25, .17, 0]) * fold + 1e-6)) < 1
        head = (x / .165) ** 2 + ((y - .9) * high / .22) ** 2 + ((z - lean * 1.25 - .03) / .2) ** 2 < 1
        arms = (x / .17) ** 2 + ((y - .62) * high / .2) ** 2 + ((z - lean - .24) / .2) ** 2 < 1
        mound = np.hypot(x, z) < np.interp(y, [-.2, 0, .06, .1], [.85, .8, .6, 0])
        return body | head | arms | mound
    def radius(a, y):
        far = np.zeros_like(a)
        for d in np.linspace(.02, 1., 90):
            on = inside(np.stack([np.sin(a) * d, y, np.cos(a) * d], -1))
            far = np.where(on, d, far)
        from scipy.ndimage import gaussian_filter
        far = gaussian_filter(far, .9, mode=('nearest', 'wrap'))
        return np.maximum(far + lump(a, y * 2) + crust(a, y * 5), .015)
    m = Model()
    skin(m, 'SaltStone', radius, -.25, high * 1.01, 52, 46)
    m.save(f'{OUT}Models/{name}.glb')
    plant(name, .4, high)


def kiln():
    """A charcoal pile that has been burning for years."""
    m = Model()
    lumps, fine = waves(41, .16), waves(42, .06, .3)
    skin(m, 'AshStone', lambda a, y: np.maximum(2.7 * np.sqrt(np.maximum(0, 1 - np.clip(y / 2.5, 0, 1) ** 2.2)) * (1 + lumps(a, y) * .35) + fine(a, y), .25), -.4, 2.5, 26, 44)
    r = np.random.default_rng(43)
    for k in range(9):
        a = k / 9 * 2 * np.pi + r.uniform(-.2, .2)
        y = r.uniform(.18, .5)
        out_ = np.array([np.sin(a), 0, np.cos(a)])
        at = out_ * 2.62 + [0, y, 0]
        tube(m, 'Molten', [at - out_ * .4, at + out_ * .09], [.13, .11], 7, repeat=1.)
        for _ in range(3):
            b = a + r.uniform(-.25, .25)
            foot = np.array([np.sin(b), 0, np.cos(b)]) * r.uniform(2.9, 3.2)
            tube(m, 'Coal', [foot, np.array([np.sin(b), 0, np.cos(b)]) * 1.8 + [r.uniform(-.2, .2), r.uniform(1.3, 1.9), 0]], [.085, .06], 6, repeat=.8)
    m.save(f'{OUT}Models/CoalKiln.glb')
    def more(f):
        f.node('Smoke', None, '.', scene='Scenes/Effects/Smoke.tscn', transform='Transform3D(1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 2.3, 0)')
        f.node('Light', 'OmniLight3D', '.', transform='Transform3D(1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0.5, 3.4)', light_color=color(1, .42, .14), light_energy=2.2, omni_range=9., distance_fade_enabled=True, distance_fade_begin=60., distance_fade_length=20.)
    plant('CoalKiln', 2.6, 2.2, shape=lambda f: f.make('CylinderShape3D', radius=2.4, height=2.2), extra=more)


def votive():
    """A candle as high as a house, for one bell of the six."""
    m = Model()
    rough = waves(51, .05)
    skin(m, 'RockAsh', lambda a, y: np.interp(y, [-1.5, .5, .55, 1.5, 1.55, 2.1], [4.4, 4.2, 3.7, 3.55, 3.1, 3.]) + rough(a, y), -1.5, 2.1, 14, 40, 2.6)
    r = np.random.default_rng(52)
    runs = [(r.uniform(0, 6.28), r.uniform(.1, .26), r.uniform(4, 16), r.uniform(.12, .34)) for _ in range(26)]
    lump = waves(53, .09)
    def radius(a, y):
        wide = np.interp(y, [2, 2.4, 3.4, 19.6, 20.2, 20.5], [3., 2.75, 2.3, 2.05, 2.0, 1.75]) + lump(a, y * .4)
        for at, w, long_, thick in runs:
            d = np.abs((a - at + np.pi) % (2 * np.pi) - np.pi) / w
            low = 20.3 - long_
            wide += thick * np.exp(-d ** 2 * 2.2) * np.clip((y - low) / .5, 0, 1) * (1 + .6 * np.exp(-((y - low - .6) / .7) ** 2))
        return wide
    skin(m, 'Tallow', radius, 2., 20.5, 60, 64, 18.5, top=False)
    # The hollow it has burnt into itself.
    ring = np.linspace(0, 2 * np.pi, 65)
    p = np.concatenate([np.stack([np.sin(ring) * q, np.full(65, h), np.cos(ring) * q], 1) for q, h in ((1.78, 20.48), (1.5, 20.2), (.9, 19.8), (.01, 19.7))])
    m.add('Tallow', p, np.asarray(grid(4, 64)), np.tile([0, 1, 0], (len(p), 1)), np.full((len(p), 2), -1.108))
    tube(m, 'Coal', [(0, 19.6, 0), (.05, 20.6, .02), (.22, 21.2, .06)], [.13, .11, .08], 7, repeat=.8)
    m.save(f'{OUT}Models/Votive.glb')
    flame = Model()
    skin_at(flame, 'CandleFlame', (0, 0, 0), .62, 3.4)
    flame.save(f'{OUT}Models/VotiveFlame.glb')
    f = File()
    f.node('Votive', 'StaticBody3D', groups=['pillar'], script=f.use('Scripts/World/Votive.cs', 'Script'), **{'metadata/radius': 4.3})
    f.node('Model', None, '.', scene=f'{OUT}Models/Votive.glb')
    f.node('Foot', 'CollisionShape3D', '.', transform='Transform3D(1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0.3, 0)', shape=f.make('CylinderShape3D', radius=4., height=3.6))
    f.node('Shape', 'CollisionShape3D', '.', transform='Transform3D(1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 11.2, 0)', shape=f.make('CylinderShape3D', radius=2.4, height=18.6))
    f.node('Flame', None, '.', scene=f'{OUT}Models/VotiveFlame.glb', transform='Transform3D(1, 0, 0, 0, 1, 0, 0, 0, 1, 0.15, 20.9, 0.05)')
    f.node('Light', 'OmniLight3D', '.', transform='Transform3D(1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 23.5, 0)', light_color=color(1, .66, .34), light_energy=7., omni_range=44.)
    f.scene('Scenes/Biomes/Votive.tscn')


def wreck():
    """What the sea has left of a ship: the ribs of one side stand, the other lies broken."""
    global rng
    rng = np.random.default_rng(81)
    m = Model()
    long_ = 6.8
    beam = lambda z: 2.3 * (1 - np.abs(z / (long_ + .5)) ** 2.4)
    rise = lambda z: 1.1 * np.abs(z / long_) ** 3
    z = np.linspace(-long_, long_, 14)
    tube(m, 'BarkShore', np.stack([z * 0, .05 + rise(z), z], 1), np.full(14, .19), 6, repeat=1., rough=.05)
    s = np.linspace(0, 1, 8)
    for k, at in enumerate(np.linspace(-long_ + .7, long_ - .7, 13)):
        for side in (-1, 1):
            whole = rng.uniform(.75, 1.05) if side > 0 else rng.uniform(.2, .62)
            if rng.random() < .1: continue
            t = s * whole
            curve = np.stack([side * beam(at) * np.sin(t * 1.5) ** .8, .08 + rise(at) + 2.7 * t ** 2.1, np.full(8, at) + .1 * np.sin(k * 2.)], 1)
            tube(m, 'BarkShore', curve, .115 - .045 * s, 6, repeat=1., rough=.09)
    # Planks that still hold.
    for r, (a, b) in enumerate(((-5.6, 5.8), (-5.2, 4.9), (-3.9, 5.4), (-1.2, 4.6), (1.3, 5.1))):
        zz, t = np.linspace(a, b, 12), .24 + r * .125
        line = np.stack([beam(zz) * np.sin(t * 1.5) ** .8 + .09, .1 + rise(zz) + 2.7 * t ** 2.1, zz], 1)
        for i in range(11):
            p, q = line[i], line[i + 1]
            up = np.array([.10, .15, 0])
            o = np.array([p - up, q - up, q + up, p + up])
            n = unit(np.cross(q - p, up))
            n = n if n[0] > 0 else -n
            uv = np.array([[0, zz[i]], [0, zz[i + 1]], [.3, zz[i + 1]], [.3, zz[i]]])
            for way in (1, -1):
                f = [(0, 1, 2), (0, 2, 3)] if np.dot(np.cross(o[1] - o[0], o[2] - o[0]), n * way) > 0 else [(0, 2, 1), (0, 3, 2)]
                m.add('BarkShore', o + n * .03 * way, f, np.tile(n * way, (4, 1)), uv)
    tube(m, 'BarkShore', [(0, .9, long_ - .1), (0, 2.4, long_ + .5), (.05, 4.1, long_ + .75)], [.2, .17, .12], 7, repeat=1., rough=.05)
    # The mast lies beside it.
    tube(m, 'BarkShore', [(-2.2, .15, -4.5), (-3.1, .22, 0), (-4.2, .1, 4.4)], [.2, .18, .11], 8, repeat=1., rough=.04)
    m.save(f'{OUT}Models/Wreck.glb')
    def more(f):
        f.node('Other', 'CollisionShape3D', '.', transform='Transform3D(0.9, -0.43, 0, 0.43, 0.9, 0, 0, 0, 1, -1.1, 0.35, 0)', shape=f.make('BoxShape3D', size=(1.6, .5, 11.)))
        f.node('Mast', 'CollisionShape3D', '.', transform='Transform3D(0.976, 0, -0.218, 0, 1, 0, 0.218, 0, 0.976, -3.1, 0.15, 0)', shape=f.make('BoxShape3D', size=(.4, .4, 9.)))
        f.node('Keel', 'CollisionShape3D', '.', transform=f'Transform3D(1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 1.6, {num(long_ + .2)})', shape=f.make('BoxShape3D', size=(.5, 3.6, 1.)))
        f.node('Hull', 'CollisionShape3D', '.', transform='Transform3D(1, 0, 0, 0, 1, 0, 0, 0, 1, 2, 1.1, 0)', shape=f.make('BoxShape3D', size=(.7, 2.6, 11.5)))
    plant('Wreck', 3., 1., shape=lambda f: f.make('BoxShape3D', size=(1.4, .5, 11.)), extra=more)


def grave():
    """For somebody the sea has brought. Nobody knew his name."""
    global rng
    rng = np.random.default_rng(82)
    m = Model()
    tube(m, 'BarkShore', [(0, -.4, 0), (.02, .5, .01), (0, 1.35, 0)], [.06, .055, .045], 6, repeat=.7, rough=.09)
    tube(m, 'BarkShore', [(-.42, .98, .05), (0, 1.01, .055), (.4, .95, .05)], [.04, .045, .036], 6, repeat=.7, rough=.09)
    for k in range(4): tube(m, 'Leaves', [(-.07, .93 + k * .045, -.05 + k * .01), (0, .97 + k * .035, .1), (.07, 1.05 - k * .03, -.05)], [.013, .015, .013], 4, (.5, .42, .28), 0., .3, cap=False)
    lump = waves(83, .05)
    a, r = np.meshgrid(np.linspace(0, 2 * np.pi, 21), [1., .8, .5, .2, .0])
    p = np.stack([np.sin(a) * r * .42, .24 * (1 - r ** 2) - .04 + lump(a, r) * .3 * (r > 0), .95 + np.cos(a) * r * .95], -1)
    f = np.asarray(grid(5, 20))
    if np.cross(p.reshape(-1, 3)[f[50][1]] - p.reshape(-1, 3)[f[50][0]], p.reshape(-1, 3)[f[50][2]] - p.reshape(-1, 3)[f[50][0]])[1] < 0: f = f[:, ::-1]
    m.add('SandStone', p.reshape(-1, 3), f)
    m.save(f'{OUT}Models/Grave.glb')
    plant('Grave', .12, 1.3)


# ---------- materials ----------

f = File()
f.resource(OUT + 'Leaves.tres', 'ShaderMaterial', resource_name='"Leaves"', shader=f.use('Art/Shaders/flora.gdshader', 'Shader'), **{'shader_parameter/bark': f.use('Art/Props/Wood_Color.jpg', 'Texture2D')})
for n, picture, metres, rough in (('SaltStone', 'Salt', 1.6, .6), ('AshStone', 'Ash', 3., .95), ('SandStone', 'Shore', 4.4, .95)):
    f = File()
    f.resource(f'{OUT}{n}.tres', 'StandardMaterial3D', resource_name=f'"{n}"', albedo_texture=f.use(f'{OUT}Textures/{picture}_Color.png', 'Texture2D'), roughness=rough, normal_enabled=True, normal_texture=f.use(f'{OUT}Textures/{picture}_Normal.png', 'Texture2D'), uv1_triplanar=True, uv1_scale=(1 / metres,) * 3, texture_filter=5)
f = File()
f.resource(OUT + 'Tallow.tres', 'StandardMaterial3D', resource_name='"Tallow"', albedo_color=color(.74, .66, .52), roughness=.5, texture_filter=5)
f = File()
f.resource(OUT + 'Coal.tres', 'StandardMaterial3D', resource_name='"Coal"', albedo_color=color(.16, .15, .15), albedo_texture=f.use('Art/Props/Wood_Color.jpg', 'Texture2D'), roughness=.92, normal_enabled=True, normal_texture=f.use('Art/Props/Wood_Normal.jpg', 'Texture2D'), texture_filter=5)

fir('FirA', 11., 2.7, 1); fir('FirB', 14., 2.5, 2, 2.4); fir('FirC', 9.5, 2.3, 3, 2., True)
fir('FirSnowA', 10.5, 2.6, 6, snow=True); fir('FirSnowB', 13., 2.3, 7, 2.2, snow=True)
wreck(); grave()
birch('BirchA', 8., 4); birch('BirchB', 6.6, 5)
stook(); scarecrow(); shrine(); kiln(); votive()
menhir('MenhirA', 61, 3.6, .72, .42); menhir('MenhirB', 62, 2.5, .85, .5); menhir('MenhirC', 63, 4.8, .8, .55)
penitent('PenitentA', 71, False); penitent('PenitentB', 72, True); penitent('PenitentC', 73, True)
