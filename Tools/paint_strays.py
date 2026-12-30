# Pictures, materials and import settings of the small enemies and of the coats. Needs Pillow and numpy.
#   paint_strays.py <folder with Croucher, Wolf and Sexton> <unity Assets> <this project>
# From then on the .tres files are the truth. Running this again overwrites them.
import os, re, shutil, sys, numpy as np
from PIL import Image
source, unity, here = sys.argv[1:4]
S = 'Art/Strays/'


def write(path, text):
    os.makedirs(os.path.dirname(f'{here}/{path}'), exist_ok=True)
    open(f'{here}/{path}', 'w', newline='\n').write(text)


def settings(path, normal=False, fine=False):
    write(path + '.import', f'''[remap]

importer="texture"
type="CompressedTexture2D"

[deps]

source_file="res://{path}"

[params]

compress/mode=2
compress/high_quality={"true" if fine else "false"}
compress/lossy_quality=0.7
compress/normal_map={1 if normal else 2}
mipmaps/generate=true
mipmaps/limit=-1
roughness/mode=1
process/fix_alpha_border=false
process/premult_alpha=false
process/normal_map_invert_y=false
process/size_limit=0
detect_3d/compress_to=0
''')


def copy(src, dst, most=4096, **how):
    os.makedirs(os.path.dirname(f'{here}/{dst}'), exist_ok=True)
    i = Image.open(src)
    if i.width > most: i.resize((most, most), Image.LANCZOS).save(f'{here}/{dst}', quality=95)
    else: shutil.copyfile(src, f'{here}/{dst}')
    settings(dst, **how)


def orm(mask, dst, smooth):
    """Unity: metal in red, occlusion in green, 1 where no skin is in blue, smoothness in alpha. Here alpha says where there is skin."""
    i = Image.open(mask).convert('RGBA')
    if i.width > 2048: i = Image.merge('RGBA', [c.resize((2048, 2048), Image.LANCZOS) for c in i.split()])
    a = np.asarray(i).astype(np.float32)
    out = np.stack([a[..., 1], 255 - a[..., 3] * smooth, a[..., 0], 255 - a[..., 2]], -1).clip(0, 255).astype(np.uint8)
    Image.fromarray(out).save(f'{here}/{dst}')
    settings(dst, fine=True)


def material(path, shader, maps, **values):
    text = f'[gd_resource type="ShaderMaterial" format=3]\n\n[ext_resource type="Shader" path="res://Art/Shaders/{shader}.gdshader" id="1"]\n'
    text += ''.join(f'[ext_resource type="Texture2D" path="res://{p}" id="{i}"]\n' for i, p in enumerate(maps.values(), 2))
    spread = values.pop('spread', None)
    text += '\n[resource]\nshader = ExtResource("1")\n' + ''.join(f'shader_parameter/{k} = ExtResource("{i}")\n' for i, k in enumerate(maps, 2)) + ''.join(f'shader_parameter/{k} = {v}\n' for k, v in values.items())
    if spread: text += f'metadata/spread = Vector2({spread[0]}, {spread[1]})\n'
    write(path, text)


def model(path, materials, rest=False):
    many = ',\n'.join(f'"{n}": {{\n"use_external/enabled": true,\n"use_external/path": "res://{p}"\n}}' for n, p in materials.items())
    write(path + '.import', f'''[remap]

importer="scene"
importer_version=1
type="PackedScene"

[deps]

source_file="res://{path}"

[params]

nodes/root_type=""
nodes/root_name=""
nodes/apply_root_scale=true
nodes/root_scale=1.0
meshes/ensure_tangents=true
meshes/generate_lods=true
meshes/create_shadow_meshes=true
meshes/light_baking=0
meshes/force_disable_compression={"true" if rest else "false"}
skins/use_named_skins=true
animation/import=false
materials/extract=0
_subresources={{
"materials": {{
{many}
}}
}}
gltf/naming_version=2
gltf/embedded_image_handling=1
''')


for kind, part, smooth in (('Croucher', 'body', .85), ('Wolf', 'body', .85), ('Sexton', 'body', .85), ('Wolf', 'crest', 1.)):
    f, t, name = f'{source}/{kind}/{kind}_{part}_', f'{S}{kind}/{part.capitalize()}_', part.capitalize()
    copy(f + 'Color.jpg', t + 'Color.jpg')
    copy(f + 'Normal.jpg', t + 'Normal.jpg', normal=True)
    copy(f + 'Glow.jpg', t + 'Glow.jpg', most=2048)
    orm(f + 'Mask.png', t + 'ORM.png', smooth)
    material(f'{S}{kind}/{name}_Look.tres', 'skin', {'colour_map': t + 'Color.jpg', 'normal_map': t + 'Normal.jpg', 'orm_map': t + 'ORM.png', 'glow_map': t + 'Glow.jpg'})
    model(f'{S}{kind}/{name}.glb', {f'{kind}_{name}': f'{S}{kind}/{name}_Look.tres'}, rest=part == 'body')
f = f'{source}/Croucher/Croucher_'
copy(f + 'eye_Color.png', S + 'Eye/Ball_Color.png')
copy(f + 'lid_Color.jpg', S + 'Eye/Lid_Color.jpg')
copy(f + 'lid_Normal.jpg', S + 'Eye/Lid_Normal.jpg', normal=True)
material(S + 'Eye/Ball_Look.tres', 'skin', {'colour_map': S + 'Eye/Ball_Color.png'}, rough=.12, metal=0.)
material(S + 'Eye/Lid_Look.tres', 'skin', {'colour_map': S + 'Eye/Lid_Color.jpg', 'normal_map': S + 'Eye/Lid_Normal.jpg'}, rough=.74, metal=0.)
model(S + 'Eye/Eye.glb', {'Eye_Ball': S + 'Eye/Ball_Look.tres'})
for n in ('Lid', 'Mound'): model(f'{S}Eye/{n}.glb', {'Eye_Lid': S + 'Eye/Lid_Look.tres'})

for coat in ('Fur', 'Stone', 'Dirt', 'Bark', 'Feathers', 'Moss', 'Wax', 'Bone', 'Iron', 'Char', 'Pelt', 'Gold', 'Hide', 'Scales'):
    text = open(f'{unity}/Art/Fiends/Coats/{coat}.mat').read()
    def value(name, usual=0.):
        found = re.search(rf'- _Coat{name}: (\S+)', text)
        return float(found[1]) if found else usual
    def colour(name, usual=(0, 0, 0)):
        found = re.search(rf'- _Coat{name}: {{r: (\S+), g: (\S+), b: (\S+), a: (\S+)}}', text)
        return tuple(float(x) for x in found.groups()[:3]) if found else usual
    copy(f'{unity}/Art/Fiends/Coats/{coat}.png', f'Art/Coats/{coat}.png', fine=True)
    more = {}
    if any(colour('Sheen')): more['sheen'] = 'Color({}, {}, {}, 1)'.format(*colour('Sheen'))
    if any(colour('Glow')): more['embers'], more['ember_height'] = 'Vector3({}, {}, {})'.format(*colour('Glow')), value('Embers', .3)
    # Its own tint is no parameter of the shader's: Coats.Wear shades it for everyone who wears it.
    material(f'Art/Coats/{coat}.tres', 'coat', {'coat_map': f'Art/Coats/{coat}.png'}, tile=value('Tile'), drips='true' if value('Drip') > .5 else 'false', flow=value('Flow'), thick=value('Thick'), relief=value('Bump'),
             coat_metal=value('Metal'), dull=value('Dull'), shine=value('Shine'), flesh=value('Flesh'), hair=value('Fur'), spread=colour('Spread'), **more)
    print(coat, colour('Tint'))
