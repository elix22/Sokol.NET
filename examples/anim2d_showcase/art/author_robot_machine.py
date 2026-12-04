#!/usr/bin/env python3
"""Makes scene 6's state machine on the robot (Editor/anim2d/hero.rig.json) with the Skeleton panel's own commands, then
saves and exports. The game sets three data values and nothing else:
    speed (number)  0 stands, 1 walks: the "move" layer blends idle and walk by it
    hit (trigger)   the "move" layer plays "hit" once, then goes back
    wave (boolean)  the "wave" layer waves the arm while it is on (above the moving layer)

    python3 examples/anim2d_showcase/art/author_robot_machine.py [--port 4911]
"""
import argparse
import json
import os
import sys
import tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, "..", "..", ".."))
sys.path.insert(0, os.path.join(ROOT, "examples", "GameEditor", "scripts", "automation"))
from editor import Editor  # noqa: E402

EDITOR = os.path.normpath(os.path.join(HERE, "..", "Editor", "anim2d"))
ASSETS = os.path.normpath(os.path.join(HERE, "..", "Assets", "anim2d"))


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--port", type=int, default=4911)
    a = ap.parse_args()
    rig = os.path.join(EDITOR, "hero.rig.json")
    # Made again from scratch each run: drop the machine an earlier run made.
    with open(rig, encoding="utf-8") as f:
        d = json.load(f)
    d.pop("stateMachines", None)
    with open(rig, "w", encoding="utf-8") as f:
        json.dump(d, f, indent=2)

    work = tempfile.mkdtemp(prefix="author_machine_")
    os.makedirs(os.path.join(work, "project"))
    with Editor.launch(port=a.port, log_path=os.path.join(work, "editor.log"), window=(1600, 900)) as ed:
        ed.call("project.create", name="Showcase", folder=os.path.join(work, "project"))
        ed.call("skeleton.open", path=rig)
        m = "robot"
        ed.call("skeleton.addStateMachine", name=m)
        ed.call("skeleton.addValue", machine=m, name="speed", kind="number")
        ed.call("skeleton.addValue", machine=m, name="hit", kind="trigger")
        ed.call("skeleton.addValue", machine=m, name="wave", kind="boolean")

        ed.call("skeleton.addLayer", machine=m, name="move")
        ed.call("skeleton.addState", machine=m, layer="move", name="Moving", kind="blend1d", x="speed",
                points=[{"animation": "idle", "x": 0}, {"animation": "walk", "x": 1}])
        ed.call("skeleton.addState", machine=m, layer="move", name="Hit", kind="animation", animation="hit", loop=False,
                onEnter=[{"do": "event", "name": "ouch"}])
        ed.call("skeleton.addTransition", machine=m, layer="move", **{"from": "Entry"}, to="Moving")
        ed.call("skeleton.addTransition", machine=m, layer="move", **{"from": "Moving"}, to="Hit", duration=0.08,
                conditions=[{"value": "hit", "op": "triggered"}])
        ed.call("skeleton.addTransition", machine=m, layer="move", **{"from": "Hit"}, to="Moving", duration=0.25, easing="smooth",
                exitTime=1, exitFraction=True)

        ed.call("skeleton.addLayer", machine=m, name="wave")
        ed.call("skeleton.addState", machine=m, layer="wave", name="Waving", kind="animation", animation="wave")
        ed.call("skeleton.addTransition", machine=m, layer="wave", **{"from": "Entry"}, to="Waving", duration=0.25,
                conditions=[{"value": "wave", "op": "true"}])
        ed.call("skeleton.addTransition", machine=m, layer="wave", **{"from": "Waving"}, to="Entry", duration=0.25,
                conditions=[{"value": "wave", "op": "false"}])
        print(ed.call("skeleton.machine", machine=m))
        ed.call("skeleton.save")
        files = ed.call("skeleton.export", folder=ASSETS)["files"]
        print("exported", [os.path.basename(f) for f in files])


if __name__ == "__main__":
    main()
