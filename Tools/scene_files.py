"""Writes .tres and .tscn files."""
import os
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

    def scene(self, path): write(path, '[gd_scene format=3]\n\n' + self.body() + '\n'.join(self.nodes))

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
