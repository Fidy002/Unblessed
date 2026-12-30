"""Makes what the biomes are made of (see Scripts/World/Biome.cs): the pictures of their ground, their rock, and what stands on it.
python build_biomes.py [pictures] [ashes] [materials] [sound] [models]   (needs numpy, scipy and Pillow; without a word all of it)"""
import json, os, struct, sys
import numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from scene_files import *
from PIL import Image, ImageDraw
from scipy.ndimage import gaussian_filter
from scipy.spatial import cKDTree

OUT = 'Art/Biomes/'
NAMES = ('Rye', 'Forest', 'Heath', 'Salt', 'Ash', 'Snow', 'Shore')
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
    # Snow, packed by the wind into low scales.
    drift, fine = clouds(15, 2, 14), clouds(16, 60, 500, .5)
    scale = clouds(17, 6, 60, 1.3)
    ground('Snow', mix((.80, .845, .90), (.93, .945, .96), np.clip(scale * .7 + drift * .5 - .1, 0, 1)) + (fine[..., None] - .5) * .035, drift * .6 + scale * .35 + fine * .03, 6)
    # Sand in ripples, with broken shells.
    y, x = np.mgrid[:N, :N] / N
    bend, fine = clouds(18, 2, 9), clouds(19, 80, 512, .3)
    ripple = .5 + .5 * np.sin(2 * np.pi * (13 * y + 2 * x) + (bend - .5) * 26)
    ripple = ripple ** 1.5 * smooth(.3, .6, clouds(20, 2, 8))
    lay, over = strokes(21, 420, (3, 8), (2, 5), (.5, 1.), .9)
    shell = np.clip(over * 3, 0, 1) * (lay > 0)
    ground('Shore', mix(mix((.56, .47, .34), (.70, .605, .45), np.clip(ripple * .5 + bend * .5, 0, 1)) + (fine[..., None] - .5) * .09, (.80, .76, .69), shell * .75), ripple * .5 + bend * .3 + fine * .05 + shell * .12, 8)
    # For the sea: lace of foam, how thick it lies, and the small ripples as slopes.
    d, _ = cells(22, 260)
    e, _ = cells(23, 900)
    lace = np.clip(np.exp(-(d / 4.5) ** 2) + .6 * np.exp(-(e / 2.6) ** 2), 0, 1)
    small = sum(np.roll(clouds(24 + k, 10 * 2 ** k, 26 * 2 ** k, 1.), 37 * k, 0) * .6 ** k for k in range(3))
    dx, dy = np.roll(small, -1, 1) - np.roll(small, 1, 1), np.roll(small, -1, 0) - np.roll(small, 1, 0)
    k = .14 / max(dx.std(), dy.std())
    Image.fromarray((np.clip(np.stack([lace, clouds(28, 2, 30), .5 + dx * k, .5 + dy * k], -1), 0, 1) * 255 + .5).astype(np.uint8), 'RGBA').save(f'{here}/{OUT}Textures/Sea.png')
    # The rock of the salt land: the same stone, bleached.
    for source, to in (('Art/Ruins/Textures/Rock_Color.jpg', 'RockPale'), ('Art/Land/Textures/Cliff_Color.jpg', 'CliffPale')):
        a = np.asarray(Image.open(f'{here}/{source}').convert('RGB'), np.float32) / 255
        print(to, 'was', (a.mean((0, 1)) * 255).round())
        grey = a.mean(-1)
        grey = (grey - gaussian_filter(grey, 60, mode='wrap')) / grey.std()
        Image.fromarray((np.clip(np.array([.80, .78, .75]) * (1 + np.clip(grey, -2.5, 2.5)[..., None] * .085), 0, 1) * 255 + .5).astype(np.uint8)).save(f'{here}/{OUT}Textures/{to}_Color.jpg', quality=93)

if wants('pictures') or wants('ashes'):
    # What lies in the ash land, each by itself; ground.gdshader lays them out. All three are quiet by themselves: what sets them apart is what they are made of, not dark and light.
    photo = lambda p, size: np.asarray(Image.open(f'{here}/{p}').convert('RGB').resize((size, size), Image.LANCZOS), np.float32) / 255
    def even(grey, wide):
        """Only what is fine in a photo: its large blotches are what one sees repeating."""
        g = grey - gaussian_filter(grey, wide, mode='wrap')
        return np.clip(g / g.std(), -3, 3)
    # Fine ash: the wind has drawn it out into low waves.
    y, x = np.mgrid[:N, :N] / N
    fine, soft = clouds(40, 60, 500, .5), clouds(41, 3, 26, 1.3)
    wave = .5 + .5 * np.sin(2 * np.pi * (15 * y + 4 * x) + (clouds(42, 2, 7) - .5) * 22)
    wave = wave ** 1.4 * smooth(.35, .7, clouds(43, 2, 7))
    ground('AshFine', np.array([.272, .272, .28]) * (1 + (soft - .5) * .10 + (wave - .3) * .02 + (fine - .5) * .26)[..., None], wave * .28 + soft * .5 + fine * .16, 5)
    small, N = N, 2048
    # Crust: earth that has baked and crumbled, torn here and there.
    grey = photo('Art/Ruins/Textures/Mud_Color.jpg', N).mean(-1)
    crumbs = even(grey, 50)
    d, which = cells(44, 60)
    tear = np.exp(-(d / 5) ** 2) * smooth(.42, .62, clouds(45, 2, 9))
    plate = np.random.default_rng(46).uniform(-.05, .05, 60)[which]
    tone = 1 + crumbs * .13 + gaussian_filter(plate, 5, mode='wrap') - tear * .4
    h = np.clip(.62 + gaussian_filter(crumbs, 1.2, mode='wrap') * .11 - tear * .5, 0, 1)
    ground('AshCrust', np.array([.222, .208, .203]) * tone[..., None], h, 5)
    # Scree: broken stones, the large ones first, the small ones in between.
    rng = np.random.default_rng(47)
    slate = even(photo('Art/Land/Textures/Cliff_Color.jpg', N).mean(-1), 60)
    h, tone = clouds(48, 20, 400, .8) * .05 + np.clip(crumbs, -2, 2) * .012, .62 + crumbs * .07
    warm = np.zeros((N, N))
    for count, low, high in ((34, 70, 125), (190, 34, 70), (1100, 15, 34), (5200, 6, 15)):
        for _ in range(count):
            r, cx, cy = rng.uniform(low, high), rng.integers(N), rng.integers(N)
            e = int(r * 1.35) + 2
            py, px = np.mgrid[-e:e + 1, -e:e + 1].astype(np.float32)
            turn = np.sort(rng.random(rng.integers(5, 9))) * 2 * np.pi + rng.random()
            turn = np.concatenate([turn, rng.random() * 6.283 + np.arange(3) * 2.094])  # so that none is open to one side
            away = r * rng.uniform(.62, 1., len(turn))
            inside = np.min([w - px * np.cos(t) - py * np.sin(t) for t, w in zip(turn, away)], 0)
            lean = (px * rng.normal() + py * rng.normal()) * .10
            rows, cols = (cy + np.arange(-e, e + 1)) % N, (cx + np.arange(-e, e + 1)) % N
            at = np.ix_(rows, cols)
            grain = slate[np.ix_((rows + rng.integers(N)) % N, (cols + rng.integers(N)) % N)]
            top = (np.minimum(inside, r * .3) * 1.1 + r * .28 + lean + grain * min(r * .02, 1.2)) / 150
            over = (inside > 0) & (top > h[at])
            h[at] = np.where(over, top, h[at])
            tone[at] = np.where(over, rng.uniform(.86, 1.14) + grain * .08, tone[at])
            warm[at] = np.where(over, rng.normal() * .02, warm[at])
    shade = np.clip((gaussian_filter(h, 14, mode='wrap') - h) * 3.2, 0, .5)  # in the gaps
    ground('AshScree', np.array([.29, .287, .292]) * (tone * (1 - shade))[..., None] * (1 + warm[..., None] * np.array([1, .2, -1])), h, 14)
    # How the ground differs over many metres, for all biomes: which part of a picture is shown, light and dark, what lies where, warm and cold.
    N = 256
    Image.fromarray((np.stack([clouds(50, 2, 5, 1.), clouds(51, 2, 24), clouds(52, 2, 30), clouds(53, 2, 9)], -1) * 255 + .5).astype(np.uint8), 'RGBA').save(f'{here}/{OUT}Textures/Vary.png')
    N = small

def bring(name, normal, compress=2):
    if os.path.exists(f'{here}/{OUT}Textures/{name}.import'): return
    write(f'{OUT}Textures/{name}.import', f'''[remap]

importer="texture"
type="CompressedTexture2D"

[deps]

source_file="res://{OUT}Textures/{name}"

[params]

compress/mode={compress}
compress/normal_map={1 if normal else 2}
mipmaps/generate=true
detect_3d/compress_to=0
''')


# ---------- materials ----------

ROCK = dict(Rye=(2.5, 2.2, 1.75), Forest=(1.5, 1.65, 1.4), Heath=(2.2, 2.15, 2.35), Salt=(1, 1, 1), Ash=(.85, .82, .85), Snow=(1.9, 2.05, 2.3), Shore=(1.7, 1.55, 1.35))
CLIFF = dict(Rye=(1.35, 1.02, .74), Forest=(.78, .7, .56), Heath=(1.12, .93, .86), Salt=(1, 1, 1), Ash=(.42, .34, .3), Snow=(1.05, .98, 1.), Shore=(1., .8, .62), Coast=(.6, .52, .46))  # the last one stands in the sea
BARK = dict(Rye=(.62, .54, .46), Forest=(.36, .35, .33), Heath=(.6, .58, .58), Salt=(1.5, 1.52, 1.55), Ash=(.14, .13, .135), Snow=(.42, .42, .45), Shore=(1.25, 1.2, 1.12))
if wants('materials'):
    for n in ('Forest', 'Heath', 'Salt', 'Ash', 'Snow', 'Shore'): bring(n + '_Color.png', False); bring(n + '_Normal.png', True)
    for n in ('AshFine', 'AshCrust', 'AshScree'): bring(n + '_Color.png', False); bring(n + '_Normal.png', True)
    bring('Sea.png', False)
    bring('Vary.png', False, 0)  # as it is: blocks would show in something this wide
    for n in ('RockPale', 'CliffPale'): bring(n + '_Color.jpg', False)
    f = File()
    tex = lambda p: f.use(p, 'Texture2D')
    G, R = 'Art/Grass/Turf_', 'Art/Ruins/Textures/Mud_'
    f.resource('Art/Land/Ground.tres', 'ShaderMaterial', shader=f.use('Art/Shaders/ground.gdshader', 'Shader'), **{f'shader_parameter/{k}': tex(p) for k, p in dict(
        heath_colour=G + 'Color.jpg', heath_normal=G + 'Normal.jpg', heath_orm=G + 'ORM.png', mud_colour=R + 'Color.jpg', mud_normal=R + 'Normal.jpg', mud_orm=R + 'ORM.png',
        **{f'{short}_{what.lower() if what == "Normal" else "colour"}': f'{OUT}Textures/{name}_{what}.png' for short, name in dict(forest='Forest', moor='Heath', salt='Salt', ash='AshFine', crust='AshCrust', scree='AshScree', snow='Snow', shore='Shore').items() for what in ('Color', 'Normal')}, vary=OUT + 'Textures/Vary.png').items()})
    f = File()
    f.resource('Art/Land/Sea.tres', 'ShaderMaterial', render_priority=-10, shader=f.use('Art/Shaders/sea.gdshader', 'Shader'), **{'shader_parameter/foam': f.use(OUT + 'Textures/Sea.png', 'Texture2D')})
    for n in NAMES:
        pale = n == 'Salt'
        f = File()
        f.resource(f'{OUT}Rock{n}.tres', 'ORMMaterial3D', resource_name=f'"Rock{n}"', albedo_color=color(*ROCK[n]), albedo_texture=f.use(f'{OUT}Textures/RockPale_Color.jpg' if pale else 'Art/Ruins/Textures/Rock_Color.jpg', 'Texture2D'),
                   orm_texture=f.use('Art/Ruins/Textures/Rock_ORM.png', 'Texture2D'), ao_enabled=True, normal_enabled=True, normal_scale=1.25, normal_texture=f.use('Art/Ruins/Textures/Rock_Normal.jpg', 'Texture2D'), texture_filter=5)
        f = File()
        f.resource(f'{OUT}Bark{n}.tres', 'StandardMaterial3D', resource_name=f'"Bark{n}"', albedo_color=color(*BARK[n]), albedo_texture=f.use('Art/Props/Wood_Color.jpg', 'Texture2D'), roughness=.9, normal_enabled=True, normal_texture=f.use('Art/Props/Wood_Normal.jpg', 'Texture2D'), texture_filter=5)
    T = 'Art/Land/Textures/Cliff_'
    for n in CLIFF:
        pale = n == 'Salt'
        f = File()
        f.resource(f'{OUT}Cliff{n}.tres', 'ShaderMaterial', resource_name=f'"Cliff{n}"', shader=f.use('Art/Shaders/relief.gdshader', 'Shader'), **{'shader_parameter/' + k: v for k, v in dict(tint=color(*CLIFF[n]),
            colour_map=f.use(f'{OUT}Textures/CliffPale_Color.jpg' if pale else T + 'Color.jpg', 'Texture2D'), orm_map=f.use(T + 'ORM.png', 'Texture2D'), normal_map=f.use(T + 'Normal.jpg', 'Texture2D'), relief_map=f.use(T + 'Relief.png', 'Texture2D'), tile=1, bump=1.25, depth=.35, wear=0, vary=.6).items()})

# ---------- sound ----------

if wants('sound'):
    # Surf: noise that swells and breaks. Everything in it repeats after its whole length, so it has no seam.
    from scipy.io import wavfile
    rate, long_ = 44100, 24
    n = rate * long_
    f, rng, t = np.fft.rfftfreq(n, 1 / rate), np.random.default_rng(3), np.arange(n) / n
    def band(low, high, slope):
        s = np.fft.irfft(np.fft.rfft(rng.normal(size=n)) * (f > low) * np.exp(-(f / high) ** 2) / np.maximum(f, 20) ** slope, n)
        return s / s.std()
    sides = []
    for side in range(2):
        rumble, body, hiss = band(28, 160, .8), band(120, 1500, .7), band(1500, 9000, .25)
        s = rumble * .35 + body * .12
        for k in range(5):
            # Each wave roars up quickly and runs out hissing.
            p = (t - (k + .5 * (k % 2) + side * .02) / 5) % 1 * long_
            s = s + body * np.minimum(p / .9, 1) ** 2 * np.exp(-p / 1.7) * (.55 + .12 * k % .3) + hiss * np.minimum(p / 1.5, 1) ** 2 * np.exp(-p / 2.1) * .26
        sides.append(s)
    s = np.stack(sides, 1)
    # Splashes: a slap, the drops that rain back, and bubbles.
    os.makedirs(f'{here}/Sounds/Splash', exist_ok=True)
    for k in range(5):
        m = int(rate * .75)
        t2, f2 = np.arange(m) / rate, np.fft.rfftfreq(m, 1 / rate)
        def burst(low, high): x = np.fft.irfft(np.fft.rfft(rng.normal(size=m)) * np.exp(-(f2 / high) ** 2) * (1 - np.exp(-(f2 / low) ** 2)), m); return x / x.std()
        x = burst(150, 1300) * np.minimum(t2 / .006, 1) * np.exp(-t2 / .075) + burst(900, 6000) * .4 * np.minimum(t2 / .03, 1) * np.exp(-t2 / .16)
        for _ in range(14):
            at, pitch, long2 = rng.uniform(.04, .5), rng.uniform(420, 1500), rng.uniform(.012, .035)
            p = np.maximum(t2 - at, 0)
            x += .5 * (1 - at) * np.sin(2 * np.pi * (pitch * p + pitch * 5 * p ** 2)) * np.exp(-p / long2) * (t2 > at)
        x *= np.minimum((.75 - t2) / .1, 1)
        wavfile.write(f'{here}/Sounds/Splash/Splash_{k + 1}.wav', rate, (np.tanh(x / np.abs(x).max() * 1.4) * .75 * 32767).astype(np.int16))
    wavfile.write(f'{here}/Music/Surf.wav', rate, (np.tanh(s / np.abs(s).max() * 1.6) * .8 * 32767).astype(np.int16))

if wants('models'):
    import build_flora
