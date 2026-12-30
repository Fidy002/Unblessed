# Brings the Unity project's pictures over: stone masks become ORM pictures (occlusion, roughness, metal), and every picture
# gets the import settings it needs. Needs Pillow and numpy.   convert_textures.py <unity Assets> <this project> [new] [part of a path]
# new: only what is not there yet.
import sys, os, shutil, numpy as np
from concurrent.futures import ThreadPoolExecutor
from PIL import Image
Image.MAX_IMAGE_PIXELS = None
unity, here, *more = sys.argv[1:]
new = 'new' in more
A = unity + '/Art/'
only = next((m for m in more if m != 'new'), '')  # part of a path: the rest stays as it is
jobs = []


def settings(path, normal=False, fine=False, mips=True, alpha=False, lossless=False):
    res = 'res://' + os.path.relpath(path, here).replace('\\', '/')
    open(path + '.import', 'w', newline='\n').write(f'''[remap]

importer="texture"
type="CompressedTexture2D"

[deps]

source_file="{res}"

[params]

compress/mode={0 if lossless else 2}
compress/high_quality={"true" if fine else "false"}
compress/lossy_quality=0.7
compress/normal_map={1 if normal else 2}
mipmaps/generate={"true" if mips else "false"}
mipmaps/limit=-1
roughness/mode=1
process/fix_alpha_border={"true" if alpha else "false"}
process/premult_alpha=false
process/normal_map_invert_y=false
process/size_limit=0
detect_3d/compress_to=0
''')


def copy(src, dst, **how):
    def run():
        if new and os.path.exists(dst):
            return
        os.makedirs(os.path.dirname(dst), exist_ok=True)
        shutil.copyfile(src, dst)
        settings(dst, **how)
    if only in dst: jobs.append(run)


def orm(mask, dst, smooth=1., size=None):
    """Unity: metal in red, occlusion in green, smoothness in alpha."""
    def run():
        if new and os.path.exists(dst):
            return
        i = Image.open(mask).convert('RGBA')
        if size:
            i = i.resize((size, size), Image.LANCZOS)
        a = np.asarray(i).astype(np.float32)
        out = np.stack([a[..., 1], 255 - a[..., 3] * smooth, a[..., 0]], -1).clip(0, 255).astype(np.uint8)
        os.makedirs(os.path.dirname(dst), exist_ok=True)
        Image.fromarray(out).save(dst)
        settings(dst)
    if only in dst: jobs.append(run)


R, T = A + 'Ruins/Textures/', here + '/Art/Ruins/Textures/'
for n, s in dict(FortTrim=.6, Masonry=.6, Rock=.6, Statue=.6, Mud=.85, Paving=.85, Bell=1.).items():
    copy(f'{R}{n}_Color.jpg', f'{T}{n}_Color.jpg')
    copy(f'{R}{n}_Normal.jpg', f'{T}{n}_Normal.jpg', normal=True)
    orm(f'{R}{n}_Mask.png', f'{T}{n}_ORM.png', s)
    if os.path.exists(f'{R}{n}_Height.jpg'):
        def deep(n=n):  # Godot measures the depth, Unity the height
            if new and os.path.exists(f'{T}{n}_Depth.png'):
                return
            Image.fromarray(255 - np.asarray(Image.open(f'{R}{n}_Height.jpg').convert('L'))).save(f'{T}{n}_Depth.png')
            settings(f'{T}{n}_Depth.png')
        if only in T: jobs.append(deep)
copy(R + 'Bell_Glow.jpg', T + 'Bell_Glow.jpg')
for n in ('Ash', 'Flame', 'Mist', 'Spark', 'Shaft'):
    copy(f'{R}{n}.png', f'{here}/Art/Effects/{n}.png', alpha=True)
for n in ('Wood_Color', 'Wood_Normal'):
    copy(f'{A}Props/{n}.jpg', f'{here}/Art/Props/{n}.jpg', normal='Normal' in n)
copy(A + 'Grass/Turf_Color.jpg', here + '/Art/Grass/Turf_Color.jpg')
copy(A + 'Grass/Turf_Normal.jpg', here + '/Art/Grass/Turf_Normal.jpg', normal=True)
orm(A + 'Grass/Turf_Mask.png', here + '/Art/Grass/Turf_ORM.png', .85)
for n in ('Sword', 'Shield', 'Club', 'Morningstar', 'Ball', 'Bow', 'Arrow', 'Crossbow', 'Bolt'):
    copy(f'{A}Weapons/{n}_Color.jpg', f'{here}/Art/Weapons/{n}_Color.jpg')
    copy(f'{A}Weapons/{n}_Normal.jpg', f'{here}/Art/Weapons/{n}_Normal.jpg', normal=True)
    orm(f'{A}Weapons/{n}_Mask.png', f'{here}/Art/Weapons/{n}_ORM.png')
G = here + '/Art/Gore/'
copy(A + 'Fiends/Gore/Gore_Gore_Color.jpg', G + 'Gore_Color.jpg')
copy(A + 'Fiends/Gore/Gore_Gore_Normal.jpg', G + 'Gore_Normal.jpg', normal=True)
orm(A + 'Fiends/Gore/Gore_Gore_Mask.png', G + 'Gore_ORM.png')
for n in ('Arrow', 'Plate', 'Ring'):
    copy(f'{unity}/Resources/UI/Icons/{n}.png', f'{here}/Art/Interface/{n}.png', alpha=True)

H = here + '/Art/Hero/Textures/'
DRAFT = 'C:/ComfyUI/teile/entwurf_waffenrock/'
for f in sorted(os.listdir(A + 'Unblessed/Textures/')) + ['Hips04_Color.jpg']:
    if not f.endswith('_Color.jpg'):
        continue
    n = f[:-10]
    src = DRAFT if n == 'Hips04' else A + 'Unblessed/Textures/'
    copy(f'{src}{n}_Color.jpg', f'{H}{n}_Color.jpg')
    copy(f'{src}{n}_Normal.jpg', f'{H}{n}_Normal.jpg', normal=True)
    orm(f'{src}{n}_Mask.png', f'{H}{n}_ORM.png')
I = unity + '/Resources/'
for f in sorted(os.listdir(I + 'UI/Icons/')):
    if f.endswith('.png'):
        copy(I + 'UI/Icons/' + f, f'{here}/Art/Interface/Icons/{f}', alpha=True, lossless=True)
copy(I + 'Effects/BloodRim.png', here + '/Art/Interface/BloodRim.png', alpha=True, lossless=True, mips=False)
copy(A + 'Hero/Cape_Color.png', H + 'Cape_Color.png', alpha=True)
copy(A + 'Hero/Cape_Normal.png', H + 'Cape_Normal.png', normal=True)
copy(A + 'Hero/Cape_Weave.png', H + 'Cape_Weave.png')
copy(A + 'Hero/Cape_WeaveNormal.png', H + 'Cape_WeaveNormal.png', normal=True)
copy(A + 'Hero/Fur_Strands.png', H + 'Fur_Strands.png', fine=True)

K = here + '/Art/Koloss/'
for n in ('Back', 'Body', 'BracerL', 'Cleaver', 'HeadBell', 'HeadComb', 'HeadDiver', 'HeadFurnace', 'HeadSkull', 'HeadSun', 'Maul', 'PauldronL', 'Plate', 'Robe', 'Skirt', 'Spear'):
    s = f'{A}Fiends/Koloss/Koloss_{n}_'
    copy(s + 'Normal.jpg', f'{K}Textures/{n}_Normal.jpg', normal=True)
    copy(s + 'Zones.png', f'{K}Textures/{n}_Zones.png', fine=True)
    copy(s + 'Glow.jpg', f'{K}Textures/{n}_Glow.jpg')
    def shade(s=s, n=n):
        if new and os.path.exists(f'{K}Textures/{n}_Shade.png'):
            return
        i = Image.open(s + 'Mask.png').getchannel('G')
        i.resize((i.width // 2, i.height // 2), Image.LANCZOS).save(f'{K}Textures/{n}_Shade.png')
        settings(f'{K}Textures/{n}_Shade.png')
    if only in K: jobs.append(shade)
for n in ('Bone', 'Brocade', 'Gold', 'Lattice', 'Leather', 'Skin', 'Steel', 'Wax'):
    copy(f'{A}Fiends/Stuffs/{n}.png', f'{K}Stuffs/{n}.png', fine=True)
    copy(f'{A}Fiends/Stuffs/{n}_Relief.png', f'{K}Stuffs/{n}_Relief.png', fine=True)

for d in (T, H, K + 'Textures/', here + '/Art/Grass/', here + '/Art/Weapons/'):
    os.makedirs(d, exist_ok=True)
with ThreadPoolExecutor(6) as pool:
    for f in [pool.submit(j) for j in jobs]:
        f.result()
print(len(jobs), 'pictures')
