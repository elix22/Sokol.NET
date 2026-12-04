#!/usr/bin/env python3
"""Makes scene 14's "blend modes" in the GameEditor with the Skeleton panel's commands (plan M8: further blend modes
through layers): a striped sunset backdrop, and thirteen glass discs drifting over it, each in one of the modes a
fixed blend state cannot do (overlay, darken, lighten, colour dodge, colour burn, hard light, soft light, difference,
exclusion, hue, saturation, colour, luminosity; left to right, top row first). One animation, "live", loops in 4 s.

    python3 examples/anim2d_showcase/art/author_blend.py [--port 4931]
Writes Editor/anim2d/blend.rig.json and exports Assets/anim2d/blend.rigb.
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
LOOP = 4.0
MODES = ["overlay", "darken", "lighten", "colorDodge", "colorBurn", "hardLight", "softLight", "difference", "exclusion",
         "hue", "saturation", "color", "luminosity"]


def solid(c, opacity=1):
    return {"kind": "solid", "color": c, "opacity": opacity}


def linear(a, b, stops):
    return {"kind": "linear", "from": a, "to": b, "stops": [{"at": t, "color": c} for t, c in stops]}


def radial(c, edge, stops):
    return {"kind": "radial", "from": c, "to": edge, "stops": [{"at": t, "color": c2} for t, c2 in stops]}


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--port", type=int, default=4931)
    a = ap.parse_args()
    rig = os.path.join(EDITOR, "blend.rig.json")
    if os.path.exists(rig):
        os.remove(rig)
    work = tempfile.mkdtemp(prefix="author_blend_")
    os.makedirs(os.path.join(work, "project"))
    with Editor.launch(port=a.port, log_path=os.path.join(work, "editor.log"), window=(1600, 900)) as ed:
        ed.call("project.create", name="Showcase", folder=os.path.join(work, "project"))
        ed.call("skeleton.new", path=rig)
        ed.call("skeleton.mode", mode="setup")

        def shape(slot, x, y, sh, bone="root", rotation=0):
            return ed.call("skeleton.addVector", slot=slot, bone=bone, x=x, y=y, rotation=rotation, shape=sh)

        # the backdrop: a sunset sky, a sun, hills and coloured stripes across, so each disc crosses many colours
        shape("sky", 0, 180, {"kind": "rectangle", "width": 640, "height": 360, "cornerRadius": 26,
                              "fills": [{"paint": linear([0, 180], [0, -180], [(0, "#1d2b64"), (0.45, "#c94b6d"), (0.7, "#f8a145"), (1, "#ffe08a")])}]})
        shape("sun", 150, 205, {"kind": "ellipse", "width": 150, "height": 150,
                                "fills": [{"paint": radial([0, 0], [75, 0], [(0, "#fff7d1"), (0.6, "#ffd35a"), (1, "#ff8a3c")])}]})
        colours = ["#2ec4b6", "#e71d36", "#ff9f1c", "#5f0f40", "#9bc53d", "#3a86ff", "#ffffff", "#111111"]
        for i, c in enumerate(colours):
            # inside the panel: about 290 tall once turned, 70 apart
            shape("stripe%d" % i, -238 + i * 68, 184, {"kind": "rectangle", "width": 24, "height": 300, "fills": [{"paint": solid(c, 0.85)}]},
                  rotation=-20)
        # the ground fills the panel's bottom (its corners rounded as the panel's), the hills' top curves over it
        shape("ground", 0, 36, {"kind": "rectangle", "width": 640, "height": 72, "cornerRadius": 26,
                                "fills": [{"paint": solid("#0d2a1f")}]})
        shape("hills", 0, 72, {"kind": "ellipse", "width": 640, "height": 110,
                               "fills": [{"paint": linear([0, 75], [0, -75], [(0, "#2d6a4f"), (1, "#081c15")])}]})
        # thirteen discs on bones of their own, two rows
        for i, mode in enumerate(MODES):
            row, col = divmod(i, 7)
            x = -258 + col * 86 + (43 if row else 0)
            y = 250 - row * 120
            b = "d%d" % i
            ed.call("skeleton.createBone", parent="root", name=b, x=x, y=y, toX=x + 20, toY=y)
            shape(b, x, y, {"kind": "ellipse", "width": 74, "height": 74,
                            "fills": [{"paint": radial([-12, 14], [40, 0], [(0, "#ffffff"), (0.45, "#7fd8ff"), (1, "#4338ca")])}],
                            "strokes": [{"width": 3, "paint": solid("#ffffff", 0.9)}]}, bone=b)
            ed.call("skeleton.slot", slot=b, blend=mode)

        # ── the animation: every disc drifts on a loop of its own (in its bone's space: along and across it) ──
        ed.call("skeleton.animation", name="live", create=True)
        steps = 8
        for s in range(steps + 1):
            t = LOOP * s / steps
            ed.call("skeleton.time", time=t)
            ph = 2 * math.pi * t / LOOP
            for i in range(len(MODES)):
                row, col = divmod(i, 7)
                x0 = -258 + col * 86 + (43 if row else 0)
                y0 = 250 - row * 120
                p = ph + i * 0.8
                ed.call("skeleton.setBone", bone="d%d" % i, x=x0 + 34 * math.sin(p), y=y0 + 22 * math.sin(2 * p))
        ed.call("skeleton.mode", mode="setup")
        ed.call("screenshot", path=os.path.join(work, "editor.png"))
        print("editor picture:", os.path.join(work, "editor.png"))
        ed.call("skeleton.save")
        files = ed.call("skeleton.export", folder=ASSETS)["files"]
        print("exported", [os.path.basename(f) for f in files])


if __name__ == "__main__":
    main()
