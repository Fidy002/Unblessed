"""Finds out where the generator saw a part from: afterwards every place on the model has its place in the picture.

python_embeded/python.exe Tools/classes/camera.py <home> <part> <seed> [low]      writes <home>/teile/<part>_<seed>.json

low: what of the model lies lower was made up by the generator and is not compared.
"""
import json, os, sys
import numpy as np
from PIL import Image
from scipy.ndimage import binary_opening
from scipy.optimize import minimize
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from gltf import Glb


def see(eye, places):
    """Column and row in the picture of the part, and how far off."""
    d = .5 / np.tan(np.radians(eye['wide']) / 2)
    k = d / (d - places[:, 2]) * eye['size']
    return eye['x'] + places[:, 0] * k, eye['y'] - places[:, 1] * k, d - places[:, 2]


def find(picture, model, low=-1., wide=35, turns=70):
    im = np.asarray(Image.open(picture).convert('RGB')).astype(float)
    there = binary_opening(np.abs(im - np.median(im[:40, :40], (0, 1))).max(-1) > 14, iterations=3)
    ys, xs = np.where(there)
    q = max(1, round(max(there.shape) / 560))
    h, w = there.shape[0] // q, there.shape[1] // q
    wanted = there[:h * q, :w * q].reshape(h, q, w, q).mean((1, 3)) > .5
    v, t = Glb(model).surface()
    r = np.random.default_rng(0)
    area = np.linalg.norm(np.cross(v[t[:, 1]] - v[t[:, 0]], v[t[:, 2]] - v[t[:, 0]]), axis=1)
    b = r.dirichlet((1, 1, 1), 900000)
    some = (v[t[r.choice(len(t), len(b), p=area / area.sum())]] * b[..., None]).sum(1)
    size, mx, my = max(np.ptp(xs), np.ptp(ys)) * 1.1, (xs.min() + xs.max()) / 2, (ys.min() + ys.max()) / 2
    eye = lambda z: dict(wide=wide + 10 * z[3], size=size * z[0], x=mx + size * .05 * z[1], y=my + size * .05 * z[2])

    def off(z):
        if abs(z[3]) > 2: return 9
        x, y, _ = see(eye(z), some)
        x, y = (x / q).astype(int), (y / q).astype(int)
        ok = (x >= 0) & (y >= 0) & (x < w) & (y < h)
        got = np.zeros_like(wanted); got[y[ok], x[ok]] = True
        end = int(see(eye(z), np.array([[0, low, 0]]))[1][0] / q)
        return (got ^ wanted)[:max(end, 1)].sum() / wanted[:max(end, 1)].sum()
    best = minimize(off, [1, 0, 0, 0], method='Nelder-Mead', options=dict(initial_simplex=[[1, 0, 0, 0], [1.02, 0, 0, 0], [1, .1, 0, 0], [1, 0, .1, 0], [1, 0, 0, .5]], xatol=1e-4, fatol=1e-5, maxiter=turns))
    return dict(eye(best.x), off=best.fun)


if __name__ == '__main__':
    home, part, seed = sys.argv[1:4]
    low = float(sys.argv[4]) if len(sys.argv) > 4 else -1.
    got = find(f'{home}/bilder/{part}.png', f'{home}/teile/{part}_{seed}.glb', low)
    json.dump(got, open(f'{home}/teile/{part}_{seed}.json', 'w'))
    print(part, got)
