#!/usr/bin/env python3
"""Makes scene 3's snake in the GameEditor with the Skeleton panel's own commands: Import Layers, a chain of six bones
drawn along the body (New Bone), Make Mesh on the body image, Bind Weights to the chain, then the animations keyed bone by
bone in Animate mode; Save and Export into the showcase's Assets.

    python3 examples/anim2d_showcase/art/author_noodle.py [--port 4893]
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
SEGS = 6
# The painting is 960 x 320; world x = canvas x - 480, world y = 320 - canvas y. The body runs from canvas x 70 to 900 at y 200.
START, END, Y = 70 - 480, 900 - 480, 320 - 200


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--port", type=int, default=4893)
    a = ap.parse_args()
    work = tempfile.mkdtemp(prefix="author_noodle_")
    os.makedirs(os.path.join(work, "project"))
    rig = os.path.join(EDITOR, "noodle.rig.json")
    if os.path.exists(rig):
        os.remove(rig)
    with Editor.launch(port=a.port, log_path=os.path.join(work, "editor.log"), window=(1600, 900)) as ed:
        ed.call("project.create", name="Showcase", folder=os.path.join(work, "project"))
        print(ed.call("skeleton.importLayers", path=os.path.join(EDITOR, "noodle.ora")))
        ed.call("skeleton.mode", mode="setup")
        step = (END - START) / SEGS
        parent = "body"
        names = []
        for i in range(SEGS):
            name = f"seg{i + 1}"
            ed.call("skeleton.createBone", parent=parent, name=name, x=START + i * step, y=Y, toX=START + (i + 1) * step, toY=Y)
            names.append(name)
            parent = name
        print(ed.call("skeleton.makeMesh", slot="body-skin", cell=20))
        print(ed.call("skeleton.bindWeights", slot="body-skin", bones=",".join(names)))

        def key_anim(name, duration, frames, fn):
            ed.call("skeleton.animation", name=name, create=True)
            ed.call("skeleton.mode", mode="animate")
            for f in range(frames + 1):
                t = duration * f / frames
                ed.call("skeleton.time", time=t)
                for i, seg in enumerate(names):
                    rest = ed.call("skeleton.bone", bone=seg)
                    ed.call("skeleton.setBone", bone=seg, rotation=rest["rotation"] + fn(i, t / duration))

        # A travelling wave along the body: the body's heading at segment i is A sin(2 pi u - k i); each bone turns by the
        # change from the segment before (rotations add down the chain). The last keys equal the first, so it loops.
        def wave(i, u, amp=22, k=0.9):
            here = amp * math.sin(2 * math.pi * u - k * i)
            return here - (amp * math.sin(2 * math.pi * u - k * (i - 1)) if i > 0 else 0)
        key_anim("slither", 1.2, 8, wave)
        # Curl up and unroll.
        # Curl up over the tail (positive turns lift the head) and unroll.
        key_anim("coil", 1.6, 8, lambda i, u: (40 + 8 * i) * math.sin(math.pi * u) ** 2)
        # The front half rises and looks around.
        key_anim("rear", 1.6, 8, lambda i, u: (0 if i < 3 else (28 if i == 3 else -10)) * math.sin(math.pi * u) ** 0.5
                 + (6 * math.sin(4 * math.pi * u) if i == 5 else 0))
        ed.call("skeleton.mode", mode="setup")
        ed.call("skeleton.save")
        print("exported", [os.path.basename(f) for f in ed.call("skeleton.export", folder=ASSETS)["files"]])
        ed.call("skeleton.animation", name="slither")
        ed.call("skeleton.mode", mode="animate")
        ed.call("skeleton.time", time=0.3)
        ed.call("screenshot", path=os.path.join(work, "noodle_editor.png"))
        print("screenshot", os.path.join(work, "noodle_editor.png"))


if __name__ == "__main__":
    main()
