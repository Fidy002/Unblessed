# Laid the first stone: materials, modules and the arena, written once from what the Unity project had.
# From then on the .tres and .tscn files are the truth and are changed in Godot. Running this again overwrites them.
import json, os, sys, math
here = os.path.dirname(os.path.dirname(os.path.abspath(__file__))).replace('\\', '/')
models = json.load(open(here + '/Tools/models.json'))
layout = json.load(open(here + '/Tools/arena_layout.json'))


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


for large in ('', 'Large'):
    t = 2. if large else 1.
    stone('Masonry' + large, deep=3., tile=t)
    stone('Paving' + large, deep=2.6, tile=t)
    stone('Lip' + large, 'Paving', (1.9, 1.75, 1.45), deep=2., tile=t)
    stone('FortTrim' + large, deep=1.4, tile=t)
    stone('FortWall' + large, 'Masonry', (1.45, 1.38, 1.28), deep=1.4, tile=t)
    stone('Mud' + large, tile=t)
stone('Rock')
stone('Statue', tint=(.5, .5, .52))
stone('BellBronze', 'Bell', (1.5, 1.4, 1.3), bump=1., emission_enabled=True, emission='Color(0, 0, 0, 1)', emission_operator=1, emission_energy_multiplier=2., emission_texture='tex:Bell_Glow.jpg')
plain('Iron', (.13, .13, .14), .6, .6)
plain('Banner', (.31, .05, .05), 0., .9, cull_mode=2)
plain('Char', (.06, .055, .05), 0., .9)
plain('Ember', (.1, .03, .02), 0., .9, emission_enabled=True, emission=color(1, .47, .19), emission_energy_multiplier=5.)
plain('CandleWax', (.78, .7, .56), 0., .45, subsurf_scatter_enabled=True, subsurf_scatter_strength=.4)
plain('CandleFlame', (1, .6, .25), 0., 1., emission_enabled=True, emission=color(1, .62, .3), emission_energy_multiplier=9.)
f = File()
f.resource('Art/Props/Wood.tres', 'StandardMaterial3D', resource_name='"Wood"', albedo_color=color(.95, .92, .9), albedo_texture=f.use('Art/Props/Wood_Color.jpg', 'Texture2D'), roughness=.78, normal_enabled=True, normal_texture=f.use('Art/Props/Wood_Normal.jpg', 'Texture2D'), texture_filter=5)
where['Wood'] = 'Art/Props/Wood.tres'
plain('Hoop', (.14, .12, .11), .6, .62, folder='Art/Props/')
plain('Clay', (.36, .21, .15), 0., .7, folder='Art/Props/', cull_mode=2)
for n in ('Sword', 'Shield'):
    stone(n, bump=1., folder='Art/Weapons/', source='Art/Weapons/')
for n in ('Chest00', 'Arms00', 'Legs00', 'Hood00', 'Neck00', 'Head00', 'Hips04'):
    stone(n, bump=1., folder='Art/Hero/Materials/', source='Art/Hero/Textures/', cull_mode=2)
    where[f'Unblessed_{n}_Cloth'] = where.pop(n)
plain('UnderCloth', (.17, .145, .125), 0., .85, folder='Art/Hero/Materials/')
plain('UnderCap', (.24, .2, .18), 0., .85, folder='Art/Hero/Materials/')
where['Unblessed_Under_Cloth'], where['Unblessed_Under_Cap'] = where.pop('UnderCloth'), where.pop('UnderCap')

# The clean materials of the Koloss: which ones, their tint, how much metal, how many metres they stand out, whether they take its own colour.
SPAN = dict(Steel=.55, Gold=.4, Brocade=.52, Lattice=.46, Leather=.4, Skin=.45, Bone=.5, Wax=.6)
S = dict(Steel=('Steel', (.88, .92, .98), 1, 0, 0), DarkSteel=('Steel', (.42, .44, .5), 1, 0, 0), Bronze=('Steel', (.95, .62, .34), 1, 0, 0), Trim=('Gold', (1, 1, 1), 1, .003, 0), Gilt=('Gold', (1, .94, .86), 1, 0, 0),
         Brocade=('Brocade', (.8, .8, .82), 0, 0, 1), Lattice=('Lattice', (.8, .8, .82), 0, 0, 1), Loin=('Lattice', (.55, .16, .14), 0, .003, 0), Leather=('Leather', (1, 1, 1), 0, .004, 0), Skin=('Skin', (1.05, 1.02, 1), 0, 0, 1),
         Bone=('Bone', (1, 1, 1), 0, 0, 0), Plates=('Bone', (1.04, 1.02, .98), 0, .006, 0), Horn=('Bone', (.24, .19, .17), 0, 0, 0), Stone=('Bone', (.62, .68, .78), 0, 0, 0), Marble=('Bone', (1, 1.05, 1.18), 0, -.003, 0),
         Wax=('Wax', (1, 1, 1), 0, .002, 0), Honey=('Wax', (.95, .5, .12), 0, 0, 0), Glass=('Wax', (.12, .42, .3), 0, -.004, 0))
PARTS = dict(Plate='Steel Trim', PauldronL='Steel Trim', BracerL='Steel Trim', Skirt='Brocade Leather Trim', Robe='Lattice Trim', Back='Wax', HeadBell='Bronze Trim', HeadFurnace='DarkSteel Trim', HeadSun='Gilt Marble',
             HeadSkull='Bone Horn Trim', HeadDiver='Bronze Trim Glass', HeadComb='Honey', Cleaver='Steel Leather Trim', Maul='Stone Steel Leather Trim', Spear='Bronze Wax Leather Trim', Body='Skin Plates Loin Leather')
for part, names in PARTS.items():
    f, stuffs = File(), [S[n] for n in names.split()]
    four = [stuffs[min(i, len(stuffs) - 1)] for i in range(4)]
    vec = lambda k: 'Vector4(' + ', '.join(num(k(s)) for s in four) + ')'
    p = {'shader': f.use('Art/Shaders/clad.gdshader', 'Shader')}
    tex = lambda path: f.use('Art/Koloss/' + path, 'Texture2D')
    p |= {'shader_parameter/zones': tex(f'Textures/{part}_Zones.png'), 'shader_parameter/relief': tex(f'Textures/{part}_Normal.jpg'), 'shader_parameter/shade_map': tex(f'Textures/{part}_Shade.png'), 'shader_parameter/glow_map': tex(f'Textures/{part}_Glow.jpg')}
    for s, l in zip(four, 'abcd'):
        p |= {f'shader_parameter/stuff_{l}': tex(f'Stuffs/{s[0]}.png'), f'shader_parameter/relief_{l}': tex(f'Stuffs/{s[0]}_Relief.png'), f'shader_parameter/tint_{l}': color(*s[1])}
    p |= {'shader_parameter/metal': vec(lambda s: s[2]), 'shader_parameter/dyed': vec(lambda s: s[4]), 'shader_parameter/span': vec(lambda s: SPAN[s[0]]), 'shader_parameter/rise': vec(lambda s: s[3])}
    p['shader_parameter/glow_strength'] = 0. if part in ('Cleaver', 'Maul', 'Spear') else 5.
    f.resource(f'Art/Koloss/Materials/{part}.tres', 'ShaderMaterial', **p)
    where['Koloss_' + part] = f'Art/Koloss/Materials/{part}.tres'

# ---------- how the models are brought in ----------

folders = {n: 'Art/Ruins/Models/' for n in models} | {n: 'Art/Props/' for n in ('Barrel', 'Crate', 'Urn')} | {n: 'Art/Weapons/' for n in ('Sword', 'Shield')} | {n: 'Art/Koloss/Models/' for n in ('Koloss', 'Maul', 'Cleaver', 'Spear')} | {'Hero': 'Art/Hero/Models/'}
for name, m in models.items():
    rest = folders[name].startswith('Art/Koloss')
    mats = ',\n'.join(f'"{n}": {{\n"use_external/enabled": true,\n"use_external/path": "res://{where[n]}"\n}}' for n in m['materials'])
    write(f'{folders[name]}{name}.glb.import', f'''[remap]

importer="scene"
importer_version=1
type="PackedScene"

[deps]

source_file="res://{folders[name]}{name}.glb"

[params]

nodes/root_type=""
nodes/root_name=""
nodes/apply_root_scale=true
nodes/root_scale=1.0
meshes/ensure_tangents=true
meshes/generate_lods=true
meshes/create_shadow_meshes=true
meshes/light_baking=0
meshes/force_disable_compression={'true' if rest else 'false'}
skins/use_named_skins=true
animation/import=false
_subresources={{
"materials": {{
{mats}
}}
}}
gltf/naming_version=2
gltf/embedded_image_handling=1
''')

# ---------- fire and mist ----------

for name, size, energy, reach, shadow in (('TorchFlame', .87, 35.74, 17.4, False), ('PitFlame', 2.27, 247.9, 61.8, True)):
    f = File()
    quad = f.make('QuadMesh')
    def look(picture, tint, f=f):
        return f.make('StandardMaterial3D', transparency=1, blend_mode=1, shading_mode=0, vertex_color_use_as_albedo=True, disable_fog=True, albedo_color=color(*tint), albedo_texture=f.use(f'Art/Effects/{picture}.png', 'Texture2D'), billboard_mode=3, billboard_keep_scale=True)
    def fade(young, old, rise, f=f):
        g = f.make('Gradient', offsets=f'PackedFloat32Array(0, {rise}, 0.6, 1)', colors='PackedColorArray(' + ', '.join(num(x) for c, a in ((young, 0), (young, 1), (old, 1 - rise), (old, 0)) for x in (*c, a)) + ')')
        return f.make('GradientTexture1D', gradient=g, use_hdr=True)
    shrink = f.make('CurveTexture', curve=f.make('Curve', _data='[Vector2(0, 1), 0.0, -0.3, 0, 0, Vector2(1, 0.35), -0.9, 0.0, 0, 0]', point_count=2))
    fire = f.make('ParticleProcessMaterial', emission_shape=1, emission_sphere_radius=.3 * size, direction=(0, 1, 0), spread=7., initial_velocity_min=.9 * size, initial_velocity_max=1.7 * size, gravity=(0, 0, 0), angle_min=-23., angle_max=23., scale_min=.4 * size, scale_max=.75 * size, scale_curve=shrink, color=color(1, .71, .5, .7), color_ramp=fade((1, .82, .5), (1, .3, .06), .15))
    sparks = f.make('ParticleProcessMaterial', emission_shape=1, emission_sphere_radius=.25 * size, direction=(0, 1, 0), spread=12., initial_velocity_min=.9 * size, initial_velocity_max=2.2 * size, gravity=(0, .4, 0), scale_min=.025, scale_max=.05, turbulence_enabled=True, turbulence_noise_strength=.5, turbulence_noise_scale=2.5, color=color(1, .6, .25), color_ramp=fade((1, 1, 1), (1, .3, .1), .05))
    q1, q2 = f.make('QuadMesh', material=look('Flame', (3.3, 1.2, .32))), f.make('QuadMesh', material=look('Spark', (4, 1.8, .6)))
    f.sub = [s for s in f.sub if s[1] != quad.split('"')[1]]
    f.node(name, 'Node3D')
    f.node('Fire', 'GPUParticles3D', '.', cast_shadow=0, amount=32, lifetime=.7, randomness=.4, preprocess=1., process_material=fire, draw_pass_1=q1)
    f.node('Sparks', 'GPUParticles3D', '.', cast_shadow=0, amount=max(8, int(11 * size)), lifetime=1.5, randomness=.5, preprocess=2., process_material=sparks, draw_pass_1=q2)
    f.node('Glow', 'OmniLight3D', '.', transform=f'Transform3D(1, 0, 0, 0, 1, 0, 0, 0, 1, 0, {num(size * 1.25)}, {0 if shadow else .87})', light_color=color(1, .6, .3), light_energy=energy, light_specular=.5, shadow_enabled=shadow, shadow_blur=1.5, omni_range=reach, omni_attenuation=2., script=f.use('Scripts/Arena/FireLight.cs', 'Script'), distance_fade_enabled=not shadow, distance_fade_begin=70., distance_fade_length=20.)
    f.scene(f'Scenes/Effects/{name}.tscn')

f = File()
g = f.make('GradientTexture1D', gradient=f.make('Gradient', offsets='PackedFloat32Array(0, 0.3, 0.6, 1)', colors='PackedColorArray(1, 1, 1, 0, 1, 1, 1, 1, 1, 1, 1, 0.7, 1, 1, 1, 0)'))
p = f.make('ParticleProcessMaterial', emission_shape=6, emission_ring_axis=(0, 1, 0), emission_ring_height=.4, emission_ring_radius=60., emission_ring_inner_radius=16., direction=(1, 0, 0), spread=30., flatness=1., initial_velocity_min=.12, initial_velocity_max=.35, gravity=(0, 0, 0), angle_min=-17., angle_max=17., scale_min=6., scale_max=10., color=color(.42, .33, .35, .3), color_ramp=g)
q = f.make('QuadMesh', material=f.make('StandardMaterial3D', transparency=1, shading_mode=0, vertex_color_use_as_albedo=True, albedo_texture=f.use('Art/Effects/Mist.png', 'Texture2D'), billboard_mode=3, billboard_keep_scale=True, proximity_fade_enabled=True, proximity_fade_distance=1.5, distance_fade_mode=1, distance_fade_min_distance=2., distance_fade_max_distance=9.))
f.node('Mist', 'GPUParticles3D', cast_shadow=0, amount=150, lifetime=18., randomness=.3, preprocess=18., visibility_aabb='AABB(-66, -4, -66, 132, 12, 132)', process_material=p, draw_pass_1=q)
f.scene('Scenes/Effects/Mist.tscn')

# ---------- modules ----------

L, W = 1.8181818, 1.8551  # the great arenas are made of larger stones, and walls a little wider than high
FIXED = {n: (L, L, L) for n in ('ColumnDrum', 'GreatChain', 'GreatChainFallen', 'ColumnBrokenA', 'ColumnBrokenB', 'Column', 'Pedestal', 'Kerb', 'Statue', 'Banner', 'Portcullis', 'Crown', 'Bell', 'FirePit')}
for i in layout['items']:  # the exact ones
    if i['kind'] in FIXED or i['kind'].startswith('Wall') or i['kind'] in ('Gate', 'Mud', 'Paving', 'Torch'): FIXED[i['kind']] = tuple(i['s'])
box = lambda c, s: ('box', c, s)
SHAPES = {**{n: [box((0, 5, -1.27), (7.45, 10, 2.54))] for n in ('WallA', 'WallB', 'WallRuinA', 'WallRuinB', 'WallRuinC', 'Gate')},
          'Column': [box((0, .28, 0), (1.75, .56, 1.75)), ('capsule', (0, 3.4, 0), .58, 6.8)], 'ColumnBrokenA': [box((0, .28, 0), (1.75, .56, 1.75)), ('capsule', (0, 1.4, 0), .58, 2.8)], 'ColumnBrokenB': [box((0, .28, 0), (1.75, .56, 1.75)), ('capsule', (0, 2.4, 0), .58, 4.8)],
          'ColumnDrum': [box((0, .5, 0), (1.2, 1, 1))], 'Pedestal': [box((0, .62, 0), (1.8, 1.24, 1.8))], 'Rampart': [box((0, 1.1, -1.7), (6.4, 2.2, 3.4))], 'RampartHigh': [box((0, 2.05, -1.4), (3.2, 4.1, 2.8))],
          'Crate': [box((0, .475, 0), (.96, .95, .96))], 'Barrel': [('cylinder', (0, .56, 0), .43, 1.12)], 'Urn': [('cylinder', (0, .45, 0), .34, .9)], 'Statue': [('cylinder', (0, 1.55, 0), .65, 3.1)],
          'Crown': [('cylinder', (0, .05, 0), 2.8, .3)] + [('turned', 45 * k * 2 + 45, 4.9, (0, 1.8, 0), (1.2, 3.4, 1.2)) for k in range(4)], 'Bell': [('cylinder', (0, 8.35 - 3.5, 0), 1.6, 7)]}
for n in ('Tower', *(f'Rock{k}' for k in range(1, 7))): SHAPES[n] = [('hull', models[n]['hull'])]
PILLARS = {'Column': 1., 'ColumnBrokenA': 1., 'ColumnBrokenB': 1., 'Pedestal': 1.2, 'Bell': 1.9, 'Rampart': 0, 'ColumnDrum': .8}

kinds = sorted({i['kind'] for i in layout['items']} - {'Mist'})
for n in kinds:
    f, s = File(), FIXED.get(n, (1, 1, 1))
    f.node(n, 'StaticBody3D' if n in SHAPES else 'Node3D', groups=['pillar'] if PILLARS.get(n) else None, **({'metadata/radius': PILLARS[n] * s[0]} if PILLARS.get(n) else {}))
    size = lambda v: tuple(a * b for a, b in zip(v, s))
    if n.startswith('Candle'):
        high, wide = dict(CandleA=(.34, .05), CandleB=(.24, .055), CandleC=(.14, .06))[n]
        wax = f.make('CylinderMesh', top_radius=wide * .92, bottom_radius=wide, height=high, radial_segments=16, rings=1, material=f.use(where['CandleWax'], 'Material'))
        flame = f.make('SphereMesh', radius=.013, height=.075, radial_segments=8, rings=6, material=f.use(where['CandleFlame'], 'Material'))
        f.node('Wax', 'MeshInstance3D', '.', transform=f'Transform3D(1, 0, 0, 0, 1, 0, 0, 0, 1, 0, {high / 2}, 0)', mesh=wax)
        f.node('Flame', 'MeshInstance3D', '.', transform=f'Transform3D(1, 0, 0, 0, 1, 0, 0, 0, 1, 0, {high + .035:.3f}, 0)', mesh=flame, cast_shadow=0)
    else:
        parent = '.'
        if n == 'Bell':
            f.node('Swing', 'Node3D', '.', transform=f'Transform3D(1, 0, 0, 0, 1, 0, 0, 0, 1, 0, {num(8.35 * s[1])}, 0)')
            parent = 'Swing'
        f.node('Model', None, parent, scene=f'{folders[n]}{n}.glb', **({'transform': f'Transform3D({num(s[0])}, 0, 0, 0, {num(s[1])}, 0, 0, 0, {num(s[2])}, 0, 0, 0)'} if s != (1, 1, 1) else {}))
    for k, sh in enumerate(SHAPES.get(n, [])):
        rot = '1, 0, 0, 0, 1, 0, 0, 0, 1'
        if sh[0] == 'hull':
            shape, c = f.make('ConvexPolygonShape3D', points='PackedVector3Array(' + ', '.join(num(v) for p in sh[1] for v in size(p)) + ')'), (0, 0, 0)
        elif sh[0] == 'box':
            shape, c = f.make('BoxShape3D', size=size(sh[2])), size(sh[1])
        elif sh[0] == 'turned':
            a = math.radians(sh[1])
            c = size((sh[2] * math.sin(a), sh[3][1], sh[2] * math.cos(a)))
            shape = f.make('BoxShape3D', size=size(sh[4]))
            rot = ', '.join(num(v) for v in (math.cos(a), 0, math.sin(a), 0, 1, 0, -math.sin(a), 0, math.cos(a)))
        else:
            shape, c = f.make('CapsuleShape3D' if sh[0] == 'capsule' else 'CylinderShape3D', radius=sh[2] * s[0], height=sh[3] * s[1]), size(sh[1])
        f.node(f'Shape{k + 1 if k else ""}', 'CollisionShape3D', '.', transform=f'Transform3D({rot}, {", ".join(num(v) for v in c)})', shape=shape)
    if n == 'Torch':
        f.node('Flame', None, '.', scene='Scenes/Effects/TorchFlame.tscn', transform=f'Transform3D(1, 0, 0, 0, 1, 0, 0, 0, 1, 0, {num(.22 * s[0])}, {num(.38 * s[0])})')
    if n == 'FirePit':
        f.node('Flame', None, '.', scene='Scenes/Effects/PitFlame.tscn', transform=f'Transform3D(1, 0, 0, 0, 1, 0, 0, 0, 1, 0, {num(.1 * s[0])}, 0)')
    if n == 'Bell':
        f.nodes[0] = f.nodes[0].rstrip('\n') + f'\nscript = {f.use("Scripts/Arena/Bell.cs", "Script")}\n'
    f.scene(f'Scenes/Modules/{n}.tscn')

# ---------- the arena ----------


def basis(q, s):
    x, y, z, w = q[0], -q[1], -q[2], q[3]  # Unity's X is mirrored
    m = ((1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)), (2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)), (2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)))
    return [m[r][c] * s for r in range(3) for c in range(3)]


f = File()
f.node('FortressRuin', 'Node3D', script=f.use('Scripts/Arena/Arena.cs', 'Script'))
f.node('Floor', 'StaticBody3D', '.')
f.node('Shape', 'CollisionShape3D', 'Floor', transform='Transform3D(1, 0, 0, 0, 1, 0, 0, 0, 1, 0, -1, 0)', shape=f.make('CylinderShape3D', radius=60.7, height=2.))
f.node('Rim', 'StaticBody3D', '.')
for k in range(48):  # nobody leaves through a gap in the walls
    a = math.tau * k / 48
    f.node(f'Shape{k}', 'CollisionShape3D', 'Rim', transform=f'Transform3D({num(math.cos(a))}, 0, {num(math.sin(a))}, 0, 1, 0, {num(-math.sin(a))}, 0, {num(math.cos(a))}, {num(61.3 * math.sin(a))}, 10, {num(61.3 * math.cos(a))})', shape='SubResource("BoxShape3D_2")' if k else f.make('BoxShape3D', size=(8.6, 24., 1.)))
f.node('WarlordGate', 'Marker3D', '.', transform='Transform3D(-1, 0, 0, 0, 1, 0, 0, 0, -1, 0, 0.1, 49.09)')
f.node('Start', 'Marker3D', '.', transform='Transform3D(1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0.05, -26)')
seen, count = set(), {}
for i in layout['items']:
    off, t = [0, 0, 0], layout['transforms'].get(str(i['parent']))
    while t:
        off = [a + b for a, b in zip(off, t['p'])]
        t = layout['transforms'].get(str(t['parent']))
    group = i['group'] if i['group'] != 'Ruin' else 'Heart'
    if group not in seen:
        seen.add(group)
        f.node(group, 'Node3D', '.')
    k = i['kind']
    count[k] = count.get(k, 0) + 1
    s = 1 if k in FIXED or k.startswith('Candle') else i['s'][0]
    at = [a + b for a, b in zip(off, i['p'])]
    scene = f'Scenes/Modules/{k}.tscn' if k != 'Mist' else 'Scenes/Effects/Mist.tscn'
    f.node(f'{k}{count[k] if count[k] > 1 else ""}', None, group, scene=scene, transform='Transform3D(' + ', '.join(num(v) for v in (*basis(i['q'], s), -at[0], at[1], at[2])) + ')')
for k, (x, z) in enumerate(((9.45, 0), (-9.45, 0), (0, 9.45), (0, -9.45))):
    f.node(f'CandleGlow{k + 1}', 'OmniLight3D', 'Candles', transform=f'Transform3D(1, 0, 0, 0, 1, 0, 0, 0, 1, {x}, 1.84, {z})', light_color=color(1, .62, .3), light_energy=14., omni_range=12., omni_attenuation=2., script=f.use('Scripts/Arena/FireLight.cs', 'Script'))
f.scene('Scenes/Arenas/FortressRuin.tscn')

# ---------- the hour of the day ----------

f = File()
sky = f.make('ShaderMaterial', shader=f.use('Art/Shaders/dawn_sky.gdshader', 'Shader'))
env = f.make('Environment', background_mode=2, sky=f.make('Sky', sky_material=sky, radiance_size=3, process_mode=2), ambient_light_source=3, reflected_light_source=2, tonemap_mode=3, tonemap_exposure=1.27, tonemap_white=6.,
             ssao_enabled=True, ssao_radius=1.2, ssao_intensity=2.2, ssao_power=1.4, glow_enabled=True, glow_intensity=.55, glow_strength=1., glow_bloom=0., glow_blend_mode=1, glow_hdr_threshold=1.1,
             fog_enabled=True, fog_mode=1, fog_light_color=color(.21, .155, .16), fog_density=1., fog_sky_affect=0., fog_depth_curve=1., fog_depth_begin=25., fog_depth_end=230., adjustment_enabled=True, adjustment_contrast=1.1, adjustment_saturation=.94)
f.node('Dawn', 'Node3D')
f.node('Sky', 'WorldEnvironment', '.', environment=env)
d = (.9239, -.2924, -.2475)
z = tuple(-v for v in d)
x = (z[2], 0, -z[0]); n = math.hypot(*x); x = tuple(v / n for v in x)
y = (z[1] * x[2] - z[2] * x[1], z[2] * x[0] - z[0] * x[2], z[0] * x[1] - z[1] * x[0])
f.node('Sun', 'DirectionalLight3D', '.', transform='Transform3D(' + ', '.join(num(v) for r in range(3) for v in (x[r], y[r], z[r])) + ', 0, 30, 0)', light_color=color(1, .62, .4), light_energy=4.6, light_angular_distance=.5, shadow_enabled=True, shadow_opacity=.94, shadow_blur=1.2, directional_shadow_mode=2, directional_shadow_split_1=.123, directional_shadow_split_2=.293, directional_shadow_split_3=.536, directional_shadow_blend_splits=True, directional_shadow_max_distance=95.)
f.scene('Scenes/Arenas/Dawn.tscn')
print(len(where), 'materials,', len(kinds), 'modules,', len(layout['items']), 'stones')
