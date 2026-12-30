"""What bodies touch of the fortress walls: as high as the stone that is seen, so whoever climbs one finds its edge.
Measured on the models, in their own size. Used by build_scenes.py and build_world.py."""

END, TOP, BACK, FOOT = 3.725, 7.08, 1.617, 2.549  # half as long as it is; the ledge under the parapet, how deep the wall is there, and on the ground
PARAPET = (.41, 1.62, 7.76)  # from, to, and how high
MERLONS = ((-2.9, -.8), (.8, 2.9))
# Around the way through the gate, seen from the front, on one side of it: the post, and two pieces under the arch. Above it the lintel.
ARCH = (((1.771, 0), (END, 0), (END, TOP), (1.771, TOP)), ((1.824, 4.18), (1.422, 4.95), (1.824, 4.95)), ((1.422, 4.95), (.644, 5.555), (1.824, 5.555), (1.824, 4.95)))
LINTEL = ((-1.824, 5.555), (1.824, 5.555), (1.824, TOP), (-1.824, TOP))
# Broken walls, row behind row: up to which x they are how high. Those of the arenas, seen from close by, have finer steps than those out in the land.
# Rather a little under the stone than over it: nobody may climb where nothing is.
ROWS = (0, .85)  # where each row begins
RUINS = {
    'WallRuinA': ((((-2.58, 2.1), (-2.08, 2.4), (-1.62, 2.7), (-1.17, 3.3), (-0.73, 3.61), (-0.27, 4.2), (0.27, 5.1), (1.33, 5.4), (1.88, 6), (2.73, 6.89), (END, 7.09)),
                  ((-2.58, 1.81), (-2.08, 2.72), (-0.77, 3.3), (-0.27, 3.6), (0.27, 4.51), (1.02, 5.1), (1.88, 5.7), (2.73, 6.59), (3.27, 7.21), (END, 7.5))),
                  (((-2.58, 2.1), (-1.62, 2.41), (-0.27, 3.6), (0.52, 5.1), (1.88, 5.41), (2.73, 6.89), (END, 7.09)),
                  ((-2.58, 1.79), (-1.77, 2.72), (-0.27, 3.58), (0.52, 4.51), (1.33, 5.1), (2.73, 6.3), (END, 7.21)))),
    'WallRuinB': ((((-3.02, 6.6), (-2.58, 5.77), (-2.12, 5.41), (-1.67, 4.92), (-1.07, 3.91), (0.12, 3.6), (0.98, 2.1), (1.43, 3.02), (2.63, 3.9), (3.08, 4.5), (END, 5.11)),
                  ((-2.52, 5.99), (-1.73, 5.1), (-1.07, 4.5), (-0.48, 3.91), (0.12, 3.3), (0.98, 2.1), (1.43, 2.73), (2.08, 3.62), (3.02, 4.2), (END, 4.81))),
                  (((-2.52, 6), (-1.67, 5.11), (-0.88, 3.91), (0.12, 3.6), (1.38, 2.11), (2.93, 3.9), (END, 5.1)),
                  ((-2.52, 5.99), (-1.67, 5.1), (-0.67, 3.92), (0.12, 3.3), (1.38, 2.1), (2.93, 3.91), (END, 5.17)))),
    'WallRuinC': ((((-2.27, 7.09), (-1.67, 6.59), (-1.17, 4.8), (-0.48, 3.88), (0.18, 5.1), (0.73, 6.59), (1.63, 7.09), (2.38, 6.9), (3.27, 7.09), (END, 6.9)),
                  ((-3.27, 7.21), (-2.33, 7.48), (-1.67, 6.59), (-1.17, 4.8), (-0.48, 4.49), (0.18, 5.1), (0.73, 6.01), (END, 7.5))),
                  (((-2.48, 7.09), (-1.67, 6.6), (-0.48, 3.9), (0.32, 5.1), (1.13, 6.61), (END, 6.92)),
                  ((-2.48, 7.48), (-1.67, 6.6), (-0.17, 4.51), (0.73, 5.72), (END, 7.5)))),
}


def slope(y): return FOOT + (BACK - FOOT) * min(y / TOP, 1)  # its back leans


def slab(a, b, *outline): return [(x, y, -z) for x in (a, b) for y, z in outline]


def upright(outline, side=1): return [(x * side, y, z) for x, y in outline for z in (0, -slope(y))]


def wall_shapes(name, alone=False):
    """The points of the convex pieces it is made of. alone: as it stands between the arenas."""
    if name in RUINS:
        pieces = []
        for tops, near, far in zip(RUINS[name][alone], ROWS, (*ROWS[1:], None)):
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
