"""Reads and writes .glb files with numpy alone. Axes as in glTF: x to his left, y up, z ahead."""
import json, struct
import numpy as np

KIND = {5126: '<f4', 5125: '<u4', 5123: '<u2', 5121: 'u1'}
WIDE = dict(SCALAR=1, VEC2=2, VEC3=3, VEC4=4, MAT4=16)


class Glb:
    def __init__(self, path):
        raw = open(path, 'rb').read()
        n = struct.unpack('<I', raw[12:16])[0]
        self.tree, self.data = json.loads(raw[20:20 + n]), raw[20 + n + 8:]

    def get(self, i):
        a = self.tree['accessors'][i]
        v = self.tree['bufferViews'][a['bufferView']]
        assert not v.get('byteStride')
        return np.frombuffer(self.data, KIND[a['componentType']], a['count'] * WIDE[a['type']], v.get('byteOffset', 0) + a.get('byteOffset', 0)).reshape(a['count'], -1)

    def surface(self):
        """Places and triangles of all its meshes together."""
        places, faces, n = [], [], 0
        for mesh in self.tree['meshes']:
            for p in mesh['primitives']:
                v = self.get(p['attributes']['POSITION']).astype(float)
                places.append(v); faces.append(self.get(p['indices']).reshape(-1, 3).astype(int) + n); n += len(v)
        return np.concatenate(places), np.concatenate(faces)


class Writer:
    def __init__(self): self.data, self.views, self.accessors = bytearray(), [], []

    def add(self, values, kind, shape, target=None, bounds=False):
        values = np.ascontiguousarray(values, KIND[kind])
        self.data += b'\0' * (-len(self.data) % 4)
        view = dict(buffer=0, byteOffset=len(self.data), byteLength=values.nbytes)
        if target: view['target'] = target
        self.views.append(view); self.data += values.tobytes()
        entry = dict(bufferView=len(self.views) - 1, componentType=kind, count=values.size // WIDE[shape], type=shape)
        if bounds: entry.update(min=values.min(0).tolist(), max=values.max(0).tolist())
        self.accessors.append(entry)
        return len(self.accessors) - 1

    def save(self, path, **tree):
        self.data += b'\0' * (-len(self.data) % 4)
        tree = dict(asset=dict(version='2.0', generator='Tools/classes'), **tree, bufferViews=self.views, accessors=self.accessors, buffers=[dict(byteLength=len(self.data))])
        text = json.dumps(tree, separators=(',', ':')).encode()
        text += b' ' * (-len(text) % 4)
        with open(path, 'wb') as f:
            f.write(struct.pack('<4sIIII', b'glTF', 2, 28 + len(text) + len(self.data), len(text), 0x4E4F534A) + text + struct.pack('<II', len(self.data), 0x004E4942) + self.data)


def sheets(places, faces):
    """Parts again what only touches itself along an edge or at a corner. Blender cannot thin out such places, and so thinned out everything else."""
    _, first, same = np.unique(np.round(places, 6), axis=0, return_index=True, return_inverse=True)
    t = same.ravel()[faces]
    t_ok = (t[:, 0] != t[:, 1]) & (t[:, 1] != t[:, 2]) & (t[:, 2] != t[:, 0])
    t, n = t[t_ok], int(t_ok.sum())
    p = places[first]
    a, b, c = t.ravel(), np.roll(t, -1, 1).ravel(), np.roll(t, -2, 1).ravel()  # each corner with the edge that starts at it
    low, high = np.minimum(a, b), np.maximum(a, b)
    d = p[high] - p[low]; d /= np.maximum(np.linalg.norm(d, axis=1, keepdims=True), 1e-12)
    other = np.where(np.abs(d[:, :1]) < .8, [[1., 0, 0]], [[0, 1., 0]])
    x = np.cross(d, other); x /= np.linalg.norm(x, axis=1, keepdims=True); y = np.cross(d, x)
    w = p[c] - p[low]
    turn = np.arctan2((w * y).sum(1), (w * x).sum(1))
    order = np.lexsort((turn, high, low))
    key = low[order] * (len(p) + 1) + high[order]
    begin = np.r_[True, key[1:] != key[:-1]]; group = np.cumsum(begin) - 1; start = np.where(begin)[0]; many = np.bincount(group)
    spot = np.arange(len(order)) - start[group]
    along = a[order] == low[order]
    # Through the solid: with the edge that way the outside is where the angle grows.
    step = np.where(along, -1, 1)
    mate = order[start[group] + (spot + step) % many[group]]
    ok = (many[group] % 2 == 0) & (a[mate] == b[order])
    h, m = order[ok], mate[ok]
    after = lambda k: k // 3 * 3 + (k + 1) % 3
    from scipy.sparse import coo_matrix
    from scipy.sparse.csgraph import connected_components
    i, j = np.r_[h, after(h)], np.r_[after(m), m]
    count, label = connected_components(coo_matrix((np.ones(len(i)), (i, j)), shape=(3 * n,) * 2), directed=False)
    out = np.zeros((count, 3)); out[label] = p[a]
    return out, label.reshape(-1, 3)
