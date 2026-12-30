"""Takes the painted figure of Greed apart into pictures of its parts, so that each can be made into a model of its own.

python_embeded/python.exe Tools/classes/greed_pictures.py [picture] [folder]

Every part stays where it is in the picture, unless it is enlarged: then parts.json says from where to where, and by how much.
For another class: other outlines, the rest stays.
"""
import json, os, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

SOURCE = sys.argv[1] if len(sys.argv) > 1 else 'C:/ComfyUI/vorlagen/klasse_habgier.png'
OUT = sys.argv[2] if len(sys.argv) > 2 else 'C:/ComfyUI/klassen/habgier/bilder'
BACK, LINING, MIDDLE = (222, 222, 222), (34, 26, 22), 508.5
os.makedirs(OUT, exist_ok=True)
whole = Image.open(SOURCE).convert('RGB')
W, H = whole.size
A = np.asarray(whole).astype(float)
Y, X = np.mgrid[0:H, 0:W]


def inside(*points):
    im = Image.new('L', (W * 2, H * 2)); ImageDraw.Draw(im).polygon([(x * 2, y * 2) for x, y in points], fill=255)
    return np.asarray(im.resize((W, H), Image.LANCZOS)) > 127


def soft(mask, by=0.7): return np.asarray(Image.fromarray((mask * 255).astype('uint8')).filter(ImageFilter.GaussianBlur(by))).astype(float)[..., None] / 255


def lay(under, over, mask, by=0.7):
    m = soft(mask, by); return under * (1 - m) + over * m


def save(name, picture, box=(0, 0, W, H), times=2):
    im = Image.fromarray(picture.clip(0, 255).astype('uint8')).crop(box)
    im.resize((round(im.width * times), round(im.height * times)), Image.LANCZOS).save(f'{OUT}/{name}.png')
    parts[name] = dict(box=box, times=times)


parts = {}
flat = np.ones_like(A) * BACK
solid = np.abs(A - np.median(A[:40, :40], (0, 1))).max(-1) > 14

# ---------- the scarf in front ----------
cloth = inside((398, 622), (520, 636), (616, 634), (640, 800), (672, 1050), (640, 1080), (618, 1135), (575, 1110), (560, 930), (515, 905), (520, 850), (528, 750), (398, 695))
red = (A[..., 0] - A[..., 2] > 34) & cloth
body = inside((400, 628), (616, 640), (634, 790), (652, 930), (661, 1012), (612, 1052), (582, 1088), (580, 975), (600, 950), (562, 925), (558, 872), (522, 852), (530, 750), (402, 694))
red = np.asarray(Image.fromarray(((red | body) * 255).astype('uint8')).filter(ImageFilter.MedianFilter(3))) > 127
Image.fromarray((red * 255).astype('uint8')).save(OUT + '/mask_scarf.png')

# ---------- the coat, with everything above the legs ----------
between = inside((379, 826), (415, 832), (470, 838), (492, 842), (500, 838), (506, 800), (513, 800), (517, 840), (530, 845), (640, 800), (651, 893), (668, 888), (674, 940), (683, 1003), (683, 1536), (330, 1536), (337, 1003), (348, 940), (354, 886), (367, 893))
legs = (between | (Y > 1003)) & ~red
coat = lay(A, flat, legs & (Y >= 927))
coat = lay(coat, np.ones_like(A) * LINING, legs & (Y < 927) & (X > 340) & (X < 678))
# Head and hands are models of their own: here collar and cuffs stand open.
mirrored = lambda points: [(2 * MIDDLE - x, y) for x, y in points]
dark = np.ones_like(A) * LINING
top = [(459, 222), (466, 239), (482, 251), (507, 255), (534, 250), (552, 236), (558, 222), (552, 209), (552, 189)]
coat = lay(coat, flat, inside((464, 189), (464, 209), *top, (640, 150), (640, 0), (380, 0), (380, 150)))
coat = lay(coat, dark, inside((463, 189), (485, 184), (508, 182), (531, 184), (553, 189), (553, 209), *top[::-1][2:], (465, 209)))
coat = lay(coat, np.ones_like(A) * (92, 68, 48), inside((463, 190), (485, 185), (508, 183), (531, 185), (554, 190), (553, 186), (531, 180), (508, 178), (485, 180), (464, 186)))
hand = [(122, 660), (140, 672), (158, 684), (172, 700), (172, 900), (0, 900), (0, 655), (112, 652)]
mouth = [(115, 649), (125, 643), (146, 648), (162, 661), (167, 671), (159, 684), (140, 674), (122, 661)]
for turn in (list, mirrored):
    coat = lay(coat, flat, inside(*turn(hand)))
    coat = lay(coat, dark, inside(*turn(mouth)))
save('coat', coat, (0, 0, W, 1160))

# ---------- the legs without it: the right one is seen whole, the left one behind the scarf is its mirror ----------
own = A.copy()
mirror = own[:, np.clip(np.round(2 * MIDDLE - X[0]).astype(int), 0, W - 1)]
hidden = (Y < 1135) & (X > MIDDLE)
leg = np.where(hidden[..., None], mirror, own)
line = inside((345, 1010), (347, 940), (350, 880), (356, 800), (370, 720), (386, 640), (388, 596), (508.5, 596), (508.5, 850), (500, 880), (487, 930), (478, 985), (470, 1020))
line |= line[:, np.clip(np.round(2 * MIDDLE - X[0]).astype(int), 0, W - 1)]
seen = solid & (Y > 1002)
seen = np.where(hidden, seen[:, np.clip(np.round(2 * MIDDLE - X[0]).astype(int), 0, W - 1)], seen)
# Where the coat hides them, their cloth goes on upwards as it is on the thigh.
start, tall = 850, 120
back = np.abs((Y - start) % (2 * tall) - tall)
filler = A[(start + tall - back).clip(0, H - 1), np.where(X < MIDDLE, X, np.round(2 * MIDDLE - X)).astype(int).clip(372, 470)]
free = inside((386, 850), (480, 850), (470, 1005), (348, 1005), (352, 960), (358, 903), (376, 899))
free |= free[:, np.clip(np.round(2 * MIDDLE - X[0]).astype(int), 0, W - 1)]
picture = lay(flat, lay(filler, leg, free | (Y > 1000), 3), (line & (Y < 1010)) | seen)
picture[(Y > 850) & (Y < 1005) & (np.abs(X - MIDDLE) < 5) & line] *= 0.6
save('legs', picture, (300, 576, 720, H), 2.4)
# The generator paints anew what the coat hides, so that the trousers are whole.
hole = (Y < 1003) | (np.abs(Y - 1135) < 9) & (X > MIDDLE)
parts.pop('legs'); save('mask_legs', np.repeat(hole[..., None] * 255., 3, 2), (300, 576, 720, H), 2.4)
parts['legs'] = parts.pop('mask_legs')
if not os.path.exists(OUT + '/../legs_whole.png') or 'legs' in sys.argv:
    sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
    import studio
    studio.repaint(OUT + '/legs.png', OUT + '/mask_legs.png', 'Studio photograph of plain dark brown leather trousers with a simple waistband, front view, symmetric, both hips and thighs fully visible, '
        'smooth matte leather with a vertical seam down the middle of each thigh, tucked into brown leather boots, no belt, no person, plain light grey background', OUT + '/../legs_whole.png', seed=3, denoise=.8)
# In the colour of what is painted, and that itself on top of it.
box = (300, 576, 720, H)
new = np.asarray(Image.open(OUT + '/../legs_whole.png').convert('RGB').resize((box[2] - box[0], box[3] - box[1]), Image.LANCZOS)).astype(float)
at = flat.copy(); at[box[1]:box[3], box[0]:box[2]] = new
cloth, seen = (np.abs(at - BACK).max(-1) > 45) & (Y < 1003), (free & (Y > 880) & (Y < 1000) & (X < MIDDLE))
light, own = at.mean(-1), leg[seen]
tone = own.mean(0) * (1 + .55 * ((light - light[cloth].mean()) / light[cloth].mean()))[..., None]
at = lay(at, tone.clip(0, 150), cloth, 1)
inner = np.asarray(Image.fromarray((free * 255).astype('uint8')).filter(ImageFilter.MinFilter(9))) > 127
at = lay(at, leg, inner & (Y > 893) | (Y > 1003), 4)
save('legs', at, box, 2.4)

# ---------- the head down to the mail ----------
neck = inside((408, 0), (600, 0), (600, 118), (588, 150), (574, 178), (556, 196), (560, 236), (556, 300), (530, 312), (490, 312), (462, 300), (458, 236), (464, 196), (446, 178), (426, 140), (408, 118))
save('head', lay(flat, A, neck & solid, 0.6), (352, 0, 668, 320), 4)

# ---------- one hand with its cuff, the other one is its mirror ----------
save('hand', lay(flat, A, (X < 215) & (Y > 565) & solid, 0.6), (20, 560, 240, 820), 5)
json.dump(parts, open(OUT + '/parts.json', 'w'), indent=1)
