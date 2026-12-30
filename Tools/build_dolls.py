"""The bodies of the bosses as white jointed dolls: Art/Trials/<name>.glb. They are there to work on movements before there are looks.

    blender -b --factory-startup -P Tools/build_dolls.py -- <this project> [names]

Whatever is human in them is the hero's mannequin (Tools/build_mannequin.py, whose tools for carving are used here as well), its pieces
stretched onto other bones, with its fists closed. Everything else is carved the same way. Every piece hangs on one bone, and all bones
are made without a turn, so that a pose can be written down as in PoseWriter.
Axes of the game: up is Y, ahead +Z, its left +X. Bones and pieces with _l are mirrored to _r.
"""
import json, struct, sys
from pathlib import Path

ours = Path(__file__).resolve().parent
exec((ours / 'build_mannequin.py').read_text(encoding='utf-8').split('# ---------- the trunk ----------')[0].split('"""', 2)[2])
wanted = sys.argv[sys.argv.index('--') + 2:]
LINE = 0.12

# ---------- the pieces of the mannequin ----------


def read(file):
    raw = file.read_bytes()
    n = struct.unpack('<I', raw[12:16])[0]
    g, data = json.loads(raw[20:20 + n]), raw[28 + n:]
    def get(i):
        a = g['accessors'][i]; v = g['bufferViews'][a['bufferView']]
        wide = {'SCALAR': 1, 'VEC3': 3, 'VEC4': 4}[a['type']]
        return np.frombuffer(data, {5126: '<f4', 5125: '<u4', 5121: 'u1'}[a['componentType']], a['count'] * wide, v.get('byteOffset', 0)).reshape(-1, wide)
    p = g['meshes'][0]['primitives'][0]
    who = get(p['attributes']['JOINTS_0'])[:, 0]
    tint = get(p['attributes']['COLOR_0'])[:, 0]
    points, normals, faces = get(p['attributes']['POSITION']).astype(float), get(p['attributes']['NORMAL']).astype(float), get(p['indices']).reshape(-1, 3)
    out = {}
    for b in np.unique(who):
        for t in (WHITE, GREY, LINE):
            mine = (who == b) & (np.abs(tint - t) < 0.01)
            if not mine.any(): continue
            number = np.cumsum(mine) - 1
            out.setdefault(names[b], []).append((points[mine], normals[mine], number[faces[mine[faces[:, 0]]]], t))
    return out


DOLL = read(here / 'Art/Mannequin/Mannequin.glb')
S = at  # the joints of the mannequin
low = lambda n: n[:-2] if n.endswith(('_l', '_r')) else n


def between(a, b):
    """The smallest turn from one way to another."""
    a, b = unit(a), unit(b)
    v, c = np.cross(a, b), a @ b
    k = np.array([[0, -v[2], v[1]], [v[2], 0, -v[0]], [-v[1], v[0], 0]])
    return np.eye(3) + k + k @ k / (1 + c)


def about(axis, degrees):
    a, k = np.radians(degrees), np.array([[0, -axis[2], axis[1]], [axis[2], 0, -axis[0]], [-axis[1], axis[0], 0]])
    return np.eye(3) + np.sin(a) * k + (1 - np.cos(a)) * k @ k


# ---------- one body ----------


class Doll:
    def __init__(self, name): self.name, self.bones, self.pieces = name, {}, []

    def bone(self, name, on, *p):
        """Where it is, seen from the bone it is on. x to its left."""
        for side, m in ((('_l', 1), ('_r', -1)) if '*' in name else (('', 1),)):
            n, o = name.replace('_*', side), on.replace('_*', side)
            self.bones[n] = (o, (self.bones[o][1] if o else 0) + vec(p[0] * m, p[1], p[2]))

    def __getitem__(self, name): return self.bones[name][1]

    def add(self, bone, points, normals, faces, colour):
        a, b, c = (points[faces[:, i]] for i in range(3))
        if (np.cross(b - a, c - a) * normals[faces[:, 0]]).sum() < 0: faces = faces[:, ::-1]
        self.pieces.append((bone, points, normals, faces, colour))
        if '_l' in bone and (bone.endswith('_l') or '_l_' in bone):
            other = bone[:-2] + '_r' if bone.endswith('_l') else bone.replace('_l_', '_r_')
            flip = vec(-1, 1, 1)
            self.pieces.append((other, points * flip, normals * flip, faces[:, ::-1], colour))

    # ---- what comes from the mannequin

    def laid(self, source, bone, start, goal, scale, turn=np.eye(3), pre=None, round=None):
        """All pieces of one bone: scaled around start, turned, and put to goal. Balls stay round."""
        for points, normals, faces, colour in DOLL.get(source, []):
            if pre: points, normals = pre(points, normals)
            if colour == GREY and not source.startswith('ball'):
                middle = (points.min(0) + points.max(0)) / 2
                size = round or np.sort(scale)[1]
                p = (points - middle) * size + (middle - start) * scale
                n = normals
            else: p, n = (points - start) * scale, unit_all(normals / scale)
            self.add(bone, p @ turn.T + goal, n @ turn.T, faces, colour)

    def human(self, wide, deep, limbs, head=1.0, belly=1.0, legs=True, stack=(), arms=(('', 1.0),)):
        """wide: chest, belly, deep: the same from front to back. limbs: how thick each piece is.
        stack: bones that each have a chest of their own, instead of a belly, and times how wide. arms: before the names of the bones of each pair."""
        T = lambda n: self[n]
        def tall(a, b): return (T(b)[1] - T(a)[1]) / (S[b][1] - S[a][1])
        if legs:
            sx, sy = T('thigh_l')[0] / S['thigh_l'][0], (T('spine_01')[1] - T('thigh_l')[1]) / (S['spine_01'][1] - S['thigh_l'][1])
            self.laid('pelvis', 'pelvis', vec(0, S['thigh_l'][1], S['thigh_l'][2]), vec(0, *T('thigh_l')[1:]), vec(sx, sy, deep[1]))
        sy = tall('spine_01', 'spine_03')
        waist = wide[1]
        chest = vec(wide[0], tall('spine_03', 'neck_01'), deep[0])
        if not stack:
            self.laid('spine_01', 'spine_01', S['spine_01'], T('spine_01'), vec(waist, min(sy, waist), deep[1]))
            self.laid('spine_02', 'spine_02', S['spine_01'], T('spine_01'), vec(waist, sy * belly, deep[1]))
            self.laid('spine_03', 'spine_03', S['spine_03'], T('spine_03'), chest)
        for bone, m in stack: self.laid('spine_03', bone, S['spine_03'], T(bone), chest * vec(m, 1, m))
        for prefix, m in arms:
            c = chest * m
            sh = T(prefix + 'upperarm_l')
            if not prefix: self.laid('clavicle_l', 'clavicle_l', S['upperarm_l'], sh, chest, round=limbs['shoulder'])
            else: self.laid('clavicle_l', prefix + 'clavicle_l', S['upperarm_l'], sh, c, round=limbs['shoulder'] * m)
            for a, b, thick in (('upperarm_l', 'lowerarm_l', 'upperarm'), ('lowerarm_l', 'hand_l', 'forearm')):
                self.piece(a, b, prefix + a, prefix + b, limbs[thick] * m)
            self.fist(prefix + 'hand_l', limbs['hand'] * m)
        k = vec(1, 1, 1) * head
        self.laid('neck_01', 'neck_01', S['neck_01'], T('neck_01'), vec(head, tall('neck_01', 'Head'), head))
        self.laid('Head', 'Head', S['Head'], T('Head'), k)
        if not legs: return
        self.piece('thigh_l', 'calf_l', 'thigh_l', 'calf_l', limbs['thigh'])
        self.piece('calf_l', 'foot_l', 'calf_l', 'foot_l', limbs['calf'])
        f, ball_at = T('foot_l'), T('ball_l') - T('foot_l')
        k = vec(limbs['foot'], f[1] / S['foot_l'][1], ball_at[2] / (S['ball_l'][2] - S['foot_l'][2]))
        self.laid('foot_l', 'foot_l', S['foot_l'], f, k)
        self.laid('ball_l', 'ball_l', S['foot_l'], f, k)

    def piece(self, a, b, bone, end_bone, thick):
        way, goal = S[b] - S[a], self[end_bone] - self[bone]
        along = int(np.abs(way).argmax())
        k = vec(1, 1, 1) * thick
        k[along] = np.linalg.norm(goal) / np.linalg.norm(way)
        self.laid(a, bone, S[a], self[bone], k, between(way, goal))

    def fist(self, bone, thick, turn=None):
        turn = between(vec(1, 0, 0), vec(0, -1, 0)) if turn is None else turn
        goal = self[bone]
        curl = dict(index=(72, 92, 62), middle=(74, 94, 62), ring=(76, 94, 62), pinky=(78, 94, 62))
        self.laid('hand_l', bone, S['hand_l'], goal, vec(1, 1, 1) * thick, turn)
        for f, bends in curl.items():
            for n in (1, 2, 3):
                def pre(p, q, f=f, n=n):
                    for i in range(n, 0, -1):
                        r = about(vec(0, 0, 1), -bends[i - 1])
                        j = S[f'{f}_0{i}_l']
                        p, q = (p - j) @ r.T + j, q @ r.T
                    return p, q
                self.laid(f'{f}_0{n}_l', bone, S['hand_l'], goal, vec(1, 1, 1) * thick, turn, pre)
        for n in (1, 2, 3):
            def pre(p, q, n=n):
                for i in range(n, 0, -1):
                    r = about(vec(0, 1, 0), (28, 28, 34)[i - 1]) @ about(vec(1, 0, 0), (38, 12, 0)[i - 1])
                    j = S[f'thumb_0{i}_l']
                    p, q = (p - j) @ r.T + j, q @ r.T
                return p, q
            self.laid(f'thumb_0{n}_l', bone, S['hand_l'], goal, vec(1, 1, 1) * thick, turn, pre)

    # ---- what is carved

    def carve(self, bone, field, low, high, step, ratio=0.08, colour=WHITE): self.add(bone, *net(field, low, high, step, ratio), colour)

    def globe(self, bone, centre, r, fine=24): self.take(lambda: globe(bone, np.array(centre), r, fine))

    def limb(self, bone, a, b, side, fold, table, cuts, balls, step, **more): self.take(lambda: limb(bone, np.array(a, float), np.array(b, float), side, fold, table, cuts, balls, step, **more))

    def take(self, does):
        """From the tools of the mannequin, which put it on a list of their own."""
        pieces.clear()
        does()
        self.add(*pieces[0][:5])
        pieces.clear()

    def tube(self, bone, a, b, table, r0, r1, fold=AHEAD, side=LEFT, step=0.004, start=0.5, finish=0.5, folds=0.3, ball=True, **more):
        """A piece of a limb between two balls, of any thickness. table: s from 0 to 1, half width, towards the fold, away from it."""
        a, b = np.array(a, float), np.array(b, float)
        if ball: self.globe(bone, a, r0)
        self.limb(bone, a, b, side, fold, table, ((r0 * start, folds, 0, fold), (r1 * finish, folds, 0, fold)), (r0, r1), step, soft=0.012, **more)

    def trunk(self, bone, a, b, table, hollows=(), step=0.006, up=UP, more=None, power=2.3, ratio=0.06):
        """A round body along a line, closed at both ends. table: metres from a, half width, upwards, downwards."""
        a, b = np.array(a, float), np.array(b, float)
        along = unit(b - a)
        over = unit(up - along * (up @ along))
        side = np.cross(over, along)
        def field(p):
            q = p - a
            s = q @ along
            d = drawn(s, q @ side, q @ over, table, power)
            d = both(d, both(table[0][0] - s, s - table[-1][0], 0.01), 0.03)
            skin = d
            for c, r in hollows: d = socket(d, skin, ball(p, np.array(c), r + GAP), 0.006, 0.035)
            return more(p, d) if more else d
        most = max(max(r[1:4]) for r in table) + 0.03
        ends = np.stack([a + along * table[0][0], a + along * table[-1][0]])
        self.carve(bone, field, ends.min(0) - most, ends.max(0) + most, step, ratio)

    def paw(self, bone, ankle, half, front, back, high, r, toes=3, step=0.0035):
        """Flat below, with clefts between its toes."""
        x0, _, z0 = ankle
        table = np.array([(-back, half * 0.35, high * 0.45), (-back * 0.85, half * 0.62, high * 0.7), (-back * 0.4, half * 0.8, high * 0.95), (0, half * 0.86, high), (front * 0.35, half * 0.95, high * 0.86),
                          (front * 0.7, half, high * 0.62), (front * 0.9, half * 0.88, high * 0.46), (front, half * 0.55, high * 0.25)])
        def field(p):
            x, y, z = p[:, 0] - x0, p[:, 1], p[:, 2] - z0
            w, h = curve(z, table[:, (0, 1)]), curve(z, table[:, (0, 2)]) / 2
            k = np.maximum((np.abs(x / w)**2.5 + np.abs((y - h) / h)**2.5) ** 0.4, 1e-6)
            d = (k - 1) * np.minimum(w, h)
            d = both(d, both(-back - z, z - front, 0.004), 0.02)
            d = both(d, 0.0025 - y, 0.006)
            for i in range(1, toes):
                c = half * (2 * i / toes - 1)
                d = without(d, pill(p, vec(x0 + c * 0.7, high * 0.75, z0 + front * 0.45), vec(x0 + c * 1.02, high * 0.1, z0 + front * 1.05), half * 0.07, half * 0.17), 0.012)
            return without(d, ball(p, np.array(ankle, float), r + GAP), 0.004)
        self.carve(bone, field, (x0 - half - 0.03, -0.02, z0 - back - 0.03), (x0 + half + 0.03, high + 0.03, z0 + front + 0.03), step, 0.12)

    def horn(self, bone, points, radii, step=0.003, ratio=0.12):
        """A bent, tapering thing: horn, claw, tooth."""
        t, line = np.linspace(0, 1, 4 * len(points)), np.array(points, float)
        # A smooth line that begins at the first point and ends at the last.
        from math import comb
        n = len(line) - 1
        points = [sum(comb(n, i) * (1 - s) ** (n - i) * s ** i * line[i] for i in range(n + 1)) for s in t]
        radii = np.interp(t, np.linspace(0, 1, len(radii)), radii)
        def field(p):
            d = pill(p, points[0], points[1], radii[0], radii[1])
            for i in range(1, len(points) - 1): d = np.minimum(d, pill(p, points[i], points[i + 1], radii[i], radii[i + 1]))
            return d
        most = max(radii) + 0.02
        self.carve(bone, field, np.min(points, 0) - most, np.max(points, 0) + most, step, ratio)

    def sheet(self, bone, corners, ribs, thick=0.007, bay=0.12, step=0.0055):
        """A thin skin between corners that lie in one plane, the first two along the bone. Its last edges are hollowed out, as far as bay says.
        ribs: pairs of points and how thick, that hold it."""
        c = [np.array(p, float) for p in corners]
        u = unit(c[1] - c[0]); n = unit(np.cross(u, c[2] - c[1])); v = np.cross(n, u)
        flat = [np.array([(p - c[0]) @ u, (p - c[0]) @ v]) for p in c]
        line = flat[:3]
        for a, b in zip(flat[2:], flat[3:]):
            across = b - a
            inward = np.array([-across[1], across[0]]); inward /= np.linalg.norm(inward)
            if inward @ (np.mean(flat, 0) - a) < 0: inward = -inward
            line += [a + across * t + inward * bay * 4 * t * (1 - t) for t in np.linspace(0, 1, 14)[1:]]
        a = np.array(line); b = np.roll(a, -1, 0)
        def field(p):
            q = p - c[0]
            x = np.stack([q @ u, q @ v], 1)
            d, inside = np.full(len(x), 1e9), np.zeros(len(x), bool)
            for s, e in zip(a, b):
                w, k = e - s, x - s
                t = np.clip(k @ w / (w @ w), 0, 1)
                d = np.minimum(d, ((k - t[:, None] * w)**2).sum(1))
                cross = ((s[1] <= x[:, 1]) != (e[1] <= x[:, 1]))
                with np.errstate(divide='ignore', invalid='ignore'): inside ^= cross & (x[:, 0] < s[0] + (x[:, 1] - s[1]) * w[0] / w[1])
            d = np.sqrt(d) * np.where(inside, -1, 1)
            d = both(d + 0.006, np.abs(q @ n) - thick, 0.006)
            for r0, r1, k0, k1 in ribs: d = either(d, pill(p, np.array(r0, float), np.array(r1, float), k0, k1), 0.02)
            return d
        ends = np.array([*c, *[r[0] for r in ribs], *[r[1] for r in ribs]])
        self.carve(bone, field, ends.min(0) - 0.05, ends.max(0) + 0.05, step, 0.16)

    # ---- its file

    def save(self):
        order = list(self.bones)
        points = np.concatenate([p[1] for p in self.pieces]).astype('<f4')
        normals = np.concatenate([p[2] for p in self.pieces]).astype('<f4')
        base = np.cumsum([0] + [len(p[1]) for p in self.pieces])
        index = np.concatenate([p[3] + b for p, b in zip(self.pieces, base)]).astype('<u4')
        colours = np.concatenate([np.tile([p[4]] * 3 + [1], (len(p[1]), 1)) for p in self.pieces]).astype('<f4')
        joints = np.concatenate([np.tile([order.index(p[0]), 0, 0, 0], (len(p[1]), 1)) for p in self.pieces]).astype('u1')
        weights = np.tile([1, 0, 0, 0], (len(points), 1)).astype('<f4')
        nodes, binds = [], []
        for n in order:
            on, here_at = self.bones[n]
            below = [order.index(c) for c in order if self.bones[c][0] == n]
            nodes.append({'name': n, 'translation': (here_at - (self[on] if on else 0)).tolist(), **({'children': below} if below else {})})
            m = np.eye(4); m[:3, 3] = -here_at
            binds.append(m.T)
        nodes.append({'name': 'Doll', 'mesh': 0, 'skin': 0})
        data, views, accessors = b'', [], []
        def add(array, kind, code, target=None, ends=False):
            nonlocal data
            views.append({'buffer': 0, 'byteOffset': len(data), 'byteLength': array.nbytes, **({'target': target} if target else {})})
            accessors.append({'bufferView': len(views) - 1, 'componentType': code, 'count': array.size if kind == 'SCALAR' else len(array), 'type': kind,
                              **({'min': array.min(0).tolist(), 'max': array.max(0).tolist()} if ends else {})})
            data += array.tobytes() + b'\0' * (-array.nbytes % 4)
            return len(accessors) - 1
        laid = {'POSITION': add(points, 'VEC3', 5126, 34962, True), 'NORMAL': add(normals, 'VEC3', 5126, 34962), 'COLOR_0': add(colours, 'VEC4', 5126, 34962),
                'JOINTS_0': add(joints, 'VEC4', 5121, 34962), 'WEIGHTS_0': add(weights, 'VEC4', 5126, 34962)}
        faces = add(index.reshape(-1), 'SCALAR', 5125, 34963)
        bind = add(np.array(binds).astype('<f4').reshape(-1, 16), 'MAT4', 5126)
        out = {'asset': {'version': '2.0', 'generator': 'Tools/build_dolls.py'}, 'scene': 0, 'scenes': [{'name': self.name, 'nodes': [0, len(nodes) - 1]}], 'nodes': nodes,
               'materials': [{'name': 'Doll', 'pbrMetallicRoughness': {'metallicFactor': 0, 'roughnessFactor': 0.7}}],
               'meshes': [{'name': 'Doll', 'primitives': [{'attributes': laid, 'indices': faces, 'material': 0}]}],
               'skins': [{'name': 'Doll', 'joints': list(range(len(order))), 'inverseBindMatrices': bind}],
               'accessors': accessors, 'bufferViews': views, 'buffers': [{'byteLength': len(data)}]}
        text = json.dumps(out, separators=(',', ':')).encode()
        text += b' ' * (-len(text) % 4)
        (here / f'Art/Trials/{self.name}.glb').write_bytes(struct.pack('<4sII', b'glTF', 2, 28 + len(text) + len(data)) + struct.pack('<I4s', len(text), b'JSON') + text + struct.pack('<I4s', len(data), b'BIN\0') + data)
        print('DOLL', self.name, len(points), 'points', index.size // 3, 'triangles', points.min(0).round(2), points.max(0).round(2), flush=True)


def unit_all(a): return a / far(a)[:, None]


UP, AHEAD, LEFT = vec(0, 1, 0), vec(0, 0, 1), vec(1, 0, 0)
DOWN, BACK = -UP, -AHEAD
GAP = 0.0025

# ---------- the bodies ----------


def man(name):
    """The bones all of them share who have a trunk like a man, as in TrialBodies.Human."""
    d = Doll(name)
    d.bone('pelvis', '', 0, 0.96, 0)
    trunk_bones(d)
    legs(d, 0.115, -0.02, 0.44, 0.42)
    return d


def trunk_bones(d, on='pelvis', first=(0, 0.1, 0)):
    d.bone('spine_01', on, *first)
    d.bone('spine_02', 'spine_01', 0, 0.12, 0)
    d.bone('spine_03', 'spine_02', 0, 0.13, 0)
    d.bone('neck_01', 'spine_03', 0, 0.2, 0)
    d.bone('Head', 'neck_01', 0, 0.075, 0.015)
    arms(d, 'spine_03', 0.04, 0.13, 0.185, 0.01, 0.29, 0.27)


def arms(d, on, cx, cy, x, y, upper, fore, pre='', z=0.0, hand=1.0):
    d.bone(pre + 'clavicle_*', on, cx, cy, z)
    d.bone(pre + 'upperarm_*', pre + 'clavicle_*', x, y, 0)
    d.bone(pre + 'lowerarm_*', pre + 'upperarm_*', 0, -upper, 0)
    d.bone(pre + 'hand_*', pre + 'lowerarm_*', 0, -fore, 0)
    if pre: return
    d.bone('index_01_*', 'hand_*', 0, -0.09 * hand, 0.035 * hand)
    d.bone('middle_01_*', 'hand_*', 0, -0.095 * hand, 0)
    d.bone('pinky_01_*', 'hand_*', 0, -0.09 * hand, -0.035 * hand)


def legs(d, x, y, thigh, calf, foot=0.14):
    d.bone('thigh_*', 'pelvis', x, y, 0)
    d.bone('calf_*', 'thigh_*', 0, -thigh, 0)
    d.bone('foot_*', 'calf_*', 0, -calf, 0)
    d.bone('ball_*', 'foot_*', 0, -0.06, foot)


MAN = dict(shoulder=1.05, upperarm=1.12, forearm=1.15, hand=1.08, thigh=1.12, calf=1.12, foot=1.08)


def human():
    d = man('TrialHuman')
    d.human((1.03, 1.0), (1.05, 1.02), MAN, 0.88)
    return d


def giant():
    """A mountain: short legs, a chest like a barrel, arms down to the knees and a small head."""
    d = Doll('TrialGiant')
    d.bone('pelvis', '', 0, 0.84, 0)
    d.bone('spine_01', 'pelvis', 0, 0.11, 0)
    d.bone('spine_02', 'spine_01', 0, 0.15, 0)
    d.bone('spine_03', 'spine_02', 0, 0.15, 0)
    d.bone('neck_01', 'spine_03', 0, 0.26, 0.05)
    d.bone('Head', 'neck_01', 0, 0.055, 0.035)
    arms(d, 'spine_03', 0.06, 0.17, 0.30, 0.01, 0.37, 0.36, hand=1.7)
    legs(d, 0.165, -0.03, 0.36, 0.36, 0.17)
    d.human((1.72, 1.95), (1.8, 2.1), dict(shoulder=1.68, upperarm=1.7, forearm=2.0, hand=1.85, thigh=1.85, calf=1.85, foot=1.9), 0.78, 1.22)
    return d


def tail(d, at, long, thick, down=0.0):
    """Three pieces and a point."""
    d.bone('tail_1', 'pelvis', *at)
    d.bone('tail_2', 'tail_1', 0, -down, -long)
    d.bone('tail_3', 'tail_2', 0, -down, -long)
    ends = [d['tail_1'], d['tail_2'], d['tail_3'], d['tail_3'] + vec(0, -down, -long * 1.15)]
    r = np.array([1, 0.78, 0.58, 0.05]) * thick
    for i in range(3):
        d.tube(f'tail_{i + 1}', ends[i], ends[i + 1], [(0, r[i], r[i], r[i]), (0.3, r[i] * 1.08, r[i] * 1.08, r[i] * 1.08), (0.8, *[r[i] * 0.84] * 3), (1, *[r[i] * (0.8 if i < 2 else 0.3)] * 3)], r[i] * 0.97, r[i + 1] * 0.97, UP, LEFT, 0.0035)


def horns(d, bone, points, radii):
    """One on each side of a bone in the middle."""
    d.horn(bone, points, radii)
    _, p, n, f, c = d.pieces[-1]
    d.pieces.append((bone, p * [-1, 1, 1], n * [-1, 1, 1], f[:, ::-1], c))


def gargoyle():
    """Hunched, long in the arms, claws on its toes, and wings that can carry it."""
    d = Doll('TrialWinged')
    d.bone('pelvis', '', 0, 0.9, 0)
    d.bone('spine_01', 'pelvis', 0, 0.1, 0)
    d.bone('spine_02', 'spine_01', 0, 0.13, 0)
    d.bone('spine_03', 'spine_02', 0, 0.13, 0)
    d.bone('neck_01', 'spine_03', 0, 0.22, 0.02)
    d.bone('Head', 'neck_01', 0, 0.075, 0.025)
    arms(d, 'spine_03', 0.05, 0.15, 0.225, 0.01, 0.33, 0.32, hand=1.3)
    legs(d, 0.13, -0.02, 0.41, 0.39, 0.16)
    d.bone('wing_*_1', 'spine_03', 0.09, 0.13, -0.15)
    d.bone('wing_*_2', 'wing_*_1', 0.55, 0.3, 0)
    d.bone('wing_*_3', 'wing_*_2', 0.75, 0, 0)
    d.human((1.3, 1.3), (1.15, 1.1), dict(shoulder=1.3, upperarm=1.3, forearm=1.45, hand=1.4, thigh=1.35, calf=1.3, foot=1.35), 0.86)
    tail(d, (0, 0.0, -0.13), 0.24, 0.05, 0.04)
    H = d['Head']
    horns(d, 'Head', [H + vec(0.045, 0.165, 0.0), H + vec(0.10, 0.24, -0.02), H + vec(0.14, 0.24, -0.14), H + vec(0.10, 0.33, -0.22)], [0.024, 0.021, 0.014, 0.004])
    f, b = d['foot_l'], d['ball_l']
    for x in (-0.035, 0.005, 0.045): d.horn('ball_l', [b + vec(x, 0.012, 0.06), b + vec(x * 1.15, 0.02, 0.105), b + vec(x * 1.25, -b[1] + 0.006, 0.15)], [0.017, 0.014, 0.003], 0.0025)
    a, e, k = d['wing_l_1'], d['wing_l_2'], d['wing_l_3']
    out = unit(e - a)
    d.globe('wing_l_1', a, 0.05); d.globe('wing_l_2', e, 0.042); d.globe('wing_l_3', k, 0.034)
    back = lambda z: vec(0, 0, -z)
    d.sheet('wing_l_1', [a + out * 0.06 + back(0.02), e - out * 0.055, e - out * 0.03 + back(0.80), a + out * 0.03 + back(0.42)], [(a + out * 0.07, e - out * 0.062, 0.038, 0.032), (e - out * 0.05 + back(0.02), e - out * 0.03 + back(0.79), 0.02, 0.008)])
    d.sheet('wing_l_2', [e + LEFT * 0.045, k - LEFT * 0.04, k - LEFT * 0.012 + back(0.86), e + LEFT * 0.0 + back(0.81)], [(e + LEFT * 0.058, k - LEFT * 0.05, 0.031, 0.025), (k - LEFT * 0.03 + back(0.02), k - LEFT * 0.012 + back(0.85), 0.018, 0.007)])
    tip = k + vec(0.78, 0, -0.16)
    d.sheet('wing_l_3', [k + LEFT * 0.035, tip, k + vec(0.42, 0, -0.66), k + vec(0.012, 0, -0.87)], [(k + LEFT * 0.046, tip, 0.024, 0.007), (k + vec(0.05, 0, -0.03), k + vec(0.42, 0, -0.65), 0.015, 0.006)], bay=0.07)
    d.horn('wing_l_2', [e + vec(0, 0.03, 0.02), e + vec(-0.01, 0.1, 0.05), e + vec(-0.02, 0.13, 0.13)], [0.02, 0.014, 0.003], 0.0025)
    return d


def manyarmed():
    """Three chests on top of each other, and a pair of arms on each."""
    d = Doll('TrialArms')
    d.bone('pelvis', '', 0, 0.96, 0)
    d.bone('spine_01', 'pelvis', 0, 0.13, 0)
    d.bone('spine_02', 'spine_01', 0, 0.19, 0)
    d.bone('spine_03', 'spine_02', 0, 0.2, 0)
    d.bone('neck_01', 'spine_03', 0, 0.21, 0)
    d.bone('Head', 'neck_01', 0, 0.08, 0.015)
    arms(d, 'spine_03', 0.05, 0.145, 0.2, 0.01, 0.31, 0.3)
    arms(d, 'spine_02', 0.05, 0.135, 0.17, 0.0, 0.31, 0.3, 'mid_')
    arms(d, 'spine_01', 0.05, 0.125, 0.14, 0.0, 0.31, 0.3, 'low_')
    legs(d, 0.12, -0.02, 0.44, 0.42)
    d.human((1.12, 1.1), (1.05, 1.02), dict(MAN, hand=1.12), 0.88, stack=(('spine_01', 0.84), ('spine_02', 0.93), ('spine_03', 1.0)), arms=(('', 1.0), ('mid_', 0.93), ('low_', 0.86)))
    return d


def keeper():
    """A broad, heavy man who leads something on a chain."""
    d = Doll('TrialKeeper')
    d.bone('pelvis', '', 0, 0.94, 0)
    d.bone('spine_01', 'pelvis', 0, 0.1, 0)
    d.bone('spine_02', 'spine_01', 0, 0.13, 0)
    d.bone('spine_03', 'spine_02', 0, 0.13, 0)
    d.bone('neck_01', 'spine_03', 0, 0.21, 0.02)
    d.bone('Head', 'neck_01', 0, 0.065, 0.02)
    arms(d, 'spine_03', 0.05, 0.14, 0.215, 0.01, 0.3, 0.29, hand=1.2)
    legs(d, 0.13, -0.02, 0.43, 0.41, 0.15)
    d.human((1.24, 1.3), (1.32, 1.45), dict(shoulder=1.3, upperarm=1.38, forearm=1.5, hand=1.3, thigh=1.35, calf=1.35, foot=1.3), 0.86, 1.1)
    return d


def manylegged():
    """The trunk of a man on six legs that end in spikes."""
    d = Doll('TrialLegs')
    d.bone('pelvis', '', 0, 0.95, 0)
    d.bone('waist', 'pelvis', 0, 0.17, 0.42)
    trunk_bones(d, 'waist', (0, 0, 0))
    d.bone('tail_1', 'pelvis', 0, 0.05, -0.52)
    for leg, z, out, far in (('front', 0.36, 0.2, 0.2), ('mid', 0.01, 0.03, 0.03), ('hind', -0.35, -0.22, -0.22)):
        d.bone(f'{leg}_*_upper', 'pelvis', 0.2, -0.02, z)
        d.bone(f'{leg}_*_lower', f'{leg}_*_upper', 0.42, 0.32, out)
        d.bone(f'{leg}_*_foot', f'{leg}_*_lower', 0.32, -1.17, far)
    W, T = d['spine_01'], d['tail_1']
    hips = [d[f'{leg}_l_upper'] for leg in ('front', 'mid', 'hind')]
    def room(p, q):
        x, skin = np.abs(p[:, :1]) * [1, 0, 0] + p * [0, 1, 1], q
        for h in hips: q = socket(q, skin, ball(x, h, 0.098 + GAP), 0.008, 0.03)
        return q
    d.trunk('pelvis', (0, 0.96, -0.6), (0, 1.0, 0.6), [(0.02, 0.06, 0.06, 0.06), (0.08, 0.13, 0.11, 0.11), (0.22, 0.20, 0.14, 0.15), (0.42, 0.205, 0.145, 0.16), (0.6, 0.215, 0.15, 0.17), (0.8, 0.21, 0.155, 0.17), (1.0, 0.205, 0.15, 0.16), (1.12, 0.15, 0.10, 0.12), (1.18, 0.07, 0.05, 0.06)],
            [(W, 0.10), (T, 0.075)], more=room)
    d.globe('tail_1', T, 0.075)
    d.trunk('tail_1', T, T + vec(0, 0.10, -1), [(0.03, 0.10, 0.10, 0.09), (0.12, 0.19, 0.18, 0.17), (0.3, 0.25, 0.235, 0.22), (0.5, 0.235, 0.215, 0.2), (0.68, 0.15, 0.135, 0.13), (0.8, 0.05, 0.045, 0.045)], [(T, 0.075)])
    for leg in ('front', 'mid', 'hind'):
        a, b, c = (d[f'{leg}_l_{p}'] for p in ('upper', 'lower', 'foot'))
        d.tube(f'{leg}_l_upper', a, b, [(0, 0.085, 0.09, 0.09), (0.2, 0.09, 0.105, 0.10), (0.5, 0.075, 0.085, 0.08), (0.85, 0.058, 0.06, 0.06), (1, 0.058, 0.058, 0.058)], 0.098, 0.058, UP, unit(np.cross(b - a, UP)), 0.004, start=0.4, finish=0.4)
        outward = unit(vec(b[0] - a[0], 0, b[2] - a[2]))
        d.tube(f'{leg}_l_lower', b, c, [(0, 0.058, 0.058, 0.058), (0.12, 0.064, 0.075, 0.068), (0.35, 0.052, 0.062, 0.055), (0.75, 0.034, 0.036, 0.036), (1, 0.032, 0.032, 0.032)], 0.058, 0.032, outward, unit(np.cross(c - b, outward)), 0.0035, start=0.4, finish=0.5)
        d.globe(f'{leg}_l_foot', c, 0.032)
        way = unit(c - b)
        d.horn(f'{leg}_l_foot', [c + way * 0.03, c + vec(0.012, -0.05, 0), vec(c[0] + 0.018, 0.004, c[2])], [0.03, 0.024, 0.004], 0.0025)
    d.human((1.03, 1.0), (1.05, 1.02), MAN, 0.88, legs=False)
    return d


def hound(): return beast('TrialHound', False)


def mount(): return beast('TrialMount', False, 0.26)


def rider():
    d = man('TrialRider')
    d.human((1.0, 0.97), (0.98, 0.96), dict(shoulder=1.05, upperarm=1.05, forearm=1.1, hand=1.08, thigh=1.08, calf=1.05, foot=1.05), 0.88)
    return d


def serpent():
    """The trunk of a man on the body of a snake, twelve pieces long."""
    d = Doll('TrialSerpent')
    d.bone('pelvis', '', 0, 0.9, 0)
    d.bone('waist', 'pelvis', 0, 0, 0)
    trunk_bones(d, 'waist', (0, 0.08, 0))
    thick = [0.15, 0.165, 0.178, 0.18, 0.176, 0.168, 0.157, 0.144, 0.129, 0.112, 0.094, 0.074, 0.052, 0.008]
    places = [(0, 0.62, -0.05), (0, 0.33, -0.25), (0, thick[3], -0.62)] + [(0, thick[i], -0.62 - 0.45 * (i - 3)) for i in range(4, 14)]
    before = np.array([0, 0.9, 0.0])
    for i, at_ in enumerate(places[:12], 1):
        d.bone(f'tail_{i}', 'pelvis' if i == 1 else f'tail_{i - 1}', *(np.array(at_) - before))
        before = np.array(at_)
    ends = [np.array([0, 0.9, 0.0])] + [np.array(q, float) for q in places]
    for i in range(13):
        a, b, r, q = ends[i], ends[i + 1], thick[i], thick[i + 1]
        last = i == 12
        d.tube('pelvis' if i == 0 else f'tail_{i}', a, b, [(0, r, r, r), (0.25, (r * 3 + q) / 4 * 1.05, (r * 3 + q) / 4 * 1.05, (r * 3 + q) / 4), (0.7, (r + 3 * q) / 4 * 1.05, (r + 3 * q) / 4 * 1.05, (r + 3 * q) / 4), (1, q, q, q)] if not last
               else [(0, r, r, r), (0.3, r * 1.25, r * 1.1, r), (0.6, r * 0.8, r * 0.7, r * 0.7), (1, 0.006, 0.006, 0.006)], r * 0.96, q * 0.96 if not last else 0.004, UP if i > 1 else AHEAD, LEFT, 0.005 if i < 9 else 0.0035, start=0.35, finish=0.35)
    d.human((1.1, 1.08), (1.08, 1.06), MAN, 0.88, legs=False)
    return d


def knuckles():
    """Short hind legs, a trunk that leans ahead, and arms so long and heavy that it walks on its fists."""
    d = Doll('TrialKnuckles')
    d.bone('pelvis', '', 0, 0.74, -0.34)
    d.bone('spine_01', 'pelvis', 0, 0.10, 0.10)
    d.bone('spine_02', 'spine_01', 0, 0.12, 0.13)
    d.bone('spine_03', 'spine_02', 0, 0.11, 0.13)
    d.bone('neck_01', 'spine_03', 0, 0.17, 0.17)
    d.bone('Head', 'neck_01', 0, 0.035, 0.06)
    arms(d, 'spine_03', 0.07, 0.1, 0.30, -0.02, 0.46, 0.45, z=0.06, hand=2.0)
    legs(d, 0.16, -0.04, 0.32, 0.30, 0.15)
    d.human((1.8, 1.45), (1.9, 1.75), dict(shoulder=1.95, upperarm=1.85, forearm=2.4, hand=2.0, thigh=1.65, calf=1.6, foot=1.55), 0.88, 1.35)
    return d


def beast(name='TrialBeast', horned=True, high=0.0):
    """high: metres it stands higher on thinner legs with hooves, for somebody to ride on."""
    d = Doll(name)
    thin = 0.84 if high else 1.0
    d.bone('pelvis', '', 0, 1.25 + high, -0.6)
    d.bone('spine', 'pelvis', 0, 0.05, 0.6)
    d.bone('chest', 'spine', 0, 0, 0.6)
    d.bone('neck_1', 'chest', 0, 0.1, 0.3)
    if horned:
        d.bone('neck_2', 'neck_1', 0, 0.3, 0.32)
        d.bone('head', 'neck_2', 0, 0.25, 0.28)
    elif high:
        d.bone('neck_2', 'neck_1', 0, 0.40, 0.2)
        d.bone('head', 'neck_2', 0, 0.36, 0.13)
    else:
        d.bone('neck_2', 'neck_1', 0, 0.17, 0.22)
        d.bone('head', 'neck_2', 0, 0.12, 0.2)
    d.bone('jaw', 'head', 0, -0.1, 0.05)
    d.bone('tail_1', 'pelvis', 0, 0.05, -0.3)
    d.bone('tail_2', 'tail_1', 0, 0, -0.35)
    d.bone('tail_3', 'tail_2', 0, 0, -0.35)
    for leg, on, x, y, z in (('front', 'chest', 0.27, -0.1, 0.05), ('hind', 'pelvis', 0.24, -0.05, 0)):
        d.bone(f'{leg}_*_upper', on, x, y, z)
        d.bone(f'{leg}_*_lower', f'{leg}_*_upper', 0, -0.58 - high / 2, 0)
        d.bone(f'{leg}_*_foot', f'{leg}_*_lower', 0, -0.54 - high / 2, 0)
    fore, hind = d['front_l_upper'], d['hind_l_upper']
    room = lambda c, r, d_, p: socket(d_, d_, ball(np.abs(p[:, :1]) * [1, 0, 0] + p * [0, 1, 1], c, r), 0.012, 0.035)
    WAIST, RIBS, NECK = d['spine'], d['chest'], d['neck_1']
    # Along its back: loins, belly, chest, with a ball between each two.
    d.trunk('pelvis', (0, 1.25 + high, -1.0), (0, 1.27 + high, 0), [(0.0, 0.05, 0.07, 0.05), (0.06, 0.13, 0.16, 0.13), (0.2, 0.215, 0.235, 0.20), (0.4, 0.235, 0.255, 0.225), (0.62, 0.22, 0.25, 0.22), (0.8, 0.205, 0.235, 0.225), (0.93, 0.19, 0.21, 0.21)],
            [(WAIST, 0.205), (d['tail_1'], 0.075)], more=lambda p, q: room(hind, 0.135, q, p))
    d.globe('spine', WAIST, 0.205, 32)
    d.trunk('spine', (0, 1.29 + high, 0), (0, 1.30 + high, 0.6), [(0.06, 0.20, 0.215, 0.22), (0.16, 0.225, 0.24, 0.265), (0.3, 0.24, 0.25, 0.295), (0.44, 0.235, 0.25, 0.295), (0.53, 0.21, 0.235, 0.26)], [(WAIST, 0.205), (RIBS, 0.225)])
    d.globe('chest', RIBS, 0.225, 32)
    d.trunk('chest', (0, 1.28 + high, 0.6), (0, 1.33 + high, 1.1), [(-0.02, 0.225, 0.25, 0.27), (0.1, 0.265, 0.29, 0.32), (0.22, 0.27, 0.285, 0.33), (0.34, 0.235, 0.235, 0.30), (0.43, 0.17, 0.17, 0.22), (0.49, 0.09, 0.10, 0.12)],
            [(RIBS, 0.23), (NECK, 0.15)], more=lambda p, q: room(fore, 0.15, q, p))
    # Neck and head.
    d.tube('neck_1', NECK, d['neck_2'], [(0, 0.15, 0.15, 0.15), (0.35, 0.155, 0.17, 0.165), (0.7, 0.135, 0.15, 0.145), (1, 0.118, 0.125, 0.125)], 0.148, 0.118, UP + BACK, LEFT, 0.005)
    d.tube('neck_2', d['neck_2'], d['head'], [(0, 0.118, 0.125, 0.125), (0.4, 0.12, 0.13, 0.13), (1, 0.092, 0.10, 0.10)], 0.118, 0.085, UP + BACK, LEFT, 0.0045)
    H = d['head']
    d.globe('head', H, 0.085)
    def skull(p):
        q = p - H
        s = either(egg(q, vec(0, 0.055, 0.045), vec(0.115, 0.105, 0.145)), egg(q, vec(0, 0.0, 0.26), vec(0.07, 0.062, 0.165)), 0.09)
        if not horned: s = either(s, egg(q, vec(0, 0.01, 0.16), vec(0.125, 0.085, 0.17)), 0.07)
        s = either(s, pill(q, vec(0, 0.10, 0.12), vec(0, 0.045, 0.36), 0.026, 0.03), 0.05)
        for x in (1, -1): s = without(s, egg(q, vec(x * 0.095, 0.055, 0.155), vec(0.03, 0.026, 0.05)), 0.02)
        s = both(s, -0.045 - q[:, 1] + 0.06 * np.clip(0.1 - q[:, 2], 0, 1), 0.012)
        return without(s, ball(q, vec(0, 0, 0), 0.085 + 0.006), 0.008)
    d.carve('head', skull, H + vec(-0.16, -0.14, -0.15), H + vec(0.16, 0.2, 0.47), 0.0045, 0.12)
    d.take(lambda: inlay('head', skull, np.stack([np.zeros(60), H[1] + np.interp(np.linspace(0, 1, 60), [0, .3, 1], [0.12, 0.19, 0.075]), H[2] + np.linspace(-0.07, 0.4, 60)], 1), 0.004))
    if horned:
        d.horn('head', [H + vec(0.075, 0.12, 0.03), H + vec(0.21, 0.22, 0.05), H + vec(0.27, 0.10, 0.34), H + vec(0.10, 0.05, 0.62)], [0.042, 0.038, 0.029, 0.006])
        d.pieces.append(('head', d.pieces[-1][1] * [-1, 1, 1], d.pieces[-1][2] * [-1, 1, 1], d.pieces[-1][3][:, ::-1], WHITE))
    if high:
        horns(d, 'head', [H + vec(0.06, 0.13, 0.0), H + vec(0.09, 0.2, -0.01), H + vec(0.075, 0.27, 0.01)], [0.03, 0.028, 0.004])
        def saddle(p):
            x, z = p[:, 0], p[:, 2] - 0.3
            top = 1.555 + high - 2.6 * x**2 + 1.9 * np.maximum(np.abs(z) - 0.06, 0)**2
            return both(np.abs(p[:, 1] - top) - 0.026, (np.sqrt((x / 0.21)**2 + (z / 0.27)**2) - 1) * 0.2, 0.02)
        d.carve('spine', saddle, (-0.26, 1.35 + high, -0.02), (0.26, 1.75 + high, 0.62), 0.005, 0.12, GREY)
    elif not horned:
        # Teeth and ears instead, and around its neck what the chain hangs on.
        for x, z in ((0.05, 0.3), (0.062, 0.22)): horns(d, 'head', [H + vec(x, -0.03, z), H + vec(x * 1.05, -0.08, z + 0.006), H + vec(x, -0.125, z + 0.012)], [0.016, 0.012, 0.003])
        horns(d, 'head', [H + vec(0.075, 0.13, -0.01), H + vec(0.13, 0.2, -0.06), H + vec(0.12, 0.25, -0.19)], [0.034, 0.026, 0.004])
        A, B = d['neck_1'], d['neck_2']
        way = unit(B - A); c = A + (B - A) * 0.5
        def ring(p):
            q = p - c
            s = q @ way
            r = far(q - s[:, None] * way)
            band = both(np.abs(r - 0.182) - 0.02, np.abs(s) - 0.045, 0.012)
            eye = c + unit(np.cross(way, LEFT)) * -0.225 if (unit(np.cross(way, LEFT)) @ UP) < 0 else c + unit(np.cross(way, LEFT)) * 0.225
            k = p - eye
            hoop = np.sqrt((np.sqrt((k @ way)**2 + (k @ unit(eye - c))**2) - 0.045)**2 + k[:, 0]**2) - 0.013
            return either(band, hoop, 0.01)
        d.carve('neck_1', ring, c - 0.3, c + 0.3, 0.005, 0.12, GREY)
    K = d['jaw']
    d.carve('jaw', lambda p: without(both(either(egg(p, K + vec(0, 0.0, 0.18), vec(0.056, 0.034, 0.165)), pill(np.abs(p[:, :1]) * [1, 0, 0] + p * [0, 1, 1], K + vec(0.05, 0.045, -0.01), K + vec(0.03, 0.0, 0.14), 0.024, 0.026), 0.03), p[:, 1] - K[1] - 0.045, 0.008), ball(p, H, 0.092), 0.006),
            K + vec(-0.1, -0.07, -0.06), K + vec(0.1, 0.1, 0.38), 0.004, 0.12)
    # Tail.
    ends = [d['tail_1'], d['tail_2'], d['tail_3'], d['tail_3'] + vec(0, 0, -0.38)]
    for i, r in enumerate((0.072, 0.056, 0.042)):
        d.tube(f'tail_{i + 1}', ends[i], ends[i + 1], [(0, r, r, r), (0.3, r * 1.08, r * 1.08, r * 1.08), (0.8, r * 0.84, r * 0.84, r * 0.84), (1, r * (0.8 if i < 2 else 0.35), r * (0.8 if i < 2 else 0.35), r * (0.8 if i < 2 else 0.35))], r * 0.97, (0.056, 0.042, 0.004)[i] * 0.97, UP, LEFT, 0.0035)
    # Legs: thick where they carry, thin above the paw.
    slim = lambda table: [(row[0], *(v * thin for v in row[1:])) for row in table]
    for leg, r, bulge in (('front', 0.128, BACK), ('hind', 0.122, AHEAD)):
        a, b, c = d[f'{leg}_l_upper'], d[f'{leg}_l_lower'], d[f'{leg}_l_foot']
        d.tube(f'{leg}_l_upper', a, b, slim([(0, 0.115, 0.12, 0.12), (0.14, 0.135, 0.155, 0.15), (0.35, 0.13, 0.155, 0.14), (0.65, 0.098, 0.105, 0.10), (0.9, 0.082, 0.082, 0.084), (1, 0.08, 0.075, 0.08)]), r, 0.077 * thin, AHEAD, LEFT, 0.0045, start=0.45, finish=0.45)
        d.tube(f'{leg}_l_lower', b, c, slim([(0, 0.08, 0.075, 0.08), (0.18, 0.083, 0.086, 0.088), (0.45, 0.066, 0.068, 0.07), (0.75, 0.052, 0.052, 0.056), (1, 0.055, 0.055, 0.06)]), 0.077 * thin, 0.055 * thin, AHEAD, LEFT, 0.004, start=0.45, finish=0.5)
        d.globe(f'{leg}_l_foot', c, 0.055 * thin)
        if high: d.paw(f'{leg}_l_foot', c, 0.088, 0.12, 0.08, 0.125, 0.055 * thin, 1)
        else: d.paw(f'{leg}_l_foot', c, 0.115, 0.235, 0.115, 0.105, 0.055)
    return d


def inlay(bone, field, line, wide=0.0026):
    """A thin dark line let into a surface, to see which way it is turned."""
    line = np.array(line)
    def g(p, e=2e-4): return np.stack([field(p + d) - field(p - d) for d in np.eye(3) * e], 1) / (2 * e)
    for _ in range(20):
        s = g(line)
        line = line - np.clip(field(line) / np.maximum((s * s).sum(1), 0.1), -0.02, 0.02)[:, None] * s
    out = unit_all(g(line))
    along = unit_all(np.gradient(line, axis=0))
    side = np.cross(along, out)
    n, ring, points, normals, faces = len(line), 6, [], [], []
    taper = np.minimum(1, np.minimum(np.arange(n), np.arange(n)[::-1]) / 5)[:, None]
    for k in range(ring):
        a = np.pi * k / (ring - 1)
        points.append(line + side * np.cos(a) * wide * taper + out * (np.sin(a) * 0.0016 - 0.0002))
        normals.append(unit_all(out * 2 + side * np.cos(a) * 0.6 + out * np.sin(a) * 0.6))
    for k in range(ring - 1):
        for i in range(n - 1):
            a, b = k * n + i, (k + 1) * n + i
            faces += [(a, b, b + 1), (a, b + 1, a + 1)]
    pieces.append((bone, np.concatenate(points), np.concatenate(normals), np.array(faces), LINE))


for make in (human, giant, beast, gargoyle, manyarmed, manylegged, keeper, hound, mount, rider, serpent, knuckles):
    if wanted and make.__name__ not in wanted: continue
    make().save()
