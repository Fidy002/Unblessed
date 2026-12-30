"""The clean materials of the Lamb: where on it each one lies, and the fleece itself.
python Tools/paint_lamb.py <workshop> <this project>   (needs numpy, scipy and Pillow)

The workshop holds what build_lamb.py was given: lamm.npz (triangles and texture places of the body at rest, x to its left, y backwards,
z up, in metres), its painted colours lamm_Image_0.png, relief lamm_Image_2.png, and fell_2.png, a picture of karakul.
Writes Lamb_Zones.png and Head_Zones.png: a channel for each material, holding the distance to its border, 15 mm to either end, half grey
on the border itself. Also says which triangles are the head, and what every point is made of, for build_lamb.py."""
import sys, numpy as np
from PIL import Image
from scipy.ndimage import distance_transform_edt, gaussian_filter
from scipy.spatial import cKDTree
from scipy.sparse import coo_matrix
from scipy.sparse.csgraph import connected_components
from scipy.special import ndtri
Image.MAX_IMAGE_PIXELS = None
shop, here = sys.argv[1:3]; ART = here + '/Art/Lamb/'; SIZE, REACH, DOTS = 4096, .015, 400000
a = np.load(shop + '/lamm.npz'); tri, uv = a['tri'].astype(float), a['uv'].astype(float)
n = np.cross(tri[:, 1] - tri[:, 0], tri[:, 2] - tri[:, 0]); area = np.linalg.norm(n, axis=1) / 2
colour = np.asarray(Image.open(shop + '/lamm_Image_0.png').convert('RGB'), np.float32) / 255
r = np.random.default_rng(3); pick = np.minimum(np.searchsorted(np.cumsum(area) / area.sum(), r.random(DOTS)), len(tri) - 1); f = r.dirichlet((1, 1, 1), DOTS)
dots = np.einsum('ij,ijk->ik', f, tri[pick]); at = np.einsum('ij,ijk->ik', f, uv[pick]); tree = cKDTree(dots)
c = colour[np.clip(((1 - at[:, 1]) * SIZE).astype(int), 0, SIZE - 1), np.clip((at[:, 0] * SIZE).astype(int), 0, SIZE - 1)]
FAR, WHO = tree.query(dots, 24, workers=-1)

def tidy(on, least, wide):
    """Specks and holes gone, the outline smoothed."""
    near = np.exp(-.5 * (FAR / wide) ** 2); on = on.astype(float)
    for _ in range(4): on = ((on[WHO] * near).sum(1) / near.sum(1) > .5).astype(float)
    i, j = np.repeat(np.arange(DOTS), 8), WHO[:, 1:9].ravel(); same = on[i] == on[j]
    _, piece = connected_components(coo_matrix((np.ones(same.sum()), (i[same], j[same])), (DOTS, DOTS)), False)
    small = np.bincount(piece)[piece] * area.sum() / DOTS < least; return np.where(small, 1 - on, on) > 0

R, G, B = c.T; x, y, z = dots.T; light = c.max(1); hue = (light - c.min(1)) / np.maximum(light, 1e-3)
forward = (y < -.55) & (z > 1.2)
skull = tidy(forward & (c.min(1) > .30) & (hue < .45) & (z < 1.88) & (np.abs(x) < .3) & (y < -.72), .002, .006)
horn = tidy(forward & ~skull & (R > 1.18 * B) & (z > 1.44) & ((np.abs(x) > .16) | (z > 1.72)) & (light > .05), .02, .008)
# Within the coils and in the sockets the painter left it dark.
around = cKDTree(dots[::6]).query(dots, 60, workers=-1)[1]; coils, face = horn[::6][around].mean(1), skull[::6][around].mean(1)
horn = tidy(horn | ~skull & (y < -.6) & ((z > 1.80) | (z > 1.765) & (y < -.80) | ((x > .30) | (x < -.22)) & (z > 1.46) | (coils > .3) & (np.abs(x - .02) > .2) | (face > .3) & (y < -.9) & (z > 1.42)), .02, .008)
red = (R > .16) & (R > 2.2 * G); gold = (R > .28) & (G > .42 * R) & (B < .62 * R) & ~red
back = (y > -.42) & (y < .56) & (z > .62)
cloth = tidy((red | gold) & back & ~horn, .02, .010)
gilt = tidy(gold & (cloth | (y < -.62) & (z > 1.05) & (z < 1.62) & ~horn & ~skull), .0012, .005)
hoof = tidy(z < .105 - .22 * np.clip(y - np.where(y < 0, -.66, .56), 0, .3), .002, .008)
KIND = np.select([hoof, horn, skull, gilt, cloth], [5, 4, 3, 2, 1], 0)
np.save(shop + '/lamm_art.npy', KIND[tree.query(a['co'].astype(float))[1]])

# ---------- the maps ----------
which = np.full((SIZE, SIZE), -1); bary = np.zeros((SIZE, SIZE, 3), np.float32); xy = np.stack([uv[..., 0] * SIZE - .5, (1 - uv[..., 1]) * SIZE - .5], -1)
for i, q in enumerate(xy):
    x0, y0 = np.maximum(np.floor(q.min(0)).astype(int), 0); x1, y1 = np.minimum(np.ceil(q.max(0)).astype(int) + 1, SIZE); d = (q[1, 0] - q[0, 0]) * (q[2, 1] - q[0, 1]) - (q[2, 0] - q[0, 0]) * (q[1, 1] - q[0, 1])
    if x1 <= x0 or y1 <= y0 or abs(d) < 1e-9: continue
    X, Y = np.meshgrid(np.arange(x0, x1) - q[0, 0], np.arange(y0, y1) - q[0, 1]); b = (X * (q[2, 1] - q[0, 1]) - Y * (q[2, 0] - q[0, 0])) / d; e = (Y * (q[1, 0] - q[0, 0]) - X * (q[1, 1] - q[0, 1])) / d; s = np.stack([1 - b - e, b, e], -1); on = s.min(-1) > -.02
    which[y0:y1, x0:x1][on] = i; bary[y0:y1, x0:x1][on] = s[on]
used = which >= 0; p = np.einsum('ij,ijk->ik', bary[used], tri[which[used]]); far, who = tree.query(p, 24, workers=-1)
def border(on, wide): near = np.exp(-.5 * (far / wide) ** 2) + 1e-9; return wide * ndtri(np.clip((on[who] * near).sum(1) / near.sum(1), .006, .994))
def stack(layers):
    lie = [np.full(len(p), 1.)]
    for on in layers: lie = [np.minimum(l, -on) for l in lie] + [on]
    return lie
nearest = distance_transform_edt(~used, return_distances=False, return_indices=True)
def write(name, lie):
    out = np.zeros((SIZE, SIZE, 4), np.float32)
    for i, l in enumerate(lie): flat = np.zeros((SIZE, SIZE), np.float32); flat[used] = .5 + .5 * np.clip(l / REACH, -1, 1); out[..., i] = flat[nearest[0], nearest[1]]
    Image.fromarray((out * 255 + .5).astype(np.uint8)).save(ART + f'Textures/{name}_Zones.png')
    won = np.argmax(np.stack(lie), 0); print(name, 'shares', [round(float((won == i).mean()), 3) for i in range(len(lie))])
print(f'texel {np.sqrt(area.sum() / used.sum()) * 1000:.2f} mm')
flesh = border((KIND == 0).astype(float), .008); s, h = border((KIND == 3).astype(float), .007), border((KIND == 4).astype(float), .008)
write('Lamb', stack([border(np.isin(KIND, (1, 2)).astype(float), .009), border((KIND == 2).astype(float), .005), border((KIND == 5).astype(float), .008)]))
write('Head', stack([s, h]))
# The head is a surface of its own, a little larger than what is bone and horn: the border itself lies within it.
grown = np.isin(KIND, (3, 4)); near = tree.query(tri.mean(1), 12, workers=-1); head = (grown[near[1]] & (near[0] < .03)).any(1); np.save(shop + '/lamm_kopf.npy', head); print('head', int(head.sum()), 'of', len(head))
Image.open(shop + '/lamm_Image_2.png').convert('RGB').save(ART + 'Textures/Lamb_Normal.jpg', quality=95)
# What the painter meant as shade: how much darker a place is than everything around it, on fleece and bone alike.
grey = colour.mean(-1); wide = gaussian_filter(grey, 24) + .02; shade = np.clip(.55 + .45 * grey / wide, .35, 1); Image.fromarray((shade * 255).astype(np.uint8)).resize((2048, 2048), Image.LANCZOS).save(ART + 'Textures/Lamb_Shade.png')

# ---------- the fleece ----------
full = np.asarray(Image.open(shop + '/fell_2.png').convert('RGB').resize((1024, 1024), Image.LANCZOS), np.float32) / 255
full = full / (gaussian_filter(full, (90, 90, 0), mode='reflect') + .01) * full.mean((0, 1)); m = 128; N = 1024 - m; t = np.linspace(0, 1, m, dtype=np.float32); t = t * t * (3 - 2 * t)
def wrap(q):  # its end fades into what lies before its beginning
    keep = q[:N].copy(); w = t.reshape(-1, *[1] * (q.ndim - 1)); keep[:m] = q[:m] * np.sqrt(w) + q[N:] * np.sqrt(1 - w); return keep
tile = np.swapaxes(wrap(np.swapaxes(wrap(full), 0, 1)), 0, 1); tile = np.asarray(Image.fromarray((np.clip(tile, 0, 1) * 255).astype(np.uint8)).resize((1024, 1024), Image.LANCZOS), np.float32) / 255
grey = tile.mean(-1); high = gaussian_filter(grey, 1.2, mode='wrap'); lo, hi = np.percentile(high, (2, 99)); high = np.clip((high - lo) / (hi - lo), 0, 1)
gx, gy = (np.roll(high, -1, 1) - np.roll(high, 1, 1)) * 4.5, (np.roll(high, 1, 0) - np.roll(high, -1, 0)) * 4.5; L = np.sqrt(gx * gx + gy * gy + 1)
Image.fromarray((np.clip(np.stack([.5 - .5 * gx / L, .5 - .5 * gy / L, .22 + .30 * high, high], -1), 0, 1) * 255).astype(np.uint8)).save(ART + 'Textures/Fleece_Relief.png')
Image.fromarray((np.clip(tile * 1.25, 0, 1) * 255).astype(np.uint8)).save(ART + 'Textures/Fleece.png')
