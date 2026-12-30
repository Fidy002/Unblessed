# The pattern by which blood lies on a figure, as a block of space that repeats in every direction: so it knows no seams.
# Needs Pillow, numpy and scipy.  python Tools/make_blood_pattern.py
# Red: how much blood it takes until this place is covered: single drops first, then splashes, at last everything between them.
# Green: how high the clots stand. Blue: the same as red for trickles, which run along y.
import os, numpy as np
from PIL import Image
from scipy.ndimage import gaussian_filter, zoom

N, WIDE, HIGH = 128, 16, 8  # places along each side, and how the slices lie in the picture
dice = np.random.default_rng(11)
here = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))


def noise(cells):
    """Soft, repeating, about -1 to 1."""
    n = gaussian_filter(dice.standard_normal((N, N, N)), N / cells / 2.2, mode='wrap')
    return n / (n.std() * 2.2)


def balls(count, low, high, value, power=2.0, down=None):
    """The highest of many soft balls at every place. down: they are drawn out along y and hang from a thin thread."""
    out = np.zeros((N, N, N), np.float32)  # z, y, x
    for _ in range(count):
        r = low + (high - low) * dice.random() ** power
        at = dice.random(3) * N
        long = 0 if down is None else down[0] + (down[1] - down[0]) * dice.random()
        z, x = [np.arange(int(c - r) - 1, int(c + r) + 2) for c in (at[0], at[2])]
        y = np.arange(int(at[1] - r) - 1, int(at[1] + r + long) + 2)
        up = np.clip((y - at[1]) / max(long, 1e-3), 0, 1) if long else np.zeros(len(y))
        off_y = np.where(y > at[1], np.maximum(y - at[1] - long, 0) if long else y - at[1], y - at[1])
        round_ = r * (1 - 0.45 * np.sin(up * np.pi / 2)) if long else np.full(len(y), r)
        d = np.sqrt((z - at[0])[:, None, None] ** 2 + off_y[None, :, None] ** 2 + (x - at[2])[None, None, :] ** 2) / round_[None, :, None]
        v = np.where(d < 1, value(r, dice.random()) + 0.35 * (1 - d) - (0.25 * up)[None, :, None], 0)
        where = np.ix_(z % N, y % N, x % N)
        out[where] = np.maximum(out[where], v)
    return out


def even(field):
    """Every value equally often."""
    rank = np.empty(field.size, np.float32)
    rank[np.argsort(field, axis=None, kind='stable')] = np.linspace(0, 1, field.size)
    return rank.reshape(field.shape)


def bent(field, far, cells):
    """Pulled out of shape, so that nothing stays round."""
    from scipy.ndimage import map_coordinates
    grid = np.meshgrid(*[np.arange(N)] * 3, indexing='ij')
    return map_coordinates(field, [g + noise(cells) * far for g in grid], order=1, mode='grid-wrap')


large = balls(60, 11, 24, lambda r, c: 0.1 + 0.5 * c)
middle = balls(420, 4, 9, lambda r, c: 0.05 + 0.75 * c)
small = balls(3600, 1.3, 3.2, lambda r, c: 0.05 + 0.85 * c)
splashes = np.maximum(bent(np.maximum(large, middle), 4.5, 9), small) + 0.10 * noise(7) + 0.03 * noise(22)
red = 1 - even(gaussian_filter(splashes, 0.6, mode='wrap'))

clots = np.maximum(balls(900, 4, 10, lambda r, c: 0.25 + 0.4 * c), 0.8 * balls(5000, 1.8, 4, lambda r, c: 0.2 + 0.5 * c))
clots = gaussian_filter(bent(clots, 2.0, 12), 0.8, mode='wrap') + 0.05 * noise(16)
green = np.clip((clots - np.percentile(clots, 1)) / (np.percentile(clots, 99.5) - np.percentile(clots, 1)), 0, 1)

runs = balls(420, 1.8, 4.2, lambda r, c: 0.3 + 0.6 * c, down=(18, 62))
blue = 1 - np.clip(gaussian_filter(bent(runs, 1.2, 8), 0.5, mode='wrap'), 0, 1)

block = (np.stack([red, green, blue], -1) * 255 + 0.5).clip(0, 255).astype(np.uint8)
sheet = np.zeros((HIGH * N, WIDE * N, 3), np.uint8)
for z in range(N): sheet[z // WIDE * N:(z // WIDE + 1) * N, z % WIDE * N:(z % WIDE + 1) * N] = block[z]
Image.fromarray(sheet).save(here + '/Art/Effects/BloodPattern.png', optimize=True)
open(here + '/Art/Effects/BloodPattern.png.import', 'w', newline='\n').write(f'''[remap]

importer="3d_texture"
type="CompressedTexture3D"

[deps]

source_file="res://Art/Effects/BloodPattern.png"

[params]

compress/mode=0
compress/high_quality=false
compress/lossy_quality=0.7
compress/hdr_compression=1
compress/channel_pack=1
mipmaps/generate=true
mipmaps/limit=-1
slices/horizontal={WIDE}
slices/vertical={HIGH}
''')
print('covered at 0.2, 0.5:', (red < 0.2).mean(), (red < 0.5).mean(), 'trickles', (blue < 0.5).mean())
