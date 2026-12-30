"""What bodies touch of the fortress walls: as high as the stone that is seen, so whoever climbs one finds its edge.
Measured on the models, in their own size. Used by build_scenes.py and build_world.py."""

END, TOP, BACK, FOOT = 3.725, 7.08, 1.617, 2.549  # half as long as it is; the ledge under the parapet, how deep the wall is there, and on the ground
PARAPET = (.41, 1.62, 7.76)  # from, to, and how high
MERLONS = ((-2.9, -.8), (.8, 2.9))
# Around the way through the gate, seen from the front, on one side of it: the post, and two pieces under the arch. Above it the lintel.
ARCH = (((1.771, 0), (END, 0), (END, TOP), (1.771, TOP)), ((1.824, 4.18), (1.422, 4.95), (1.824, 4.95)), ((1.422, 4.95), (.644, 5.555), (1.824, 5.555), (1.824, 4.95)))
LINTEL = ((-1.824, 5.555), (1.824, 5.555), (1.824, TOP), (-1.824, TOP))
# Broken walls: up to which x they are how high. Those of the arenas, seen from close by, are finer: a row in front and one behind.
RUINS = {
    'WallRuinA': (((-2.52, 2.1), (-2.1, 2.4), (-1.56, 2.7), (-.78, 3.6), (-.24, 4.2), (.3, 5.1), (1.38, 5.41), (1.92, 6.), (2.76, 6.89), (END, 7.18)),
                  ((-3., 1.51), (-2.52, 1.81), (-2.1, 2.72), (-1.56, 3.3), (-.24, 3.59), (.3, 4.5), (1.32, 5.09), (1.92, 6.28), (2.76, 6.6), (END, 7.21)),
                  ((-2.04, 2.), (-1.2, 3.15), (-.24, 3.88), (1.35, 5.1), (2.76, 6.6), (END, 7.2))),
    'WallRuinB': (((-3.06, 6.3), (-2.52, 6.), (-1.74, 5.4), (-1.08, 4.2), (-.48, 3.9), (.06, 3.6), (1.02, 2.1), (2.64, 3.9), (3.06, 4.5), (END, 5.1)),
                  ((-3.06, 6.29), (-2.58, 5.98), (-1.74, 5.1), (-1.08, 4.5), (-.48, 3.91), (.06, 3.31), (1.02, 2.09), (2.1, 3.89), (3.06, 4.2), (END, 5.39)),
                  ((-2.58, 6.3), (-1.74, 5.25), (.06, 3.9), (1.38, 2.1), (END, 4.06))),
    'WallRuinC': (((-2.34, 7.48), (-1.74, 6.6), (-1.2, 4.8), (-.48, 3.88), (.18, 5.1), (.72, 6.6), (1.56, 7.5), (2.4, 6.9), (3.24, 7.18), (END, 6.9)),
                  ((-2.34, 7.48), (-1.74, 6.6), (-1.2, 4.8), (-.12, 4.5), (.72, 6.), (1.56, 7.79), (END, 7.5)),
                  ((-1.74, 7.47), (-.48, 4.21), (.72, 5.56), (1.56, 7.63), (END, 7.29))),
}


def slope(y): return FOOT + (BACK - FOOT) * min(y / TOP, 1)  # its back leans


def slab(a, b, *outline): return [(x, y, -z) for x in (a, b) for y, z in outline]


def upright(outline, side=1): return [(x * side, y, z) for x, y in outline for z in (0, -slope(y))]


def wall_shapes(name, alone=False):
    """The points of the convex pieces it is made of. alone: as it stands between the arenas."""
    if name in RUINS:
        front, back, whole = RUINS[name]
        pieces = []
        for tops, near, far in ((whole, 0, None),) if alone else ((front, 0, .85), (back, .85, None)):
            x = -END
            for to, high in tops:
                pieces.append(slab(x, to, (0, near), (high, near), (high, far or slope(high)), (0, far or FOOT)))
                x = to
        return pieces
    near, far, high = PARAPET
    if name == 'Gate': pieces = [upright(LINTEL)] + [upright(p, side) for side in (1, -1) for p in ARCH]
    else: pieces = [slab(-END, END, (0, 0), (TOP, 0), (TOP, BACK), (0, FOOT))]
    pieces.append(slab(-END, END, (TOP - .1, near), (high, near), (high, far), (TOP - .1, far)))
    if name != 'WallA': pieces += [slab(a, b, (high - .1, .52), (8.58, .52), (8.25, far), (high - .1, far)) for a, b in MERLONS]
    return pieces
