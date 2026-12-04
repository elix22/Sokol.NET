#!/usr/bin/env python3
"""Makes scene 4's character in the GameEditor from the robot (Editor/anim2d/hero.*), with the Skeleton panel's own
commands: IK on both legs to foot targets on the ground (feet stay planted when the hip moves), a two-bone IK that aims the
front arm at a target the game moves, a firefly bone following a closed circular path, a clip window on the belly with a
picture scrolling behind it, and hit shapes on the head and the body. Then the animations, Save and Export.

    python3 examples/anim2d_showcase/art/author_rig4.py [--port 4892]
"""
import argparse
import math
import os
import shutil
import sys
import tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, "..", "..", ".."))
sys.path.insert(0, os.path.join(ROOT, "examples", "GameEditor", "scripts", "automation"))
from editor import Editor  # noqa: E402

EDITOR = os.path.normpath(os.path.join(HERE, "..", "Editor", "anim2d"))
ASSETS = os.path.normpath(os.path.join(HERE, "..", "Assets", "anim2d"))


def circle_path(cx, cy, r):
    k = 0.5523 * r
    pts = []
    # knots at right, top, left, bottom (counter-clockwise); each: in-handle, knot, out-handle
    for ang in (0, 90, 180, 270):
        a = math.radians(ang)
        kx, ky = cx + r * math.cos(a), cy + r * math.sin(a)
        tx, ty = -math.sin(a), math.cos(a)          # tangent (counter-clockwise)
        pts += [kx - tx * k, ky - ty * k, kx, ky, kx + tx * k, ky + ty * k]
    return pts


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--port", type=int, default=4892)
    a = ap.parse_args()
    work = tempfile.mkdtemp(prefix="author_rig4_")
    os.makedirs(os.path.join(work, "project"))
    # Start from the robot: the editor-owned hero file, copied (its pages and image are shared).
    shutil.copy(os.path.join(EDITOR, "hero.rig.json"), os.path.join(EDITOR, "rig4.rig.json"))
    shutil.copy(os.path.join(EDITOR, "hero.pages.json"), os.path.join(EDITOR, "rig4.pages.json"))
    with Editor.launch(port=a.port, log_path=os.path.join(work, "editor.log"), window=(1600, 900)) as ed:
        ed.call("project.create", name="Showcase", folder=os.path.join(work, "project"))
        print(ed.call("skeleton.open", path=os.path.join(EDITOR, "rig4.rig.json")))
        ed.call("skeleton.mode", mode="setup")

        # Feet planted: targets on the ground where the feet are, two-bone IK on each leg.
        for side, x in (("front", 6), ("back", -6)):
            ed.call("skeleton.createBone", parent="root", name=f"foot-{side}", x=x, y=3, toX=x + 12, toY=3)
            ed.call("skeleton.addIk", name=f"leg-{side}", bones=f"leg-{side}-upper,leg-{side}-lower", target=f"foot-{side}")

        # Aim: the front arm reaches for a target the game moves with the pointer.
        ed.call("skeleton.createBone", parent="root", name="aim", x=110, y=170, toX=122, toY=170)
        ed.call("skeleton.addIk", name="aim", bones="arm-front-upper,arm-front-lower", target="aim", stretch=False)

        # A firefly on a circle round the robot.
        ed.call("skeleton.addShape", kind="path", slot="orbit", bone="root", points=circle_path(0, 150, 150), closed=True)
        ed.call("skeleton.createBone", parent="root", name="firefly", x=150, y=150, toX=162, toY=150)
        ed.call("skeleton.addPathConstraint", name="orbit", bones="firefly", target="orbit", position=0, rotate="tangent")
        ed.call("skeleton.copyImage", image="glow", slot="firefly", bone="firefly", x=150, y=150, width=40, height=40)

        # A window on the belly panel: a sparkle scrolls behind it and is cut to the window.
        ed.call("skeleton.createBone", parent="torso", name="screen-dot", x=-40, y=128, toX=-30, toY=128)
        ed.call("skeleton.addShape", kind="clip", slot="screen", bone="torso", points=[-24, 113, 24, 113, 24, 143, -24, 143], end="screen-dot")
        ed.call("skeleton.copyImage", image="sparkle", slot="screen-dot", bone="screen-dot", x=-40, y=128, width=24, height=24)

        # Hit shapes for touch.
        ed.call("skeleton.addShape", kind="hitshape", slot="hit-head", bone="head", points=[-50, 198, 52, 198, 52, 290, -50, 290])
        ed.call("skeleton.addShape", kind="hitshape", slot="hit-body", bone="torso", points=[-42, 98, 42, 98, 42, 204, -42, 204])

        # Animations: crouch (the hip drops, feet stay put by IK) and the scrolling screen.
        ed.call("skeleton.animation", name="crouch", create=True)
        ed.call("skeleton.mode", mode="animate")
        rest = ed.call("skeleton.bone", bone="hip")
        for t, dy in ((0, 0), (0.6, -28), (1.2, 0)):
            ed.call("skeleton.time", time=t)
            ed.call("skeleton.setBone", bone="hip", y=rest["y"] + dy)
        ed.call("skeleton.animation", name="screen", create=True)
        ed.call("skeleton.mode", mode="animate")
        rest = ed.call("skeleton.bone", bone="screen-dot")
        # Positions are in the parent's space: the torso stands upright (turned a quarter turn), so its y runs right to left.
        for t, dx in ((0, 0), (1.0, 80)):
            ed.call("skeleton.time", time=t)
            ed.call("skeleton.setBone", bone="screen-dot", y=rest["y"] - dx)
        ed.call("skeleton.mode", mode="setup")
        ed.call("skeleton.save")
        print("exported", [os.path.basename(f) for f in ed.call("skeleton.export", folder=ASSETS)["files"]])
        ed.call("screenshot", path=os.path.join(work, "rig4_editor.png"))
        print("screenshot", os.path.join(work, "rig4_editor.png"))


if __name__ == "__main__":
    main()
