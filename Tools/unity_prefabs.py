"""Reads the Unity project's prefabs, materials and meshes as they lie on disk, nested prefabs and their changes included."""
import os, re, struct, yaml
import numpy as np

CLASSES = {1: 'GameObject', 4: 'Transform', 23: 'Renderer', 33: 'MeshFilter', 54: 'Rigidbody', 64: 'MeshCollider', 65: 'BoxCollider', 108: 'Light', 114: 'Script', 135: 'SphereCollider', 136: 'CapsuleCollider', 198: 'Particles', 199: 'ParticleLook', 1001: 'Instance'}
Loader = getattr(yaml, 'CSafeLoader', yaml.SafeLoader)


def turned(q):
    x, y, z, w = q
    return np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)], [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)], [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]])


def data(text): return bytes.fromhex(re.sub(r'[^0-9a-fA-F]', '', str(text)))


def vec(d, keys='xyz'): return [float(d[k]) for k in keys]


class Unity:
    def __init__(self, assets):
        self.assets, self.paths, self.read = assets.replace('\\', '/'), {}, {}
        for folder, _, files in os.walk(self.assets):
            for f in files:
                if f.endswith('.meta'):
                    m = re.search(r'^guid: (\w+)', open(f'{folder}/{f}', encoding='utf-8', errors='ignore').read(400), re.M)
                    if m: self.paths[m[1]] = f'{folder}/{f[:-5]}'.replace('\\', '/')

    def path(self, ref): return self.paths.get((ref or {}).get('guid'))

    def name(self, ref):
        p = self.path(ref)
        return os.path.basename(p).split('.')[0] if p else None

    def file(self, path):
        """All its objects: id: (class, fields, stripped)."""
        if path not in self.read:
            out = {}
            for part in re.split(r'^--- !u!', open(path, encoding='utf-8').read(), flags=re.M)[1:]:
                head, body = part.split('\n', 1)
                m = re.match(r'(\d+) &(-?\d+)( stripped)?', head)
                fields = next(iter(yaml.load(body, Loader).values()))
                out[int(m[2])] = (int(m[1]), fields, bool(m[3]))
            self.read[path] = out
        return self.read[path]

    def material(self, path):
        """Colours, numbers, pictures and their tiling."""
        m = next(f for k, f, _ in self.file(path).values() if k == 21)
        p = m['m_SavedProperties']
        flat = lambda l: {k: v for d in l for k, v in d.items()}
        return dict(name=m['m_Name'], colours=flat(p['m_Colors']), numbers=flat(p['m_Floats']), pictures={k: (self.path(v['m_Texture']), vec(v['m_Scale'], 'xy')) for k, v in flat(p['m_TexEnvs']).items() if self.path(v['m_Texture'])}, keywords=m.get('m_ValidKeywords') or [])

    def tree(self, path):
        """The prefab as nested dictionaries: name, on, at, turn, size, parts [(class, fields)], children, prefab (what it was put in from)."""
        if not path.endswith('.prefab'):
            return dict(name=os.path.basename(path).split('.')[0], on=True, at=[0, 0, 0], turn=[0, 0, 0, 1], size=[1, 1, 1], parts=[], children=[], prefab=path, id=None, ids={})
        objects = self.file(path)
        nodes, roots = {}, []  # by the id of the transform

        def node(fid):
            if fid in nodes: return nodes[fid]
            kind, f, stripped = objects[fid]
            if stripped:  # belongs to a nested prefab
                root = instance(f['m_PrefabInstance']['fileID'])
                return nodes.setdefault(fid, root)
            g = objects[f['m_GameObject']['fileID']][1]
            n = nodes[fid] = dict(name=str(g['m_Name']), on=bool(g['m_IsActive']), at=vec(f['m_LocalPosition']), turn=vec(f['m_LocalRotation'], 'xyzw'), size=vec(f['m_LocalScale']), parts=[], children=[], prefab=None, id=fid, go=f['m_GameObject']['fileID'], ids={})
            for c in g['m_Component']:
                k, cf, _ = objects[c['component']['fileID']]
                if k != 4: n['parts'].append([k, cf, c['component']['fileID']])
            for c in f['m_Children']: n['children'].append(node(c['fileID']))
            return n

        made = {}

        def instance(fid):
            if fid in made: return made[fid]
            f = objects[fid][1]['m_Modification']
            source = objects[fid][1]['m_SourcePrefab']
            root = made[fid] = self.tree(self.path(source))
            root = made[fid] = dict(root, prefab=self.path(source))
            for m in f['m_Modifications']:
                self.change(root, m)
            for r in f.get('m_RemovedComponents') or []:
                for n in walk(root): n['parts'] = [p for p in n['parts'] if p[2] != r['fileID']]
            return root

        for fid, (kind, f, stripped) in objects.items():
            if kind == 4 and not stripped and not f['m_Father']['fileID']: roots.append(node(fid))
        for fid, (kind, f, stripped) in objects.items():
            if kind == 1001:
                parent = f['m_Modification']['m_TransformParent']['fileID']
                root = instance(fid)
                if not parent: roots.append(root)
                elif root not in node(parent)['children']: node(parent)['children'].append(root)
        # Parts added to nested prefabs
        for fid, (kind, f, stripped) in objects.items():
            if stripped or kind in (1, 4, 1001) or 'm_GameObject' not in f: continue
            k, g, s = objects.get(f['m_GameObject']['fileID'], (0, {}, False))
            if s:
                root = instance(g['m_PrefabInstance']['fileID'])
                want = g['m_CorrespondingSourceObject']['fileID']
                next((n for n in walk(root) if n.get('go') == want), root)['parts'].append([kind, f, fid])
        assert len(roots) == 1, (path, len(roots))
        return roots[0]

    def change(self, root, m):
        want, what, value = m['target']['fileID'], m['propertyPath'], m['value']
        for n in walk(root):
            if n.get('id') == want or (n is root and n.get('id') is None and what.startswith('m_Local')):
                r = re.match(r'm_Local(Position|Rotation|Scale)\.(\w)$', what)
                if r: n[dict(Position='at', Rotation='turn', Scale='size')[r[1]]]['xyzw'.index(r[2])] = float(value)
                return
            if n.get('go') == want:
                if what == 'm_Name': n['name'] = str(value)
                if what == 'm_IsActive': n['on'] = bool(int(value))
                return
            for p in n['parts']:
                if p[2] == want:
                    import copy
                    p[1] = copy.deepcopy(p[1])
                    at, steps = p[1], re.findall(r'[^.\[\]]+', what.replace('.Array.data', ''))
                    try:
                        for s in steps[:-1]: at = at[int(s) if s.isdigit() else s]
                        s = steps[-1]
                        ref = m.get('objectReference') or {}
                        at[int(s) if s.isdigit() else s] = ref if ref.get('fileID') else value
                    except (KeyError, IndexError, TypeError): pass
                    return

    def mesh(self, path):
        """points, normals, uvs, and a list of triangles for each material, still as Unity sees them."""
        f = next(f for k, f, _ in self.file(path).values() if k == 43)
        v = f['m_VertexData']
        raw, count = data(v['_typelessdata']), v['m_VertexCount']
        size = {0: 4, 1: 2, 2: 1, 3: 1, 4: 2, 5: 2, 10: 4, 11: 4}
        kinds = {0: '<f4', 1: '<f2', 2: 'u1', 3: 'i1', 4: '<u2', 5: '<i2', 10: '<u4', 11: '<i4'}
        channels = v['m_Channels']
        start, strides = {}, {}
        for c in channels:
            d = c['dimension'] & 15
            if d: strides[c['stream']] = max(strides.get(c['stream'], 0), c['offset'] + d * size[c['format']])
        at = 0
        for s in sorted(strides):
            strides[s] = (strides[s] + 3) // 4 * 4
            start[s] = at
            at = (at + strides[s] * count + 15) // 16 * 16
        def get(i):
            c = channels[i]
            d = c['dimension'] & 15
            if not d: return None
            b, w = size[c['format']], strides[c['stream']]
            a = np.frombuffer(raw, 'u1', w * count, start[c['stream']]).reshape(count, w)[:, c['offset']:c['offset'] + d * b]
            return a.copy().view(kinds[c['format']]).reshape(count, d).astype(np.float32) * {2: 1 / 255, 3: 1 / 127, 4: 1 / 65535, 5: 1 / 32767}.get(c['format'], 1)
        index = np.frombuffer(data(f['m_IndexBuffer']), '<u4' if f['m_IndexFormat'] else '<u2')
        w = 4 if f['m_IndexFormat'] else 2
        subs = [index[s['firstByte'] // w: s['firstByte'] // w + s['indexCount']].astype(np.uint32) + s['baseVertex'] for s in f['m_SubMeshes']]
        return dict(points=get(0), normals=get(1), uvs=get(4), subs=subs)


def walk(n):
    yield n
    for c in n['children']: yield from walk(c)
