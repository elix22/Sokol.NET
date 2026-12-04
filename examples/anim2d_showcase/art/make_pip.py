#!/usr/bin/env python3
"""Paints scene 5's character ("Pip", a bunny) as a layered OpenRaster file: long ears in two pieces each and a scarf in
three pieces, each piece in its own nested group, so the GameEditor's Import Layers makes a chain of bones for them and
physics can swing them. Made for this project from simple shapes, free to ship.

Output: ../Editor/anim2d/pip.ora (canvas 640 x 640; the editor maps canvas x - 320 to world x and 640 - y to world y).

Run:  python3 examples/anim2d_showcase/art/make_pip.py
"""
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from make_kit import Layer, ellipse, limb, pivot, write_ora, s, LINE  # noqa: E402

OUT = os.path.normpath(os.path.join(HERE, "..", "Editor", "anim2d", "pip.ora"))

FUR = (236, 240, 250, 255)
FUR_DARK = (204, 210, 228, 255)
PINK = (244, 162, 178, 255)
SCARF = (226, 78, 70, 255)
SCARF_DARK = (186, 52, 50, 255)
STRIPE = (255, 214, 102, 255)

# Joints on the canvas (y down). Each chain runs from its base outwards.
EAR_L = [(292, 262), (280, 178), (262, 96)]
EAR_R = [(350, 262), (366, 178), (388, 98)]
SCARF_TAIL = [(286, 404), (236, 424), (192, 452), (156, 488)]


def ear_piece(name, a, b, width):
    L = Layer(name)
    limb(L, a[0], a[1], b[0], b[1], width, FUR)
    # the pink inside, a thinner stripe along the middle
    import math
    dx, dy = b[0] - a[0], b[1] - a[1]
    n = math.hypot(dx, dy)
    ux, uy = dx / n, dy / n
    L.d.line([s(a[0] + ux * 6), s(a[1] + uy * 6), s(b[0] - ux * 4), s(b[1] - uy * 4)], fill=PINK, width=int(s(width * 0.42)))
    return L


def scarf_piece(name, a, b, width, last=False):
    L = Layer(name)
    limb(L, a[0], a[1], b[0], b[1], width, SCARF if not last else SCARF_DARK)
    mx, my = (a[0] + b[0]) / 2, (a[1] + b[1]) / 2
    L.d.ellipse([s(mx - 6), s(my - 6), s(mx + 6), s(my + 6)], fill=STRIPE)
    if last:
        # fringe at the end
        for k in (-10, 0, 10):
            L.d.line([s(b[0] + k * 0.6), s(b[1] + 4), s(b[0] + k * 0.6 - 6), s(b[1] + 22)], fill=SCARF_DARK, width=int(s(4)))
    return L


def chain(prefix, joints, piece):
    """Nested groups: prefix-1 (pivot at joint 0) holds piece 1 and group prefix-2 (pivot at joint 1), and so on."""
    node = None
    for i in range(len(joints) - 2, -1, -1):
        p = piece(f"{prefix}-{i + 1}", joints[i], joints[i + 1], i)
        children = [p] if node is None else [node, p]   # the outer piece under the inner one: the joint reads as a fold
        node = (f"{prefix}-{i + 1}", pivot(*joints[i]), children)
    return node


def paint():
    torso = Layer("torso")
    ellipse(torso, 320, 476, 84, 92, FUR)
    ellipse(torso, 326, 492, 50, 58, (255, 255, 255, 255), line=None)

    feet = Layer("feet")
    ellipse(feet, 282, 572, 34, 18, FUR_DARK)
    ellipse(feet, 360, 572, 34, 18, FUR)

    wrap = Layer("scarf-wrap")
    wrap.d.rounded_rectangle([s(250), s(384), s(392), s(414)], radius=s(14), fill=LINE)
    wrap.d.rounded_rectangle([s(254), s(388), s(388), s(410)], radius=s(11), fill=SCARF)
    for x in (282, 322, 362):
        wrap.d.ellipse([s(x - 6), s(393), s(x + 6), s(405)], fill=STRIPE)

    head = Layer("head")
    ellipse(head, 322, 322, 90, 78, FUR)
    ellipse(head, 270, 350, 18, 11, PINK, line=None)
    ellipse(head, 378, 350, 18, 11, PINK, line=None)

    face = Layer("face")
    for ex in (292, 352):
        ellipse(face, ex, 316, 11, 15, LINE, line=None)
        ellipse(face, ex + 3, 310, 4, 5, (255, 255, 255, 255), line=None)
    face.d.polygon([(s(315), s(338)), (s(329), s(338)), (s(322), s(347))], fill=PINK)
    face.d.arc([s(306), s(342), s(322), s(358)], 20, 160, fill=LINE, width=s(3))
    face.d.arc([s(322), s(342), s(338), s(358)], 20, 160, fill=LINE, width=s(3))

    ear_l = chain("ear-left", EAR_L, lambda n, a, b, i: ear_piece(n, a, b, 40 - i * 6))
    ear_r = chain("ear-right", EAR_R, lambda n, a, b, i: ear_piece(n, a, b, 40 - i * 6))
    scarf = chain("scarf", SCARF_TAIL, lambda n, a, b, i: scarf_piece(n, a, b, 30 - i * 3, last=i == len(SCARF_TAIL) - 2))

    # The stack: groups are bones; bottom first in each list.
    return ("body", pivot(320, 560), [
        scarf,
        torso,
        feet,
        ("head", pivot(322, 392), [ear_l, ear_r, head, face]),
        wrap,
    ])


if __name__ == "__main__":
    write_ora(OUT, paint())
