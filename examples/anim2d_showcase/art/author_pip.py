#!/usr/bin/env python3
"""Makes scene 5's character in the GameEditor with the Skeleton panel's own commands: Import Layers from the painting
(Editor/anim2d/pip.ora), Aim each ear and scarf bone along its piece, physics on every ear and scarf bone, the animations,
then Save and Export into the showcase's Assets. Kept as a script so the content can be made again after the painting
changes.

    python3 examples/anim2d_showcase/art/author_pip.py [--port 4895] [--shots DIR]
Needs a built GameEditor (examples/GameEditor/bin/Debug/net10.0/GameEditor).
"""
import argparse
import os
import sys
import tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, "..", "..", ".."))
sys.path.insert(0, os.path.join(ROOT, "examples", "GameEditor", "scripts", "automation"))
sys.path.insert(0, HERE)
from editor import Editor  # noqa: E402
from make_pip import EAR_L, EAR_R, SCARF_TAIL  # noqa: E402

EDITOR = os.path.normpath(os.path.join(HERE, "..", "Editor", "anim2d"))
ASSETS = os.path.normpath(os.path.join(HERE, "..", "Assets", "anim2d"))


def world(p):
    """Painting (canvas) point to the skeleton's world: x from the canvas centre, y up from the bottom."""
    return p[0] - 320, 640 - p[1]


# Physics per chain piece, inner first: (strength, damping, gravity, wind, inertia). A chain's pieces each lag behind their
# parent's own swing, so inertia below 1 keeps the whole chain from whipping round (tried in the editor: see the log).
EARS = ((140, 0.3, 0, 3, 0.6), (100, 0.3, 0, 4, 0.6))
SCARF = ((60, 0.5, 4, 8, 0.35), (55, 0.5, 4, 9, 0.35), (50, 0.5, 4, 10, 0.35))

# Each animation: (time, bone, values). Rotation in degrees and x / y in world units are offsets from the rest pose;
# scale is a factor of it.
ANIMATIONS = {
    "idle": [
        (0.0, "body", dict(scaleY=1.0)), (0.9, "body", dict(scaleY=1.03)), (1.8, "body", dict(scaleY=1.0)),
        (0.0, "head", dict(rotation=0)), (0.9, "head", dict(rotation=3)), (1.8, "head", dict(rotation=0)),
    ],
    "hop": [
        (0.0, "body", dict(y=0, scaleY=1.0)), (0.15, "body", dict(y=-10, scaleY=0.88)), (0.45, "body", dict(y=130, scaleY=1.08)),
        (0.75, "body", dict(y=-12, scaleY=0.86)), (0.95, "body", dict(y=0, scaleY=1.0)),
    ],
    # Shown by the "mood" slider, not played: 0 s ears up, 1 s ears down.
    "droop": [
        (0.0, "ear-left-1", dict(rotation=0)), (1.0, "ear-left-1", dict(rotation=70)),
        (0.0, "ear-left-2", dict(rotation=0)), (1.0, "ear-left-2", dict(rotation=45)),
        (0.0, "ear-right-1", dict(rotation=0)), (1.0, "ear-right-1", dict(rotation=-70)),
        (0.0, "ear-right-2", dict(rotation=0)), (1.0, "ear-right-2", dict(rotation=-45)),
    ],
    "shake": [
        (0.0, "head", dict(rotation=0)), (0.1, "head", dict(rotation=14)), (0.2, "head", dict(rotation=-14)),
        (0.3, "head", dict(rotation=12)), (0.4, "head", dict(rotation=-12)), (0.55, "head", dict(rotation=0)), (1.2, "head", dict(rotation=0)),
    ],
}


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--port", type=int, default=4895)
    ap.add_argument("--shots", help="folder for editor screenshots (setup, and mid-hop with physics)")
    a = ap.parse_args()
    work = tempfile.mkdtemp(prefix="author_pip_")
    os.makedirs(os.path.join(work, "project"))
    rig = os.path.join(EDITOR, "pip.rig.json")
    if os.path.exists(rig):
        os.remove(rig)      # a fresh import: everything below is the whole of it
    with Editor.launch(port=a.port, log_path=os.path.join(work, "editor.log"), window=(1600, 900)) as ed:
        ed.call("project.create", name="Showcase", folder=os.path.join(work, "project"))
        print(ed.call("skeleton.importLayers", path=os.path.join(EDITOR, "pip.ora")))
        ed.call("skeleton.mode", mode="setup")

        # Point every chain bone along its piece, so physics swings it about the right joint.
        for prefix, joints in (("ear-left", EAR_L), ("ear-right", EAR_R), ("scarf", SCARF_TAIL)):
            for i in range(len(joints) - 1):
                tx, ty = world(joints[i + 1])
                ed.call("skeleton.aimBone", bone=f"{prefix}-{i + 1}", toX=tx, toY=ty)

        for prefix, settings in (("ear-left", EARS), ("ear-right", EARS), ("scarf", SCARF)):
            for i, (strength, damping, gravity, wind, inertia) in enumerate(settings):
                ed.call("skeleton.addPhysics", bone=f"{prefix}-{i + 1}", strength=strength, damping=damping, gravity=gravity, wind=wind,
                        inertia=inertia)

        if a.shots:
            ed.call("skeleton.select", bone="scarf-1")
            ed.call("skeleton.selectConstraint", name="scarf-1-physics")
            ed.call("screenshot", path=os.path.join(a.shots, "pip_setup.png"))

        for name, keys in ANIMATIONS.items():
            ed.call("skeleton.animation", name=name, create=True)
            ed.call("skeleton.mode", mode="animate")
            for t, bone, values in sorted(keys, key=lambda k: k[0]):
                ed.call("skeleton.time", time=t)
                rest = ed.call("skeleton.bone", bone=bone)
                args = {k: (rest[k] * v if k.startswith("scale") else rest[k] + v) for k, v in values.items()}
                ed.call("skeleton.setBone", bone=bone, **args)

        if a.shots:
            ed.call("skeleton.animation", name="hop")
            ed.call("skeleton.physics", on=True)
            ed.call("skeleton.time", time=0.55)
            ed.call("screenshot", path=os.path.join(a.shots, "pip_hop_physics.png"))
            print("ear tip while falling:", ed.call("skeleton.bone", bone="ear-left-2")["worldRotation"])
            ed.call("skeleton.physics", on=False)
            print("ear tip, physics off:", ed.call("skeleton.bone", bone="ear-left-2")["worldRotation"])

        ed.call("skeleton.mode", mode="setup")
        # The mood slider shows "droop" at a time the game sets (0 happy .. 1 sad); before physics, so the ears bounce.
        ed.call("skeleton.addSlider", animation="droop", name="mood", time=0, additive=True)   # adds to whatever the ears do
        # A little robot (the hero file) rides on the bunny's head, waving: a nested skeleton with its own animation.
        ed.call("skeleton.addNested", skeleton="hero", slot="rider", bone="head", x=0, y=392, scale=0.36, animation="wave", skin="orange", before="ear-left-1")
        if a.shots:
            ed.call("skeleton.selectConstraint", name="mood")
            ed.call("skeleton.setConstraint", name="mood", setting="time", value=1)
            ed.call("screenshot", path=os.path.join(a.shots, "pip_mood_nested.png"))
            ed.call("skeleton.setConstraint", name="mood", setting="time", value=0)
        ed.call("skeleton.save")
        files = ed.call("skeleton.export", folder=ASSETS)["files"]
        print("exported", [os.path.basename(f) for f in files])


if __name__ == "__main__":
    main()
