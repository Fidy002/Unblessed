"""Everything the hero can wear: a material for each set of textures in Art/Hero/Textures, and how his model is brought in.
Only what he has on is ever loaded, so the model itself carries no materials but those of the cloth under everything.
make_wardrobe.py <this project>"""
import os, re, sys

here = sys.argv[1]
for f in sorted(os.listdir(here + '/Art/Hero/Textures')):
    if not f.endswith('_ORM.png'):
        continue
    n = f[:-8]
    path = f'{here}/Art/Hero/Materials/{n}.tres'
    if os.path.exists(path):
        continue  # it may have been changed by hand
    t = [f'Art/Hero/Textures/{n}_{s}' for s in ('Color.jpg', 'ORM.png', 'Normal.jpg')]
    with open(path, 'w', newline='\n') as out:
        out.write('[gd_resource type="ORMMaterial3D" format=3]\n\n' + ''.join(f'[ext_resource type="Texture2D" path="res://{p}" id="{i + 1}"]\n' for i, p in enumerate(t))
                  + f'''
[resource]
resource_name = "{n}"
albedo_texture = ExtResource("1")
orm_texture = ExtResource("2")
ao_enabled = true
normal_enabled = true
normal_texture = ExtResource("3")
texture_filter = 5
cull_mode = 2
''')

path = here + '/Art/Hero/Models/Hero.glb.import'
s = open(path).read()
under = ',\n'.join(f'"Unblessed_Under_{n}": {{\n"use_external/enabled": true,\n"use_external/fallback_path": "res://Art/Hero/Materials/Under{n}.tres",\n"use_external/path": "res://Art/Hero/Materials/Under{n}.tres"\n}}' for n in ('Cap', 'Cloth'))
s = re.sub(r'_subresources=.*?(?=gltf/)', lambda _: '_subresources={\n"materials": {\n' + under + '\n}\n}\n', s, count=1, flags=re.S)
open(path, 'w', newline='\n').write(s)
