#!/usr/bin/env python3
"""Makes scene 7's HUD in the GameEditor from the painting (Editor/anim2d/hud.ora) with the Skeleton panel's commands:
Import Layers, a hit shape on each menu button, a "menu" state machine whose click listeners set the choice, and a "hud"
data model the game sets and reads:
    health (number)  the bar's fill (clamped to 0..1, eased)
    tint (color)     the fill's colour
    choice (number)  read back from the menu machine; it also moves the selector under the chosen button

    python3 examples/anim2d_showcase/art/author_hud.py [--port 4914]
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
from make_hud import BUTTONS, BUTTON_Y, BW, BH  # noqa: E402

EDITOR = os.path.normpath(os.path.join(HERE, "..", "Editor", "anim2d"))
ASSETS = os.path.normpath(os.path.join(HERE, "..", "Assets", "anim2d"))
NAMES = ["play", "shop", "quit"]


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--port", type=int, default=4914)
    a = ap.parse_args()
    rig = os.path.join(EDITOR, "hud.rig.json")
    if os.path.exists(rig):
        os.remove(rig)
    work = tempfile.mkdtemp(prefix="author_hud_")
    os.makedirs(os.path.join(work, "project"))
    with Editor.launch(port=a.port, log_path=os.path.join(work, "editor.log"), window=(1600, 900)) as ed:
        ed.call("project.create", name="Showcase", folder=os.path.join(work, "project"))
        print(ed.call("skeleton.importLayers", path=os.path.join(EDITOR, "hud.ora")))
        ed.call("skeleton.mode", mode="setup")
        for cx, name in zip(BUTTONS, NAMES):
            ed.call("skeleton.addShape", kind="rectangle", slot="hit-" + name, bone="hud", x=cx - 320, y=360 - BUTTON_Y, width=BW, height=BH)

        ed.call("skeleton.addStateMachine", name="menu")
        ed.call("skeleton.addValue", machine="menu", name="choice", kind="number")
        for i, name in enumerate(NAMES):
            ed.call("skeleton.addListener", machine="menu", target="hit-" + name, on="click",
                    actions=[{"do": "setNumber", "name": "choice", "number": i}, {"do": "event", "name": "choose"}])

        ed.call("skeleton.addDataModel", name="hud")
        ed.call("skeleton.addDataValue", model="hud", name="health", kind="number", number=1)
        ed.call("skeleton.addDataValue", model="hud", name="tint", kind="color", color="#5ad26e")
        ed.call("skeleton.addDataValue", model="hud", name="choice", kind="number")
        ed.call("skeleton.addBinding", model="hud", value="health", target="boneScaleX", name="fill",
                converters=[{"kind": "clamp", "a": 0, "b": 1}, {"kind": "smooth", "a": 8}])
        ed.call("skeleton.addBinding", model="hud", value="tint", target="slotColor", name="fill-fill")   # Import Layers names slots group-layer
        ed.call("skeleton.addBinding", model="hud", value="choice", target="machineNumber", machine="menu", name="choice", direction="toSource")
        sel = ed.call("skeleton.bone", bone="selector")
        spacing = BUTTONS[1] - BUTTONS[0]
        ed.call("skeleton.addBinding", model="hud", value="choice", target="boneX", name="selector",
                converters=[{"kind": "mapRange", "a": 0, "b": 2, "c": sel["x"], "d": sel["x"] + 2 * spacing}])
        ed.call("skeleton.save")
        files = ed.call("skeleton.export", folder=ASSETS)["files"]
        print("exported", [os.path.basename(f) for f in files])


if __name__ == "__main__":
    main()
