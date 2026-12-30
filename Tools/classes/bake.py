"""blender -b --factory-startup -P Tools/classes/bake.py -- Tools/classes/greed.json Coat

Makes one mesh of a class fit for the game: fewer triangles, a new map, and on it what the fine model shows: its colours, its roughness and
metal, its shape as a normal map, and for each spot where it lies, so that dress.py can lay the picture on it."""
import json, os, sys
import bpy
import numpy as np
from mathutils import Matrix

plan, wanted = json.load(open(sys.argv[sys.argv.index('--') + 1])), sys.argv[sys.argv.index('--') + 2]
home, mesh = plan['home'], plan['meshes'][wanted]
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.render.engine, scene.cycles.samples, scene.cycles.device = 'CYCLES', 1, 'CPU'
UP = np.array([[1, 0, 0], [0, 0, -1], [0, 1, 0]], float)  # from the axes of glTF to those of Blender
fine, light = [], []


def only(objects, active):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objects: o.select_set(True)
    bpy.context.view_layer.objects.active = active


for name, count in zip(mesh['of'], mesh['faces']):
    seen = np.load(f'{home}/bau/{name}.npz')
    part = name.rstrip('2')
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=f'{home}/teile/{part}_{plan["parts"][part]["seed"]}.glb', merge_vertices=False)
    new = [o for o in bpy.data.objects if o not in before]
    dense = next(o for o in new if o.type == 'MESH')
    dense.parent = None
    material = dense.data.materials[0]
    # Built anew from the numbers: placed, cut, and with the map of its own texture.
    from_file = dense.data
    loops = np.empty(len(from_file.loops), 'i'); from_file.loops.foreach_get('vertex_index', loops)
    uv = np.empty(len(loops) * 2, 'f'); from_file.uv_layers[0].data.foreach_get('uv', uv)
    at = np.zeros((len(from_file.vertices), 2), 'f'); at[loops] = uv.reshape(-1, 2)
    local = seen['local']
    assert len(local) == len(at), (len(local), len(at))
    p, faces = local * seen['size'] + seen['start'], seen['faces']
    if seen['mirror']: p, faces = p * (-1, 1, 1), faces[:, ::-1]
    me = bpy.data.meshes.new(name)
    me.from_pydata((p @ UP.T).tolist(), [], faces.tolist())
    me.uv_layers.new(name='UVMap').data.foreach_set('uv', at[faces.ravel()].ravel())
    me.materials.append(material)
    o = bpy.data.objects.new(name, me); scene.collection.objects.link(o)
    for old in new: bpy.data.objects.remove(old)
    only([o], o)
    bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.mesh.remove_doubles(threshold=1e-5); bpy.ops.mesh.delete_loose()
    bpy.ops.object.mode_set(mode='OBJECT'); bpy.ops.object.shade_smooth()
    fine.append(o)
    whole, thin = np.load(f'{home}/bau/{name}_sheets.npz')['place'], np.load(f'{home}/bau/{name}_sheets.npz')['faces']
    me = bpy.data.meshes.new(name + '_low'); me.from_pydata((whole @ UP.T).tolist(), [], thin.tolist())
    low = bpy.data.objects.new(name + '_low', me); scene.collection.objects.link(low)
    # Crumbs that nobody would miss
    only([low], low)
    bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT'); bpy.ops.mesh.separate(type='LOOSE'); bpy.ops.object.mode_set(mode='OBJECT')
    pieces = list(bpy.context.selected_objects)
    big = [q for q in pieces if max(q.dimensions) > .012 and len(q.data.polygons) > 60]
    print('PIECES', name, len(pieces), 'kept', len(big), sorted((len(q.data.polygons) for q in big), reverse=True)[:12])
    for q in pieces:
        if q not in big: bpy.data.objects.remove(q)
    only(big, big[0]); bpy.ops.object.join(); low = big[0]
    m = low.modifiers.new('d', 'DECIMATE'); m.ratio = min(1, count / len(low.data.polygons)); m.use_collapse_triangulate = True
    bpy.ops.object.modifier_apply(modifier='d')
    print('LOW', name, len(low.data.polygons))
    light.append(low)

only(light, light[0])
if len(light) > 1: bpy.ops.object.join()
low = light[0]
low.data.materials.clear()
bpy.ops.object.shade_smooth_by_angle(angle=np.radians(55))
bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT')


def arrange():
    bpy.ops.mesh.select_all(action='SELECT'); bpy.ops.uv.average_islands_scale()
    bpy.ops.uv.pack_islands(rotate=True, margin_method='FRACTION', margin=3 / mesh['texture'], shape_method='CONCAVE')


scene.tool_settings.use_uv_select_sync = True
bpy.ops.uv.smart_project(angle_limit=np.radians(50), island_margin=0, area_weight=0); arrange()
# Folded cloth can lie on itself there: those places are taken apart further, or one side would show the other.
bpy.ops.mesh.select_all(action='SELECT'); bpy.ops.uv.select_overlap()
bpy.ops.uv.smart_project(angle_limit=np.radians(20), island_margin=0, area_weight=0); arrange()
bpy.ops.object.mode_set(mode='OBJECT')

side = mesh['texture']
paint = bpy.data.materials.new('low'); paint.use_nodes = True; low.data.materials.append(paint)
board = paint.node_tree.nodes.new('ShaderNodeTexImage'); paint.node_tree.nodes.active = board
bake = scene.render.bake
bake.use_selected_to_active, bake.cage_extrusion, bake.max_ray_distance, bake.margin, bake.use_clear = True, .006, .016, 0, True
colours = {m: next(l for l in m.node_tree.links if l.to_socket.name == 'Base Color').from_socket for m in {o.data.materials[0] for o in fine}}


def shine(source):
    """Lets the fine model glow with something of itself."""
    for material, colour in colours.items():
        tree = material.node_tree
        for n in [n for n in tree.nodes if n.name.startswith('bake')]: tree.nodes.remove(n)
        glow = tree.nodes.new('ShaderNodeEmission'); glow.name = 'bake_glow'
        out = next(n for n in tree.nodes if n.type == 'OUTPUT_MATERIAL')
        if source == 'colour': tree.links.new(colour, glow.inputs[0])
        elif source in ('Position', 'Normal'):
            g = tree.nodes.new('ShaderNodeNewGeometry'); g.name = 'bake_geo'; tree.links.new(g.outputs[source], glow.inputs[0])
        else:
            join = tree.nodes.new('ShaderNodeCombineXYZ'); join.name = 'bake_join'
            shader = next(n for n in tree.nodes if n.type == 'BSDF_PRINCIPLED')
            for i, what in enumerate(('Roughness', 'Metallic')):
                into = shader.inputs[what]
                if into.is_linked: tree.links.new(into.links[0].from_socket, join.inputs[i])
                else: join.inputs[i].default_value = into.default_value
            tree.links.new(join.outputs[0], glow.inputs[0])
        tree.links.new(glow.outputs[0], out.inputs['Surface'])


only(fine + [low], low)
got = {}
for what, kind in (('colour', 'EMIT'), ('rough', 'EMIT'), ('Position', 'EMIT'), ('Normal', 'EMIT'), ('tangent', 'NORMAL')):
    if kind == 'EMIT': shine(what)
    image = bpy.data.images.new(what, side, side, alpha=True, float_buffer=True); image.colorspace_settings.name = 'Non-Color'
    board.image = image
    # Once from close by, so that thin cloth does not show its other side, and once from farther off for whatever that misses.
    for reach, (out, ray) in dict(near=(.0025, .007), far=(.007, .018)).items():
        bake.cage_extrusion, bake.max_ray_distance = out, ray
        bpy.ops.object.bake(type=kind)
        a = np.empty(side * side * 4, 'f'); image.pixels.foreach_get(a)
        got[what, reach] = a.reshape(side, side, 4)[::-1][..., :3].astype('f4')
    print('BAKED', what)
good = {r: (np.linalg.norm(got['Normal', r], axis=-1) > .5) & (got['tangent', r][..., 2] > .62) for r in ('near', 'far')}
got = dict({w: np.where(good['near'][..., None], got[w, 'near'], got[w, 'far']) for w in ('colour', 'rough', 'Position', 'Normal', 'tangent')}, there=good['near'] | good['far'])
# And where the light mesh itself lies: the picture is laid on that one.
bake.use_selected_to_active = False
only([low], low)
tree = paint.node_tree
glow, geo = tree.nodes.new('ShaderNodeEmission'), tree.nodes.new('ShaderNodeNewGeometry')
tree.links.new(glow.outputs[0], next(n for n in tree.nodes if n.type == 'OUTPUT_MATERIAL').inputs['Surface'])
for what in ('Position', 'Normal'):
    tree.links.new(geo.outputs[what], glow.inputs[0])
    image = bpy.data.images.new('own' + what, side, side, alpha=True, float_buffer=True); image.colorspace_settings.name = 'Non-Color'
    board.image = image
    bpy.ops.object.bake(type='EMIT')
    a = np.empty(side * side * 4, 'f'); image.pixels.foreach_get(a)
    got['own' + what] = a.reshape(side, side, 4)[::-1][..., :3] @ UP.astype('f4')
got['island'] = np.linalg.norm(got['ownNormal'], axis=-1) > .5
got['there'] &= got['island'] & (np.linalg.norm(got['Position'] @ UP.astype('f4') - got['ownPosition'], axis=-1) < .006)
for what in ('Position', 'Normal'): got[what] = got[what] @ UP.astype('f4')
me = low.data
me.calc_loop_triangles()
tri = np.empty(len(me.loop_triangles) * 3, 'i'); me.loop_triangles.foreach_get('loops', tri)
corner = np.empty(len(me.loops), 'i'); me.loops.foreach_get('vertex_index', corner)
v = np.empty(len(me.vertices) * 3, 'f'); me.vertices.foreach_get('co', v)
v = v.reshape(-1, 3) @ np.array(low.matrix_world.to_3x3()).T + np.array(low.matrix_world.translation)
n = np.empty(len(me.loops) * 3, 'f'); me.corner_normals.foreach_get('vector', n)
uv = np.empty(len(me.loops) * 2, 'f'); me.uv_layers.active.data.foreach_get('uv', uv)
uv = uv.reshape(-1, 2); uv[:, 1] = 1 - uv[:, 1]
np.savez(f'{home}/bau/{wanted}_low.npz', place=v @ UP, vertex=corner[tri], normal=(n.reshape(-1, 3) @ UP)[tri], uv=uv[tri])
np.savez(f'{home}/bau/{wanted}_maps.npz', **got)
