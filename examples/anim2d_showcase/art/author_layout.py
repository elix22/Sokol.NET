#!/usr/bin/env python3
"""Makes scene 16's "layout" in the GameEditor with the Skeleton panel's commands (plan M10): one file that lays out on a
360-wide phone and on a tablet.
  row.rig.json   a list row: a rounded bar as wide as the list, a dot and a label bound to its index ("Row 12")
  layout.rig.json the page, every part a layout box: a header (a title filling the row, a badge), a carousel of five
                  slides that goes round without end and snaps, a row of tags that wraps onto more lines on a narrow
                  screen, a grid of four numbers, and a list of 1000 rows that scrolls (only the rows in sight are made);
                  the page scrolls too on a short screen
    python3 examples/anim2d_showcase/art/author_layout.py [--port 4936]
Writes Editor/anim2d/{row,layout}.rig.json and exports Assets/anim2d/{row,layout}.rigb.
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
COLOURS = ["#3b82f6", "#ef4444", "#10b981", "#f59e0b", "#8b5cf6", "#ec4899"]


def solid(c, opacity=1):
    return {"kind": "solid", "color": c, "opacity": opacity}


def rect(fill, radius=10, **more):
    s = {"kind": "rectangle", "fitLayout": True, "cornerRadius": radius, "fills": [{"paint": fill}]}
    s.update(more)
    return s


def label(text, size, colour="ffffff", align="center", sizing="fixed", valign="middle"):
    return {"text": text, "fitLayout": True, "sizing": sizing, "align": align, "valign": valign, "wrap": sizing != "autoWidth",
            "styles": [{"size": size, "color": colour}]}


def author_row(ed):
    rig = os.path.join(EDITOR, "row.rig.json")
    ed.call("skeleton.new", path=rig)
    ed.call("skeleton.mode", mode="setup")
    # the root a box as wide as the list gives it, 36 high; the bar fitted to it
    ed.call("skeleton.setLayout", bone="root", layout={"width": "fill", "height": 36})
    ed.call("skeleton.addVector", slot="bar", x=0, y=0, shape=rect(solid("#ffffff", 0.07), 9))
    ed.call("skeleton.addVector", slot="dot", x=20, y=-18, shape={"kind": "ellipse", "width": 14, "height": 14, "fills": [{"paint": solid("#7dd3fc")}]})
    ed.call("skeleton.addText", slot="label", x=38, y=-6, text={"text": "Row", "sizing": "autoWidth", "styles": [{"size": 16, "color": "e5e7eb"}]})
    ed.call("skeleton.addDataModel", name="row")
    ed.call("skeleton.addDataValue", model="row", name="index", kind="number")
    ed.call("skeleton.addBinding", model="row", value="index", target="slotText", name="label",
            converters=[{"kind": "toText", "a": 0}, {"kind": "template", "text": "Row {0} of 1000"}])
    ed.call("skeleton.save")
    print("row exported", [os.path.basename(f) for f in ed.call("skeleton.export", folder=ASSETS)["files"]])


def author_page(ed):
    rig = os.path.join(EDITOR, "layout.rig.json")
    ed.call("skeleton.new", path=rig)
    ed.call("skeleton.mode", mode="setup")

    def box(name, layout, parent="root"):
        ed.call("skeleton.createBone", parent=parent, name=name, x=0, y=0, toX=10, toY=0)
        ed.call("skeleton.setLayout", bone=name, layout=layout)

    ed.call("skeleton.setLayout", bone="root", layout={"width": "fill", "height": "fill", "direction": "column", "padding": 12, "gap": [10, 10],
                                                        "align": "stretch", "scroll": "vertical"})
    ed.call("skeleton.addVector", slot="page", bone="root", x=0, y=0, shape=rect({"kind": "linear", "from": [0, 0], "to": [0, -640],
                                                                                    "stops": [{"at": 0, "color": "#1e293b"}, {"at": 1, "color": "#0f172a"}]}, 0))
    # the header: a title filling the row, a badge
    box("header", {"height": 52, "direction": "row", "align": "center", "padding": [14, 0, 10, 0], "gap": [10, 0]})
    ed.call("skeleton.addVector", slot="header-bg", bone="header", x=0, y=0, shape=rect({"kind": "linear", "from": [0, 0], "to": [400, 0],
                                                                                         "stops": [{"at": 0, "color": "#4f46e5"}, {"at": 1, "color": "#9333ea"}]}, 14))
    box("title", {"width": "fill", "height": 30}, "header")
    ed.call("skeleton.addText", slot="title-text", bone="title", x=0, y=0, text=label("Layout everywhere", 20, align="start"))
    box("badge", {"width": 64, "height": 28}, "header")
    ed.call("skeleton.addVector", slot="badge-bg", bone="badge", x=0, y=0, shape=rect(solid("#ffffff", 0.22), 14))
    ed.call("skeleton.addText", slot="badge-text", bone="badge", x=0, y=0, text=label("M10", 14))
    # the carousel
    box("carousel", {"height": 120, "direction": "row", "scroll": "horizontal", "endless": True, "snap": True, "gap": [12, 0]})
    for i in range(5):
        box(f"slide{i}", {"width": 220, "height": 120}, "carousel")
        ed.call("skeleton.addVector", slot=f"slide{i}-bg", bone=f"slide{i}", x=0, y=0, shape=rect({"kind": "linear", "from": [0, 0], "to": [220, -120],
                                                                                                    "stops": [{"at": 0, "color": COLOURS[i]}, {"at": 1, "color": "#111827"}]}, 16))
        ed.call("skeleton.addText", slot=f"slide{i}-text", bone=f"slide{i}", x=0, y=0, text=label(f"Slide {i + 1}\nswipe me", 22))
    # the tags: a row that wraps
    box("tags", {"direction": "row", "wrap": True, "gap": [8, 8]})
    for i, word in enumerate(["vector", "text", "layout", "scroll", "carousel", "grid", "wrap", "pinned", "right to left", "virtual list"]):
        box(f"tag{i}", {"padding": [12, 6, 12, 6]}, "tags")
        ed.call("skeleton.addVector", slot=f"tag{i}-bg", bone=f"tag{i}", x=0, y=0, shape=rect(solid(COLOURS[i % 6], 0.85), 13))
        ed.call("skeleton.addText", slot=f"tag{i}-text", bone=f"tag{i}", x=0, y=0, text=label(word, 15, sizing="autoWidth", align="start", valign="top"))
    # the numbers: a grid of two columns
    box("stats", {"direction": "grid", "columns": 2, "gap": [10, 10]})
    for i, (n, what) in enumerate([("60", "frames a second"), ("1000", "rows in the list"), ("0", "bytes a frame"), ("5", "slides round")]):
        box(f"stat{i}", {"height": 64, "padding": 10}, "stats")
        ed.call("skeleton.addVector", slot=f"stat{i}-bg", bone=f"stat{i}", x=0, y=0, shape=rect(solid("#ffffff", 0.06), 12,
                                                                                                  strokes=[{"width": 1.5, "paint": solid(COLOURS[i], 0.8)}]))
        ed.call("skeleton.addText", slot=f"stat{i}-text", bone=f"stat{i}", x=0, y=0, text=label(f"{n}\n{what}", 15))
    # the list: 1000 rows, only those in sight made
    box("list", {"height": 300, "scroll": "vertical", "clip": True})
    ed.call("skeleton.addVector", slot="list-bg", bone="list", x=0, y=0, shape=rect(solid("#000000", 0.25), 12))
    ed.call("skeleton.addNested", skeleton="row", slot="rows", bone="list", x=8, y=-6, stepY=-44, model="row", local=True)
    ed.call("skeleton.addDataModel", name="item")
    ed.call("skeleton.addDataValue", model="item", name="score", kind="number")
    ed.call("skeleton.addDataModel", name="page")
    ed.call("skeleton.addDataValue", model="page", name="rows", kind="list", itemModel="item", number=1000)
    ed.call("skeleton.addBinding", model="page", value="rows", target="listRepeat", name="rows")
    ed.call("skeleton.save")
    print("page exported", [os.path.basename(f) for f in ed.call("skeleton.export", folder=ASSETS)["files"]])


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--port", type=int, default=4936)
    a = ap.parse_args()
    for f in ("row.rig.json", "layout.rig.json"):
        if os.path.exists(os.path.join(EDITOR, f)):
            os.remove(os.path.join(EDITOR, f))
    work = tempfile.mkdtemp(prefix="author_layout_")
    os.makedirs(os.path.join(work, "project"))
    with Editor.launch(port=a.port, log_path=os.path.join(work, "editor.log"), window=(1600, 900)) as ed:
        ed.call("project.create", name="Showcase", folder=os.path.join(work, "project"))
        author_row(ed)
        author_page(ed)


if __name__ == "__main__":
    main()
