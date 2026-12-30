"""The lever beside a portcullis, and the step before the sill of its gate.
blender -b --factory-startup -P Tools/build_lever.py -- <this project>
Metres, as Godot sees it: up is Y, whoever pulls it stands in +Z. LeverArm lies along +Z and turns around its own origin."""
import bpy, bmesh, math, os, random, sys
from mathutils import Matrix, Vector

OUT = sys.argv[sys.argv.index('--') + 1] + '/Art/Ruins/Models/'
TO = Matrix(((1, 0, 0), (0, 0, -1), (0, 1, 0))).to_4x4()  # from Godot's axes to Blender's
REPEAT = {'FortTrim': 2.4, 'Iron': 1., 'Wood': .8}  # metres until a picture repeats
random.seed(7)


def start():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    return {n: bpy.data.materials.new(n) for n in REPEAT}


def add(parts, bm, name, bevel, smooth=False):
    if bevel:
        sharp = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle() > .6]
        bmesh.ops.bevel(bm, geom=sharp, offset=bevel, segments=2, profile=.6, affect='EDGES', clamp_overlap=True)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    for f in bm.faces: f.smooth = smooth
    parts.append((bm, name))


def block(parts, name, low, high, bevel=.02, taper=1., rough=0.):
    """taper: how wide it is at the top, compared to its foot."""
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1)
    mid, size = (Vector(low) + Vector(high)) / 2, Vector(high) - Vector(low)
    if rough: bmesh.ops.subdivide_edges(bm, edges=bm.edges[:], cuts=3, use_grid_fill=True)
    for v in bm.verts:
        t = 1 + (taper - 1) * (v.co.y + .5)
        v.co = Vector((mid.x + v.co.x * size.x * t, mid.y + v.co.y * size.y, mid.z + v.co.z * size.z * t))
        if rough: v.co += Vector(random.uniform(-rough, rough) for _ in range(3))
    add(parts, bm, name, bevel)


def rod(parts, name, axis, rings, sides=14, bevel=0.):
    """rings: how far along the axis, and how thick there."""
    bm = bmesh.new()
    along = Vector(axis)
    a = Vector((0, 1, 0)) if abs(along.y) < .5 else Vector((1, 0, 0))
    b = along.cross(a)
    loops = [[bm.verts.new(at + (a * math.cos(i * math.tau / sides) + b * math.sin(i * math.tau / sides)) * r) for i in range(sides)]
             for at, r in ((along * d if not isinstance(d, tuple) else Vector(d), r) for d, r in rings)]
    for p, q in zip(loops, loops[1:]):
        for i in range(sides): bm.faces.new((p[i], p[(i + 1) % sides], q[(i + 1) % sides], q[i]))
    bm.faces.new(loops[0]); bm.faces.new(loops[-1])
    add(parts, bm, name, bevel, True)


def ball(parts, name, at, radius):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=16, v_segments=10, radius=radius)
    bmesh.ops.translate(bm, vec=Vector(at), verts=bm.verts)
    add(parts, bm, name, 0, True)


def cheek(parts, x, thick, wide, low, hinge):
    """An iron plate, round at the top."""
    bm = bmesh.new()
    rim = [(-wide, low), (wide, low)] + [(wide * math.cos(a), hinge + wide * math.sin(a)) for a in (i * math.pi / 10 for i in range(11))]
    sides = [[bm.verts.new((x + s * thick / 2, y, z)) for z, y in rim] for s in (-1, 1)]
    for s in sides: bm.faces.new(s)
    for i in range(len(rim)): bm.faces.new((sides[0][i], sides[0][(i + 1) % len(rim)], sides[1][(i + 1) % len(rim)], sides[1][i]))
    add(parts, bm, 'Iron', .008)


def save(parts, looks, name):
    mesh = bpy.data.meshes.new(name)
    whole = bmesh.new()
    uv = whole.loops.layers.uv.new('UVMap')
    names = sorted({n for _, n in parts})
    for n in names: mesh.materials.append(looks[n])
    for bm, n in parts:
        new = {v: whole.verts.new(v.co) for v in bm.verts}
        for f in bm.faces:
            g = whole.faces.new([new[v] for v in f.verts])
            g.smooth, g.material_index = f.smooth, names.index(n)
            flat = max(range(3), key=lambda i: abs(f.normal[i]))  # laid on from the side it looks to
            u, w = ((2, 1), (0, 2), (0, 1))[flat]
            for l in g.loops: l[uv].uv = (l.vert.co[u] / REPEAT[n], l.vert.co[w] / REPEAT[n])
    whole.transform(TO)
    whole.to_mesh(mesh)
    thing = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(thing)
    bpy.ops.export_scene.gltf(filepath=OUT + name + '.glb', export_format='GLB', export_image_format='NONE', export_yup=True, export_animations=False)
    print(name, len(mesh.polygons), 'faces')


HINGE = 1.1
looks, p = start(), []
block(p, 'FortTrim', (-.42, -.3, -.42), (.42, .2, .42), .03, .96, .008)
block(p, 'FortTrim', (-.27, .16, -.27), (.27, .84, .27), .025, .84, .006)
block(p, 'Iron', (-.25, .7, -.25), (.25, .78, .25), .008)
block(p, 'Iron', (-.25, .82, -.25), (.25, .87, .25), .008)
for x in (-.105, .105): cheek(p, x, .045, .13, .84, HINGE)
rod(p, 'Iron', (1, 0, 0), [((-.17, HINGE, 0), .045), ((.17, HINGE, 0), .045)], bevel=.008)
save(p, looks, 'LeverFoot')

looks, p = start(), []
rod(p, 'Iron', (1, 0, 0), [(-.07, .075), (.07, .075)], 18, .01)
rod(p, 'Iron', (0, 0, 1), [(-.17, .04), (0, .05), (.3, .038), (.47, .033)], 10)
ball(p, 'Iron', (0, 0, -.18), .075)
rod(p, 'Wood', (0, 0, 1), [(.45, .036), (.5, .045), (.62, .041), (.74, .046), (.78, .038)], 14)
rod(p, 'Iron', (0, 0, 1), [(.435, .05), (.465, .05)], 14, .006)
rod(p, 'Iron', (0, 0, 1), [(.765, .05), (.795, .05)], 14, .006)
ball(p, 'Iron', (0, 0, .82), .05)
save(p, looks, 'LeverArm')

# Three worn blocks side by side.
looks, p = start(), []
for low, high in ((-3.2, -1.25), (-1.23, .95), (.97, 3.2)):
    block(p, 'FortTrim', (low, -.3, -.3), (high, .235 + random.uniform(-.01, .005), .3 + random.uniform(-.04, 0)), .03, 1., .007)
save(p, looks, 'GateStep')
