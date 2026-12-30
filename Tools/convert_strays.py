# The bodies of the small enemies. In their files the bones hide in spare texture channels and in a Bones.txt, both seen by
# Unity's axes; here they become a real skeleton. Run by Blender:
#   blender -b --factory-startup -P Tools/convert_strays.py -- <folder with Croucher, Wolf and Sexton> <this project>
import bpy, os, sys
from mathutils import Matrix, Quaternion, Vector

source, here = sys.argv[sys.argv.index('--') + 1:][:2]
UP = Matrix(((1, 0, 0, 0), (0, 0, -1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))  # from Godot's axes to Blender's


def godot(v): return Vector((v.x, v.z, -v.y))
def mirror(n): return Vector((-n[0], n[1], n[2]))
def turned(n): return Quaternion((n[3], n[0], -n[1], -n[2])).normalized()


def load(path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=path)
    meshes = [o for o in bpy.data.objects if o.type == 'MESH']
    assert len(meshes) == 1, path
    o, m = meshes[0], meshes[0].matrix_world.copy()
    o.parent = None
    o.data.transform(m)
    o.matrix_world.identity()
    if m.determinant() < 0: o.data.flip_normals()
    for other in list(bpy.data.objects):
        if other != o: bpy.data.objects.remove(other)
    return o


def save(path, **more):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.export_scene.gltf(filepath=path, export_format='GLB', export_image_format='NONE', export_yup=True, export_animations=False, export_apply=False, export_tangents=False, export_attributes=False, **more)


def named(o, name, material):
    o.name = o.data.name = name
    o.data.materials.clear()
    m = bpy.data.materials.new(material)
    o.data.materials.append(m)


def still(kind, name, folder, material):
    o = load(f'{source}/{kind}/{name}.fbx')
    name = name.capitalize()
    named(o, name, material)
    while len(o.data.uv_layers) > 1: o.data.uv_layers.remove(o.data.uv_layers[-1])
    pts = [godot(v.co) for v in o.data.vertices]
    print('SIZE', name, [round(min(p[i] for p in pts), 3) for i in range(3)], [round(max(p[i] for p in pts), 3) for i in range(3)])
    save(f'{here}/Art/Strays/{folder}/{name}.glb')


def body(kind):
    o = load(f'{source}/{kind}/Body.fbx')
    named(o, 'Skin', f'{kind}_Body')
    me = o.data
    lines = [l.split() for l in open(f'{source}/{kind}/Bones.txt') if l.strip()]
    bones = [(l[1], [float(n) for n in l[2:]]) for l in lines if l[0] == 'bone']

    # Which bones move a point, and how much.
    layers = [l for l in me.uv_layers]
    assert len(layers) >= 5, (kind, [l.name for l in layers])
    groups = [o.vertex_groups.new(name=n) for n, _ in bones]
    seen = {}
    for l in me.loops:
        if l.vertex_index in seen: continue
        seen[l.vertex_index] = [tuple(layers[c].data[l.index].uv) for c in range(1, 5)]
    for vertex, shares in seen.items():
        whole = sum(s for _, s in shares)
        for bone, share in shares:
            if share > 1e-4: groups[round(bone)].add([vertex], share / whole, 'ADD')
    while len(me.uv_layers) > 1: me.uv_layers.remove(me.uv_layers[-1])

    # Where every point was at rest, and which way it looked: x, y | z, normal x | normal y, z. Coats are laid out on that.
    for n in ('RestA', 'RestB', 'RestC'): me.uv_layers.new(name=n, do_init=False)
    a, b, c = me.uv_layers[1:4]
    places, normals = [godot(v.co) for v in me.vertices], [godot(v.normal) for v in me.vertices]
    for l in me.loops:
        p, n = places[l.vertex_index], normals[l.vertex_index]
        a.data[l.index].uv, b.data[l.index].uv, c.data[l.index].uv = (p[0], 1 - p[1]), (p[2], 1 - n[0]), (n[1], 1 - n[2])

    # All bones lie side by side: StrayRig puts each where it belongs.
    frame = bpy.data.objects.new('Bones', bpy.data.armatures.new('Bones'))
    bpy.context.scene.collection.objects.link(frame)
    bpy.context.view_layer.objects.active = frame
    bpy.ops.object.mode_set(mode='EDIT')
    for name, n in bones:
        bone = frame.data.edit_bones.new(name)
        bone.head, bone.tail = (0, 0, 0), (0, .1, 0)
        bone.matrix = UP @ Matrix.LocRotScale(mirror(n), turned(n[3:]), None)
    bpy.ops.object.mode_set(mode='OBJECT')
    o.parent = frame
    o.modifiers.new('Bones', 'ARMATURE').object = frame
    save(f'{here}/Art/Strays/{kind}/Body.glb', export_skins=True, export_def_bones=False, export_rest_position_armature=True)

    # What only the rig wants to know.
    number = {n: i for i, (n, _) in enumerate(bones)}
    vec = lambda v: ', '.join(f'{x + 0:.5f}' for x in v)
    many = lambda vs: 'PackedVector3Array(' + ', '.join(vec(v) for v in vs) + ')'
    props = {}
    spots = [(number[l[1]], [float(n) for n in l[2:]]) for l in lines if l[0] == 'spot']
    if spots:
        props['SpotBones'] = 'PackedInt32Array(' + ', '.join(str(i) for i, _ in spots) + ')'
        props['SpotPlaces'] = many(mirror(n) for _, n in spots)
        props['SpotWays'] = many(mirror(n[3:6]).normalized() for _, n in spots)
        props['SpotRooms'] = 'PackedFloat32Array(' + ', '.join(f'{n[6]:.5f}' for _, n in spots) + ')'
    for l in lines:
        n = [float(x) for x in l[2:]]
        if l[0] == 'joint': props[l[1].capitalize()] = f'Vector3({vec(mirror(n))})'
        if l[0] == 'length': props['TailLink'] = f'{n[0]:.5f}'
        if l[0] == 'limb': props['Arm' if l[1] == 'arm' else 'Leg'] = f'Vector3({vec(n)})'
    wicks = [mirror([float(n) for n in l[2:]]) for l in lines if l[0] == 'wick']
    if wicks: props['Wicks'] = many(wicks)
    text = '[gd_resource type="Resource" script_class="StrayShape" format=3]\n\n[ext_resource type="Script" path="res://Scripts/Strays/StrayShape.cs" id="1"]\n'
    text += f'[ext_resource type="PackedScene" path="res://Art/Strays/{kind}/Body.glb" id="2"]\n'
    if wicks: text += f'[ext_resource type="PackedScene" path="res://Art/Strays/{kind}/Crest.glb" id="3"]\n'
    props['Body'] = 'ExtResource("2")'
    if wicks: props['Crest'] = 'ExtResource("3")'
    text += '\n[resource]\nscript = ExtResource("1")\n' + ''.join(f'{k} = {v}\n' for k, v in props.items())
    open(f'{here}/Art/Strays/{kind}/{kind}.tres', 'w', newline='\n').write(text)
    print('BODY', kind, len(bones), 'bones', len(me.vertices), 'points', max(len([g for g in v.groups]) for v in me.vertices))


for kind in ('Croucher', 'Wolf', 'Sexton'): body(kind)
for name in ('eye', 'lid', 'mound'): still('Croucher', name, 'Eye', 'Eye_Ball' if name == 'eye' else 'Eye_Lid')
still('Wolf', 'Crest', 'Wolf', 'Wolf_Crest')
