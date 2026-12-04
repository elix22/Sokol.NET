#!/usr/bin/env python3
"""Makes scene 13's "living shapes" in the GameEditor with the Skeleton panel's commands: vector shapes whose settings are
keyed and whose outlines bones bend (plan M8: keyable shape settings, bones on paths).
  - a jellyfish: four tapered tentacles, each a path bound to a chain of four bones (Bind to bones) that wave; its head
    breathes (size keys) and its gradient's tint pulses (colour keys)
  - a spinner: a ring stroked part way round, its trim keyed (start, end and offset) so it chases itself
  - a blob: a round path whose points are keyed into a wobbling star and back (path keys)
  - a lamp whose colour goes red, amber, green (fill colour keys)
  - a frame with a dashed outline whose dashes march (dash offset keys)
One animation, "live", loops seamlessly in 2 seconds.

    python3 examples/anim2d_showcase/art/author_living.py [--port 4926]
Writes Editor/anim2d/living.rig.json and exports Assets/anim2d/living.rigb.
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
LOOP = 2.0


def solid(c, opacity=1):
    return {"kind": "solid", "color": c, "opacity": opacity}


def linear(a, b, stops):
    return {"kind": "linear", "from": a, "to": b, "stops": [{"at": t, "color": c} for t, c in stops]}


def radial(c, edge, stops):
    return {"kind": "radial", "from": c, "to": edge, "stops": [{"at": t, "color": c2} for t, c2 in stops]}


def smooth_ring(n, r):
    """A circle of n smooth knots (counter-clockwise), handles a third of the way to the neighbours along the tangent."""
    k = []
    h = r * 4 / 3 * math.tan(math.pi / (2 * n))
    for i in range(n):
        a = 2 * math.pi * i / n
        x, y = r * math.cos(a), r * math.sin(a)
        tx, ty = -math.sin(a), math.cos(a)
        k += [x - tx * h, y - ty * h, x, y, x + tx * h, y + ty * h]
    return k


def tentacle(length, top, tip):
    """A tapered tentacle hanging down from (0, length / 2) to a round tip at (0, -length / 2), in its own space."""
    half = length / 2
    k = []
    steps = 6
    # left side down, the tip, right side up: straight segments (binding splits them further)
    for i in range(steps + 1):
        t = i / steps
        y = half - t * length
        w = top + (tip - top) * t
        k += [-w, y, -w, y, -w, y]
    # a round tip
    k += [-tip, -half - tip * 0.8, 0, -half - tip * 1.4, tip, -half - tip * 0.8]
    for i in range(steps, -1, -1):
        t = i / steps
        y = half - t * length
        w = top + (tip - top) * t
        k += [w, y, w, y, w, y]
    return k


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--port", type=int, default=4926)
    a = ap.parse_args()
    rig = os.path.join(EDITOR, "living.rig.json")
    if os.path.exists(rig):
        os.remove(rig)
    work = tempfile.mkdtemp(prefix="author_living_")
    os.makedirs(os.path.join(work, "project"))
    with Editor.launch(port=a.port, log_path=os.path.join(work, "editor.log"), window=(1600, 900)) as ed:
        ed.call("project.create", name="Showcase", folder=os.path.join(work, "project"))
        ed.call("skeleton.new", path=rig)
        ed.call("skeleton.mode", mode="setup")

        def shape(slot, x, y, sh, bone="root", rotation=0):
            return ed.call("skeleton.addVector", slot=slot, bone=bone, x=x, y=y, rotation=rotation, shape=sh)

        # the backdrop: a deep-sea panel
        shape("sea", 0, 180, {"kind": "rectangle", "width": 640, "height": 360, "cornerRadius": 26,
                              "fills": [{"paint": linear([0, 180], [0, -180], [(0, "#0f3a5c"), (1, "#06182b")])}],
                              "strokes": [{"width": 3, "paint": solid("#2b5c86")}]})

        # ── the jellyfish: four tentacles on bone chains, behind its head ──
        jx, top = -150, 214
        seg = 38
        tentacles = []
        for i, dx in enumerate((-45, -15, 15, 45)):
            x = jx + dx
            names = []
            parent = "root"
            for j in range(4):
                n = "t%d%s" % (i, "abcd"[j])
                ed.call("skeleton.createBone", parent=parent, name=n, x=x, y=top - j * seg, toX=x, toY=top - (j + 1) * seg)
                names.append(n)
                parent = n
            length = seg * 4
            shape("tentacle%d" % i, x, top - length / 2, {"kind": "path", "contours": [{"knots": tentacle(length, 9, 3)}],
                                                          "fills": [{"paint": linear([0, length / 2], [0, -length / 2],
                                                                                     [(0, "#f6a6d8"), (1, "#7b4fd6")], )}]},
                  bone=names[0], rotation=90)      # the chain points down: turned back so the outline hangs down
            ed.call("skeleton.bindShape", slot="tentacle%d" % i)
            tentacles.append(names)
        ed.call("skeleton.createBone", parent="root", name="head", x=jx, y=226, toX=jx, toY=290)
        shape("head", jx, 238, {"kind": "ellipse", "width": 150, "height": 96,
                                "fills": [{"paint": radial([0, 18], [75, 0], [(0, "#ffe4f5"), (0.55, "#f39bd0"), (1, "#8a4fd8")])}],
                                "strokes": [{"width": 2, "paint": solid("#ffffff", 0.35)}]}, bone="head")
        shape("eye-l", jx - 22, 236, {"kind": "ellipse", "width": 12, "height": 16, "fills": [{"paint": solid("#2a1240")}]}, bone="head")
        shape("eye-r", jx + 22, 236, {"kind": "ellipse", "width": 12, "height": 16, "fills": [{"paint": solid("#2a1240")}]}, bone="head")

        # ── the spinner, the blob, the lamp, the marching frame ──
        shape("spinner-track", 180, 270, {"kind": "ellipse", "width": 74, "height": 74, "strokes": [{"width": 8, "paint": solid("#ffffff", 0.12)}]})
        shape("spinner", 180, 270, {"kind": "ellipse", "width": 74, "height": 74,
                                    "strokes": [{"width": 8, "cap": "round", "trimEnd": 0.1, "paint": solid("#7cf0c6")}]})
        shape("blob", 180, 110, {"kind": "path", "contours": [{"knots": smooth_ring(8, 46)}],
                                 "fills": [{"paint": radial([-10, 12], [50, 0], [(0, "#fff3b0"), (1, "#ff9f43")])}],
                                 "strokes": [{"width": 3, "join": "round", "paint": solid("#b8602a")}]})
        shape("lamp-base", 20, 255, {"kind": "rectangle", "width": 28, "height": 40, "cornerRadius": 6, "fills": [{"paint": solid("#2c3442")}]})
        shape("lamp", 20, 290, {"kind": "ellipse", "width": 46, "height": 46, "fills": [{"paint": solid("#ff4d4d")}],
                                "strokes": [{"width": 3, "paint": solid("#ffffff", 0.5)}]})
        shape("frame", 20, 110, {"kind": "rectangle", "width": 150, "height": 80, "cornerRadius": 10,
                                 "fills": [{"paint": solid("#ffffff", 0.06)}],
                                 "strokes": [{"width": 3, "cap": "round", "dashes": [10, 6], "paint": solid("#9ad7ff")}]})

        # ── the animation ──
        ed.call("skeleton.animation", name="live", create=True)
        ed.call("skeleton.mode", mode="animate")
        steps = 8
        for s in range(steps + 1):
            t = LOOP * s / steps
            ed.call("skeleton.time", time=t)
            ph = 2 * math.pi * t / LOOP
            # tentacles: a travelling wave down each chain
            for i, names in enumerate(tentacles):
                for j, n in enumerate(names):
                    rest = ed.call("skeleton.bone", bone=n)["rotation"] if s == 0 else None
                    if rest is not None:
                        tentacles[i][j] = (n, rest)
            for i, chain in enumerate(tentacles):
                for j, (n, rest) in enumerate(chain):
                    ed.call("skeleton.setBone", bone=n, rotation=rest + (10 + 4 * j) * math.sin(ph - j * 0.9 + i * 0.7))
        for s in range(steps + 1):
            t = LOOP * s / steps
            ed.call("skeleton.time", time=t)
            ph = 2 * math.pi * t / LOOP
            # the head breathes and its tint pulses
            ed.call("skeleton.keyShape", slot="head", setting="size", values=[150 - 8 * math.sin(ph), 96 + 6 * math.sin(ph)])
            glow = 0.5 + 0.5 * math.sin(ph)
            ed.call("skeleton.keyShape", slot="head", setting="fill0.color", values=[1, 1 - 0.25 * glow, 1 - 0.1 * glow, 1])
            # the spinner chases itself: its arc grows and shrinks while it goes round
            arc = 0.08 + 0.62 * (0.5 - 0.5 * math.cos(ph))
            ed.call("skeleton.keyShape", slot="spinner", setting="stroke0.trim", values=[0, arc, t / LOOP])
            # the marching dashes: two dash cycles (32 units) per loop
            ed.call("skeleton.keyShape", slot="frame", setting="stroke0.dashOffset", values=[-32 * t / LOOP])
        # the lamp: red, amber, green, red
        for t, c in ((0, [1, 0.3, 0.3, 1]), (0.66, [1, 0.75, 0.2, 1]), (1.33, [0.3, 0.9, 0.45, 1]), (2.0, [1, 0.3, 0.3, 1])):
            ed.call("skeleton.time", time=t)
            ed.call("skeleton.keyShape", slot="lamp", setting="fill0.color", values=c)
        # the blob: round at 0, 1 and 2; a wobbly star at 0.5 and 1.5 (every other point out, the rest in)
        for t, amount in ((0, 0), (0.5, 1), (1.0, 0), (1.5, -1), (2.0, 0)):
            ed.call("skeleton.time", time=t)
            offs = []
            for knot in range(8):
                ang = 2 * math.pi * knot / 8
                push = (14 if knot % 2 == 0 else -9) * amount
                offs += [push * math.cos(ang), push * math.sin(ang)] * 3          # the point and both handles
            ed.call("skeleton.keyShapePoint", slot="blob", offsets=offs)
        ed.call("skeleton.mode", mode="setup")
        ed.call("screenshot", path=os.path.join(work, "editor.png"))
        print("editor picture:", os.path.join(work, "editor.png"))
        ed.call("skeleton.save")
        files = ed.call("skeleton.export", folder=ASSETS)["files"]
        print("exported", [os.path.basename(f) for f in files])


if __name__ == "__main__":
    main()
