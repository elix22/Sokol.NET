#!/usr/bin/env python3
"""Makes scene 8 in the GameEditor from the paintings (Editor/anim2d/card.ora, team.ora) with the Skeleton panel's commands.

card: Import Layers; the three portraits moved into one slot and the three star rows into one (data picks the one shown);
    a hit shape; "idle" and "bounce" animations; a "card" state machine (a click bounces it and reports "picked"); a "card"
    data model:  face (image) -> the portrait shown, score (number) -> the bar, level (number) -> "stars-1..3" made as
    text, selected (boolean) -> the gold ring.
team: Import Layers; the banner colours moved into one slot; a "row" bone that repeats the card (its own machine runs each
    copy) once per item of the "members" list; hit shapes on +, - and the banner with click listeners reporting add,
    remove and banner; a "team" data model: members (list of "member": face, score, level, selected), banner (choice of
    colour), count (the list's length, read back).

    python3 examples/anim2d_showcase/art/author_team.py [--port 4916]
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
from make_team import CARD_H, TEAM_W, TEAM_H, PLUS, MINUS, BTN_Y, BTN_R, BANNER  # noqa: E402

EDITOR = os.path.normpath(os.path.join(HERE, "..", "Editor", "anim2d"))
ASSETS = os.path.normpath(os.path.join(HERE, "..", "Assets", "anim2d"))
CARD_SCALE, STEP = 0.62, 112
ROW_X, ROW_Y = -224, 93          # world: the first card's bottom centre


def world(cx, cy):
    return cx - TEAM_W / 2, TEAM_H - cy


def key(ed, bone, t, **values):
    ed.call("skeleton.time", time=t)
    rest = ed.call("skeleton.bone", bone=bone)
    ed.call("skeleton.setBone", bone=bone, **{k: (rest[k] * v if k.startswith("scale") else rest[k] + v) for k, v in values.items()})


def author_card(ed):
    print(ed.call("skeleton.importLayers", path=os.path.join(EDITOR, "card.ora")))
    for other in ("face-bunny", "face-robot"):
        print(ed.call("skeleton.moveImages", **{"from": other, "to": "face-cat"}))
    for other in ("stars-2", "stars-3"):
        print(ed.call("skeleton.moveImages", **{"from": other, "to": "stars-1"}))
    ed.call("skeleton.mode", mode="setup")
    ed.call("skeleton.addShape", kind="rectangle", slot="hit", bone="card", x=0, y=CARD_H / 2, width=140, height=180)

    ed.call("skeleton.animation", name="idle", create=True)
    for t, dy in ((0, 0), (0.5, 4), (1.0, 0)):
        key(ed, "card", t, y=dy)
    ed.call("skeleton.animation", name="bounce", create=True)
    for t, sc in ((0, 1), (0.12, 1.14), (0.3, 0.97), (0.42, 1)):
        key(ed, "card", t, scaleX=sc, scaleY=sc)
    ed.call("skeleton.mode", mode="setup")

    m = "card"
    ed.call("skeleton.addStateMachine", name=m)
    ed.call("skeleton.addValue", machine=m, name="bounce", kind="trigger")
    ed.call("skeleton.addLayer", machine=m, name="main")
    ed.call("skeleton.addState", machine=m, layer="main", name="Idle", kind="animation", animation="idle")
    ed.call("skeleton.addState", machine=m, layer="main", name="Bounce", kind="animation", animation="bounce", loop=False)
    ed.call("skeleton.addTransition", machine=m, layer="main", **{"from": "Entry"}, to="Idle")
    ed.call("skeleton.addTransition", machine=m, layer="main", **{"from": "Idle"}, to="Bounce", duration=0.05, conditions=[{"value": "bounce", "op": "triggered"}])
    ed.call("skeleton.addTransition", machine=m, layer="main", **{"from": "Bounce"}, to="Idle", duration=0.15, exitTime=0.45)
    ed.call("skeleton.addListener", machine=m, target="hit", on="click", actions=[{"do": "fire", "name": "bounce"}, {"do": "event", "name": "picked"}])

    ed.call("skeleton.addDataModel", name="card")
    ed.call("skeleton.addDataValue", model="card", name="face", kind="image", text="face-cat")
    ed.call("skeleton.addDataValue", model="card", name="score", kind="number", number=0.7)
    ed.call("skeleton.addDataValue", model="card", name="level", kind="number", number=3)
    ed.call("skeleton.addDataValue", model="card", name="selected", kind="boolean")
    ed.call("skeleton.addBinding", model="card", value="face", target="slotAttachment", name="face-cat")
    ed.call("skeleton.addBinding", model="card", value="score", target="boneScaleX", name="bar",
            converters=[{"kind": "clamp", "a": 0, "b": 1}, {"kind": "smooth", "a": 6}])
    ed.call("skeleton.addBinding", model="card", value="level", target="slotAttachment", name="stars-1",
            converters=[{"kind": "clamp", "a": 1, "b": 3}, {"kind": "round", "a": 0}, {"kind": "toText", "a": 0}, {"kind": "template", "text": "stars-{0}"}])
    ed.call("skeleton.addBinding", model="card", value="selected", target="slotAlpha", name="card-ring")
    print(ed.call("skeleton.data"))
    ed.call("skeleton.save")
    print("card exported", [os.path.basename(f) for f in ed.call("skeleton.export", folder=ASSETS)["files"]])


def author_team(ed):
    print(ed.call("skeleton.importLayers", path=os.path.join(EDITOR, "team.ora")))
    for other in ("banner-blue", "banner-green"):
        print(ed.call("skeleton.moveImages", **{"from": other, "to": "banner-red"}))
    ed.call("skeleton.mode", mode="setup")
    ed.call("skeleton.createBone", parent="team", name="row", x=ROW_X, y=ROW_Y, toX=ROW_X + 20, toY=ROW_Y)
    ed.call("skeleton.addNested", skeleton="card", slot="cards", bone="row", x=ROW_X, y=ROW_Y, scale=CARD_SCALE, machine="card", stepX=STEP)
    for name, (cx, cy), (w, h) in (("hit-plus", PLUS, (2 * BTN_R + 8, 2 * BTN_R + 8)), ("hit-minus", MINUS, (2 * BTN_R + 8, 2 * BTN_R + 8)),
                                   ("hit-banner", ((BANNER[0] + BANNER[2]) / 2, BTN_Y), (BANNER[2] - BANNER[0], BANNER[3] - BANNER[1]))):
        x, y = world(cx, cy)
        ed.call("skeleton.addShape", kind="rectangle", slot=name, bone="team", x=x, y=y, width=w, height=h)

    m = "team"
    ed.call("skeleton.addStateMachine", name=m)
    for shape, event in (("hit-plus", "add"), ("hit-minus", "remove"), ("hit-banner", "banner")):
        ed.call("skeleton.addListener", machine=m, target=shape, on="click", actions=[{"do": "event", "name": event}])

    ed.call("skeleton.addDataModel", name="member")
    ed.call("skeleton.addDataValue", model="member", name="face", kind="image", text="face-cat")
    ed.call("skeleton.addDataValue", model="member", name="score", kind="number", number=0.6)
    ed.call("skeleton.addDataValue", model="member", name="level", kind="number", number=1)
    ed.call("skeleton.addDataValue", model="member", name="selected", kind="boolean")
    ed.call("skeleton.addDataModel", name="team")
    ed.call("skeleton.addDataValue", model="team", name="members", kind="list", itemModel="member", number=3)
    ed.call("skeleton.addDataValue", model="team", name="banner", kind="choice", options=["banner-red", "banner-blue", "banner-green"])
    ed.call("skeleton.addDataValue", model="team", name="count", kind="number")
    ed.call("skeleton.addBinding", model="team", value="members", target="listRepeat", name="cards")
    ed.call("skeleton.addBinding", model="team", value="banner", target="slotAttachment", name="banner-red")
    ed.call("skeleton.addBinding", model="team", value="count", target="listSize", name="members", direction="toSource")
    print(ed.call("skeleton.data"))
    ed.call("skeleton.save")
    print("team exported", [os.path.basename(f) for f in ed.call("skeleton.export", folder=ASSETS)["files"]])


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--port", type=int, default=4916)
    a = ap.parse_args()
    for f in ("card.rig.json", "team.rig.json"):
        if os.path.exists(os.path.join(EDITOR, f)):
            os.remove(os.path.join(EDITOR, f))
    work = tempfile.mkdtemp(prefix="author_team_")
    os.makedirs(os.path.join(work, "project"))
    with Editor.launch(port=a.port, log_path=os.path.join(work, "editor.log"), window=(1600, 900)) as ed:
        ed.call("project.create", name="Showcase", folder=os.path.join(work, "project"))
        author_card(ed)
        author_team(ed)


if __name__ == "__main__":
    main()
