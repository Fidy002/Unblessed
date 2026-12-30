"""Writes .tres and .tscn files."""
import json, os, re
here = os.path.dirname(os.path.dirname(os.path.abspath(__file__))).replace('\\', '/')


def write(path, text):
    full = here + '/' + path
    os.makedirs(os.path.dirname(full), exist_ok=True)
    open(full, 'w', newline='\n', encoding='utf-8').write(text)


def num(v):
    return repr(round(float(v), 6)).rstrip('0').rstrip('.') if '.' in repr(round(float(v), 6)) and 'e' not in repr(round(float(v), 6)) else repr(round(float(v), 6))


def show(v):
    if isinstance(v, bool): return 'true' if v else 'false'
    if isinstance(v, (int, float)): return num(v)
    if isinstance(v, tuple): return ('Vector3(' if len(v) == 3 else 'Vector2(') + ', '.join(map(num, v)) + ')'
    return v


def color(*c):
    return 'Color(' + ', '.join(num(x) for x in (*c, *([1] if len(c) == 3 else []))) + ')'


RUINS = json.load(open(here + '/Tools/ruin_shapes.json', encoding='utf-8'))


def fitted(path, text):
    """What bodies touch of some ruins has been measured on their models: convex pieces, corner by corner, in ruin_shapes.json.
    They take the place of the plain shapes, but for those named in "keep"."""
    if path not in RUINS: return text
    blocks, kept, gone, at = re.split(r'\n(?=\[)', text.rstrip('\n')), [], set(), None
    for block in blocks:
        if 'type="CollisionShape3D"' in block and re.search(r'name="([^"]+)"', block)[1] not in RUINS[path]['keep']:
            gone.add(re.search(r'SubResource\("([^"]+)"\)', block)[1])
            if at is None: at = len(kept)
        else: kept.append(block)
    shapes, nodes, names = [], [], (f'Shape{k if k > 1 else ""}' for k in range(1, 999))
    names = (n for n in names if not any(f'name="{n}"' in block for block in kept))
    for k, points in enumerate(RUINS[path]['bodies'], 1):
        shapes.append(f'[sub_resource type="ConvexPolygonShape3D" id="Hull_{k}"]\npoints = PackedVector3Array({", ".join(map(str, points))})')
        nodes.append(f'[node name="{next(names)}" type="CollisionShape3D" parent="."]\nshape = SubResource("Hull_{k}")')
    kept[at:at] = nodes
    first = next(i for i, block in enumerate(kept) if block.startswith('[node'))
    kept[first:first] = shapes
    kept = [b for b in kept if not (b.startswith('[sub_resource') and re.search(r' id="([^"]+)"', b)[1] in gone)]
    return '\n'.join(b.rstrip('\n') + '\n' for b in kept)


class File:
    """A .tres or .tscn."""
    def __init__(self): self.ext, self.sub, self.nodes = {}, [], []

    def use(self, path, kind):
        if path not in self.ext: self.ext[path] = (f'{len(self.ext) + 1}', kind)
        return f'ExtResource("{self.ext[path][0]}")'

    def make(self, kind, **props):
        name = f'{kind}_{len(self.sub) + 1}'
        self.sub.append((kind, name, props))
        return f'SubResource("{name}")'

    def node(self, name, kind=None, parent=None, scene=None, groups=None, **props):
        head = f'[node name="{name}"' + (f' type="{kind}"' if kind else '') + (f' parent="{parent}"' if parent is not None else '')
        if groups: head += ' groups=[' + ', '.join(f'"{g}"' for g in groups) + ']'
        if scene: head += f' instance={self.use(scene, "PackedScene")}'
        self.nodes.append(head + ']\n' + ''.join(f'{k} = {show(v)}\n' for k, v in props.items()))

    def body(self):
        out = ''.join(f'[ext_resource type="{k}" path="res://{p}" id="{i}"]\n' for p, (i, k) in self.ext.items()) + '\n'
        for kind, name, props in self.sub:
            out += f'[sub_resource type="{kind}" id="{name}"]\n' + ''.join(f'{k} = {show(v)}\n' for k, v in props.items()) + '\n'
        return out

    def scene(self, path): write(path, fitted(path, '[gd_scene format=3]\n\n' + self.body() + '\n'.join(self.nodes)))

    def resource(self, path, kind, **props):
        write(path, f'[gd_resource type="{kind}" format=3]\n\n' + self.body() + '[resource]\n' + ''.join(f'{k} = {show(v)}\n' for k, v in props.items()))


# ---------- materials ----------

where = {}  # name of a material in the models: its file


def stone(name, picture=None, tint=(1, 1, 1), bump=1.25, deep=0., tile=1., folder='Art/Ruins/Materials/', source='Art/Ruins/Textures/', **more):
    f, picture = File(), picture or name.replace('Large', '')
    tex = lambda what: f.use(f'{source}{picture}_{what}', 'Texture2D')
    props = dict(resource_name=f'"{name}"', albedo_color=color(*tint), albedo_texture=tex('Color.jpg'), orm_texture=tex('ORM.png'), ao_enabled=True, normal_enabled=True, normal_scale=bump, normal_texture=tex('Normal.jpg'), texture_filter=5)
    if deep:
        props |= dict(heightmap_enabled=True, heightmap_scale=deep, heightmap_deep_parallax=True, heightmap_min_layers=8, heightmap_max_layers=24, heightmap_flip_texture=True, heightmap_texture=tex('Depth.png'))
    if tile != 1: props['uv1_scale'] = (tile, tile, tile)
    props |= {k: (f.use(source + v[4:], 'Texture2D') if isinstance(v, str) and v.startswith('tex:') else v) for k, v in more.items()}
    f.resource(folder + name + '.tres', 'ORMMaterial3D', **props)
    where[name] = folder + name + '.tres'


def plain(name, tint, metal=0., rough=.6, folder='Art/Ruins/Materials/', **more):
    File().resource(folder + name + '.tres', 'StandardMaterial3D', resource_name=f'"{name}"', albedo_color=color(*tint), metallic=metal, roughness=rough, **more)
    where[name] = folder + name + '.tres'


def basis(q, s):
    x, y, z, w = q[0], -q[1], -q[2], q[3]  # Unity's X is mirrored
    m = ((1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)), (2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)), (2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)))
    return [m[r][c] * s for r in range(3) for c in range(3)]
