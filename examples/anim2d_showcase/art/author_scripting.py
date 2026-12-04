#!/usr/bin/env python3
"""Makes scene 17's "scripted" part in the GameEditor (plan M11): a project whose code is Source/Scripts/ShowcaseScripts.cs
(the same file the showcase compiles), built so the editor runs the scripts; then, with the Skeleton panel's commands:
  - a core with sparks going round it (node script Sparks, on a slot of its own) over a blob whose outline breathes (path
    effect Wobble on the blob shape)
  - seven chips, one per hook, placed round a ring (layout script Ring on the ring's box)
  - an energy bar filling a notch at a time (converter Steps on the bar's scale binding)
  - a state machine: the core bobs (its curve a curve script, Springy) until the energy reaches the threshold (condition
    Charged), then flashes (the sparks' colour keyed: a script setting key) and the pulse is counted and the energy spent
    (action Pulse on entering)
    python3 examples/anim2d_showcase/art/author_scripting.py [--port 4938]
Writes Editor/anim2d/scripted.rig.json and exports Assets/anim2d/scripted.rigb.
"""
import argparse
import os
import sys
import tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, "..", "..", ".."))
sys.path.insert(0, os.path.join(ROOT, "examples", "GameEditor", "scripts", "automation"))
from editor import Editor  # noqa: E402

SHOWCASE = os.path.normpath(os.path.join(HERE, ".."))
EDITOR = os.path.join(SHOWCASE, "Editor", "anim2d")
ASSETS = os.path.join(SHOWCASE, "Assets", "anim2d")
HOOKS = [("node", "#f59e0b"), ("layout", "#10b981"), ("convert", "#3b82f6"), ("path", "#ec4899"),
         ("condition", "#8b5cf6"), ("action", "#ef4444"), ("curve", "#14b8a6")]


def solid(c, opacity=1):
    return {"kind": "solid", "color": c, "opacity": opacity}


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--port", type=int, default=4938)
    a = ap.parse_args()
    rig = os.path.join(EDITOR, "scripted.rig.json")
    if os.path.exists(rig):
        os.remove(rig)
    work = os.path.realpath(tempfile.mkdtemp(prefix="author_scripting_"))   # /var is a link: the project's relative paths need the real one
    code = open(os.path.join(SHOWCASE, "Source", "Scripts", "ShowcaseScripts.cs")).read()
    with Editor.launch(port=a.port, log_path=os.path.join(work, "editor.log"), window=(1600, 900)) as ed:
        ed.call("project.create", name="Scripted", folder=work, kind="2d")
        ed.call("script.write", path="Source/ShowcaseScripts.cs", code=code)
        built = ed.call("script.build")
        assert built["succeeded"], built
        classes = {c["class"] for c in ed.call("skeleton.scriptInfo")["classes"]}
        assert {"Showcase.Sparks", "Showcase.Ring", "Showcase.Springy"} <= classes, classes

        ed.call("skeleton.new", path=rig)
        ed.call("skeleton.mode", mode="setup")
        # the core: a breathing blob, sparks going round it
        ed.call("skeleton.createBone", parent="root", name="core", x=0, y=30, toX=40, toY=30)
        ed.call("skeleton.addVector", slot="blob", bone="core", x=0, y=30, shape={
            "kind": "star", "width": 110, "height": 110, "sides": 8, "innerRadius": 0.82,
            "fills": [{"paint": {"kind": "radial", "from": [0, 0], "to": [60, 0], "stops": [{"at": 0, "color": "#a78bfa"}, {"at": 1, "color": "#4c1d95"}]}}]})
        ed.call("skeleton.addScript", **{"class": "Showcase.Wobble", "name": "wobble", "target": "blob", "attachment": "blob",
                                          "settings": [{"name": "depth", "number": 0.1}, {"name": "speed", "number": 2.5}]})
        ed.call("skeleton.addScript", **{"class": "Showcase.Sparks", "name": "sparks", "target": "sparks", "bone": "core",
                                          "settings": [{"name": "count", "number": 14}, {"name": "radius", "number": 78}]})
        # the ring of chips, one per hook
        ed.call("skeleton.createBone", parent="root", name="ring", x=-170, y=200, toX=-150, toY=200)
        ed.call("skeleton.setLayout", bone="ring", layout={"width": 340, "height": 340})
        for i, (word, colour) in enumerate(HOOKS):
            ed.call("skeleton.createBone", parent="ring", name=f"chip{i}", x=0, y=0, toX=10, toY=0)
            ed.call("skeleton.setLayout", bone=f"chip{i}", layout={"width": 84, "height": 30, "padding": [6, 4, 6, 4]})
            ed.call("skeleton.addVector", slot=f"chip{i}-bg", bone=f"chip{i}", x=0, y=0, shape={
                "kind": "rectangle", "fitLayout": True, "cornerRadius": 15, "fills": [{"paint": solid(colour, 0.9)}]})
            ed.call("skeleton.addText", slot=f"chip{i}-text", bone=f"chip{i}", x=0, y=0, text={
                "text": word, "fitLayout": True, "sizing": "fixed", "align": "center", "valign": "middle", "styles": [{"size": 14, "color": "ffffff"}]})
        ed.call("skeleton.addScript", **{"class": "Showcase.Ring", "name": "ring", "target": "ring"})
        # the energy bar
        ed.call("skeleton.createBone", parent="root", name="bar", x=-100, y=-190, toX=-80, toY=-190)
        ed.call("skeleton.addVector", slot="bar-bg", bone="bar", x=100, y=0, local=True, shape={
            "kind": "rectangle", "width": 204, "height": 18, "cornerRadius": 9, "fills": [{"paint": solid("#ffffff", 0.12)}]})
        ed.call("skeleton.createBone", parent="bar", name="fill", x=-98, y=-190, toX=-80, toY=-190)   # world places
        ed.call("skeleton.addVector", slot="bar-fill", bone="fill", x=100, y=0, local=True, shape={
            "kind": "rectangle", "width": 200, "height": 14, "cornerRadius": 7,
            "fills": [{"paint": {"kind": "linear", "from": [0, 0], "to": [200, 0], "stops": [{"at": 0, "color": "#22d3ee"}, {"at": 1, "color": "#f59e0b"}]}}]})
        ed.call("skeleton.addScript", **{"class": "Showcase.Steps", "name": "steps", "settings": [{"name": "steps", "number": 4}]})
        ed.call("skeleton.addDataModel", name="hud")
        ed.call("skeleton.addDataValue", model="hud", name="energy", kind="number")
        ed.call("skeleton.addBinding", model="hud", value="energy", target="boneScaleX", name="fill", converters=[{"kind": "script", "text": "steps"}])
        # the machine's scripts
        ed.call("skeleton.addScript", **{"class": "Showcase.Charged", "name": "charged", "settings": [{"name": "threshold", "number": 1}]})
        ed.call("skeleton.addScript", **{"class": "Showcase.Pulse", "name": "pulse"})
        ed.call("skeleton.addScript", **{"class": "Showcase.Springy", "name": "springy", "settings": [{"name": "bounces", "number": 3}]})
        # bob: the core rises and springs back (a curve script on the first key)
        ed.call("skeleton.animation", name="bob", create=True)
        ed.call("skeleton.time", time=0)
        ed.call("skeleton.setBone", bone="core", y=30)
        ed.call("skeleton.time", time=0.5)
        ed.call("skeleton.setBone", bone="core", y=48)
        ed.call("skeleton.time", time=1)
        ed.call("skeleton.setBone", bone="core", y=30)
        ed.call("skeleton.scriptCurve", bone="core", property="y", time=0, script="springy")
        # flash: the sparks' colour keyed (a script setting key), the ring turned
        ed.call("skeleton.animation", name="flash", create=True)
        for t, colour in ((0, "#fbbf24"), (0.25, "#ffffff"), (0.6, "#fbbf24")):
            ed.call("skeleton.time", time=t)
            ed.call("skeleton.keyScript", name="sparks", setting="colour", color=colour)
        for t, turn in ((0, 0), (0.5, 360 / 7), (1, 0)):          # out and back: no jump when the flash ends
            ed.call("skeleton.time", time=t)
            ed.call("skeleton.keyScript", name="ring", setting="turn", number=turn)
        ed.call("skeleton.addStateMachine", name="glow")
        ed.call("skeleton.addValue", machine="glow", name="energy", kind="number")
        ed.call("skeleton.addValue", machine="glow", name="pulses", kind="number")
        ed.call("skeleton.addLayer", machine="glow", name="base")
        ed.call("skeleton.addState", machine="glow", layer="base", name="idle", kind="animation", animation="bob", loop=True)
        ed.call("skeleton.addState", machine="glow", layer="base", name="charged", kind="animation", animation="flash", loop=False,
                onEnter=[{"do": "script", "name": "pulse"}])
        ed.call("skeleton.addTransition", machine="glow", layer="base", **{"from": "Entry"}, to="idle")
        ed.call("skeleton.addTransition", machine="glow", layer="base", **{"from": "idle"}, to="charged", duration=0.1,
                conditions=[{"value": "charged", "op": "script"}])
        ed.call("skeleton.addTransition", machine="glow", layer="base", **{"from": "charged"}, to="idle", duration=0.2, exitTime=1, exitFraction=True)
        ed.call("skeleton.save")
        uses = ed.call("skeleton.scriptInfo")["uses"]
        assert all(u["made"] for u in uses if u["kind"] != "curve"), uses
        print("scripted exported", [os.path.basename(f) for f in ed.call("skeleton.export", folder=ASSETS)["files"]])


if __name__ == "__main__":
    main()
