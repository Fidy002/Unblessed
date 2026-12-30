# The land and the arenas in it, written once from what the Unity project had: pictures, models, materials, modules, arenas.
# From then on the .tres and .tscn files are the truth and are changed in Godot. Running this again overwrites them.
# Needs Pillow, numpy and PyYAML.   build_world.py <unity Assets>
import json, math, os, re, shutil, struct, sys
import numpy as np
from PIL import Image
from scene_files import *
from unity_prefabs import Unity, walk, turned
from wall_shapes import wall_shapes

unity = Unity(sys.argv[1])
A = unity.assets + '/Art/'
models = json.load(open(here + '/Tools/models.json'))
P = unity.assets + '/Prefabs/'
L = 1.8181818
IMPORT = lambda path, mode, normal, extra='': f'''[remap]

importer="texture"
type="CompressedTexture2D"

[deps]

source_file="res://{path}"

[params]

compress/mode={mode}
compress/normal_map={1 if normal else 2}
mipmaps/generate=true
roughness/mode=1
process/fix_alpha_border=false
detect_3d/compress_to=0
'''


def picture(source, path, normal=False, change=None):
    os.makedirs(os.path.dirname(f'{here}/{path}'), exist_ok=True)
    if change: change(Image.open(source)).save(f'{here}/{path}')
    else: shutil.copyfile(source, f'{here}/{path}')
    write(path + '.import', IMPORT(path, 2, normal))


def orm(smooth):
    def make(i):
        a = np.asarray(i.convert('RGBA')).astype(np.float32)
        return Image.fromarray(np.stack([a[..., 1], 255 - a[..., 3] * smooth, a[..., 0]], -1).clip(0, 255).astype(np.uint8))
    return make


# ---------- pictures ----------

C, T = 'Art/Land/Textures/Cliff_', 'Art/Arenas/Textures/'
picture(A + 'Land/Textures/Cliff_Color.jpg', C + 'Color.jpg')
picture(A + 'Land/Textures/Cliff_Normal.jpg', C + 'Normal.jpg', True)
picture(A + 'Land/Textures/Cliff_Mask.png', C + 'ORM.png', change=orm(.6))
def deep(i):  # see relief.gdshader: nothing of it is in the mesh
    a = 255 - np.asarray(i.convert('L'))
    return Image.fromarray(np.stack([a, a, a * 0], -1))


picture(A + 'Land/Textures/Cliff_Height.jpg', C + 'Relief.png', change=deep)
for n in ('Molten_Color', 'Rust_Color', 'Rust_Normal', 'Shine_Color'): picture(f'{A}Arenas/Textures/{n}.png', f'{T}{n}.png', 'Normal' in n)

# ---------- materials ----------

M = 'Art/Arenas/Materials/'


def relief(name, of, tint=(1, 1, 1), depth=0., tile=1., wear=0., vary=.5, folder=M, source='Art/Ruins/Textures/', bump=1.25):
    f = File()
    tex = lambda what: f.use(f'{source}{of}_{what}', 'Texture2D')
    p = dict(resource_name=f'"{name}"', shader=f.use('Art/Shaders/relief.gdshader', 'Shader'))
    p |= {'shader_parameter/' + k: v for k, v in dict(tint=color(*tint), colour_map=tex('Color.jpg'), orm_map=tex('ORM.png'), normal_map=tex('Normal.jpg'), relief_map=tex('Relief.png'), tile=tile, bump=bump, depth=depth, wear=wear, vary=vary).items()}
    f.resource(f'{folder}{name}.tres', 'ShaderMaterial', **p)
    where[name] = f'{folder}{name}.tres'


relief('Cliff', 'Cliff', depth=.35, vary=.6, folder='Art/Land/', source='Art/Land/Textures/')
for large in ('', 'Large'):
    t = 2. if large else 1.
    for n, of, tint in (('ChapelStone', 'Masonry', (1.3, 1.17, .97)), ('ChapelTrim', 'Paving', (1.55, 1.38, 1.12)), ('ChapelFloor', 'Paving', (1.2, 1.06, .88)),
                        ('SootStone', 'Masonry', (.66, .58, .55)), ('SootTrim', 'Paving', (.78, .7, .66)), ('SootFloor', 'Paving', (.7, .65, .63)), ('Earth', 'Mud', (1.5, 1.47, 1.45)), ('AshGround', 'Mud', (1.15, 1.25, 1.38))):
        if of == 'Mud': stone(n + large, of, tint, tile=t, folder=M)
        else: relief(n + large, of, tint, {'Masonry': .07, 'Paving': .05}[of], t, 0. if 'Floor' in n else .4)
    for n, tint, metal, rough, bump in (('Rust', (1, 1, 1), .35, .68, 1.), ('OldBronze', (.75, 1.1, .9), .55, .58, .8)):
        f = File()
        f.resource(f'{M}{n}{large}.tres', 'StandardMaterial3D', resource_name=f'"{n}{large}"', albedo_color=color(*tint), albedo_texture=f.use(T + 'Rust_Color.png', 'Texture2D'), metallic=metal, roughness=rough, normal_enabled=True, normal_scale=bump, normal_texture=f.use(T + 'Rust_Normal.png', 'Texture2D'), texture_filter=5, uv1_scale=(t, t, t))
        where[n + large] = f'{M}{n}{large}.tres'


def glowing(name, tint, rough, glow, energy=1., by=None):
    f = File()
    more = dict(emission_operator=1, emission_texture=f.use(T + by, 'Texture2D')) if by else {}
    f.resource(f'{M}{name}.tres', 'StandardMaterial3D', resource_name=f'"{name}"', albedo_color=color(*tint), roughness=rough, emission_enabled=True, emission=color(*glow), emission_energy_multiplier=energy, texture_filter=5, **more)
    where[name] = f'{M}{name}.tres'


glowing('Wax', (.6, .49, .33), .52, (.022, .01, .003))
glowing('WaxRed', (.34, .045, .035), .38, (.03, .004, .002))
glowing('WaxLit', (.6, .49, .33), .52, (.75, .28, .065), by='Shine_Color.png')
glowing('WaxRedLit', (.3, .04, .03), .45, (.5, .07, .02), by='Shine_Color.png')
glowing('CandleFlame', (0, 0, 0), 1., (1, .405, .09), 4.2)
glowing('Molten', (.02, .015, .012), .75, (1, 1, 1), 5., by='Molten_Color.png')
# Emission is multiplied with the picture only if the colour itself is white, see emission_operator.
f = File()
f.resource('Art/Props/Bark.tres', 'StandardMaterial3D', resource_name='"Bark"', albedo_color=color(.5, .5, .54), albedo_texture=f.use('Art/Props/Wood_Color.jpg', 'Texture2D'), roughness=.88, normal_enabled=True, normal_texture=f.use('Art/Props/Wood_Normal.jpg', 'Texture2D'), texture_filter=5)
where['Bark'] = 'Art/Props/Bark.tres'
for n in ('Wood', 'Hoop', 'Clay'): where[n] = f'Art/Props/{n}.tres'
for n in ('Statue', 'Masonry', 'Paving', 'FortWall', 'FortTrim', 'Iron'): where[n] = f'Art/Ruins/Materials/{n}.tres'

# ---------- models ----------


def bring(path, materials):
    mats = ',\n'.join(f'"{n}": {{\n"use_external/enabled": true,\n"use_external/path": "res://{where[n]}"\n}}' for n in materials)
    write(path + '.import', f'''[remap]

importer="scene"
importer_version=1
type="PackedScene"

[deps]

source_file="res://{path}"

[params]

nodes/apply_root_scale=true
nodes/root_scale=1.0
meshes/ensure_tangents=true
meshes/generate_lods=true
meshes/create_shadow_meshes=true
meshes/light_baking=0
animation/import=false
_subresources={{
"materials": {{
{mats}
}}
}}
gltf/naming_version=2
gltf/embedded_image_handling=1
''')


for n in ('Crate', 'Barrel', 'Urn', 'Statue'):
    for s in ('', 'Shards'): bring(f'Art/Props/{n}{s}.glb', models[n + s]['materials'])
for n in ('TreeA', 'TreeB', 'TreeC'): bring(f'Art/Props/{n}.glb', ['Bark'])
bring('Art/Props/ChainLink.glb', [])


def glb(path, mesh, names):
    """One mesh, one surface for each material. Godot's X is Unity's mirrored, which would leave every triangle inside out: so its corners change places too."""
    blob, views, access, parts = b'', [], [], []
    def put(a, kind, target, **more):
        nonlocal blob
        a = np.ascontiguousarray(a)
        views.append(dict(buffer=0, byteOffset=len(blob), byteLength=a.nbytes, target=target))
        access.append(dict(bufferView=len(views) - 1, componentType=5125 if a.dtype == np.uint32 else 5126, count=len(a), type=kind, **more))
        blob += a.tobytes() + b'\0' * (-a.nbytes % 4)
        return len(access) - 1
    mirror = np.array([-1, 1, 1], np.float32)
    for k, sub in enumerate(mesh['subs']):
        if not len(sub): continue
        used, index = np.unique(sub.reshape(-1, 3)[:, [0, 2, 1]], return_inverse=True)
        p = (mesh['points'][used] * mirror).astype(np.float32)
        a = dict(POSITION=put(p, 'VEC3', 34962, min=p.min(0).tolist(), max=p.max(0).tolist()), NORMAL=put((mesh['normals'][used] * mirror).astype(np.float32), 'VEC3', 34962))
        if mesh['uvs'] is not None: a['TEXCOORD_0'] = put((mesh['uvs'][used][:, :2] * [1, -1] + [0, 1]).astype(np.float32), 'VEC2', 34962)
        parts.append(dict(attributes=a, indices=put(index.reshape(-1).astype(np.uint32), 'SCALAR', 34963), material=k))
    name = os.path.basename(path)[:-4]
    head = json.dumps(dict(asset=dict(version='2.0'), scene=0, scenes=[dict(nodes=[0])], nodes=[dict(mesh=0, name=name)], meshes=[dict(name=name, primitives=parts)], materials=[dict(name=n) for n in names], accessors=access, bufferViews=views, buffers=[dict(byteLength=len(blob))])).encode()
    head += b' ' * (-len(head) % 4)
    os.makedirs(os.path.dirname(f'{here}/{path}'), exist_ok=True)
    with open(f'{here}/{path}', 'wb') as out:
        out.write(struct.pack('<III', 0x46546C67, 2, 28 + len(head) + len(blob)) + struct.pack('<II', len(head), 0x4E4F534A) + head + struct.pack('<II', len(blob), 0x004E4942) + blob)
    bring(path, names)


# ---------- effects ----------

f = File()
fade = f.make('GradientTexture1D', gradient=f.make('Gradient', offsets='PackedFloat32Array(0, 0.35, 0.6, 1)', colors='PackedColorArray(1, 1, 1, 0, 1, 1, 1, 1, 1, 1, 1, 0.65, 1, 1, 1, 0)'))
way = (.9239 * .05, -.2924 * .05, -.2475 * .05)
p = f.make('ParticleProcessMaterial', emission_shape=6, emission_ring_axis=(0, 1, 0), emission_ring_height=.1, emission_ring_radius=47.27, emission_ring_inner_radius=9.45, direction=tuple(v * 20 for v in way), spread=0., initial_velocity_min=.05, initial_velocity_max=.05, gravity=(0, 0, 0), scale_min=3.08, scale_max=5.88, color=color(1, .6, .36, .07), color_ramp=fade)
q = f.make('QuadMesh', size=(1, 5.5), material=f.make('StandardMaterial3D', transparency=1, blend_mode=1, cull_mode=2, shading_mode=0, vertex_color_use_as_albedo=True, disable_fog=True, albedo_texture=f.use('Art/Effects/Shaft.png', 'Texture2D'), proximity_fade_enabled=True, proximity_fade_distance=1.5))
f.node('Beams', 'GPUParticles3D', cast_shadow=0, amount=36, lifetime=12., randomness=.25, preprocess=12., visibility_aabb='AABB(-60, -25, -60, 120, 50, 120)', transform_align=3, process_material=p, draw_pass_1=q)
f.scene('Scenes/Effects/Beams.tscn')

f = File()
shade = f.make('GradientTexture1D', gradient=f.make('Gradient', offsets='PackedFloat32Array(0, 0.12, 0.6, 1)', colors='PackedColorArray(1, 0.72, 0.5, 0, 1, 0.76, 0.56, 1, 1, 1, 1, 0.88, 1, 1, 1, 0)'))
wide = f.make('CurveTexture', curve=f.make('Curve', _limits='[0.0, 3.0, 0.0, 1.0]', _data='[Vector2(0, 0.5), 0.0, 1.9, 0, 1, Vector2(1, 2.4), 1.9, 0.0, 1, 0]', point_count=2))
p = f.make('ParticleProcessMaterial', emission_shape=1, emission_sphere_radius=.4, direction=(0, 1, 0), spread=7., initial_velocity_min=1.1, initial_velocity_max=1.7, gravity=(-.16, 0, 0), angle_min=0., angle_max=360., scale_min=2., scale_max=3.2, scale_curve=wide, color=color(.11, .09, .085, .55), color_ramp=shade)
q = f.make('QuadMesh', material=f.make('StandardMaterial3D', transparency=1, shading_mode=0, vertex_color_use_as_albedo=True, albedo_texture=f.use('Art/Effects/Mist.png', 'Texture2D'), billboard_mode=3, billboard_keep_scale=True, proximity_fade_enabled=True, proximity_fade_distance=1.5))
f.node('Smoke', 'GPUParticles3D', cast_shadow=0, amount=29, lifetime=9., randomness=.3, preprocess=9., visibility_aabb='AABB(-18, -4, -8, 26, 30, 16)', process_material=p, draw_pass_1=q)
f.scene('Scenes/Effects/Smoke.tscn')

pit = open(here + '/Scenes/Effects/TorchFlame.tscn', encoding='utf-8').read()


def flame(name, size, energy, reach):
    """Like a torch, in another size."""
    k = size / .87
    s = pit.replace('"TorchFlame"', f'"{name}"')
    for key in ('emission_sphere_radius', 'initial_velocity_min', 'initial_velocity_max'):
        s = re.sub(rf'^{key} = ([\d.]+)', lambda m: f'{key} = {num(float(m[1]) * k)}', s, flags=re.M)
    s = re.sub(r'^(scale_(?:min|max)) = ([\d.]+)', lambda m: m[0] if float(m[2]) < .1 else f'{m[1]} = {num(float(m[2]) * k)}', s, flags=re.M)
    s = re.sub(r'^light_energy = .*', f'light_energy = {num(energy)}', s, flags=re.M)
    s = re.sub(r'^omni_range = .*', f'omni_range = {num(reach)}', s, flags=re.M)
    s = re.sub(r'(name="Glow".*\n)transform = .*', rf'\1transform = Transform3D(1, 0, 0, 0, 1, 0, 0, 0, 1, 0, {num(size * 1.25)}, 0.6)', s)
    write(f'Scenes/Effects/{name}.tscn', s)


flame('CampFlame', 1., 48., 22.)
flame('FurnaceFlame', 1.2 * L, 39.67, 16.36)

# ---------- from a Unity prefab to nodes ----------

TURN = lambda q: basis(q, 1.)


def place(at, turn=(0, 0, 0, 1), size=1.):
    s = size if isinstance(size, (list, tuple)) else [size] * 3
    b = basis(turn, 1.)
    return 'Transform3D(' + ', '.join(num(v) for v in (*[b[r * 3 + c] * s[c] for r in range(3) for c in range(3)], -at[0], at[1], at[2])) + ')'


def put(n, at, turn, size):
    """Where something in n lies as its parent sees it."""
    m = turned(turn)
    p = np.array(at) + m @ (np.array(size) * n['at'])
    x, y, z, w = turn
    a, b, c, d = n['turn']
    q = (w * a + x * d + y * c - z * b, w * b - x * c + y * d + z * a, w * c + x * b - y * a + z * d, w * d - x * a - y * b - z * c)
    return p.tolist(), q, [s * t for s, t in zip(size, n['size'])]


def light(f, g, parent, at, name):
    far = float(g['m_Range'])
    c = g['m_Color']
    f.node(name, 'OmniLight3D', parent, transform=place(at), light_color=color(c['r'], c['g'], c['b']), light_energy=float(g['m_Intensity']), light_specular=.5, omni_range=far, omni_attenuation=2., shadow_enabled=int(g['m_Shadows']['m_Type']) > 0, script=f.use('Scripts/Arena/FireLight.cs', 'Script'), distance_fade_enabled=True, distance_fade_begin=max(70., far * 5), distance_fade_length=30.)


def fill(f, root, path, kind=None):
    """Everything that is not a model: what one runs into, walks around, lights and smoke."""
    count = {}
    def name(n):
        count[n] = count.get(n, 0) + 1
        return n + (str(count[n]) if count[n] > 1 else '')
    def visit(n, at, turn, size):
        for k, g, _ in n['parts']:
            if k == 65:
                m = turned(turn)
                c = np.array(at) + m @ (np.array(size) * [float(g['m_Center'][a]) for a in 'xyz'])
                f.node(name('Shape'), 'CollisionShape3D', '.', transform=place(c, turn), shape=f.make('BoxShape3D', size=tuple(float(g['m_Size'][a]) * s for a, s in zip('xyz', size))))
            elif k == 136:
                c = np.array(at) + turned(turn) @ (np.array(size) * [float(g['m_Center'][a]) for a in 'xyz'])
                f.node(name('Shape'), 'CollisionShape3D', '.', transform=place(c, turn), shape=f.make('CapsuleShape3D', radius=float(g['m_Radius']) * size[0], height=float(g['m_Height']) * size[1]))
            elif k == 64: f.node(name('Shape'), 'CollisionShape3D', '.', transform=place(at, turn), shape=f.make('CylinderShape3D', radius=size[0], height=2 * size[1]))  # Unity's cylinder
            elif k == 108: light(f, g, '.', at, name('Glow'))
            elif k == 114 and unity.name(g['m_Script']) == 'Pillar' and n is not root:
                f.node(name('Foot'), 'Marker3D', '.', groups=['pillar'], transform=place(at), **{'metadata/radius': float(g['radius']) * size[0]}, **({'metadata/hollow': True} if int(g['hollow']) else {}))
        if n['name'] == 'Smoke': f.node(name('Smoke'), None, '.', scene='Scenes/Effects/Smoke.tscn', transform=place(at, size=1.3 if at[1] > 21 else 1.))
        elif n['name'] == 'Flame': f.node(name('Flame'), None, '.', scene='Scenes/Effects/FurnaceFlame.tscn', transform=place(at))
        else:
            for c in n['children']: visit(c, *put(c, at, turn, size))
    visit(root, [0, 0, 0], [0, 0, 0, 1], [1, 1, 1])


def pillar(n):
    g = next((g for k, g, _ in n['parts'] if k == 114 and unity.name(g['m_Script']) == 'Pillar'), None)
    return dict(groups=['pillar'], **{'metadata/radius': float(g['radius'])}, **({'metadata/hollow': True} if int(g['hollow']) else {})) if g else {}


def solid(n): return any(k in (64, 65, 136) for m in walk(n) for k, _, _ in m['parts'])


done, drawn = {}, {}  # what a module looks like: its scene, its model


def module(style, n):
    """The scene for this instance. Some of a kind have larger pictures or brighter lights than the others."""
    kind = os.path.basename(n['prefab'])[:-7]
    mats = [unity.name(m) for k, g, _ in n['parts'] if k == 23 for m in g['m_Materials']]
    key = (style, kind, tuple(mats), tuple(round(float(g['m_Range']), 2) for m in walk(n) for k, g, _ in m['parts'] if k == 108))
    if key in done: return done[key]
    same = sum(k[:2] == key[:2] for k in done)
    title = kind + ('' if not same else 'Large' if same == 1 else str(same))
    mesh = next(g['m_Mesh'] for k, g, _ in n['parts'] if k == 33)
    look = drawn.setdefault((style, kind, tuple(mats)), f'Art/Arenas/{style}/{title}.glb')
    if look.endswith(f'/{title}.glb'): glb(look, unity.mesh(unity.path(mesh)), mats)
    f = File()
    f.node(title, 'StaticBody3D' if solid(n) else 'Node3D', **pillar(n))
    f.node('Model', None, '.', scene=look)
    fill(f, n, title)
    done[key] = f'Scenes/Modules/{style}/{title}.tscn'
    f.scene(done[key])
    return done[key]


# ---------- things in the land ----------


def breakable(name, stuff, high, wide, below, shape):
    f = File()
    f.node(name, 'StaticBody3D', script=f.use('Scripts/World/Breakable.cs', 'Script'), Pieces=f.use(f'Art/Props/{name}Shards.glb', 'PackedScene'), Of=stuff, Height=high, Wide=wide, Below=below)
    f.node('Model', None, '.', scene=f'Art/Props/{name}.glb')
    s = f.make('BoxShape3D', size=(.96, high, .96)) if shape == 'box' else f.make('CapsuleShape3D', radius=wide * .95, height=high)
    f.node('Shape', 'CollisionShape3D', '.', transform=place((0, high / 2, 0)), shape=s)
    f.scene(f'Scenes/Modules/{name}.tscn')


breakable('Crate', 0, .95, .5, 0., 'box')
breakable('Barrel', 0, 1.12, .43, 0., '')
breakable('Urn', 1, .9, .34, 0., '')
breakable('Statue', 2, 3.1, .65, 1., '')
for n in 'ABC':
    f = File()
    f.node('Tree' + n, 'StaticBody3D', groups=['pillar'], **{'metadata/radius': .5})
    f.node('Model', None, '.', scene=f'Art/Props/Tree{n}.glb')
    f.node('Shape', 'CollisionShape3D', '.', transform=place((0, 1.2, 0)), shape=f.make('CapsuleShape3D', radius=.27, height=3.))
    f.scene(f'Scenes/Land/Tree{n}.tscn')

# The arenas are built of larger stones than what stands alone between them. See convert_models.py and carve_stones.py.
for n in ('WallRuinA', 'WallRuinB', 'WallRuinC', 'ColumnBrokenA', 'ColumnBrokenB', 'Pedestal'):
    raw = open(f'{here}/Art/Land/Models/{n}.glb', 'rb').read()
    bring(f'Art/Land/Models/{n}.glb', [m['name'] for m in json.loads(raw[20:20 + struct.unpack('<I', raw[12:16])[0]])['materials']])
    f = File()
    f.node(n, 'StaticBody3D', **({} if n[0] == 'W' else dict(groups=['pillar'], **{'metadata/radius': 1.2 if n == 'Pedestal' else 1.})))
    f.node('Model', None, '.', scene=f'Art/Land/Models/{n}.glb')
    if n[0] == 'W': shapes = [('ConvexPolygon', (0, 0, 0), dict(points='PackedVector3Array(' + ', '.join(num(v) for q in piece for v in q) + ')')) for piece in wall_shapes(n, True)]
    elif n == 'Pedestal': shapes = [('Box', (0, .62, 0), dict(size=(1.8, 1.24, 1.8)))]
    else: shapes = [('Box', (0, .28, 0), dict(size=(1.75, .56, 1.75))), ('Capsule', (0, 1.4 if n[-1] == 'A' else 2.4, 0), dict(radius=.58, height=2.8 if n[-1] == 'A' else 4.8))]
    for k, (kind, at, props) in enumerate(shapes): f.node(f'Shape{k + 1 if k else ""}', 'CollisionShape3D', '.', transform=place(at), shape=f.make(kind + 'Shape3D', **props))
    f.scene(f'Scenes/Land/{n}.tscn')

f = File()
f.node('CampFire', 'Node3D', groups=['pillar'], **{'metadata/radius': 1.1})
f.node('FirePit', None, '.', scene='Art/Ruins/Models/FirePit.glb')
f.node('Flame', None, '.', scene='Scenes/Effects/CampFlame.tscn', transform=place((0, .1, 0)))
f.scene('Scenes/Land/CampFire.tscn')

# A bell with its mouth up, sunk in to its lip. In it glows what it throws with.
f = File()
glow = f.make('StandardMaterial3D', albedo_color=color(.02, .015, .012), roughness=.75, emission_enabled=True, emission=color(1, 1, 1), emission_operator=1, emission_energy_multiplier=2.2, emission_texture=f.use(T + 'Molten_Color.png', 'Texture2D'), uv1_scale=(2, 2, 2))
g = f.make('GradientTexture1D', use_hdr=True, gradient=f.make('Gradient', offsets='PackedFloat32Array(0, 0.05, 0.75, 1)', colors='PackedColorArray(1, 1, 1, 0, 1, 1, 1, 1, 1, 0.45, 0.2, 0.8, 1, 0.3, 0.1, 0)'))
p = f.make('ParticleProcessMaterial', emission_shape=1, emission_sphere_radius=.7, direction=(0, 1, 0), spread=0., scale_min=.03, scale_max=.075, color=color(1, .6, .25), color_ramp=g)
q = f.make('QuadMesh', material=f.make('StandardMaterial3D', transparency=1, blend_mode=1, shading_mode=0, vertex_color_use_as_albedo=True, disable_fog=True, albedo_color=color(4, 1.8, .6), albedo_texture=f.use('Art/Effects/Spark.png', 'Texture2D'), billboard_mode=3, billboard_keep_scale=True))
f.node('JumpPad', 'Node3D', script=f.use('Scripts/World/JumpPad.cs', 'Script'))
f.node('Cup', 'Node3D', '.')
k = 1.3 / 1.708
f.node('Bell', None, 'Cup', scene='Art/Ruins/Models/Bell.glb', transform=f'Transform3D({num(k)}, 0, 0, 0, {num(-k)}, 0, 0, 0, {num(-k)}, 0, {num(.3 - 6.6 * k)}, 0)')
f.node('Glow', 'MeshInstance3D', 'Cup', cast_shadow=0, transform=place((0, .1, 0)), mesh=f.make('CylinderMesh', top_radius=1.12, bottom_radius=1.12, height=.04, radial_segments=32, rings=1, material=glow))
f.node('Light', 'OmniLight3D', '.', transform=place((0, .9, 0)), light_color=color(1, .5, .2), light_energy=9., omni_range=9., omni_attenuation=2., script=f.use('Scripts/Arena/FireLight.cs', 'Script'), distance_fade_enabled=True, distance_fade_begin=80., distance_fade_length=30.)
f.node('Embers', 'GPUParticles3D', '.', cast_shadow=0, amount=60, lifetime=1.5, randomness=.15, transform=place((0, .3, 0)), process_material=p, draw_pass_1=q)
f.scene('Scenes/Land/JumpPad.tscn')

# ---------- arenas ----------

SMALL = ('Rubble', 'Clutter', 'Small')
BAKED = dict(Banner=L, Bell=L, Pedestal=L, Torch=1.45)  # modules that have their size already


def arena(style):
    root = unity.tree(f'{P}Arenas/{style}.prefab')
    f = File()
    ground = f'Art/Arenas/{style}/Ground.bytes'
    os.makedirs(f'{here}/Art/Arenas/{style}', exist_ok=True)
    shutil.copyfile(f'{A}Arenas/{style}/Ground.bytes', f'{here}/{ground}')
    f.node(style, 'Node3D', script=f.use('Scripts/Arena/Arena.cs', 'Script'), GroundMap=f'"res://{ground}"')
    f.node('Floor', 'StaticBody3D', '.')
    f.node('Shape', 'CollisionShape3D', 'Floor', transform=place((0, -1, 0)), shape=f.make('CylinderShape3D', radius=60.7, height=2.))
    beams = next(g for g in root['children'] if g['name'] == 'Beams')
    f.node('Beams', None, '.', scene='Scenes/Effects/Beams.tscn', transform=place(beams['at']))
    f.node('Mirror', 'ReflectionProbe', '.', transform=place((0, 6, 0)), intensity=.8, blend_distance=8., max_distance=200., size=(136, 60, 136), origin_offset=(0, -2.5, -20), enable_shadows=True, ambient_mode=0)
    count = {}
    aside = 'Transform3D(-0.471, 0, -0.882, 0, 1, 0, 0.882, 0, -0.471, 30, -0.16, 16)' if style == 'Foundry' else None  # where its bell stands since it has a guardian
    for g in root['children']:
        if g['name'] in ('Warlord Gate', 'Beams'): continue
        assert g['at'] == [0, 0, 0] and g['size'] == [1, 1, 1], g['name']
        f.node(g['name'], 'Node3D', '.', groups=['detail'] if g['name'] in SMALL else None)
        for n in g['children']:
            kind = os.path.basename(n['prefab'])[:-7] if n['prefab'] else n['name']
            count[kind] = count.get(kind, 0) + 1
            title, where_ = kind + (str(count[kind]) if count[kind] > 1 else ''), place(n['at'], n['turn'], n['size'])
            if kind == 'Floor': continue
            if kind == 'Bell' and aside:
                f.node('BellArch', None, g['name'], scene='Scenes/Modules/Foundry/BellArch.tscn', transform='Transform3D(-0.856364, 0, -1.603637, 0, 1.818182, 0, 1.603637, 0, -0.856364, 30, -0.16, 16)')
                f.node(title, None, g['name'], scene='Scenes/Modules/Bell.tscn', transform=aside)
                continue
            if kind == 'HangingChain':
                s = next(p for k, p, _ in n['parts'] if k == 114)
                f.node(title, 'MultiMeshInstance3D', g['name'], transform=where_, script=f.use('Scripts/World/HangingChain.cs', 'Script'), LinkSize=float(s['linkSize']), Slack=float(s['slack']), Link=f.use('Art/Props/ChainLink.glb', 'PackedScene'), Look=f.use('Art/Ruins/Materials/Iron.tres', 'Material'))
                end = next(c for c in n['children'] if c['name'] == 'End')
                f.node('End', 'Marker3D', f'{g["name"]}/{title}', transform=place(end['at']))
            elif not n['prefab']:
                p = pillar(n)
                f.node(title, 'Marker3D', g['name'], transform=where_, **p)
            elif f'/Arenas/{style}/' in n['prefab']: f.node(title, None, g['name'], scene=module(style, n), transform=where_)
            else:
                k = BAKED.get(kind, 1.)
                scene = 'Scenes/Effects/Mist.tscn' if kind == 'Mist' else f'Scenes/{"Land" if kind.startswith("Tree") else "Modules"}/{kind}.tscn'
                f.node(title, None, g['name'], scene=scene, transform=place(n['at'], n['turn'], n['size'][0] / k))
    f.scene(f'Scenes/Arenas/{style}.tscn')
    print(style, sum(count.values()), 'stones')


arena('Chapel')
arena('Foundry')

# ---------- the world ----------

f = File()
scenes = lambda folder, names: 'Array[PackedScene]([' + ', '.join(f.use(f'Scenes/{folder}/{n}.tscn', 'PackedScene') for n in names) + '])'
ruin, chapel, foundry = (f.use(f'Scenes/Arenas/{n}.tscn', 'PackedScene') for n in ('FortressRuin', 'Chapel', 'Foundry'))
f.node('World', 'Node3D', script=f.use('Scripts/World/World.cs', 'Script'), Styles=f'Array[PackedScene]([{ruin}, {chapel}, null, {foundry}])',
       Rocks=scenes('Modules', [f'Rock{k}' for k in range(1, 7)]), Trees=scenes('Land', ['TreeA', 'TreeB', 'TreeC']), Walls=scenes('Land', ['WallRuinA', 'WallRuinB', 'WallRuinC']), Columns=scenes('Land', ['ColumnBrokenA', 'ColumnBrokenB']),
       Clutter=scenes('Modules', ['Crate', 'Barrel', 'Urn']), Fire=f.use('Scenes/Land/CampFire.tscn', 'PackedScene'), Pedestal=f.use('Scenes/Land/Pedestal.tscn', 'PackedScene'), Statue=f.use('Scenes/Modules/Statue.tscn', 'PackedScene'), Pad=f.use('Scenes/Land/JumpPad.tscn', 'PackedScene'), Candle=f.use('Scenes/Biomes/Votive.tscn', 'PackedScene'), Wet=f.use('Art/Biomes/CliffCoast.tres', 'Material'))
f.node('Ground', 'Node3D', '.', script=f.use('Scripts/World/Ground.cs', 'Script'), Look=f.use('Art/Land/Ground.tres', 'Material'))
lands = ('Rye', 'Forest', 'Heath', 'Salt', 'Ash', 'Snow', 'Shore')
f.node('Climate', 'Node3D', '.', script=f.use('Scripts/World/Climate.cs', 'Script'), process_priority=11, Moods='Array[Object]([' + ', '.join(f.use(f'Data/Moods/{n}.tres', 'Resource') for n in lands) + '])', Drifts=scenes('Biomes', [f'Drift{n}' for n in lands]))
f.node('Sea', 'MeshInstance3D', '.', script=f.use('Scripts/World/Sea.cs', 'Script'), Look=f.use('Art/Land/Sea.tres', 'Material'), Spray=f.use('Scenes/Effects/Spray.tscn', 'PackedScene'), Surf=f.use('Music/Surf.wav', 'AudioStream'))
f.node('Hollows', None, '.', scene='Scenes/Effects/Hollows.tscn')
f.node('Vermin', 'MultiMeshInstance3D', '.', script=f.use('Scripts/World/Vermin.cs', 'Script'))
f.scene('Scenes/World.tscn')
print(len(done), 'modules')
