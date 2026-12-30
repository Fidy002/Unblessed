"""Puts the parts of a class where they are in its picture, in metres, and cuts off what belongs to another part.

python_embeded/python.exe Tools/classes/place.py Tools/classes/greed.json      writes <home>/bau/<part>.npz

For each part the camera must have been found (camera.py). Column and row are those of the whole picture. Depth cannot be read from it:
each part is moved until it lies as deep as another one does in a box they share, at its middle or at its front.
"""
import json, os, sys
import numpy as np
from PIL import Image, ImageDraw
from scipy.ndimage import gaussian_filter, maximum_filter, minimum_filter
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from gltf import Glb, sheets


def cut(faces, keep): return faces[keep[faces].all(1)]


def within(outline, col, row):
    im = Image.new('L', (2048, 3200)); ImageDraw.Draw(im).polygon([(x * 2, y * 2) for x, y in outline], fill=1)
    return np.asarray(im)[(row * 2).astype(int).clip(0, 3199), (col * 2).astype(int).clip(0, 2047)] > 0


if __name__ == '__main__':
    plan = json.load(open(sys.argv[1]))
    home, unit, placed = plan['home'], plan['metres'], {}
    pictures = json.load(open(home + '/bilder/parts.json'))
    os.makedirs(home + '/bau', exist_ok=True)
    for name, part in plan['parts'].items():
        source = f'{home}/teile/{name}_{part["seed"]}'
        glb, eye, shot = Glb(source + '.glb'), json.load(open(source + '.json')), pictures[name]
        local, faces = glb.surface()
        local = local.copy()
        size = eye['size'] / shot['times'] * unit
        col = (eye['x'] + local[:, 0] * eye['size']) / shot['times'] + shot['box'][0]
        row = (eye['y'] - local[:, 1] * eye['size']) / shot['times'] + shot['box'][1]
        start = np.array([(eye['x'] / shot['times'] + shot['box'][0] - plan['middle']) * unit, (plan['soles'] - eye['y'] / shot['times'] - shot['box'][1]) * unit, 0])
        deep = local[:, 2] * size
        if 'depth' in part:
            box, how = part['depth']['box'], part['depth']['at']
            other = placed[part['depth']['of']]
            lies = lambda c, r, z: (lambda z: np.quantile(z, .98) if how == 'front' else (np.quantile(z, .98) + np.quantile(z, .02)) / 2)(z[(c > box[0]) & (c < box[2]) & (r > box[1]) & (r < box[3])])
            start[2] = lies(*other) - lies(col, row, deep)
        start[2] += part.get('back', 0) * -1
        placed[name] = col, row, deep + start[2]
        keep = (row > part.get('below', -1e9)) & (row < part.get('above', 1e9))
        if 'cut' in part:  # only what lies beyond a line, on its right as one goes along it
            (ax, ay), (bx, by) = part['cut']
            keep &= (bx - ax) * (row - ay) - (by - ay) * (col - ax) > 0
        for hole in part.get('holes', ()):  # what stands in an outline of the picture, before or behind a depth
            z = local[:, 2] * size + start[2]
            keep &= ~(within(hole['outline'], col, row) & (z > hole.get('from', -9)) & (z < hole.get('to', 9)))
        if 'tuck' in part:  # narrower below a row, so that it goes into the collar
            top, end, by, axis = part['tuck']
            much = np.clip((row - top) / (end - top), 0, 1) * by
            local[:, 0] -= (local[:, 0] + start[0] / size) * much
            local[:, 2] -= (local[:, 2] - (axis - start[2]) / size) * much
        if 'under' in part:  # stays behind the front of what is worn over it
            cell, spare = .004, .018
            cc, cr, cz = placed[part['under']]
            a, b = np.round((cc - plan['middle']) * unit / cell).astype(int) + 200, np.round(cr * unit / cell).astype(int)
            front = np.full((600, 401), -9.); np.maximum.at(front, (b, a.clip(0, 400)), cz)
            front = np.where(front < 0, 9, front); front = minimum_filter(front, 5)
            x, y, z = np.round((col - plan['middle']) * unit / cell).astype(int).clip(-200, 200) + 200, np.round(row * unit / cell).astype(int), local[:, 2] * size + start[2]
            over = np.zeros_like(front); np.maximum.at(over, (y, x), z - front[y, x] + spare)
            over = gaussian_filter(maximum_filter(over, 9), 3)
            t = np.clip((z - .0) / .08, 0, 1)
            local[:, 2] -= over[y, x] * t * t * (3 - 2 * t) / size
        if 'shift' in part:  # pixels of the picture: right, down
            start = start + np.array([part['shift'][0], -part['shift'][1], 0]) * unit
        # Something the generator made too deep: a box in the picture, and how far each depth beyond that of its rim is kept.
        for (left, top, right, bottom), rim, kept in part.get('flatten', ()):
            rx, ry = (col - (left + right) / 2) / (right - left) * 2, (row - (top + bottom) / 2) / (bottom - top) * 2
            much = np.clip(1.6 - 1.6 * np.maximum(np.abs(rx), np.abs(ry)), 0, 1); much = much * much * (3 - 2 * much)
            over = np.maximum(local[:, 2] - rim, 0)
            local[:, 2] -= over * much * (1 - kept)
        out = dict(local=local, faces=cut(faces, keep), size=size, start=start, mirror=False)
        p, f = sheets(local * size + start, out['faces'])
        for name_, side in ((name, False), (name + '2', True))[:2 if part.get('twin') else 1]:
            np.savez(f'{home}/bau/{name_}.npz', **dict(out, mirror=side))
            np.savez(f'{home}/bau/{name_}_sheets.npz', place=p * ((-1, 1, 1) if side else (1, 1, 1)), faces=f[:, ::-1] if side else f)
        print(name, len(faces), len(out['faces']), 'start', start.round(3), 'size', round(size, 3))
