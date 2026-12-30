"""Lays the picture onto the baked mesh, wherever it was seen from the front, and writes the textures.

python_embeded/python.exe Tools/classes/dress.py Tools/classes/greed.json Coat Art/Classes/Greed

The generator smears fine patterns; the picture has them sharp. Its colours are first brought to those of the picture, so that sides and back go with the front."""
import json, os, sys
import numpy as np
from PIL import Image
from scipy.ndimage import binary_erosion, distance_transform_edt, gaussian_filter, map_coordinates
from scipy.spatial import cKDTree
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from camera import see

plan, wanted, target = json.load(open(sys.argv[1])), sys.argv[2], sys.argv[3]
home, mesh = plan['home'], plan['meshes'][wanted]
maps = np.load(f'{home}/bau/{wanted}_maps.npz')
there, hit = maps['island'], maps['there']
# Where the fine model was missed, or something else was hit, the colour round about goes on.
over = distance_transform_edt(~hit, return_distances=False, return_indices=True)
place, turned, made = maps['ownPosition'][there].astype(float), maps['ownNormal'][there].astype(float), maps['colour'][over[0], over[1]][there].astype(float)
made = np.where(made <= .0031308, made * 12.92, 1.055 * np.maximum(made, 1e-6) ** (1 / 2.4) - .055)  # as pictures keep it
r = np.random.default_rng(0)


def smooth(x, a, b):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


parts = {}
for name in mesh['of']:
    seen = dict(np.load(f'{home}/bau/{name}.npz'))
    parts[name] = seen
light = np.load(f'{home}/bau/{wanted}_low.npz')
trees = [cKDTree((s['local'][np.unique(s['faces'])[::9]] * s['size'] + s['start']) * ((-1, 1, 1) if s['mirror'] else (1, 1, 1))) for s in parts.values()]
nearest = lambda p: np.argmin([t.query(p, workers=6)[0] for t in trees], 0)
whose = nearest(place) if len(parts) > 1 else np.zeros(len(place), int)

out = made.copy()
for i, (name, seen) in enumerate(parts.items()):
    part = name.rstrip('2')
    source = f'{home}/teile/{part}_{plan["parts"][part]["seed"]}.json'
    eye, shot = json.load(open(source)), json.load(open(f'{home}/bilder/parts.json'))[part]
    picture = np.asarray(Image.open(f'{home}/bilder/{part}.png').convert('RGB')).astype(float) / 255
    solid = np.abs(picture - np.median(picture[:40, :40], (0, 1))).max(-1) > .06
    edge = distance_transform_edt(solid)
    mine = whose == i
    flip = np.array((-1, 1, 1) if seen['mirror'] else (1, 1, 1))
    local, normal = (place[mine] * flip - seen['start']) / seen['size'], turned[mine] * flip
    # How near the nearest surface is, for each spot of the picture.
    v, t = (light['place'] * flip - seen['start']) / seen['size'], light['vertex'].reshape(-1, 3)
    if len(parts) > 1: t = t[nearest(light['place'][t].mean(1)) == i]
    area = np.linalg.norm(np.cross(v[t[:, 1]] - v[t[:, 0]], v[t[:, 2]] - v[t[:, 0]]), axis=1)
    pick, b = r.choice(len(t), 4000000, p=area / area.sum()), r.dirichlet((1, 1, 1), 4000000)
    q = 2
    x, y, deep = see(eye, np.einsum('ij,ijk->ik', b, v[t[pick]]))
    h, w = picture.shape[0] // q + 1, picture.shape[1] // q + 1
    spot = np.clip((y / q).astype(int), 0, h - 1) * w + np.clip((x / q).astype(int), 0, w - 1)
    order = np.lexsort((deep, spot)); first = np.unique(spot[order], return_index=True)
    near = np.full(h * w, 9.); near[first[0]] = deep[order][first[1]]
    x, y, deep = see(eye, local)
    spot = np.clip((y / q).astype(int), 0, h - 1) * w + np.clip((x / q).astype(int), 0, w - 1)
    free = deep - near[spot] < .007 / seen['size']
    d = .5 / np.tan(np.radians(eye['wide']) / 2)
    way = np.array((0, 0, d)) - local; way /= np.linalg.norm(way, axis=1, keepdims=True)
    face = (way * normal).sum(1)
    share = free * smooth(face, .28, .55) * smooth(map_coordinates(edge, (y, x), order=1, mode='nearest'), 1.5, 5 * eye['size'] / 2400 + 2)
    fresh = np.stack([map_coordinates(picture[..., c], (y, x), order=2, mode='nearest') for c in range(3)], 1).clip(0, 1)
    sure = share > .95
    a = np.c_[made[mine], np.ones(mine.sum())]
    keep = np.random.default_rng(1).choice(np.where(sure)[0], min(200000, sure.sum()))
    # Towards what the picture has, but no further than the numbers bear out.
    pull = np.linalg.solve(a[keep].T @ a[keep] + np.eye(4) * len(keep) * .002, a[keep].T @ fresh[keep] + np.r_[np.eye(3), np.zeros((1, 3))] * len(keep) * .002)
    base = (a @ pull).clip(.01, 1)
    print(name, 'from the picture', round(share.mean(), 3), 'made', made[mine][keep].mean(0).round(3), 'picture', fresh[keep].mean(0).round(3))
    for left, top, right, bottom in plan['parts'][part].get('mend', ()):  # pale ends that the generator took for the background
        here = (x / shot['times'] + shot['box'][0] > left) & (x / shot['times'] + shot['box'][0] < right) & (y / shot['times'] + shot['box'][1] > top) & (y / shot['times'] + shot['box'][1] < bottom) & (place[mine][:, 2] > .06)
        good = here & sure & (fresh[:, 0] - fresh[:, 2] > .15)
        pale = smooth(base[:, 0] - base[:, 2], .16, .05) * here * smooth(base[:, 0], .2, .3)
        base = base * (1 - pale[:, None]) + fresh[good].mean(0) * .85 * pale[:, None]
    out[mine] = base * (1 - share[:, None]) + fresh * share[:, None]

# Round about each island the colour goes on, so that no seam shows from afar.
at = distance_transform_edt(~there, return_distances=False, return_indices=True)
def full(values):
    m = np.zeros(there.shape + values.shape[1:]); m[there] = values
    return m[at[0], at[1]]


os.makedirs(target, exist_ok=True)
stem = f'{target}/{os.path.basename(target)}_{wanted}'
save = lambda a, end, **k: Image.fromarray((a.clip(0, 1) * 255 + .5).astype('uint8')).save(stem + end, **k)
save(full(out), '_Color.jpg', quality=94, subsampling=0)
rough = maps['rough'][over[0], over[1]][there]
save(full(np.c_[np.ones(len(rough)), rough[:, 0].clip(.35, 1), rough[:, 1]]), '_ORM.png')
bump = maps['tangent'][over[0], over[1]][there].astype(float)
bump = full(bump)
save(bump, '_Normal.jpg', quality=95, subsampling=0)
