#!/usr/bin/env python3
"""Makes scene 15's "text" in the GameEditor with the Skeleton panel's commands (plan M9):
  - a title whose letters a keyed modifier lifts and tints in a wave that runs through it
  - a Hebrew paragraph and an Arabic paragraph, each mixed with English words and numbers, wrapped in boxes (right to left)
  - a counter line the scene sets from code each second (each copy its own text)
  - a ring of words running round a turning wheel (text on a path)
  - a long sentence shrunk to fit a small box, and one cut with an ellipsis
One animation, "live", loops in 4 s.

    python3 examples/anim2d_showcase/art/author_text.py [--port 4934]
Writes Editor/anim2d/text.rig.json and exports Assets/anim2d/text.rigb.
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
K = 0.5522848


def circle(r):
    """A clockwise circle of radius r starting at the left (y up): text on it reads along the top, letters upright."""
    k = r * K
    return [
        -r, -k, -r, 0, -r, k,
        -k, r, 0, r, k, r,
        r, k, r, 0, r, -k,
        k, -r, 0, -r, -k, -r,
    ]


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--port", type=int, default=4934)
    a = ap.parse_args()
    rig = os.path.join(EDITOR, "text.rig.json")
    if os.path.exists(rig):
        os.remove(rig)
    work = tempfile.mkdtemp(prefix="author_text_")
    os.makedirs(os.path.join(work, "project"))
    with Editor.launch(port=a.port, log_path=os.path.join(work, "editor.log"), window=(1600, 900)) as ed:
        ed.call("project.create", name="Showcase", folder=os.path.join(work, "project"))
        ed.call("skeleton.new", path=rig)
        ed.call("skeleton.mode", mode="setup")

        def shape(slot, x, y, sh, bone="root"):
            return ed.call("skeleton.addVector", slot=slot, bone=bone, x=x, y=y, shape=sh)

        def text(slot, x, y, t, bone="root"):
            return ed.call("skeleton.addText", slot=slot, bone=bone, x=x, y=y, text=t)

        shape("paper", 0, 180, {"kind": "rectangle", "width": 640, "height": 360, "cornerRadius": 26,
                                "fills": [{"paint": {"kind": "linear", "from": [0, 180], "to": [0, -180],
                                                     "stops": [{"at": 0, "color": "#22304a"}, {"at": 1, "color": "#141b2b"}]}}]})
        # the title: centred, a wave of lifted, tinted letters
        text("title", -300, 350, {"text": "Text in every direction", "sizing": "fixed", "width": 600, "height": 50, "align": "center",
                                  "styles": [{"size": 34, "color": "ffffff"}],
                                  "modifiers": [{"unit": "letters", "from": 0, "to": 0.12, "softness": 0.12, "y": 10, "scale": 1.25,
                                                 "tint": "ffd166ff"}]})
        # two paragraphs, right to left, with English and numbers
        card = {"kind": "rectangle", "width": 290, "height": 128, "cornerRadius": 12, "fills": [{"paint": {"kind": "solid", "color": "#ffffff", "opacity": 0.06}}]}
        shape("card-he", 155, 226, card)
        shape("card-ar", -155, 226, card)
        text("hebrew", 20, 282, {"text": "שלום! הדמות רצה ב־60 פריימים לשנייה על Redmi 6A וגם על iPhone 7, בגרסה 1.0.6.",
                                 "width": 270, "styles": [{"size": 19, "color": "ffe08a"}]})
        text("arabic", -290, 282, {"text": "مرحباً بكم! هذا النص العربي يعمل مع English والأرقام 2026 و 3.14 أيضاً.",
                                   "width": 270, "styles": [{"size": 18, "color": "9be7ff"}]})
        # the counter: its words set by the scene's code (each copy its own)
        text("counter", -290, 150, {"text": "Copies on screen: 1 · frame 0", "sizing": "autoWidth", "styles": [{"size": 18, "color": "c3f584"}]})
        # fit and ellipsis
        shape("fit-box", -170, 85, {"kind": "rectangle", "width": 220, "height": 50, "cornerRadius": 6,
                                    "strokes": [{"width": 1.5, "paint": {"kind": "solid", "color": "#ffffff", "opacity": 0.3}}]})
        text("fit", -280, 110, {"text": "A long sentence made smaller until the whole of it fits inside this small box.",
                                "sizing": "fixed", "width": 220, "height": 50, "overflow": "fit", "styles": [{"size": 22, "color": "ffffff"}]})
        shape("cut-box", -170, 30, {"kind": "rectangle", "width": 220, "height": 30, "cornerRadius": 6,
                                    "strokes": [{"width": 1.5, "paint": {"kind": "solid", "color": "#ffffff", "opacity": 0.3}}]})
        text("cut", -280, 44, {"text": "This line is far too long for its box and ends with dots", "sizing": "fixed", "width": 220, "height": 28,
                               "overflow": "ellipsis", "wrap": False, "styles": [{"size": 18, "color": "ffffff"}]})
        # the wheel: a ring of words round a turning bone
        ed.call("skeleton.createBone", parent="root", name="wheel", x=170, y=75, toX=230, toY=75)
        shape("hub", 170, 75, {"kind": "ellipse", "width": 70, "height": 70,
                               "fills": [{"paint": {"kind": "radial", "from": [0, 0], "to": [35, 0], "stops": [{"at": 0, "color": "#ff9f43"}, {"at": 1, "color": "#c2410c"}]}}]},
              bone="wheel")
        text("ring", 170, 75, {"text": "ROUND AND ROUND · سلام · שלום ·", "sizing": "autoWidth", "styles": [{"size": 16, "color": "ffffff"}],
                               "path": {"closed": True, "knots": circle(52)}}, bone="wheel")

        # ── the animation: the wave runs through the title, the wheel turns ──
        ed.call("skeleton.animation", name="live", create=True)
        for t, off in ((0, -0.15), (LOOP, 1.0)):
            ed.call("skeleton.time", time=t)
            ed.call("skeleton.keyText", slot="title", setting="modifier0.offset", value=off)
        for s in range(5):
            t = LOOP * s / 4
            ed.call("skeleton.time", time=t)
            ed.call("skeleton.setBone", bone="wheel", rotation=-90 * s)
        ed.call("skeleton.mode", mode="setup")
        missing = {s: ed.call("skeleton.textInfo", slot=s)["missing"] for s in ("title", "hebrew", "arabic", "counter", "fit", "cut", "ring")}
        print("missing letters:", missing)
        ed.call("skeleton.save")
        files = ed.call("skeleton.export", folder=ASSETS)["files"]
        print("exported", [os.path.basename(f) for f in files])


if __name__ == "__main__":
    main()
