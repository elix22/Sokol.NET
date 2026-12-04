#!/usr/bin/env python3
"""Paints scene 2's character ("Kit", a cat) as a layered OpenRaster file, the way an artist hands over a layered
painting: each part on its own layer, the parts that move together in a group, and a small "pivot" dot in each group where
that part turns. Made for this project from simple shapes, free to ship.

Output: ../Editor/anim2d/kit.ora. The GameEditor's Skeleton panel imports it (Import Layers): groups become bones, layers
become images, and the animations are made there.

Run:  python3 examples/anim2d_showcase/art/make_kit.py
"""
import io
import os
import zipfile
from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.normpath(os.path.join(HERE, "..", "Editor", "anim2d", "kit.ora"))
W, H = 640, 640
SS = 3

FUR = (232, 160, 92, 255)
FUR_DARK = (196, 120, 62, 255)
CREAM = (252, 236, 212, 255)
LINE = (58, 40, 36, 255)
PINK = (240, 150, 160, 255)


class Layer:
    def __init__(self, name):
        self.name = name
        self.im = Image.new("RGBA", (W * SS, H * SS), (0, 0, 0, 0))
        self.d = ImageDraw.Draw(self.im)

    def png(self):
        small = self.im.resize((W, H), Image.LANCZOS)
        b = io.BytesIO()
        small.save(b, "PNG")
        return b.getvalue()


def s(v):
    return v * SS


def ellipse(L, cx, cy, rx, ry, fill, line=LINE, lw=4):
    L.d.ellipse([s(cx - rx), s(cy - ry), s(cx + rx), s(cy + ry)], fill=fill, outline=line, width=s(lw) if line else 0)


def limb(L, x0, y0, x1, y1, width, fill, end=None):
    import math
    dx, dy = x1 - x0, y1 - y0
    n = math.hypot(dx, dy)
    nx, ny = -dy / n * width / 2, dx / n * width / 2
    lw = 4
    # outline: a fatter shape under the fill
    for grow, col in ((lw, LINE), (0, fill)):
        gx, gy = nx * (1 + grow / width * 2), ny * (1 + grow / width * 2)
        L.d.polygon([(s(x0 + gx), s(y0 + gy)), (s(x1 + gx), s(y1 + gy)), (s(x1 - gx), s(y1 - gy)), (s(x0 - gx), s(y0 - gy))], fill=col)
        r = width / 2 + grow
        L.d.ellipse([s(x0 - r), s(y0 - r), s(x0 + r), s(y0 + r)], fill=col)
        L.d.ellipse([s(x1 - r), s(y1 - r), s(x1 + r), s(y1 + r)], fill=col)
    if end:
        ex, ey, er, ec = end
        ellipse(L, ex, ey, er, er * 0.75, ec)


def pivot(x, y):
    L = Layer("pivot")
    L.d.ellipse([s(x - 3), s(y - 3), s(x + 3), s(y + 3)], fill=(255, 0, 255, 255))
    return L


def paint():
    # tail
    tail = Layer("tail")
    import math
    pts = [(222 - 90 * math.sin(t / 20 * math.pi / 2) - 10 * t / 20, 420 - 110 * t / 20) for t in range(21)]
    # One outline under the whole tail, then the fill, so the segments do not show.
    for grow, dark in ((8, None), (0, True)):
        for i in range(len(pts)):
            w = 30 - i * 0.7 + grow
            col = LINE if grow else (FUR_DARK if i > 15 else FUR)
            x, y = pts[i]
            tail.d.ellipse([s(x - w / 2), s(y - w / 2), s(x + w / 2), s(y + w / 2)], fill=col)
            if i + 1 < len(pts):
                x2, y2 = pts[i + 1]
                tail.d.line([s(x), s(y), s(x2), s(y2)], fill=col, width=int(s(w)))

    leg_back = Layer("leg")
    limb(leg_back, 262, 452, 258, 556, 40, FUR_DARK, end=(262, 566, 26, FUR_DARK))
    leg_front = Layer("leg")
    limb(leg_front, 322, 452, 330, 556, 42, FUR, end=(336, 566, 27, FUR))

    arm_back = Layer("arm")
    limb(arm_back, 268, 372, 250, 468, 32, FUR_DARK, end=(250, 476, 19, FUR_DARK))
    arm_front = Layer("arm")
    limb(arm_front, 350, 372, 370, 468, 34, FUR, end=(372, 476, 20, FUR))

    torso = Layer("torso")
    ellipse(torso, 300, 410, 92, 74, FUR)
    ellipse(torso, 312, 420, 52, 50, CREAM, line=None)

    head = Layer("head")
    # ears behind the head shape
    for ex, sign in ((262, -1), (372, 1)):
        head.d.polygon([(s(ex - 38), s(232)), (s(ex + sign * 18), s(132)), (s(ex + 38), s(232))], fill=LINE)
        head.d.polygon([(s(ex - 30), s(228)), (s(ex + sign * 16), s(146)), (s(ex + 30), s(228))], fill=FUR)
        head.d.polygon([(s(ex - 16), s(226)), (s(ex + sign * 12), s(170)), (s(ex + 16), s(226))], fill=PINK)
    ellipse(head, 318, 262, 100, 84, FUR)
    ellipse(head, 340, 290, 56, 40, CREAM, line=None)

    face = Layer("face")
    for ex in (300, 366):
        ellipse(face, ex, 252, 13, 17, LINE, line=None)
        ellipse(face, ex + 4, 246, 4, 5, (255, 255, 255, 255), line=None)
    face.d.polygon([(s(330), s(276)), (s(344), s(276)), (s(337), s(286))], fill=PINK)
    face.d.arc([s(318), s(280), s(338), s(298)], 20, 160, fill=LINE, width=s(3))
    face.d.arc([s(336), s(280), s(356), s(298)], 20, 160, fill=LINE, width=s(3))
    for y, dy in ((282, -6), (292, 0)):
        face.d.line([s(380), s(y), s(430), s(y + dy)], fill=LINE, width=s(2))
        face.d.line([s(292), s(y), s(242), s(y + dy)], fill=LINE, width=s(2))

    # The stack: groups are bones; bottom first in each list.
    return ("body", pivot(296, 452), [
        ("leg-back", pivot(262, 452), [leg_back]),
        ("tail", pivot(222, 420), [tail]),
        ("arm-back", pivot(268, 372), [arm_back]),
        torso,
        ("leg-front", pivot(322, 452), [leg_front]),
        ("head", pivot(318, 338), [head, face]),
        ("arm-front", pivot(350, 372), [arm_front]),
    ])


def write_ora(path, tree):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    files = []

    def stack_xml(node, indent):
        name, piv, children = node
        lines = [f'{indent}<stack name="{name}">']
        for c in reversed(children + [piv]):          # OpenRaster lists the topmost first
            if isinstance(c, tuple):
                lines += stack_xml(c, indent + "  ")
            else:
                src = f"data/layer{len(files)}.png"
                files.append((src, c.png()))
                lines.append(f'{indent}  <layer name="{c.name}" src="{src}" x="0" y="0" opacity="1.0" visibility="visible"/>')
        lines.append(f"{indent}</stack>")
        return lines

    body = "\n".join(stack_xml(tree, "    "))
    xml = f'<?xml version="1.0" encoding="UTF-8"?>\n<image version="0.0.5" w="{W}" h="{H}">\n  <stack>\n{body}\n  </stack>\n</image>\n'
    with zipfile.ZipFile(path, "w") as z:
        z.writestr(zipfile.ZipInfo("mimetype"), "image/openraster", compress_type=zipfile.ZIP_STORED)
        z.writestr("stack.xml", xml, compress_type=zipfile.ZIP_DEFLATED)
        for src, data in files:
            z.writestr(src, data, compress_type=zipfile.ZIP_DEFLATED)
    print("wrote", path, "layers", len(files))


if __name__ == "__main__":
    write_ora(OUT, paint())
