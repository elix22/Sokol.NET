#!/usr/bin/env python3
"""Makes scene 2's character in the GameEditor, step by step, with the editor's own commands (the same edits as the Skeleton
panel's tools): Import Layers from the painting, then the animations keyed bone by bone in Animate mode, then Save and Export
into the showcase's Assets. Kept as a script so the content can be made again after the painting changes.

    python3 examples/anim2d_showcase/art/author_kit.py [--port 4894]
Needs a built GameEditor (examples/GameEditor/bin/Debug/net10.0/GameEditor).
"""
import argparse
import os
import sys
import tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, "..", "..", ".."))
sys.path.insert(0, os.path.join(ROOT, "examples", "GameEditor", "scripts", "automation"))
from editor import Editor  # noqa: E402

EDITOR = os.path.normpath(os.path.join(HERE, "..", "Editor", "anim2d"))
ASSETS = os.path.normpath(os.path.join(HERE, "..", "Assets", "anim2d"))

# Each animation: duration, then (time, bone, values) keys. Rotation in degrees and x / y in world units are offsets from
# the rest pose; scale is a factor of it.
ANIMATIONS = {
    "idle": (1.6, [
        (0.0, "body", dict(rotation=0, scaleY=1.0)), (0.8, "body", dict(rotation=-2, scaleY=1.03)), (1.6, "body", dict(rotation=0, scaleY=1.0)),
        (0.0, "head", dict(rotation=0)), (0.8, "head", dict(rotation=5)), (1.6, "head", dict(rotation=0)),
        (0.0, "tail", dict(rotation=-12)), (0.8, "tail", dict(rotation=14)), (1.6, "tail", dict(rotation=-12)),
        (0.0, "arm-front", dict(rotation=0)), (0.8, "arm-front", dict(rotation=4)), (1.6, "arm-front", dict(rotation=0)),
    ]),
    "wave": (1.0, [
        (0.0, "arm-front", dict(rotation=125)), (0.25, "arm-front", dict(rotation=145)), (0.5, "arm-front", dict(rotation=118)),
        (0.75, "arm-front", dict(rotation=145)), (1.0, "arm-front", dict(rotation=125)),
        (0.0, "head", dict(rotation=-6)), (0.5, "head", dict(rotation=-10)), (1.0, "head", dict(rotation=-6)),
    ]),
    "jump": (1.0, [
        (0.0, "body", dict(y=0)), (0.18, "body", dict(y=-18)), (0.5, "body", dict(y=110)), (0.82, "body", dict(y=-12)), (1.0, "body", dict(y=0)),
        (0.0, "leg-front", dict(rotation=0)), (0.5, "leg-front", dict(rotation=35)), (0.82, "leg-front", dict(rotation=-8)), (1.0, "leg-front", dict(rotation=0)),
        (0.0, "leg-back", dict(rotation=0)), (0.5, "leg-back", dict(rotation=-35)), (0.82, "leg-back", dict(rotation=8)), (1.0, "leg-back", dict(rotation=0)),
        (0.0, "arm-front", dict(rotation=0)), (0.5, "arm-front", dict(rotation=150)), (1.0, "arm-front", dict(rotation=0)),
        (0.0, "arm-back", dict(rotation=0)), (0.5, "arm-back", dict(rotation=-150)), (1.0, "arm-back", dict(rotation=0)),
        (0.0, "tail", dict(rotation=0)), (0.5, "tail", dict(rotation=-30)), (1.0, "tail", dict(rotation=0)),
    ]),
}


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--port", type=int, default=4894)
    a = ap.parse_args()
    work = tempfile.mkdtemp(prefix="author_kit_")
    os.makedirs(os.path.join(work, "project"))
    rig = os.path.join(EDITOR, "kit.rig.json")
    if os.path.exists(rig):
        os.remove(rig)      # a fresh import: the animations below are the whole of it
    with Editor.launch(port=a.port, log_path=os.path.join(work, "editor.log"), window=(1600, 900)) as ed:
        ed.call("project.create", name="Showcase", folder=os.path.join(work, "project"))
        print(ed.call("skeleton.importLayers", path=os.path.join(EDITOR, "kit.ora")))
        for name, (duration, keys) in ANIMATIONS.items():
            ed.call("skeleton.animation", name=name, create=True)
            ed.call("skeleton.mode", mode="animate")
            for t, bone, values in sorted(keys, key=lambda k: k[0]):
                ed.call("skeleton.time", time=t)
                rest = ed.call("skeleton.bone", bone=bone)
                args = {k: (rest[k] * v if k.startswith("scale") else rest[k] + v) for k, v in values.items()}
                ed.call("skeleton.setBone", bone=bone, **args)
        ed.call("skeleton.mode", mode="setup")
        ed.call("skeleton.save")
        files = ed.call("skeleton.export", folder=ASSETS)["files"]
        print("exported", [os.path.basename(f) for f in files])


if __name__ == "__main__":
    main()
