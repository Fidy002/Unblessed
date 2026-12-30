# Pictures, materials and import settings of what convert_fiends.py has brought over. Needs Pillow and numpy.
#   convert_fiend_pictures.py <unity Assets> <this project>
import os, shutil, sys, numpy as np
from PIL import Image
unity, here = sys.argv[1:3]
A = unity + '/Art/Fiends/'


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
compress/normal_map={1 if normal else 2}
mipmaps/generate=true
mipmaps/limit=-1
roughness/mode=1
process/fix_alpha_border=false
process/size_limit=0
detect_3d/compress_to=0
''')


def look(source, folder, name, glow):
    """One that is painted all over."""
    stem = f'Art/{folder}/Textures/{name}_'
    os.makedirs(f'{here}/Art/{folder}/Textures', exist_ok=True)
    for n in ('Color', 'Normal', 'Glow'):
        shutil.copyfile(f'{A}{source}_{n}.jpg', f'{here}/{stem}{n}.jpg')
        settings(f'{stem}{n}.jpg', normal=n == 'Normal')
    a = np.asarray(Image.open(f'{A}{source}_Mask.png').convert('RGBA'))
    Image.fromarray(np.stack([a[..., 1], 255 - a[..., 3], a[..., 0]], -1)).save(f'{here}/{stem}ORM.png')
    settings(f'{stem}ORM.png')
    write(f'Art/{folder}/Materials/{name}.tres', f'''[gd_resource type="ShaderMaterial" format=3]

[ext_resource type="Shader" path="res://Art/Shaders/skin.gdshader" id="1"]
[ext_resource type="Texture2D" path="res://{stem}Color.jpg" id="2"]
[ext_resource type="Texture2D" path="res://{stem}Normal.jpg" id="3"]
[ext_resource type="Texture2D" path="res://{stem}ORM.png" id="4"]
[ext_resource type="Texture2D" path="res://{stem}Glow.jpg" id="5"]

[resource]
shader = ExtResource("1")
shader_parameter/colour_map = ExtResource("2")
shader_parameter/normal_map = ExtResource("3")
shader_parameter/orm_map = ExtResource("4")
shader_parameter/glow_map = ExtResource("5")
shader_parameter/rough = 1.0
shader_parameter/metal = 1.0
shader_parameter/glow_strength = {glow}
''')


def model(folder, name, materials):
    mats = ',\n'.join(f'"{n}": {{\n"use_external/enabled": true,\n"use_external/path": "res://{p}"\n}}' for n, p in materials.items())
    path = f'Art/{folder}/Models/{name}.glb'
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
meshes/force_disable_compression=true
skins/use_named_skins=true
animation/import=false
_subresources={{
"materials": {{
{mats}
}}
}}
''')


for k in ('Bell', 'Saint', 'Root', 'Wax', 'Veil'):
    for n in ('Body', 'Gear'): look(f'{k}/{k}_{n}', k, n, 5.)
    model(k, k, {f'{k}_{n}': f'Art/{k}/Materials/{n}.tres' for n in ('Body', 'Gear')})
look('Arms/Arms_Gear', 'Arms', 'Gear', 0.)
for n in ('Blade', 'Cleaver', 'Maul', 'Spear'): model('Arms', n, {'Arms_Gear': 'Art/Arms/Materials/Gear.tres'})
for n in ('Arm', 'Candle', 'Chain', 'Maggot'): look(f'Growths/Growths_{n}', 'Growths', n, 5.)
for n, m in dict(ArmL='Arm', ArmR='Arm', CandleA='Candle', CandleB='Candle', CandleC='Candle', Link='Chain', Maggot='Maggot').items():
    model('Growths', n, {f'Growths_{m}': f'Art/Growths/Materials/{m}.tres'})

# The clean skin of an arm on a body that wears one: like the Koloss, with zones of its own.
shutil.copyfile(A + 'Growths/Growths_Arm_Zones.png', here + '/Art/Growths/Textures/Arm_Zones.png')
settings('Art/Growths/Textures/Arm_Zones.png', fine=True)
i = Image.open(A + 'Growths/Growths_Arm_Mask.png').getchannel('G')
i.resize((i.width // 2, i.height // 2), Image.LANCZOS).save(here + '/Art/Growths/Textures/Arm_Shade.png')
settings('Art/Growths/Textures/Arm_Shade.png')
clean = open(here + '/Art/Koloss/Materials/Body.tres').read()
for n in ('Zones.png', 'Normal.jpg', 'Shade.png', 'Glow.jpg'): clean = clean.replace('Koloss/Textures/Body_' + n, 'Growths/Textures/Arm_' + n)
write('Art/Growths/Materials/ArmClean.tres', clean)

# A Koloss under a coat wears the skin it was painted with, not the clean one.
look('Koloss/Koloss_Body', 'Koloss', 'Painted', 5.)
