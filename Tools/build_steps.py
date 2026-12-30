"""Mixes what is heard of somebody who walks: his boots on stone and on soft ground, and what he wears.
And the bare hands and feet of strays.
blender -b --factory-startup -P Tools/build_steps.py -- <folder with the packs> <this project>
Only recordings, all CC0; which ones and where they are from: Sounds/CREDITS.md. The packs lie unpacked in steps, rpg and creature2.
The boot is what one hears. It is deeper than the thin recordings. Steps are heard all the time, so they are dull and begin softly:
they belong in the background. Armour comes a moment later."""
import aud, glob, os, sys, wave
import numpy as np

SRC, HERE = sys.argv[sys.argv.index('--') + 1:]
RATE = 44100
files = {os.path.splitext(os.path.basename(f))[0]: f
         for pack in ('rpg/x/**/*.wav', 'creature2/x/**/*.ogg', 'steps/x/**/*.flac') for f in glob.glob(f'{SRC}/{pack}', recursive=True)}

def filtered(d, low, high):
    """Only what lies between so many hertz, with soft edges."""
    size = 2 * len(d); f = np.fft.rfft(d, size); hz = np.fft.rfftfreq(size, 1 / RATE)
    f *= 1 / np.sqrt(1 + (hz / high) ** 4) / np.sqrt(1 + (low / np.maximum(hz, 1e-3)) ** 4)
    return np.fft.irfft(f, size)[:len(d)]

def loudness(d):
    """Of its loudest 50 ms."""
    k = RATE // 20
    return np.sqrt(np.convolve(d ** 2, np.ones(k) / k).max())

def layer(name, speed, low, high, lasts, before=.012):
    """before: how long after its start it is loudest. lasts: seconds until it has died away."""
    s = aud.Sound(files[name]); d = np.asarray(s.data(), np.float64); d = d.reshape(len(d), -1).mean(1)
    n = int(len(d) / s.specs[0] * RATE / speed)
    d = filtered(np.interp(np.linspace(0, len(d) - 1, n), np.arange(len(d)), d), low, high)
    k = RATE // 200
    peak = int(np.convolve(d ** 2, np.ones(k), 'same').argmax())
    d = d[max(0, peak - int(before * RATE)):][:int(lasts * RATE)]
    rise = min(len(d), RATE // 400)
    d[:rise] *= np.linspace(0, 1, rise)
    d *= np.cos(np.linspace(0, np.pi / 2, len(d))) ** 1.5
    return d / loudness(d)

def save(folder, number, layers, loud, dull):
    parts = [(layer(*what) * volume, int(at * RATE)) for what, volume, at in layers]
    d = np.zeros(max(len(p) + at for p, at in parts))
    for p, at in parts: d[at:at + len(p)] += p
    if dull:  # hardly anything above so many hertz, and no click in front
        d = filtered(filtered(np.concatenate([d, np.zeros(RATE // 50)]), 20, dull), 20, dull)
        rise = RATE // 100
        d[:rise] *= np.sin(np.linspace(0, np.pi / 2, rise)) ** 2
        d[-rise:] *= np.linspace(1, 0, rise)
    d *= loud / loudness(d)
    d = np.tanh(d * 1.2) / 1.2  # rounds off single hard peaks
    d *= loud / loudness(d)
    d *= min(1., .95 / np.abs(d).max())
    path = f'{HERE}/Sounds/{folder}'; os.makedirs(path, exist_ok=True)
    with wave.open(f'{path}/{folder}_{number}.wav', 'wb') as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(RATE); w.writeframes((d * 32767).astype('<i2').tobytes())
    print(f'{folder}_{number} {len(d) / RATE:.2f}s, peak {np.abs(d).max():.2f}, loud {loudness(d):.3f}')

def sounds(folder, variants, loud=.2, dull=0):
    for i, v in enumerate(variants, 1): save(folder, i, v, loud, dull)

FEET = ('L1', 'R1', 'L2', 'R2', 'L3', 'R3')
def weight(speed, lasts=.13): return 'stomp_01', speed, 45, 260, lasts

# ---------- boots ----------
sounds('StoneStep', [[(('Fantozzi-Stone' + f, s, 110, 3400, .26), 1, 0), (weight(w), .8, 0)]
                     for s, w in ((.78, 1.7), (.68, 1.5)) for f in FEET], dull=650)
sounds('SoftStep', [[(('Fantozzi-Sand' + f, s, 90, 1900, .3), 1, 0), (('cloth-heavy', s * 1.3, 90, 900, .2), .45, .01), (weight(w), .9, 0)]
                    for s, w in ((.72, 1.45), (.62, 1.3)) for f in FEET], dull=450)
# Both feet, one a moment after the other, with all his weight.
sounds('StoneLand', [[(('Fantozzi-Stone' + a, .62, 80, 3200, .34), 1, 0), (('Fantozzi-Stone' + b, .7, 100, 3000, .26), .6, .055), (weight(1.05, .26), 1.3, 0)]
                     for a, b in (('L1', 'R2'), ('R3', 'L2'), ('L2', 'R1'), ('R1', 'L3'))], .26, dull=900)
sounds('SoftLand', [[(('Fantozzi-Sand' + a, .56, 70, 1700, .38), 1, 0), (('Fantozzi-Sand' + b, .66, 90, 1700, .28), .6, .06), (weight(.95, .28), 1.4, 0)]
                    for a, b in (('L1', 'R2'), ('R3', 'L2'), ('L2', 'R1'), ('R1', 'L3'))], .26, dull=700)

# ---------- snow ----------
# It gives way with a dull crunch: a handful of short bits of sand, closer and closer together, as the boot presses it down.
def crunch(feet, speed, grains, spread, low=420, high=2600, loud=.55):
    return [((f'Fantozzi-Sand{feet[i % len(feet)]}', speed * (1.15 - .05 * i), low, high, .075 + .012 * (i % 3), .014), loud * (.55 + .45 * np.sin(np.pi * (i + .6) / grains)), spread * (1 - (1 - i / grains) ** 1.5))
            for i in range(grains)]
sounds('SnowStep', [[(('Fantozzi-Sand' + f, s * .8, 70, 900, .3), .9, 0), (weight(w, .16), .55, .01)] + crunch((f, g, 'L2', 'R3'), s, 8, .17)
                    for s, w in ((.92, 1.35), (.8, 1.2)) for f, g in zip(FEET, FEET[1:] + FEET[:1])], dull=520)
sounds('SnowLand', [[(('Fantozzi-Sand' + a, .5, 55, 800, .42), 1.1, 0), (('Fantozzi-Sand' + b, .6, 70, 900, .3), .6, .06), (weight(.85, .3), 1.2, 0)] + crunch((a, b, 'R2'), .78, 11, .26)
                    for a, b in (('L1', 'R2'), ('R3', 'L2'), ('L2', 'R1'), ('R1', 'L3'))], .26, dull=750)
sounds('PawSnow', [[(('Fantozzi-Sand' + f, .95, 120, 1100, .15), .8, 0), (weight(1.9, .09), .4, 0)] + crunch((f, 'R1'), 1.15, 5, .08)
                   for f in FEET], dull=550)

# ---------- strays ----------
# Bare skin that slaps down, and nails that only just scrape along the stone. Short, for they have four of them.
sounds('PawStone', [[(('cloth-heavy', s, 130, 1500, .13, .008), 1, 0), (('Fantozzi-Stone' + f, .9, 500, 3000, .11), .4, .006), (weight(2.3, .08), .5, 0)]
                    for s, f in zip((1.3, 1.16, 1.4, 1.22, 1.08, 1.34), FEET)], dull=700)
sounds('PawSoft', [[(('Fantozzi-Sand' + f, .8, 150, 1700, .15), .8, 0), (('cloth-heavy', s, 100, 900, .13, .008), 1, 0), (weight(2., .09), .6, 0)]
                   for s, f in zip((1.2, 1.05, 1.3, 1.12, .98, 1.25), FEET)], dull=500)
# All of it comes down out of a leap.
sounds('PawLand', [[(('cloth-heavy', s, 80, 1200, .28, .01), 1, 0), (('Fantozzi-Sand' + a, .7, 120, 1700, .26), .5, .03), (('cloth-heavy', s * 1.3, 120, 1300, .15, .008), .6, .06), (weight(1.25, .22), 1.1, 0)]
                   for s, a in ((.85, 'L1'), (.78, 'R3'), (.92, 'L2'), (.81, 'R1'))], .26, dull=800)

# ---------- what he wears ----------
WORN = {  # recordings, speed, lowest and highest hertz
    'Cloth': (('cloth', 'cloth-heavy'), .85, 120, 1800), 'Leather': (('cloth-heavy', 'cloth'), .68, 90, 1300),
    'Chain': (('chainmail1', 'chainmail2'), .82, 180, 3000), 'Plate': (('armor-light', 'chainmail2'), .74, 160, 2800)}
for stuff, ((a, b), s, low, high) in WORN.items():
    sounds(stuff + 'Step', [[((a if i % 3 else b, s * k, low, high, .2, .03), 1, .02)] for i, k in enumerate((1.1, 1, 1.16, .94, 1.06, .9))], dull=high * .4)
    sounds(stuff + 'Move', [[((a, s * k, low, high, .4, .07), 1, 0), ((b, s * j, low, high, .35, .06), .6, .07)] for k, j in ((.95, 1), (.88, 1.08), (1.02, .92), (.92, 1.02))])
    sounds(stuff + 'Land', [[((a, s * k, low, high, .4, .03), 1, .01), ((b, s * j, low, high, .3, .03), .55, .1)] for k, j in ((.85, 1), (.8, 1.08), (.9, .94), (.77, 1.03))])
