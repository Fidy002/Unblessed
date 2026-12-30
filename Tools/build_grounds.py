"""Makes what the ground turns into where an attack runs over it: one picture for each element, one below the other, in the order of
Element.cs: fire, thorns, light, frost, blood, and torn earth for those without one. All of them repeat.
Grounds_Color.png: colour, height. Grounds_Normal.png: slope in x and y, roughness, where it glows.
python build_grounds.py   (needs numpy, scipy and Pillow)"""
import os
from multiprocessing import Pool
import numpy as np
from PIL import Image
from scipy.ndimage import gaussian_filter
from scipy.spatial import cKDTree

HERE = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
N = 1024
Y, X = np.mgrid[:N, :N]


def blur(a, s): return gaussian_filter(a, s, mode='wrap')
def step(a, b, x): t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)
def mix(a, b, t): return np.asarray(a, float) * (1 - t[..., None]) + np.asarray(b, float) * t[..., None]
def even(a): a = a - a.min(); return a / a.max()


def clouds(seed, low, high, slope=1.6):
    """0 to 1. low, high: how many waves fit in."""
    f = np.hypot(np.fft.fftfreq(N)[:, None], np.fft.rfftfreq(N)[None]) * N
    much = np.where((f >= low) & (f <= high), 1 / np.maximum(f, 1) ** slope, 0)
    a = np.fft.irfft2(np.fft.rfft2(np.random.default_rng(seed).normal(size=(N, N))) * much, (N, N))
    return np.clip((a - a.mean()) / a.std() * .22 + .5, 0, 1)


def cells(seed, count, bend=50):
    """Pixels to the border of the nearest cell, a number of its own for each cell, and a slope of its own."""
    rng = np.random.default_rng(seed)
    p = rng.random((count, 2)) * N
    all_ = np.concatenate([p + [x, y] for x in (-N, 0, N) for y in (-N, 0, N)])
    at = np.stack([X + (clouds(seed + 1, 3, 24) - .5) * bend, Y + (clouds(seed + 2, 3, 24) - .5) * bend], -1).reshape(-1, 2)
    _, i = cKDTree(all_).query(at, 2)
    a, b = all_[i[:, 0]], all_[i[:, 1]]
    border = np.abs(((at - (a + b) / 2) * (b - a)).sum(1) / np.linalg.norm(b - a, axis=1)).reshape(N, N)
    own, lean = rng.random(count), rng.normal(size=(count, 2))
    k = i[:, 0] % count
    return border, own[k].reshape(N, N), (((at - a) * lean[k]).sum(1) / (N / np.sqrt(count))).reshape(N, N)


def picture(path):
    a = np.asarray(Image.open(f'{HERE}/Art/{path}').convert('RGB').resize((N, N), Image.LANCZOS), float) / 255
    return a, a.mean(-1)


def roots(seed, count, thick, long):
    """Wound over each other: height, along the grain, and where there are any."""
    rng = np.random.default_rng(seed)
    high, grain = np.zeros((N, N)), np.zeros((N, N))

    def stamp(x, y, r, base, g):
        w = int(np.ceil(r)) + 1
        ys, xs = np.arange(int(y) - w, int(y) + w + 1), np.arange(int(x) - w, int(x) + w + 1)
        d2 = ((ys[:, None] - y) ** 2 + (xs[None] - x) ** 2) / (r * r)
        h = np.where(d2 < 1, base + r * np.sqrt(np.maximum(0, 1 - d2)), 0)
        at = np.ix_(ys % N, xs % N)
        over = h > high[at]
        high[at] = np.where(over, h, high[at]); grain[at] = np.where(over, g, grain[at])

    for k in range(count):
        x, y, turn, bend = rng.random() * N, rng.random() * N, rng.random() * 2 * np.pi, 0.
        full, reach, base = rng.uniform(*thick), int(rng.uniform(*long)), 26 * k / count
        tone = rng.random()
        for s in range(reach):
            t = s / reach
            bend = bend * .97 + rng.normal() * .0035
            turn += bend
            r = max(1.6, full * (1 - t) ** .7 * (1 + .12 * np.sin(s * .13 + tone * 9)))
            x += np.cos(turn) * 1.6; y += np.sin(turn) * 1.6
            stamp(x, y, r, base + 5 * np.sin(s * .03 + tone * 20), tone)
            if s % 26 == 13 and full > 7: # a thorn
                side = turn + (np.pi / 2 if rng.random() < .5 else -np.pi / 2) + rng.normal() * .3
                l = rng.uniform(1.3, 2.3) * full
                for q in range(int(l)): stamp(x + np.cos(side) * (r * .7 + q), y + np.sin(side) * (r * .7 + q), max(.9, full * .32 * (1 - q / l)), base + r + 3, 2.)
    return high, grain


def fire():
    crust, tone = picture('Biomes/Textures/AshCrust_Color.png')
    a, own, lean = cells(11, 46, 90)
    b, own2, _ = cells(12, 420, 40)
    much = clouds(13, 1, 6)
    wide = 3 + 11 * step(.35, .75, much)
    crack = np.exp(-(a / wide) ** 2)
    fine = np.exp(-(b / (1 + 2.4 * much)) ** 2) * step(.42, .68, much)
    glow = np.clip(crack + .55 * fine + .28 * np.exp(-a / 26) * step(.4, .8, much), 0, 1) * (.55 + .45 * clouds(14, 8, 90, 1))
    height = even(.55 * step(0, 30, a) + .12 * own + .1 * lean + .2 * blur(tone, 1) + .12 * step(0, 8, b))
    colour = np.clip(crust * .34 * (.6 + .5 * own2[..., None]), 0, 1) * (.45 + .55 * step(0, 14, a))[..., None]
    colour = mix(colour, (.42, .4, .39), .35 * step(.62, .85, clouds(15, 20, 200, 1)) * step(10, 40, a)) # ash on it
    return colour, height, .92 - .1 * crack, glow, 9


def thorns():
    earth, tone = picture('Ruins/Textures/Mud_Color.jpg')
    high, grain = roots(21, 46, (6, 21), (260, 620))
    there = step(.5, 6, high)
    bark = clouds(22, 40, 380, .6)
    wood = mix((.25, .19, .13), (.40, .33, .22), np.clip(grain, 0, 1)) * (.55 + .8 * bark)[..., None]
    wood = mix(wood, (.27, .33, .12), .55 * step(.52, .72, clouds(23, 3, 40)) * (grain < 1.5)) # moss
    wood = mix(wood, (.62, .54, .38), .85 * (grain > 1.5)) # thorns are paler
    dark = np.clip((blur(high, 9) - high) / 16, 0, 1) # in the shade of others
    colour = mix(earth * (.55, .47, .38), wood, there) * (1 - .72 * dark)[..., None]
    height = even(high + 5 * tone + 2.5 * bark * there)
    return colour, height, .88 - .2 * there * bark, .5 * step(.6, .8, clouds(24, 2, 14)) * (1 - there) * dark, 11


def light():
    stone, tone = picture('Biomes/Textures/Salt_Color.png')
    a, own, lean = cells(31, 34, 110)
    b, _, _ = cells(32, 210, 60)
    much = clouds(33, 1, 7)
    line = np.exp(-(a / (2.2 + 3.4 * much)) ** 2)
    thin = np.exp(-(b / 1.7) ** 2) * step(.45, .62, much)
    glow = np.clip(line + .7 * thin + .22 * np.exp(-a / 22), 0, 1)
    grey = blur(tone, .7) - blur(tone, 40)
    colour = np.array([.86, .81, .71]) * (.88 + .16 * own + 1.1 * grey)[..., None]
    colour = mix(colour, (.93, .74, .36), .85 * np.clip(line + thin, 0, 1)) * (.72 + .28 * step(0, 9, a))[..., None]
    height = even(.4 * step(0, 9, a) + .12 * own + .12 * lean + 1.1 * grey + .08 * step(0, 4, b))
    return colour, height, .55 - .25 * line, glow, 6


def frost():
    _, tone = picture('Biomes/Textures/Snow_Color.png')
    deep, wave = clouds(41, 1, 7), clouds(42, 5, 60)
    colour = mix(mix((.13, .33, .50), (.38, .66, .80), step(.2, .8, deep)), (.62, .84, .92), .45 * step(.45, .85, wave))
    height, white, glow = .25 * wave, np.zeros((N, N)), np.zeros((N, N))
    # Breaks that go down into it: a sharp line, and beside it a veil on one side only.
    for seed, count, wide, veil, much in ((43, 16, 2.6, 46, 1.), (44, 70, 1.6, 20, .7), (45, 330, 1.1, 8, .4)):
        a, own, lean = cells(seed, count, 120)
        some = step(.36, .56, clouds(seed + 20, 2, 16)) if count > 20 else 1.
        line = np.exp(-(a / wide) ** 2) * some
        white = np.maximum(white, much * np.maximum(line, .55 * np.exp(-a / veil) * step(.45, .9, own) * (.4 + .9 * clouds(seed + 30, 12, 240, 1)) * some))
        height = height + much * (.16 * lean * some - .3 * line)
        glow = np.maximum(glow, line * much)
        colour = colour * (1 + .16 * much * (own - .5) * some)[..., None] if count > 20 else colour * (.86 + .26 * own)[..., None]
    rng, bubble = np.random.default_rng(46), np.zeros((N, N))
    for x, y, r in zip(rng.integers(0, N, 900), rng.integers(0, N, 900), rng.uniform(1, 4.5, 900)):
        w = int(r) + 2
        ys, xs = np.arange(y - w, y + w + 1), np.arange(x - w, x + w + 1)
        d = np.hypot(ys[:, None] - y, xs[None] - x) / r
        at = np.ix_(ys % N, xs % N)
        bubble[at] = np.maximum(bubble[at], np.clip(1.4 - abs(d - .75) * 3, 0, 1) * (d < 1.1))
    rime = step(.50, .72, .6 * clouds(47, 2, 12) + .4 * clouds(48, 20, 300, .8)) # hoar frost lies on it
    colour = mix(colour, (.90, .96, .99), np.clip(white + .3 * bubble, 0, 1))
    colour = mix(colour, np.array([.86, .93, .97]) * 1., .82 * rime) * (.93 + .14 * (tone - tone.mean()) / max(tone.std(), 1e-3) * .4)[..., None]
    height = even(height + .22 * rime * (.6 + .8 * clouds(49, 60, 400, .4)))
    return colour, height, np.clip(.1 + .14 * white + .55 * rime, 0, 1), glow, 5


def blood():
    earth, tone = picture('Ruins/Textures/Mud_Color.jpg')
    pool = step(.47, .56, .75 * clouds(51, 2, 14) + .25 * clouds(52, 14, 120, 1))
    a, _, _ = cells(53, 60, 130)
    b, _, _ = cells(54, 300, 70)
    vein = np.clip(np.exp(-(a / 8) ** 2) + .6 * np.exp(-(b / 4) ** 2) * step(.4, .6, clouds(55, 2, 10)), 0, 1)
    colour = np.array([.36, .055, .045]) * (.45 + 1.1 * tone)[..., None]
    colour = mix(colour, (.17, .006, .012), pool)
    colour = mix(colour, (.50, .10, .085), .75 * vein * (1 - .6 * pool))
    height = even(.5 * tone * (1 - pool) + .3 * (1 - pool) + .42 * blur(vein, 1.2) + .02 * clouds(56, 6, 40))
    return colour, height, .72 - .62 * pool * (1 - .6 * vein) - .3 * vein * (1 - pool), vein * step(.45, .7, clouds(57, 2, 12)), 8


def earth():
    mud, tone = picture('Ruins/Textures/Mud_Color.jpg')
    stones, grey = picture('Biomes/Textures/AshScree_Color.png')
    a, own, lean = cells(61, 30, 120)
    b, own2, lean2 = cells(62, 190, 70)
    wide = 5 + 13 * clouds(63, 2, 10)
    broken = step(.45, .6, clouds(64, 2, 9))
    crack = np.clip(np.exp(-(a / wide) ** 2) + .8 * np.exp(-(b / (wide * .4)) ** 2) * broken, 0, 1)
    lies = step(.52, .66, clouds(65, 3, 30)) * (1 - crack)
    warm = stones * np.array([1.12, .98, .82])
    colour = mix(mud * np.array([1.1, .92, .76]) * (.72 + .4 * own + .25 * own2 * broken)[..., None], warm, .75 * lies) * (1 - .86 * crack)[..., None]
    height = even(.5 * (1 - blur(crack, 1.5)) + .16 * own + .2 * lean + .1 * lean2 * broken + .22 * tone + .2 * grey * lies)
    return colour, height, np.full((N, N), .95), crack, 13


def made(make):
    colour, height, rough, glow, bump = make()
    soft = blur(height, .8) * bump * 4
    dx, dy = (np.roll(soft, -1, 1) - np.roll(soft, 1, 1)) / 2, (np.roll(soft, -1, 0) - np.roll(soft, 1, 0)) / 2
    long = np.sqrt(dx * dx + dy * dy + 1)
    return np.dstack([colour, height]), np.dstack([.5 - .5 * dx / long, .5 - .5 * dy / long, rough, glow])


def main():
    with Pool(3) as many: colours, slopes = zip(*many.map(made, (fire, thorns, light, frost, blood, earth), 1))
    for name, all_ in (('Color', colours), ('Normal', slopes)):
        a = (np.clip(np.concatenate(all_), 0, 1) * 255 + .5).astype(np.uint8)
        Image.fromarray(a, 'RGBA').save(f'{HERE}/Art/Effects/Grounds_{name}.png')
        if name == 'Color': look = a
    # Only to look at: all six side by side.
    out = os.environ.get('LOOK')
    if out: Image.fromarray(np.vstack([np.hstack([look[i * N:(i + 1) * N, :, :3] for i in r]) for r in ((0, 1, 2), (3, 4, 5))])).resize((1536, 1024)).save(out)


if __name__ == '__main__': main()
