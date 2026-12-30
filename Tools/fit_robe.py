"""Fits the robe of the Koloss to its arms and takes the round plates of bone off its elbows and knees. Run it after convert_models.py has written Koloss.glb
and convert_fiends.py has written Data/Bodies/Koloss.json, once only on each new model:
    python Tools/fit_robe.py path/to/oben_kutte.glb      (needs numpy, scipy and Pillow)

The robe was laid on as it was painted, leaning forward: the arms went past behind the sleeves, and pressing the cloth out of the flesh
crumpled and tore it. Here the painted robe is brought round the trunk and the arms first and then widened, softly, until the body stays
inside it, at rest as well as with bent, raised and swinging arms. Only the places, normals and weights of the robe change; its triangles,
its texture and the skeleton stay as they are. Axes as in glTF: x to its left, y up, z ahead."""
import json, struct, sys
import numpy as np
from PIL import Image
from scipy.sparse import coo_matrix, diags
from scipy.spatial import cKDTree

MODEL, MAP = 'Art/Koloss/Models/Koloss.glb', 'Data/Bodies/Koloss.json'
KIND = {5126: '<f4', 5125: '<u4', 5123: '<u2', 5121: 'u1'}
WIDE = dict(SCALAR=1, VEC2=2, VEC3=3, VEC4=4, MAT4=16)


class Glb:
    def __init__(self, path):
        raw = open(path, 'rb').read()
        n = struct.unpack('<I', raw[12:16])[0]
        self.tree, self.data = json.loads(raw[20:20 + n]), bytearray(raw[20 + n + 8:])

    def get(self, i):
        """A view into the file: what is written into it is saved."""
        a = self.tree['accessors'][i]
        v = self.tree['bufferViews'][a['bufferView']]
        assert not v.get('byteStride')
        return np.frombuffer(self.data, KIND[a['componentType']], a['count'] * WIDE[a['type']], v.get('byteOffset', 0) + a.get('byteOffset', 0)).reshape(a['count'], -1)

    def mesh(self, name=None):
        p = next(m for m in self.tree['meshes'] if name in (None, m.get('name')))['primitives'][0]
        return self.get(p['indices']).reshape(-1, 3).astype(int), {k: self.get(i) for k, i in p['attributes'].items()}, p['attributes']

    def save(self, path):
        text = json.dumps(self.tree, separators=(',', ':')).encode()
        text += b' ' * (-len(text) % 4)
        with open(path, 'wb') as f:
            f.write(struct.pack('<4sIIII', b'glTF', 2, 28 + len(text) + len(self.data), len(text), 0x4E4F534A) + text + struct.pack('<II', len(self.data), 0x004E4942) + self.data)


class Bones:
    def __init__(self, glb):
        skin, nodes = glb.tree['skins'][0], glb.tree['nodes']
        self.names, self.back = [nodes[j]['name'] for j in skin['joints']], glb.get(skin['inverseBindMatrices']).reshape(-1, 4, 4).transpose(0, 2, 1).astype(float)
        self.home = np.linalg.inv(self.back)
        up = {c: i for i, n in enumerate(nodes) for c in n.get('children', ())}
        self.line = []  # each bone with all it hangs from
        for j in skin['joints']:
            line = [j]
            while line[-1] in up: line.append(up[line[-1]])
            self.line.append({nodes[k]['name'] for k in line})

    def at(self, name): return self.home[self.names.index(name)][:3, 3]

    def turned(self, *turns):
        """What moves each bone from its rest. turns: bone, axis, degrees; the later ones around where the earlier ones have brought it."""
        now = self.home.copy()
        for name, axis, deg in turns:
            a, t = np.asarray(axis, float), np.radians(deg)
            k = np.array([[0, -a[2], a[1]], [a[2], 0, -a[0]], [-a[1], a[0], 0]])
            m = np.eye(4)
            m[:3, :3] += np.sin(t) * k + (1 - np.cos(t)) * k @ k
            p = now[self.names.index(name)][:3, 3].copy()
            m[:3, 3] = p - m[:3, :3] @ p
            for i, line in enumerate(self.line):
                if name in line: now[i] = m @ now[i]
        return now @ self.back


def smooth(x, a, b):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def normals(p, faces):
    n = np.zeros_like(p)
    for k in range(3): np.add.at(n, faces[:, k], np.cross(p[faces[:, 1]] - p[faces[:, 0]], p[faces[:, 2]] - p[faces[:, 0]]))
    return n / np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-12)


def spread(p, reach):
    """Averages over everything within reach."""
    pairs = cKDTree(p).query_pairs(reach * 2, output_type='ndarray')
    w = np.exp(-.5 * (np.linalg.norm(p[pairs[:, 0]] - p[pairs[:, 1]], axis=1) / reach) ** 2)
    m = coo_matrix((np.r_[w, w, np.ones(len(p))], (np.r_[pairs[:, 0], pairs[:, 1], np.arange(len(p))], np.r_[pairs[:, 1], pairs[:, 0], np.arange(len(p))]))).tocsr()
    return diags(1 / np.asarray(m.sum(1)).ravel()) @ m


def extent(at, low, high, stations, width):
    """Middle and half breadth of something at stations along it, evened out."""
    out = []
    for s in stations:
        near = np.abs(at - s) < width
        a, b = np.quantile(low[near], .01), np.quantile(high[near], .99)
        out.append(((a + b) / 2, (b - a) / 2))
    out = np.array(out)
    for _ in range(3): out = (np.r_[out[:1], out[:-1]] + 2 * out + np.r_[out[1:], out[-1:]]) / 4
    return out


def carry(at, p, stations, mine, wanted):
    """From one middle and half breadth to the other."""
    f = lambda table, k: np.interp(at, stations, table[:, k])
    return (p - f(mine, 0)) * f(wanted, 1) / f(mine, 1) + f(wanted, 0)


def fit(glb, source):
    bones = Bones(glb)
    faces, robe, where = glb.mesh('Robe')
    corners, painted, _ = Glb(source).mesh()
    assert np.array_equal(robe['TEXCOORD_0'][faces], painted['TEXCOORD_0'][corners]), 'not the robe this one was made from'
    # As dress_fiend.py laid it on: tilted by ten degrees, then stretched.
    p, t = painted['POSITION'].astype(float), np.radians(10)
    p = np.stack([p[:, 0], np.cos(t) * p[:, 1] - np.sin(t) * p[:, 2], np.sin(t) * p[:, 1] + np.cos(t) * p[:, 2]], 1)
    low, high = p.min(0), p.max(0)
    p = (p - (low + high) / 2) * np.array((1.42, .72, .56)) / (high - low) + (0, 1.24, -.093)

    body_faces, body, _ = glb.mesh('Body')
    skin = body['POSITION'].astype(float)
    side, arm_x, elbow = np.abs(p[:, 0]), np.abs(skin[:, 0]), bones.at('lowerarm_l')[0]

    # The trunk, height by height.
    ys = np.arange(.94, 1.56, .04)
    trunk, chest = side < .17, arm_x < .17
    def slab(v, on, axis, width=.03): return extent(v[on, 1], v[on, axis], v[on, axis], ys, width)
    mine, wanted = slab(p, trunk, 2), slab(skin, chest, 2)
    wanted[:, 1] += .038
    trunk_z = carry(p[:, 1], p[:, 2], ys, mine, wanted)
    # And how broad it is, below the arms.
    low_y = np.arange(.94, 1.25, .04)
    broad = lambda v, on: np.array([np.quantile(np.abs(v[on & (np.abs(v[:, 1] - y) < .03), 0]), .985) for y in low_y])
    ratio = np.maximum((broad(skin, arm_x < .4) + .035) / broad(p, side < .3), 1)
    ratio = np.convolve(np.pad(ratio, 1, 'edge'), (.25, .5, .25), 'valid')
    trunk_x = p[:, 0] * np.interp(p[:, 1], low_y, ratio)
    # The sleeves, from the shoulder on: round the arm, as wide as they were painted or wide enough.
    xs = np.arange(.24, .72, .04)
    sleeve, arm = side > .2, arm_x > .2
    out = np.stack([p[:, 0] * 1., p[:, 1], p[:, 2]], 1)
    arms = {}
    for axis in (1, 2):
        on = sleeve & (p[:, 1] > 1.22)
        a = extent(side[on], p[on, axis], p[on, axis], xs, .03)
        on = arm & (skin[:, 1] > 1.3)
        b = extent(arm_x[on], skin[on, axis], skin[on, axis], xs, .03)
        b[:, 1] = np.maximum(a[:, 1], b[:, 1] + .03)
        arms[axis] = carry(side, p[:, axis], xs, a, b)
    on = smooth(side, .20, .33) * smooth(p[:, 1], 1.14, 1.26)
    out[:, 0] = trunk_x * (1 - on) + p[:, 0] * on
    out[:, 1] = p[:, 1] * (1 - on) + arms[1] * on
    out[:, 2] = trunk_z * (1 - on) + arms[2] * on
    p = out

    # It moves like the flesh beneath it.
    count = len(bones.names)
    def table(joints, weights, n):
        w = np.zeros((n, count))
        for k in range(4): np.add.at(w, (np.arange(n), joints[:, k].astype(int)), weights[:, k])
        return w
    flesh = table(body['JOINTS_0'], body['WEIGHTS_0'], len(skin))
    may = np.array([n.startswith(('spine', 'pelvis', 'neck', 'clavicle', 'upperarm', 'lowerarm')) for n in bones.names])
    soft = spread(p, .022)
    def weigh():
        ok = (flesh * may).sum(1) > .5
        far, who = cKDTree(skin[ok]).query(p, 8)
        near = 1 / (far + .02)
        w = np.einsum('ij,ijk->ik', near, flesh[ok][who]) * may
        for _ in range(2): w = soft @ w
        w = np.where(w < np.sort(w, 1)[:, -4][:, None], 0, w)
        w[w < .004 * w.sum(1, keepdims=True)] = 0
        return w / w.sum(1, keepdims=True)

    # What has to stay inside: the body, and over the forearms the bracers with it.
    solid, solid_n, solid_w = [skin, skin[body_faces].mean(1)], [body['NORMAL'].astype(float)], [flesh, flesh[body_faces].mean(1)]
    solid_n.append(solid_n[0][body_faces].mean(1))
    for name in ('BracerL', 'BracerR'):
        _, b, _ = glb.mesh(name)
        q, n = b['POSITION'].astype(float), b['NORMAL'].astype(float)
        axis = q.mean(0)
        away = (q - axis) * (0, 1, 1)
        outer = (away * n).sum(1) > .5 * np.linalg.norm(away, axis=1)
        solid.append(q[outer]); solid_n.append(n[outer]); solid_w.append(table(b['JOINTS_0'], b['WEIGHTS_0'], len(q))[outer])
    solid, solid_n, solid_w = np.concatenate(solid), np.concatenate(solid_n), np.concatenate(solid_w)

    both = lambda *turns: bones.turned(*[(n + s, (a[0], a[1] * m, a[2] * m), d) for s, m in (('_l', 1), ('_r', -1)) for n, a, d in turns])
    ahead, up, across = (0, 0, 1), (0, 1, 0), (1, 0, 0)
    poses = [(both(), .020)] + [(both(*t), .006) for t in (
        [('upperarm', ahead, -60), ('lowerarm', up, -70)], [('upperarm', ahead, -20), ('lowerarm', up, -110)], [('upperarm', ahead, 50), ('lowerarm', up, -60)],
        [('upperarm', up, -80), ('lowerarm', up, -30)], [('upperarm', up, 35)], [('upperarm', ahead, -75)], [('upperarm', ahead, -50), ('upperarm', across, -60), ('lowerarm', across, -80)])]
    posed = []
    for move, gap in poses:
        m = np.einsum('ij,jkl->ikl', solid_w, move)
        q = np.einsum('ikl,il->ik', m[:, :3, :3], solid) + m[:, :3, 3]
        n = np.einsum('ikl,il->ik', m[:, :3, :3], solid_n)
        posed.append((move, gap, cKDTree(q), q, n / np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-9)))
    wide = spread(p, .03)
    for turn in range(30):
        if turn % 6 == 0: w = weigh()
        push, most = np.zeros_like(p), np.zeros(len(p))
        for move, gap, tree, q, n in posed:
            m = np.einsum('ij,jkl->ikl', w, move)
            now = np.einsum('ikl,il->ik', m[:, :3, :3], p) + m[:, :3, 3]
            _, who = tree.query(now, 10)
            # In the crook of the arm the cloth lies against another part of it: that may squeeze it, but not push it away.
            own = np.exp(-(np.linalg.norm(solid[who] - p[:, None], axis=2) / .06) ** 2) + 1e-9
            own *= np.linalg.norm(solid[who] - p[:, None], axis=2) < .11
            sure = own.sum(1)
            own /= np.maximum(sure, 1e-9)[:, None]
            need = gap - (((now[:, None] - q[who]) * n[who]).sum(-1) * own).sum(1)
            need = np.where((need > .1) | (sure < .02), 0, np.maximum(need, 0))
            back = np.einsum('ikl,ik->il', np.linalg.inv(m[:, :3, :3]).transpose(0, 2, 1), (n[who] * own[..., None]).sum(1))
            back /= np.maximum(np.linalg.norm(back, axis=1, keepdims=True), 1e-9)
            more = need > most
            push[more], most[more] = (back * need[:, None])[more], need[more]
        print(turn, 'inside', int((most > .012).sum()), 'deepest %.3f' % most.max())
        push = np.clip(wide @ push * 1.5, -.02, .02)
        p = p + push

    order = np.empty(len(robe['POSITION']), int)
    order[faces.ravel()] = corners.ravel()
    n = normals(p, corners)
    robe['POSITION'][:], robe['NORMAL'][:] = p[order], n[order]
    robe['TEXCOORD_1'][:] = robe['POSITION'][:, :2]
    robe['TEXCOORD_2'][:] = np.stack([robe['POSITION'][:, 2], robe['NORMAL'][:, 0]], 1)
    robe['TEXCOORD_3'][:] = robe['NORMAL'][:, 1:]
    best = np.argsort(-w, 1)[:, :4][order]
    share = np.take_along_axis(w[order], best, 1)
    robe['JOINTS_0'][:] = np.where(share > 0, best, 0)
    robe['WEIGHTS_0'][:] = share / share.sum(1, keepdims=True)
    a = glb.tree['accessors'][where['POSITION']]
    a['min'], a['max'] = ([float(x) for x in f(robe['POSITION'], axis=0)] for f in (np.min, np.max))
    return robe['POSITION'][faces].astype(float)


def ease(glb, name):
    """The front rim of the pauldrons lay in the cloth: a little larger and further ahead they go over it."""
    faces, m, where = glb.mesh(name)
    p = m['POSITION']
    middle = (p.min(0) + p.max(0)) / 2
    p[:] = (p - middle) * 1.1 + middle + (.01 * np.sign(middle[0]), .005, .048)
    a = glb.tree['accessors'][where['POSITION']]
    a['min'], a['max'] = ([float(x) for x in f(p, axis=0)] for f in (np.min, np.max))
    return p[faces].astype(float)


def covers(name, tri):
    """Tells the map of the body again which spots a part lies over."""
    data = json.load(open(MAP))
    bit = 1 << data['coverings'].index(name)
    a, e, f = tri[:, 0], tri[:, 1] - tri[:, 0], tri[:, 2] - tri[:, 0]
    before = after = 0
    for s in data['skin']:
        n = np.array(s[6:9])
        o = np.array(s[3:6]) + n * .3
        h = np.cross(-n, f)
        d = (e * h).sum(1)
        d = np.where(np.abs(d) < 1e-12, 1e-12, d)
        u = ((o - a) * h).sum(1) / d
        q = np.cross(o - a, e)
        v, t = (q @ -n) / d, (f * q).sum(1) / d
        on = bool(((u >= 0) & (v >= 0) & (u + v <= 1) & (t > 0) & (t < .31)).any())
        before, after = before + bool(s[10] & bit), after + on
        s[10] = s[10] & ~bit | bit * on
    json.dump(data, open(MAP, 'w', newline='\n'), separators=(',', ':'))
    print(name, 'covered spots', before, '->', after)


def bare_joints(model, mesh, picture):
    """Skin where round plates of bone lay on elbows and knees: they looked like white spots."""
    glb = Glb(model)
    faces, m, _ = glb.mesh(mesh)
    sheet = np.array(Image.open(picture))
    size, p, uv = len(sheet), m['POSITION'].astype(float), m['TEXCOORD_0'].astype(float)
    bones, on = Bones(glb), np.zeros(sheet.shape[:2], bool)
    for name, away in (('lowerarm_l', (0, .05, -.16)), ('lowerarm_r', (0, .05, -.16)), ('calf_l', (0, .02, .3)), ('calf_r', (0, .02, .3))):
        if name not in bones.names: continue
        spot = bones.at(name) + away
        spot = p[np.argmin(np.linalg.norm(p - spot, axis=1))]
        for f in faces[np.linalg.norm(p[faces] - spot, axis=2).min(1) < .062]:
            q = uv[f] * size - .5
            x0, y0 = np.floor(q.min(0)).astype(int) - 1
            x1, y1 = np.ceil(q.max(0)).astype(int) + 2
            x, y = np.meshgrid(np.arange(x0, x1), np.arange(y0, y1))
            b, c = np.linalg.solve(np.stack([q[1] - q[0], q[2] - q[0]], 1), np.stack([x.ravel() - q[0, 0], y.ravel() - q[0, 1]]))
            at = p[f[0]] + b[:, None] * (p[f[1]] - p[f[0]]) + c[:, None] * (p[f[2]] - p[f[0]])
            ok = (np.minimum(np.minimum(b, c), 1 - b - c) > -.35) & (np.linalg.norm(at - spot, axis=1) < .062)
            on[np.clip(y.ravel()[ok], 0, size - 1), np.clip(x.ravel()[ok], 0, size - 1)] = True
    print(picture, 'bone taken off', int((on & (sheet[..., 1] > 127)).sum()), 'texels')
    sheet[on] = (255, 0, 0, 0)
    Image.fromarray(sheet).save(picture)


if __name__ == '__main__':
    glb = Glb(MODEL)
    moved = dict(Robe=fit(glb, sys.argv[1]), PauldronL=ease(glb, 'PauldronL'), PauldronR=ease(glb, 'PauldronR'))
    glb.save(MODEL)
    for name, tri in moved.items(): covers(name, tri)
    bare_joints(MODEL, 'Body', 'Art/Koloss/Textures/Body_Zones.png')
    bare_joints('Art/Growths/Models/ArmL.glb', 'ArmL', 'Art/Growths/Textures/Arm_Zones.png')
