#!/usr/bin/env python3
"""Writes a small skeleton in the DragonBones data format (5.5), made for this project from simple shapes, to test the
GameEditor's DragonBones import: a lantern hanging from a post. It has bones, images, a mesh (a banner), an image trimmed in
its atlas, a "swing" animation with an event, and a "flicker" animation that swaps images and fades a colour.

Output: ../Editor/anim2d/dragonbones/lantern_ske.json, lantern_tex.json, lantern_tex.png
Run:  python3 examples/anim2d_showcase/art/make_dragonbones_sample.py
DragonBones measures y downwards and turns clockwise: the numbers below are in that system.
"""
import json
import os
from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.normpath(os.path.join(HERE, "..", "Editor", "anim2d", "dragonbones"))
LINE = (58, 40, 36, 255)


def images():
    def img(w, h, draw):
        im = Image.new("RGBA", (w, h), (0, 0, 0, 0))
        draw(ImageDraw.Draw(im), w, h)
        return im
    return {
        "post": img(20, 200, lambda d, w, h: d.rounded_rectangle([0, 0, w - 1, h - 1], 6, fill=(122, 84, 52, 255), outline=LINE, width=2)),
        "arm": img(120, 14, lambda d, w, h: d.rounded_rectangle([0, 0, w - 1, h - 1], 5, fill=(122, 84, 52, 255), outline=LINE, width=2)),
        "chain": img(6, 60, lambda d, w, h: [d.ellipse([0, y, 5, y + 9], outline=(90, 90, 100, 255), width=2) for y in range(0, 56, 7)]),
        "lamp": img(50, 60, lambda d, w, h: (d.rounded_rectangle([4, 8, w - 5, h - 1], 10, fill=(214, 72, 60, 255), outline=LINE, width=3),
                                            d.rectangle([14, 0, w - 15, 10], fill=(70, 60, 60, 255)),
                                            d.rectangle([12, 22, w - 13, h - 12], fill=(255, 226, 140, 255)))),
        "flame_a": img(20, 30, lambda d, w, h: d.ellipse([3, 4, w - 4, h - 1], fill=(255, 160, 40, 255))),
        "flame_b": img(20, 30, lambda d, w, h: d.ellipse([5, 0, w - 2, h - 5], fill=(255, 200, 60, 255))),
        "banner": img(50, 70, lambda d, w, h: (d.polygon([(0, 0), (w - 1, 0), (w - 1, h - 1), (w // 2, h - 14), (0, h - 1)], fill=(70, 120, 200, 255), outline=LINE),
                                              d.ellipse([16, 18, 34, 36], fill=(255, 226, 140, 255)))),
    }


def atlas(ims):
    """A simple shelf packer; flame_b is stored trimmed (its original frame is 2 px wider on the left, 4 px taller on top)."""
    W, H, x, y, shelf = 256, 256, 1, 1, 0
    page = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    subs = []
    for name, im in ims.items():
        if x + im.width + 1 > W:
            x, y, shelf = 1, y + shelf + 1, 0
        page.paste(im, (x, y))
        sub = {"name": name, "x": x, "y": y, "width": im.width, "height": im.height}
        if name == "flame_b":
            sub.update({"frameX": -2, "frameY": -4, "frameWidth": im.width + 2, "frameHeight": im.height + 4})
        subs.append(sub)
        x += im.width + 1
        shelf = max(shelf, im.height)
    return page, {"name": "lantern", "imagePath": "lantern_tex.png", "width": W, "height": H, "SubTexture": subs}


def skeleton():
    up, right, down = {"skX": -90, "skY": -90}, {"skX": 90, "skY": 90}, {"skX": -90, "skY": -90}
    return {
        "frameRate": 24, "name": "lantern", "version": "5.5", "compatibleVersion": "5.5",
        "armature": [{
            "type": "Armature", "frameRate": 24, "name": "lantern",
            "bone": [
                {"name": "root"},
                {"name": "post", "parent": "root", "length": 200, "transform": {"skX": -90, "skY": -90}},
                {"name": "arm", "parent": "post", "length": 120, "transform": {"x": 200, "skX": 90, "skY": 90}},
                {"name": "chain", "parent": "arm", "length": 60, "transform": {"x": 120, "skX": 90, "skY": 90}},
                {"name": "lamp", "parent": "chain", "transform": {"x": 60, "skX": -90, "skY": -90}},
            ],
            "slot": [
                {"name": "post", "parent": "post"},
                {"name": "banner", "parent": "post"},
                {"name": "arm", "parent": "arm"},
                {"name": "chain", "parent": "chain"},
                {"name": "lamp", "parent": "lamp"},
                {"name": "flame", "parent": "lamp", "blendMode": "add", "color": {"aM": 100}},
            ],
            "skin": [{"slot": [
                {"name": "post", "display": [{"name": "post", "transform": {"x": 100, "skX": 90, "skY": 90}}]},
                {"name": "banner", "display": [{"type": "mesh", "name": "banner", "width": 50, "height": 70,
                                                "vertices": [190, 10, 190, 60, 120, 60, 120, 10],
                                                "uvs": [0, 0, 1, 0, 1, 1, 0, 1], "triangles": [0, 1, 2, 0, 2, 3]}]},
                {"name": "arm", "display": [{"name": "arm", "transform": {"x": 60}}]},
                {"name": "chain", "display": [{"name": "chain", "transform": {"x": 30, "skX": -90, "skY": -90}}]},
                {"name": "lamp", "display": [{"name": "lamp", "transform": {"y": 30}}]},
                {"name": "flame", "display": [{"name": "flame_a", "transform": {"y": 32}}, {"name": "flame_b", "transform": {"y": 32}}]},
            ]}],
            "animation": [
                {"name": "swing", "duration": 48, "playTimes": 0,
                 "frame": [{"duration": 12}, {"duration": 36, "events": [{"name": "creak"}]}],
                 "bone": [{"name": "chain", "rotateFrame": [
                     {"duration": 12, "tweenEasing": 0, "rotate": 0}, {"duration": 24, "tweenEasing": 0, "rotate": 20},
                     {"duration": 12, "tweenEasing": 0, "rotate": -20}, {"duration": 0, "rotate": 0}]}]},
                {"name": "flicker", "duration": 12, "playTimes": 0,
                 "bone": [{"name": "lamp", "scaleFrame": [
                     {"duration": 6, "tweenEasing": 0}, {"duration": 6, "tweenEasing": 0, "x": 1.05, "y": 1.05}, {"duration": 0}]}],
                 "slot": [{"name": "flame",
                           "displayFrame": [{"duration": 3, "value": 0}, {"duration": 3, "value": 1}, {"duration": 3, "value": 0}, {"duration": 3, "value": 1}],
                           "colorFrame": [{"duration": 6, "tweenEasing": 0, "value": {"aM": 100}},
                                          {"duration": 6, "tweenEasing": 0, "value": {"aM": 60}}, {"duration": 0, "value": {"aM": 100}}]}]},
            ],
            "defaultActions": [{"gotoAndPlay": "swing"}],
        }],
    }


def main():
    os.makedirs(OUT, exist_ok=True)
    page, tex = atlas(images())
    page.save(os.path.join(OUT, "lantern_tex.png"))
    with open(os.path.join(OUT, "lantern_tex.json"), "w") as f:
        json.dump(tex, f, indent=1)
    with open(os.path.join(OUT, "lantern_ske.json"), "w") as f:
        json.dump(skeleton(), f, indent=1)
    print("wrote", OUT)


if __name__ == "__main__":
    main()
