"""Hangs a class on the skeleton of the hero, with all that swings on him, and writes the model and its materials.

python_embeded/python.exe Tools/classes/bind.py Tools/classes/greed.json Art/Classes/Greed

The figure is painted with its arms lowered; the hero stands at rest with his arms out. Each bone gets a move that brings its part of the figure
there. Bent as painted, the figure looks exactly as it was made: the places at rest are reckoned back from that.
Weights come from outlines and heights in the picture, see "bones" and "hang" in the plan. Columns and rows are those of the picture; whatever is
said of one side of him holds for the other one too.
"""
import json, os, sys
import numpy as np
from PIL import Image, ImageDraw
from scipy.sparse import coo_matrix, diags
from scipy.spatial import cKDTree
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from gltf import Glb, Writer

plan, target = json.load(open(sys.argv[1])), sys.argv[2]
home, unit, bones = plan['home'], plan['metres'], plan['bones']
root = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
hero = Glb(root + '/Art/Hero/Models/Hero.glb')
nodes, skin = hero.tree['nodes'], hero.tree['skins'][0]
names = [nodes[j]['name'] for j in skin['joints']]
rest = np.linalg.inv(hero.get(skin['inverseBindMatrices']).reshape(-1, 4, 4).transpose(0, 2, 1).astype(float))
at = lambda name: rest[names.index(name)][:3, 3]


def smooth(x, a, b):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def turn(a, b):
    """The shortest turn from one way to another."""
    a, b = a / np.linalg.norm(a), b / np.linalg.norm(b)
    v, c = np.cross(a, b), a @ b
    k = np.array([[0, -v[2], v[1]], [v[2], 0, -v[0]], [-v[1], v[0], 0]])
    return np.eye(3) + k + k @ k / (1 + c)


def stretch(way, by):
    way = way / np.linalg.norm(way)
    return np.eye(3) + (by - 1) * np.outer(way, way)


def move(linear, here, there):
    m = np.eye(4); m[:3, :3] = linear; m[:3, 3] = there - linear @ here
    return m


def turned(local):
    """As a quaternion."""
    m = local[:3, :3]
    return np.linalg.eigh(np.array([[m[0, 0] - m[1, 1] - m[2, 2], m[0, 1] + m[1, 0], m[0, 2] + m[2, 0], m[2, 1] - m[1, 2]], [0, m[1, 1] - m[0, 0] - m[2, 2], m[1, 2] + m[2, 1], m[0, 2] - m[2, 0]],
                                  [0, 0, m[2, 2] - m[0, 0] - m[1, 1], m[1, 0] - m[0, 1]], [0, 0, 0, np.trace(m)]]) / 3, UPLO='U')[1][:, -1].tolist()


def spot(col, row, z): return np.array([(col - plan['middle']) * unit, (plan['soles'] - row) * unit, z])


# ---------- where each bone brings its part ----------
trunk = bones['trunk']
k = trunk['tall']
T = move(np.diag([1, k, 1.]), np.array([0, (plan['soles'] - trunk['shoulder'][0]) * unit, trunk['shoulder'][1]]), np.array([0, *at('upperarm_l')[1:]]))
moves = {n: T for n in ('pelvis', 'spine_01', 'spine_02', 'spine_03', 'neck_01', 'Head', 'clavicle_l', 'clavicle_r')}
back = np.linalg.inv(T)
made = {}  # joints of the figure as painted
low = {m: dict(np.load(f'{home}/bau/{m}_low.npz')) for m in plan['meshes']}
for side, sign in (('_l', 1), ('_r', -1)):
    flip = np.array([sign, 1, 1])
    p = lambda name: np.array(spot(*bones[name])) * (-1, 1, 1) * flip  # given for the side on the left of the picture
    s, e, w = (back @ np.r_[at('upperarm' + side), 1])[:3], p('elbow'), p('wrist')
    h, n, a = (back @ np.r_[at('thigh' + side), 1])[:3], p('knee'), p('ankle')
    made[side] = dict(shoulder=s, elbow=e, wrist=w, hip=h, knee=n, ankle=a)
    for bone, a0, a1, end in (('upperarm', s, e, 'lowerarm'), ('lowerarm', e, w, 'hand'), ('thigh', h, n, 'calf'), ('calf', n, a, 'foot')):
        b0, b1 = at(bone + side), at(end + side)
        moves[bone + side] = move(turn(a1 - a0, b1 - b0) @ stretch(a1 - a0, np.linalg.norm(b1 - b0) / np.linalg.norm(a1 - a0)), a0, b0)
    # The boots: flat on the ground, the way his feet go.
    legs = low[bones['boots']]['place']; boot = legs[(legs[:, 0] * sign > 0) & (legs[:, 1] < a[1])]
    z0, z1 = np.quantile(boot[:, 2], (.02, .98)); front, heel = boot[boot[:, 2] > z1 - .06], boot[boot[:, 2] < z0 + .05]
    ahead = np.array([front[:, 0].mean() - heel[:, 0].mean(), front[:, 1].min() - heel[:, 1].min(), front[:, 2].mean() - heel[:, 2].mean()])
    want = (at('ball' + side) - at('foot' + side)) * (1, 0, 1)
    R = turn(ahead, want)
    sole = ((boot - a) @ R.T)[:, 1].min()
    moves['foot' + side] = moves['ball' + side] = move(R, a, np.array([at('foot' + side)[0], -sole, at('foot' + side)[2]]))
    print('foot', side, 'ankle over sole', round(-sole, 3), 'hero', at('foot' + side)[1].round(3), 'ahead', ahead.round(3))
    # The hand: palm to the front as painted, palm down at rest.
    fingers = {f: np.array([spot(c + bones['hand_shift'][0], r + bones['hand_shift'][1], z) for c, r, z in j]) * (-1, 1, 1) * flip for f, j in bones['fingers'].items()}
    made[side]['fingers'] = fingers
    frame = lambda way, palm: np.stack([way / np.linalg.norm(way), *(lambda t: (np.cross(t, way / np.linalg.norm(way)), t))(np.cross(way, palm) / np.linalg.norm(np.cross(way, palm)))], 1)
    mine = fingers['middle'][0] - w; his = at('middle_01' + side) - at('hand' + side)
    H = frame(his, np.array([0, -1., 0])) @ frame(mine, np.array([0, 0, 1.])).T
    moves['hand' + side] = move(H @ stretch(mine, np.linalg.norm(his) / np.linalg.norm(mine)), w, at('hand' + side))
    for f, j in fingers.items():
        for i in range(3):
            b0 = at(f'{f}_0{i + 1}{side}')
            next_ = f'{f}_0{i + 2}{side}' if i < 2 else next(n for n in names if n.startswith(f + '_04') and n.endswith(side))
            b1, way = at(next_), H @ (j[i + 1] - j[i])
            moves[f'{f}_0{i + 1}{side}'] = move(turn(way, b1 - b0) @ H @ stretch(j[i + 1] - j[i], np.linalg.norm(b1 - b0) / np.linalg.norm(j[i + 1] - j[i])), j[i], b0)


# ---------- weights ----------
def outline(points, col, row):
    im = Image.new('L', (2048, 3200)); ImageDraw.Draw(im).polygon([(x * 2, y * 2) for x, y in points], fill=1)
    return np.asarray(im)[(row * 2).astype(int).clip(0, 3199), (col * 2).astype(int).clip(0, 2047)] > 0


class Weights:
    def __init__(self, places): self.p, self.of = places, {}
    def lay(self, share, **what):
        """Takes this share from all that was there before and gives it to these."""
        for n in self.of: self.of[n] = self.of[n] * (1 - share)
        for n, w in what.items(): self.of[n] = self.of.get(n, 0) + share * w


def chain(value, joints, width):
    """Along a row of bones: the share of each, softly from one to the next. joints: where each but the first begins."""
    steps = [np.ones_like(value)] + [smooth(value, j - width, j + width) for j in joints] + [np.zeros_like(value)]
    return [steps[i] - steps[i + 1] if i < len(joints) else steps[i] for i in range(len(joints) + 1)]


def dress(p, w, of):
    col, row, x = p[:, 0] / unit + plan['middle'], plan['soles'] - p[:, 1] / unit, p[:, 0]
    y = (p @ T[:3, :3].T + T[:3, 3])[:, 1]
    spine = ('pelvis', 'spine_01', 'spine_02', 'spine_03')
    w.lay(1., **dict(zip(spine, chain(y, [at(b)[1] for b in spine[1:]], .05))))
    if of == 'head':
        up = smooth(-row, -bones['neck'][1], -bones['neck'][0])
        w.lay(smooth(-row, -bones['neck'][3], -bones['neck'][2]), neck_01=1.); w.lay(up, Head=1.)
        return
    if of == 'legs':
        for side, sign in (('_l', 1), ('_r', -1)):
            j = made[side]
            mine = smooth(x * sign, -.012, .012) * smooth(-p[:, 1], -j['hip'][1] - .03, -j['hip'][1] + .09)
            thigh, calf, foot = chain(-p[:, 1], [-j['knee'][1], -j['ankle'][1]], .055)
            ball = foot * smooth(p[:, 2], j['ankle'][2] + .1, j['ankle'][2] + .15)
            w.lay(mine, **{'thigh' + side: thigh, 'calf' + side: calf, 'foot' + side: foot - ball, 'ball' + side: ball})
        return
    # A coat: shoulders, then sleeves, outside of a line from the shoulder through the armpit.
    c = np.where(col < plan['middle'], col, 2 * plan['middle'] - col)
    line = bones['armpit']
    edge = np.interp(row, [r for _, r in line], [q for q, _ in line])
    soft = np.interp(row, [r for _, r in line], bones['armpit_soft'])
    arm = smooth(edge - c, -soft, soft)
    for side, sign in (('_l', 1), ('_r', -1)):
        j, mine = made[side], (x * sign > 0) * 1.
        w.lay(mine * smooth(x * sign, .05, .15) * smooth(y, 1.40, 1.56) * .8, **{'clavicle' + side: 1.})
        way = j['elbow'] - j['shoulder']; far = np.linalg.norm(way); way /= far
        way2 = j['wrist'] - j['elbow']; way2 /= np.linalg.norm(way2)
        along = (p - j['elbow']) @ ((way + way2) / np.linalg.norm(way + way2))
        fore = smooth(along, -.06, .06)
        w.lay(mine * arm, **{'upperarm' + side: 1 - fore, 'lowerarm' + side: fore})
    for plate in bones.get('stiff', ()):  # a plate that does not bend, with what lies under it
        w.lay(outline(plate['outline'], col, row) * 1., **plate['on'])


def hand(p, w, side):
    j, w_ = made[side], w
    lines = {'hand': [(j['wrist'], f[0]) for f in j['fingers'].values()]}
    for f, k in j['fingers'].items():
        for i in range(3): lines[f'{f}_0{i + 1}'] = [(k[i], k[i + 1])]
    off = []
    for group in lines.values():
        best = np.full(len(p), 9.)
        for a, b in group:
            t = np.clip(((p - a)[:, :2] @ (b - a)[:2]) / ((b - a)[:2] @ (b - a)[:2]), 0, 1)
            best = np.minimum(best, np.linalg.norm((p - a - t[:, None] * (b - a))[:, :2], axis=1))
        off.append(best)
    off = np.stack(off, 1); share = np.exp(-(off - off.min(1, keepdims=True)) / .0022); share /= share.sum(1, keepdims=True)
    w.lay(1., **{n + side: share[:, i] for i, n in enumerate(lines)})


# ---------- what hangs: threads of joints, and who belongs to them ----------
threads = {}
hang = plan.get('hang', {})
coat = low[hang['on']]['place'] if hang else None


def front(col, row, reach=.012):
    q = spot(col, row, 0)
    near = np.linalg.norm(coat[:, :2] - q[:2], axis=1) < reach
    return coat[near, 2].max() if near.any() else None


for what, rule in hang.items():
    if what == 'on': continue
    if 'ring' in rule:
        c, count = rule['ring'], rule['threads']
        angle = np.degrees(np.arctan2(coat[:, 0], -(coat[:, 2] - c)))
        far = np.hypot(coat[:, 0], coat[:, 2] - c)
        rows = rule['rows']; line = []
        for a in np.linspace(-rule['open'], rule['open'], count):
            radii = []
            for r in rows:
                near = (np.abs(angle - a) < 9) & (np.abs(coat[:, 1] - (plan['soles'] - r) * unit) < .03)
                radii.append(np.quantile(far[near], .9) - .008 if near.sum() > 3 else np.nan)
            radii = np.array(radii); ok = ~np.isnan(radii); radii = np.interp(range(len(rows)), np.where(ok)[0], radii[ok])
            t = np.radians(a)
            line.append([np.array([np.sin(t) * q, (plan['soles'] - r) * unit, c - np.cos(t) * q]) for q, r in zip(radii, rows)])
        threads[what] = np.array(line)
    else:
        threads[what] = np.array([[spot(c, r, (front(c, r) or z) - .012) for c, r, z in t] for t in rule['lines']])


def along(p, thread):
    """How far down a thread, counted in joints."""
    y = thread[:, 1]
    return np.interp(-p[:, 1], -y, np.arange(len(y)))


def swing(p, w):
    col, row = p[:, 0] / unit + plan['middle'], plan['soles'] - p[:, 1] / unit
    lies = cKDTree(coat[:, :2])
    ahead = np.array([coat[i, 2].max() for i in lies.query_ball_point(p[:, :2], .008, workers=6)])
    free = np.ones(len(p))
    for what, rule in list(hang.items())[::-1]:
        if what == 'on': continue
        line, n = threads[what], threads[what].shape[1] - 1
        if 'ring' in rule:
            within = outline(rule['within'], col, row) if 'within' in rule else 1.
            mine, value = free * within, (np.degrees(np.arctan2(p[:, 0], -(p[:, 2] - rule['ring']))) + rule['open']) / (2 * rule['open']) * (len(line) - 1)
            down = along(p, line[0])
        else:
            inside = np.zeros(len(p), bool)
            if 'mask' in rule: inside |= np.asarray(Image.open(f'{home}/bilder/{rule["mask"]}.png'))[row.astype(int).clip(0, 1535), col.astype(int).clip(0, 1023)] > 127
            if 'outline' in rule: inside |= outline(rule['outline'], col, row)
            mine = free * (inside & (ahead - p[:, 2] < rule['deep']))
            down_ = np.stack([along(p, t) for t in line], 1)
            xs = np.stack([np.interp(-p[:, 1], -t[:, 1], t[:, 0]) for t in line], 1)
            order = xs.mean(0).argsort(); assert (order == np.arange(len(order))).all()
            value = np.array([np.interp(q, s, np.arange(len(s))) if (np.diff(s) > 0).all() else 0. for q, s in zip(p[:, 0], xs)])
            down = np.where(value == 0, down_[:, 0], down_[np.arange(len(p)), np.round(value).astype(int)])
        value = value.clip(0, len(line) - 1); first = np.floor(value).astype(int).clip(0, max(len(line) - 2, 0)); second = np.minimum(first + 1, len(line) - 1); part = value - first
        begins = smooth(row, *rule['from']) * mine
        free = free * (1 - (mine > 0))
        given = {}
        for i in range(n):
            # Each piece is stiff in its middle and gives way at its joints.
            here = np.interp(down, [i - .5, i + .5], [0, 1]) if i else np.ones(len(p))
            here = here * (np.interp(down, [i + .5, i + 1.5], [1, 0]) if i < n - 1 else 1)
            for j in range(len(line)):
                given[f'hang_{what}_{j}_{i}'] = here * np.where(first == j, 1 - part, 0) + here * np.where((second == j) & (second != first), part, 0)
        w.lay(begins, **given)


# ---------- all of it ----------
pull = {n: np.linalg.inv(m) for n, m in moves.items()}
extra = {f'hang_{what}_{j}_{i}': (T @ np.r_[at_, 1])[:3] for what, line in threads.items() for j, t in enumerate(line) for i, at_ in enumerate(t)}
holds = {f'hold_{n}': (on, (moves[on] @ np.r_[spot(*where), 1])[:3]) for n, (on, *where) in plan.get('holds', {}).items()}
all_names = names + list(extra)
index = {n: i for i, n in enumerate(all_names)}
binds = np.concatenate([np.linalg.inv(rest), [np.linalg.inv(move(np.eye(3), np.zeros(3), e)) for e in extra.values()]]) if extra else np.linalg.inv(rest)
out, meshes, first_mesh, checks = Writer(), [], len(nodes), {}
for mesh, parts in plan['meshes'].items():
    seen = low[mesh]; p, faces = seen['place'], seen['vertex'].reshape(-1, 3)
    total = np.zeros((len(p), len(all_names)))
    trees = [cKDTree(np.load(f'{home}/bau/{n}_sheets.npz')['place'][::5]) for n in parts['of']]
    whose = np.argmin([t.query(p, workers=6)[0] for t in trees], 0)
    for i, name in enumerate(parts['of']):
        mine = whose == i; w = Weights(p[mine])
        if name.startswith('hand'): hand(p[mine], w, '_l' if name.endswith('2') else '_r')
        else:
            dress(p[mine], w, name)
            if name == hang.get('on', '').lower(): swing(p[mine], w)
        for n, share in w.of.items(): total[mine, index[n]] += share
    # Evened out over the mesh, so that nothing tears.
    e = np.concatenate([faces[:, [0, 1]], faces[:, [1, 2]], faces[:, [2, 0]]]); e = np.r_[e, e[:, ::-1]]
    link = coo_matrix((np.ones(len(e)), (e[:, 0], e[:, 1])), shape=(len(p),) * 2).tocsr(); link.data[:] = 1
    link = diags(1 / np.maximum(np.asarray(link.sum(1)).ravel(), 1)) @ link
    for _ in range(parts.get('even', 3)): total = total * .5 + (link @ total) * .5
    four = np.argsort(-total, 1)[:, :4]; share = np.take_along_axis(total, four, 1); share /= share.sum(1, keepdims=True)
    mix = np.zeros((len(p), 4, 4))
    for i in range(4):
        pulls = np.array([pull.get(n, pull['pelvis']) if n.startswith('hang') or n in pull else np.eye(4) for n in all_names])
        mix += share[:, i, None, None] * pulls[four[:, i]]
    there = np.einsum('nij,nj->ni', np.linalg.inv(mix), np.c_[p, np.ones(len(p))])[:, :3]
    corner = faces.ravel()
    n = np.einsum('nji,nj->ni', mix[corner, :3, :3], seen['normal'].reshape(-1, 3)); n /= np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-9)
    uv = seen['uv'].reshape(-1, 2)
    key = np.c_[corner, np.round(uv * 16384), np.round(n * 100)].astype(int)
    _, pick, same = np.unique(key, axis=0, return_index=True, return_inverse=True)
    c = corner[pick]
    weights = np.round(share[c] * 65535).astype(int); weights[:, 0] += 65535 - weights.sum(1)
    tri = same.reshape(-1, 3); tri = tri[(tri[:, 0] != tri[:, 1]) & (tri[:, 1] != tri[:, 2]) & (tri[:, 0] != tri[:, 2])]
    meshes.append(dict(name=mesh, primitives=[dict(attributes=dict(
        POSITION=out.add(there[c], 5126, 'VEC3', 34962, True), NORMAL=out.add(n[pick], 5126, 'VEC3', 34962), TEXCOORD_0=out.add(uv[pick], 5126, 'VEC2', 34962),
        JOINTS_0=out.add(four[c], 5123, 'VEC4', 34962), WEIGHTS_0=out.add(weights, 5123, 'VEC4', 34962)), indices=out.add(tri, 5125, 'SCALAR', 34963))]))
    for a in ('WEIGHTS_0',): out.accessors[meshes[-1]['primitives'][0]['attributes'][a]]['normalized'] = True
    checks[mesh] = dict(place=there, four=four, share=share)
    print(mesh, len(tri), 'triangles', len(pick), 'vertices, from', there.min(0).round(3), 'to', there.max(0).round(3))

# The skeleton as it is in the hero's own file, without his meshes.
kept = [i for i, n in enumerate(nodes) if 'mesh' not in n]
new = {old: i for i, old in enumerate(kept)}
tree = [dict({k: v for k, v in nodes[i].items() if k != 'children'}, **({'children': [new[c] for c in nodes[i]['children'] if c in new]} if any(c in new for c in nodes[i].get('children', ())) else {})) for i in kept]
joints = [new[j] for j in skin['joints']]
hips = joints[names.index('pelvis')]; from_hips = np.linalg.inv(rest[names.index('pelvis')])
for name, e in extra.items():
    *line, i = name.split('_'); i = int(i)
    above = hips if i == 0 else joints[index['_'.join(line) + f'_{i - 1}']]
    local = from_hips @ move(np.eye(3), np.zeros(3), e) if i == 0 else move(np.eye(3), np.zeros(3), e - extra['_'.join(line) + f'_{i - 1}'])
    tree[above].setdefault('children', []).append(len(tree)); joints.append(len(tree))
    tree.append(dict(name=name, translation=local[:3, 3].tolist(), rotation=turned(local)))
for name, (on, e) in holds.items():  # nobody's weight is on them, so they are no joints of the skin's own: only places
    above = joints[names.index(on)]; local = np.linalg.inv(rest[names.index(on)]) @ move(np.eye(3), np.zeros(3), e)
    tree[above].setdefault('children', []).append(len(tree)); joints.append(len(tree)); tree.append(dict(name=name, translation=local[:3, 3].tolist(), rotation=turned(local)))
binds = np.concatenate([binds] + [np.linalg.inv(move(np.eye(3), np.zeros(3), e))[None] for _, e in holds.values()])
top = next(i for i, n in enumerate(tree) if i == new[hero.tree['scenes'][0]['nodes'][0]])
for i, m in enumerate(meshes): tree[top].setdefault('children', []).append(len(tree)); tree.append(dict(name=f"{os.path.basename(target)}_{m['name']}", mesh=i, skin=0))  # not just "Head": the bone of that name would be renamed
os.makedirs(target, exist_ok=True); stem = os.path.basename(target)
out.save(f'{target}/{stem}.glb', scene=0, scenes=[dict(name='Scene', nodes=[top])], nodes=tree, meshes=meshes,
         skins=[dict(name=stem, joints=joints, inverseBindMatrices=out.add(binds.transpose(0, 2, 1).reshape(-1, 16), 5126, 'MAT4'))])
np.savez(f'{home}/bau/bound.npz', names=np.array(all_names), extra=np.array(list(extra.values())), **{f'{m}_{k}': v for m, c in checks.items() for k, v in c.items()})
for mesh in plan['meshes']:
    name = f'{stem}_{mesh}'
    with open(f'{target}/{name}.tres', 'w', newline='\n') as f:
        f.write('[gd_resource type="ORMMaterial3D" format=3]\n\n' + ''.join(f'[ext_resource type="Texture2D" path="res://Art/Classes/{stem}/{name}_{t}" id="{i}"]\n' for i, t in enumerate(('Color.jpg', 'ORM.png', 'Normal.jpg'), 1))
                + f'\n[resource]\nresource_name = "{name}"\nalbedo_texture = ExtResource("1")\norm_texture = ExtResource("2")\nnormal_enabled = true\nnormal_texture = ExtResource("3")\ntexture_filter = 5\n')
