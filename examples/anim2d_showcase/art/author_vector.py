#!/usr/bin/env python3
"""Makes scene 9's vector landscape in the GameEditor with the Skeleton panel's commands (no painting: every part is a vector
shape): a sky panel with a linear gradient, a sun with a radial gradient and a soft glow, two hills (curved paths), a dashed
road, a windmill whose star-shaped blades turn on their bone, a flower that sways, a coin ring cut by the even-odd rule, and
a progress ring stroked only part way round (trim).

    python3 examples/anim2d_showcase/art/author_vector.py [--port 4918]
Writes Editor/anim2d/vector.rig.json and exports Assets/anim2d/vector.rigb.
"""
import argparse
import math
import os
import sys
import tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, "..", "..", ".."))
sys.path.insert(0, os.path.join(ROOT, "examples", "GameEditor", "scripts", "automation"))
from editor import Editor  # noqa: E402

EDITOR = os.path.normpath(os.path.join(HERE, "..", "Editor", "anim2d"))
ASSETS = os.path.normpath(os.path.join(HERE, "..", "Assets", "anim2d"))
K = 0.5522848


def solid(c, opacity=1):
    return {"kind": "solid", "color": c, "opacity": opacity}


def linear(a, b, stops):
    return {"kind": "linear", "from": a, "to": b, "stops": [{"at": t, "color": c} for t, c in stops]}


def radial(c, edge, stops):
    return {"kind": "radial", "from": c, "to": edge, "stops": [{"at": t, "color": c2} for t, c2 in stops]}


def straight(points):
    """Knots for straight segments through points [(x, y), ...]."""
    k = []
    for x, y in points:
        k += [x, y, x, y, x, y]
    return k


def circle(cx, cy, r, reverse=False):
    pts = [(cx, cy + r, (1, 0)), (cx + r, cy, (0, -1)), (cx, cy - r, (-1, 0)), (cx - r, cy, (0, 1))]   # clockwise in y-up
    if not reverse:
        pts = pts[::-1]
    k = []
    for x, y, (dx, dy) in pts:
        if not reverse:
            dx, dy = -dx, -dy
        k += [x - dx * r * K, y - dy * r * K, x, y, x + dx * r * K, y + dy * r * K]
    return k


def hill(x0, x1, base, top, lift):
    """A hill: a curved top from (x0, base + lift) over to (x1, base), closed along the bottom."""
    mid = (x0 + x1) / 2
    k = []
    k += [x0, base - 40, x0, base - 40, x0, base - 40]                                  # bottom left
    k += [x0, base + lift, x0, base + lift, x0 + 90, base + lift + 40]                  # left rim
    k += [mid - 120, top, mid, top, mid + 120, top]                                     # the crest
    k += [x1 - 90, base + 30, x1, base, x1, base]                                       # right rim
    k += [x1, base - 40, x1, base - 40, x1, base - 40]                                  # bottom right
    return k


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--port", type=int, default=4918)
    a = ap.parse_args()
    rig = os.path.join(EDITOR, "vector.rig.json")
    if os.path.exists(rig):
        os.remove(rig)
    work = tempfile.mkdtemp(prefix="author_vector_")
    os.makedirs(os.path.join(work, "project"))
    with Editor.launch(port=a.port, log_path=os.path.join(work, "editor.log"), window=(1600, 900)) as ed:
        ed.call("project.create", name="Showcase", folder=os.path.join(work, "project"))
        ed.call("skeleton.new", path=rig)
        ed.call("skeleton.mode", mode="setup")
        # bones: the windmill's hub, the flower's stem
        ed.call("skeleton.createBone", parent="root", name="blades", x=-150, y=200, toX=-150, toY=230)
        ed.call("skeleton.createBone", parent="root", name="stem", x=60, y=40, toX=60, toY=110)

        def shape(slot, x, y, sh, bone="root", rotation=0):
            r = ed.call("skeleton.addVector", slot=slot, bone=bone, x=x, y=y, rotation=rotation, shape=sh)
            return r

        shape("sky", 0, 180, {"kind": "rectangle", "width": 640, "height": 360, "cornerRadius": 26,
                              "fills": [{"paint": linear([0, 180], [0, -180], [(0, "#22306e"), (0.55, "#7a5aa8"), (1, "#f4a35f")])}],
                              "strokes": [{"width": 3, "paint": solid("#5a649c")}]})
        shape("glow", 170, 270, {"kind": "ellipse", "width": 120, "height": 120,
                                 "fills": [{"feather": 40, "paint": solid("#ffd36b", 0.45)}]})
        shape("sun", 170, 270, {"kind": "ellipse", "width": 86, "height": 86,
                                "fills": [{"paint": radial([-12, 12], [43, 0], [(0, "#fffbe0"), (0.6, "#ffd36b"), (1, "#ff9f43")])}]})
        shape("hill-back", 0, 0, {"kind": "path", "contours": [{"knots": hill(-320, 320, 60, 170, 120)}],
                                  "fills": [{"paint": linear([0, 170], [0, 20], [(0, "#4d9a63"), (1, "#2c5e3e")])}]})
        shape("hill-front", 0, 0, {"kind": "path", "contours": [{"knots": hill(-330, 330, 10, 90, 60)}],
                                   "fills": [{"paint": linear([0, 90], [0, -30], [(0, "#6fc27c"), (1, "#3d7d4e")])}]})
        # a dashed road over the front hill
        shape("road", 0, 0, {"kind": "path", "contours": [{"closed": False, "knots":
                             [-270, 22, -270, 22, -200, 40, -40, 58, 30, 58, 120, 58, 280, 18, 230, 26, 280, 18]}],
                             "strokes": [{"width": 6, "cap": "round", "dashes": [14, 11], "paint": solid("#f6ecd2")}]})
        # windmill: a tower and star blades on the hub bone
        shape("tower", -150, 150, {"kind": "path", "contours": [{"knots": straight([(-14, -60), (14, -60), (7, 50), (-7, 50)])}],
                                   "fills": [{"paint": linear([0, 50], [0, -60], [(0, "#f3f0ea"), (1, "#bdb6ab")])}],
                                   "strokes": [{"width": 2, "join": "round", "paint": solid("#6b5f55")}]})
        shape("blade", -150, 200, {"kind": "star", "width": 120, "height": 120, "sides": 4, "innerRadius": 0.16,
                                   "fills": [{"paint": solid("#fdfaf2")}],
                                   "strokes": [{"width": 2.5, "join": "round", "paint": solid("#6b5f55")}]}, bone="blades")
        shape("hub", -150, 200, {"kind": "ellipse", "width": 14, "height": 14, "fills": [{"paint": solid("#e07a5f")}]}, bone="blades")
        # flower on the stem
        shape("stalk", 60, 75, {"kind": "rectangle", "width": 70, "height": 5, "cornerRadius": 2.5, "fills": [{"paint": solid("#2f6b3b")}]}, bone="stem")
        shape("petals", 60, 118, {"kind": "star", "width": 46, "height": 46, "sides": 7, "innerRadius": 0.55,
                                  "fills": [{"paint": radial([0, 0], [23, 0], [(0, "#ffe9f3"), (1, "#ff7eb6")])}],
                                  "strokes": [{"width": 2, "join": "round", "paint": solid("#b23a74")}]}, bone="stem")
        shape("centre", 60, 118, {"kind": "ellipse", "width": 14, "height": 14, "fills": [{"paint": solid("#ffc93c")}]}, bone="stem")
        # coin: two circles, the inner cut out by the even-odd rule
        shape("coin", 250, 150, {"kind": "path", "contours": [{"knots": circle(0, 0, 26)}, {"knots": circle(0, 0, 12)}],
                                 "fills": [{"rule": "evenOdd", "paint": linear([-26, 26], [26, -26], [(0, "#ffe27a"), (1, "#d99a1e")])}],
                                 "strokes": [{"width": 2, "paint": solid("#8a5a00")}]})
        # progress ring: a circle stroked only 70 % of the way round, round ends
        shape("track", -255, 300, {"kind": "ellipse", "width": 56, "height": 56, "strokes": [{"width": 8, "paint": solid("#ffffff", 0.18)}]})
        shape("progress", -255, 300, {"kind": "ellipse", "width": 56, "height": 56,
                                      "strokes": [{"width": 8, "cap": "round", "trimEnd": 0.7, "paint": solid("#7cf0c6")}]})

        # Everything after the sky stays inside its rounded panel: a clip polygon in the panel's outline (geometry, no stencil).
        pts = []
        for cx, cy, a0 in ((300 - 26, 26, -90), (300 - 26, 360 - 26, 0), (-300 + 26, 360 - 26, 90), (-300 + 26, 26, 180)):
            for k in range(7):
                ang = math.radians(a0 + k * 15)
                pts += [cx + 26 * math.cos(ang), cy + 26 * math.sin(ang)]
        pts = [v * (320 / 300) if i % 2 == 0 else v for i, v in enumerate(pts)]   # the panel is 640 wide
        ed.call("skeleton.addShape", kind="clip", slot="panel-clip", bone="root", points=pts, end="progress", before="glow")

        # animations: the blades turn, the flower sways
        ed.call("skeleton.animation", name="spin", create=True)
        ed.call("skeleton.mode", mode="animate")
        for t, deg in ((0, 0), (0.33, -120), (0.66, -240), (1.0, -360)):
            ed.call("skeleton.time", time=t)
            rest = ed.call("skeleton.bone", bone="blades")
            ed.call("skeleton.setBone", bone="blades", rotation=rest["rotation"] + deg)
        for t, deg in ((0, 0), (0.25, 8), (0.75, -8), (1.0, 0)):
            ed.call("skeleton.time", time=t)
            rest = ed.call("skeleton.bone", bone="stem")
            ed.call("skeleton.setBone", bone="stem", rotation=rest["rotation"] + deg)
        ed.call("skeleton.mode", mode="setup")
        ed.call("screenshot", path=os.path.join(work, "editor.png"))
        print("editor picture:", os.path.join(work, "editor.png"))
        ed.call("skeleton.save")
        files = ed.call("skeleton.export", folder=ASSETS)["files"]
        print("exported", [os.path.basename(f) for f in files])


if __name__ == "__main__":
    main()
