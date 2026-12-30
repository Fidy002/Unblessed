"""Makes what the biomes are made of (see Scripts/World/Biome.cs): the pictures of their ground, their rock, and what stands on it.
python build_biomes.py [pictures] [materials] [models]   (needs numpy, scipy and Pillow; without a word all of it)"""
import json, os, struct, sys
import numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from scene_files import *
from PIL import Image, ImageDraw
from scipy.ndimage import gaussian_filter
from scipy.spatial import cKDTree

OUT = 'Art/Biomes/'
NAMES = ('Rye', 'Forest', 'Heath', 'Salt', 'Ash')
N = 1024
only = sys.argv[1:]
wants = lambda what: not only or what in only
os.makedirs(f'{here}/{OUT}Textures', exist_ok=True)


# ---------- pictures ----------

def clouds(seed, low, high, slope=1.6):
    """Noise that repeats, 0 to 1. low, high: how many waves fit in."""
    f = np.hypot(np.fft.fftfreq(N)[:, None], np.fft.rfftfreq(N)[None]) * N
    much = np.where((f >= low) & (f <= high), 1 / np.maximum(f, 1) ** slope, 0)
    a = np.fft.irfft2(np.fft.rfft2(np.random.default_rng(seed).normal(size=(N, N))) * much, (N, N))
    a = (a - a.mean()) / a.std()
    return np.clip(a * .22 + .5, 0, 1)


def cells(seed, count):
    """Metres do not matter here: how far it is to the border of the nearest of so many cells, and which one that is."""
    p = np.random.default_rng(seed).random((count, 2)) * N
    p = np.concatenate([p + [x, y] for x in (-N, 0, N) for y in (-N, 0, N)])
    y, x = np.mgrid[:N, :N]
    at = np.stack([x + (clouds(seed + 1, 3, 40) - .5) * 60, y + (clouds(seed + 2, 3, 40) - .5) * 60], -1).reshape(-1, 2)
    d, i = cKDTree(p).query(at, 2)
    a, b = p[i[:, 0]], p[i[:, 1]]
    border = np.abs(((at - (a + b) / 2) * (b - a)).sum(1) / np.linalg.norm(b - a, axis=1))
    return border.reshape(N, N), (i[:, 0] % count).reshape(N, N)


def strokes(seed, count, long, wide, bright, bend=.4):
    """Needles, twigs, blades: short lines all over, later ones on top. Returns brightness, and height."""
    rng, big = np.random.default_rng(seed), 2
    tone, high = Image.new('F', (N * big, N * big), 0), Image.new('F', (N * big, N * big), 0)
    a, b = ImageDraw.Draw(tone), ImageDraw.Draw(high)
    for k in range(count):
        x, y, turn, l = rng.random() * N * big, rng.random() * N * big, rng.random() * 2 * np.pi, rng.uniform(*long) * big
        t2, v, w = turn + rng.normal() * bend, rng.uniform(*bright), max(1, round(rng.uniform(*wide) * big))
        pts = [(x, y), (x + np.cos(turn) * l / 2, y + np.sin(turn) * l / 2)]
        pts.append((pts[1][0] + np.cos(t2) * l / 2, pts[1][1] + np.sin(t2) * l / 2))
        for ox in (-N * big, 0, N * big):
            for oy in (-N * big, 0, N * big):
                q = [(px + ox, py + oy) for px, py in pts]
                if max(p[0] for p in q) < 0 or min(p[0] for p in q) > N * big or max(p[1] for p in q) < 0 or min(p[1] for p in q) > N * big: continue
                a.line(q, fill=v, width=w); b.line(q, fill=.3 + .7 * k / count, width=w)
    small = lambda i: np.asarray(i.resize((N, N), Image.BOX))
    return small(tone), small(high)


def mix(a, b, t): return np.asarray(a) * (1 - t[..., None]) + np.asarray(b) * t[..., None]


def ground(name, colour, height, bump):
    """Colour, with the height in alpha; and the normals."""
    h = np.clip((height - np.percentile(height, .5)) / (np.percentile(height, 99.5) - np.percentile(height, .5)), 0, 1)
    rgba = np.concatenate([np.clip(colour, 0, 1), h[..., None]], -1)
    Image.fromarray((rgba * 255 + .5).astype(np.uint8), 'RGBA').save(f'{here}/{OUT}Textures/{name}_Color.png')
    dx, dy = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * bump, (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * bump
    n = np.stack([-dx, dy, np.ones_like(h)], -1)
    n /= np.linalg.norm(n, axis=-1, keepdims=True)
    Image.fromarray(((n * .5 + .5) * 255 + .5).astype(np.uint8)).save(f'{here}/{OUT}Textures/{name}_Normal.png')
    print(name, 'mean', (colour.mean((0, 1)) * 255).round())


smooth = lambda a, b, x: (lambda t: t * t * (3 - 2 * t))(np.clip((x - a) / (b - a), 0, 1))

if wants('pictures'):
    # Moss in cushions, and between them the needles of many years.
    moss, tone = smooth(.42, .6, clouds(1, 2, 14)), clouds(2, 4, 300, 1.1)
    lay, over = strokes(3, 15000, (14, 30), (1, 1.8), (.25, 1.))
    litter = mix((.16, .10, .055), (.36, .23, .12), lay)
    green = mix((.10, .17, .05), (.27, .36, .12), np.clip(tone * 1.3 - .15, 0, 1))
    ground('Forest', mix(litter, green, moss), over * .35 * (1 - moss) + moss * (.55 + .45 * tone), 7)
    # Peat, and the twigs of the heather on it.
    lay, over = strokes(5, 11000, (10, 26), (1.2, 2.6), (.1, 1.), .9)
    bloom = smooth(.4, .62, clouds(6, 3, 24))
    ground('Heath', mix(mix((.13, .10, .085), (.36, .28, .24), lay), mix((.25, .17, .23), (.50, .33, .47), lay), bloom * .85), over * .7 + clouds(7, 3, 60) * .5, 7)
    # Plates of salt; where they push against each other a white ridge has grown.
    d, which = cells(8, 46)
    fine, wide = clouds(9, 20, 400, .9), clouds(10, 2, 10)
    ridge = np.exp(-(d / 7) ** 2) * (.6 + .8 * fine)
    plate = np.random.default_rng(11).uniform(-.035, .035, 46)[which]
    base = mix((.73, .70, .665), (.80, .765, .74), wide) + plate[..., None] + (fine[..., None] - .5) * .05
    ground('Salt', mix(base, (.93, .925, .91), np.clip(ridge * 1.2, 0, 1)), ridge + fine * .10 + smooth(0, 60, d) * .12, 9)
    # Fine ash, blown together, over black crust that has torn.
    d, _ = cells(12, 90)
    drift, fine = smooth(.46, .62, clouds(13, 2, 18)), clouds(14, 30, 420, .8)
    crust = mix((.075, .07, .072), (.13, .12, .118), fine) * (1 - .55 * np.exp(-(d / 3.5) ** 2))[..., None]
    ground('Ash', mix(crust, mix((.23, .22, .22), (.31, .30, .295), fine), drift), (1 - np.exp(-(d / 5) ** 2)) * .5 * (1 - drift) + drift * .7 + fine * .08, 7)
    # The rock of the salt land: the same stone, bleached.
    for source, to in (('Art/Ruins/Textures/Rock_Color.jpg', 'RockPale'), ('Art/Land/Textures/Cliff_Color.jpg', 'CliffPale')):
        a = np.asarray(Image.open(f'{here}/{source}').convert('RGB'), np.float32) / 255
        print(to, 'was', (a.mean((0, 1)) * 255).round())
        grey = a.mean(-1)
        grey = (grey - gaussian_filter(grey, 60, mode='wrap')) / grey.std()
        Image.fromarray((np.clip(np.array([.80, .78, .75]) * (1 + np.clip(grey, -2.5, 2.5)[..., None] * .085), 0, 1) * 255 + .5).astype(np.uint8)).save(f'{here}/{OUT}Textures/{to}_Color.jpg', quality=93)

def bring(name, normal):
    write(f'{OUT}Textures/{name}.import', f'''[remap]

importer="texture"
type="CompressedTexture2D"

[deps]

source_file="res://{OUT}Textures/{name}"

[params]

compress/mode=2
compress/normal_map={1 if normal else 2}
mipmaps/generate=true
detect_3d/compress_to=0
''')


# ---------- materials ----------

ROCK = dict(Rye=(2.5, 2.2, 1.75), Forest=(1.5, 1.65, 1.4), Heath=(2.2, 2.15, 2.35), Salt=(1, 1, 1), Ash=(.85, .82, .85))
CLIFF = dict(Rye=(1.35, 1.02, .74), Forest=(.78, .7, .56), Heath=(1.12, .93, .86), Salt=(1, 1, 1), Ash=(.42, .34, .3))
BARK = dict(Rye=(.62, .54, .46), Forest=(.36, .35, .33), Heath=(.6, .58, .58), Salt=(1.5, 1.52, 1.55), Ash=(.14, .13, .135))
if wants('materials'):
    for n in ('Forest', 'Heath', 'Salt', 'Ash'): bring(n + '_Color.png', False); bring(n + '_Normal.png', True)
    for n in ('RockPale', 'CliffPale'): bring(n + '_Color.jpg', False)
    f = File()
    tex = lambda p: f.use(p, 'Texture2D')
    G, R = 'Art/Grass/Turf_', 'Art/Ruins/Textures/Mud_'
    f.resource('Art/Land/Ground.tres', 'ShaderMaterial', shader=f.use('Art/Shaders/ground.gdshader', 'Shader'), **{f'shader_parameter/{k}': tex(p) for k, p in dict(
        heath_colour=G + 'Color.jpg', heath_normal=G + 'Normal.jpg', heath_orm=G + 'ORM.png', mud_colour=R + 'Color.jpg', mud_normal=R + 'Normal.jpg', mud_orm=R + 'ORM.png',
        **{f'{short}_{what.lower() if what == "Normal" else "colour"}': f'{OUT}Textures/{name}_{what}.png' for short, name in dict(forest='Forest', moor='Heath', salt='Salt', ash='Ash').items() for what in ('Color', 'Normal')}).items()})
    for n in NAMES:
        pale = n == 'Salt'
        f = File()
        f.resource(f'{OUT}Rock{n}.tres', 'ORMMaterial3D', resource_name=f'"Rock{n}"', albedo_color=color(*ROCK[n]), albedo_texture=f.use(f'{OUT}Textures/RockPale_Color.jpg' if pale else 'Art/Ruins/Textures/Rock_Color.jpg', 'Texture2D'),
                   orm_texture=f.use('Art/Ruins/Textures/Rock_ORM.png', 'Texture2D'), ao_enabled=True, normal_enabled=True, normal_scale=1.25, normal_texture=f.use('Art/Ruins/Textures/Rock_Normal.jpg', 'Texture2D'), texture_filter=5)
        f = File()
        f.resource(f'{OUT}Bark{n}.tres', 'StandardMaterial3D', resource_name=f'"Bark{n}"', albedo_color=color(*BARK[n]), albedo_texture=f.use('Art/Props/Wood_Color.jpg', 'Texture2D'), roughness=.9, normal_enabled=True, normal_texture=f.use('Art/Props/Wood_Normal.jpg', 'Texture2D'), texture_filter=5)
        f = File()
        T = 'Art/Land/Textures/Cliff_'
        f.resource(f'{OUT}Cliff{n}.tres', 'ShaderMaterial', resource_name=f'"Cliff{n}"', shader=f.use('Art/Shaders/relief.gdshader', 'Shader'), **{'shader_parameter/' + k: v for k, v in dict(tint=color(*CLIFF[n]),
            colour_map=f.use(f'{OUT}Textures/CliffPale_Color.jpg' if pale else T + 'Color.jpg', 'Texture2D'), orm_map=f.use(T + 'ORM.png', 'Texture2D'), normal_map=f.use(T + 'Normal.jpg', 'Texture2D'), relief_map=f.use(T + 'Relief.png', 'Texture2D'), tile=1, bump=1.25, depth=.35, wear=0, vary=.6).items()})

if wants('models'):
    import build_flora
