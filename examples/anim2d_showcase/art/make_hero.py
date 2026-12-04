#!/usr/bin/env python3
"""Draws the showcase's test character ("Bolt", a small round robot) and writes scene 1's files.

All art is drawn here from simple shapes, so it is made for this project and free to ship.
Outputs (into ../Editor/anim2d/, the files the GameEditor edits; its export writes the game files into ../Assets/anim2d/):
  hero.png         one packed texture page (straight alpha; the runtime premultiplies when loading)
  hero.pages.json  where each image sits in the page
  hero.rig.json    the skeleton, skins and animations for scene 1

Scene 1 exists before the editor could make skeletons, so its skeleton file was first written here by hand. From
milestone 2 on the GameEditor's Skeleton panel opens, saves and exports it: this script then leaves it alone.

Run:  python3 examples/anim2d_showcase/art/make_hero.py
"""
import json
import os
import sys
from PIL import Image, ImageDraw, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.normpath(os.path.join(HERE, "..", "Editor", "anim2d"))   # the editor exports from here into Assets/anim2d
SCALE = 2       # pixels per world unit in the page
SS = 4          # supersampling for smooth edges

OUTLINE = (34, 38, 52, 255)
LIMB = (120, 128, 146, 255)
LIMB_DARK = (92, 99, 116, 255)
SKINS = {
    "blue": {"main": (70, 150, 235, 255), "shade": (48, 112, 190, 255), "visor": (220, 245, 255, 255)},
    "orange": {"main": (245, 150, 60, 255), "shade": (205, 110, 35, 255), "visor": (255, 240, 215, 255)},
}


def canvas(w, h):
    """A transparent image of w x h world units, drawn supersampled."""
    im = Image.new("RGBA", (int(w * SCALE * SS), int(h * SCALE * SS)), (0, 0, 0, 0))
    return im, ImageDraw.Draw(im)


def finish(im):
    return im.resize((im.width // SS, im.height // SS), Image.LANCZOS)


def u(v):
    return v * SCALE * SS


def capsule(w, h, fill, line=OUTLINE, end=None):
    """A rounded bar lying along x; end = optional (radius, colour) disc at the far end (a hand or a foot)."""
    ch = max(h, 2 * end[0] + 2) if end else h      # room for an end disc wider than the bar
    im, d = canvas(w, ch)
    lw = u(2.5)
    r = u(h) / 2
    top = (u(ch) - u(h)) / 2
    d.rounded_rectangle([lw, top + lw, u(w) - lw, top + u(h) - lw], radius=r - lw, fill=fill, outline=line, width=int(lw))
    if end:
        er, ec = end
        cx, cy = u(w) - u(er) - lw, u(ch) / 2
        d.ellipse([cx - u(er), cy - u(er), cx + u(er), cy + u(er)], fill=ec, outline=line, width=int(lw))
    return finish(im)


def body(skin):
    c = SKINS[skin]
    im, d = canvas(84, 104)
    lw = u(3)
    d.rounded_rectangle([lw, lw, u(84) - lw, u(104) - lw], radius=u(26), fill=c["main"], outline=OUTLINE, width=int(lw))
    d.rounded_rectangle([u(16), u(58), u(68), u(92)], radius=u(10), fill=c["shade"])
    for i, col in enumerate([(255, 90, 90, 255), (255, 215, 80, 255), (110, 225, 130, 255)]):
        x = u(26 + i * 16)
        d.ellipse([x - u(5), u(70) - u(5), x + u(5), u(70) + u(5)], fill=col, outline=OUTLINE, width=int(u(1.5)))
    return finish(im)


def head(skin):
    c = SKINS[skin]
    im, d = canvas(100, 92)
    lw = u(3)
    d.rounded_rectangle([lw, lw, u(100) - lw, u(92) - lw], radius=u(34), fill=c["main"], outline=OUTLINE, width=int(lw))
    d.rounded_rectangle([u(30), u(20), u(94), u(62)], radius=u(18), fill=c["visor"], outline=OUTLINE, width=int(u(2.5)))
    for ex in (52, 76):
        d.ellipse([u(ex - 7), u(32), u(ex + 7), u(48)], fill=OUTLINE)
        d.ellipse([u(ex - 3), u(34), u(ex + 1), u(39)], fill=(255, 255, 255, 255))
    d.arc([u(56), u(46), u(76), u(58)], 20, 160, fill=OUTLINE, width=int(u(2.5)))
    return finish(im)


def antenna():
    im, d = canvas(44, 12)
    lw = u(2)
    d.rounded_rectangle([0, u(4), u(34), u(8)], radius=u(2), fill=LIMB_DARK, outline=OUTLINE, width=int(lw))
    d.ellipse([u(30), u(0.5), u(41), u(11.5)], fill=(255, 230, 90, 255), outline=OUTLINE, width=int(lw))
    return finish(im)


def glow():
    im = Image.new("RGBA", (int(u(56)), int(u(56))), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    for i in range(40, 0, -1):
        r = u(28) * i / 40
        a = int(255 * (1 - i / 40) ** 1.6)
        d.ellipse([u(28) - r, u(28) - r, u(28) + r, u(28) + r], fill=(255, 220, 120, a))
    return finish(im)


def shadow():
    im = Image.new("RGBA", (int(u(130)), int(u(30))), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    d.ellipse([u(12), u(7), u(118), u(23)], fill=(60, 50, 90, 200))
    im = im.filter(ImageFilter.GaussianBlur(u(4)))
    return finish(im)


def sparkle():
    im, d = canvas(40, 40)
    cx = cy = u(20)
    pts = []
    import math
    for i in range(8):
        r = u(19) if i % 2 == 0 else u(5)
        a = math.pi / 4 * i
        pts.append((cx + r * math.cos(a), cy + r * math.sin(a)))
    d.polygon(pts, fill=(255, 255, 220, 255))
    return finish(im)


def images():
    imgs = {
        "arm-upper": capsule(58, 22, LIMB),
        "arm-lower": capsule(56, 20, LIMB, end=(11, LIMB_DARK)),
        "leg-upper": capsule(58, 26, LIMB),
        "leg-lower": capsule(58, 24, LIMB, end=(13, LIMB_DARK)),
        "antenna": antenna(),
        "glow": glow(),
        "shadow": shadow(),
        "sparkle": sparkle(),
    }
    for skin in SKINS:
        imgs["body-" + skin] = body(skin)
        imgs["head-" + skin] = head(skin)
    return imgs


def pack(imgs, page_w=1024, pad=3):
    """Shelf packing, tallest first, with edge pixels repeated into the padding so filtering never bleeds."""
    order = sorted(imgs.items(), key=lambda kv: -kv[1].height)
    x = y = shelf = pad
    placed = {}
    for name, im in order:
        if x + im.width + pad > page_w:
            x = pad
            y += shelf + pad
            shelf = 0
        placed[name] = (x, y)
        x += im.width + pad * 2
        shelf = max(shelf, im.height + pad)
    h = 1
    while h < y + shelf + pad:
        h *= 2
    page = Image.new("RGBA", (page_w, h), (0, 0, 0, 0))
    for name, (px, py) in placed.items():
        im = imgs[name]
        # bleed: stretch the border rows and columns into the padding
        for dx in range(-pad + 1, 0):
            page.paste(im.crop((0, 0, 1, im.height)), (px + dx, py))
            page.paste(im.crop((im.width - 1, 0, im.width, im.height)), (px + im.width - 1 - dx, py))
        for dy in range(-pad + 1, 0):
            page.paste(im.crop((0, 0, im.width, 1)), (px, py + dy))
            page.paste(im.crop((0, im.height - 1, im.width, im.height)), (px, py + im.height - 1 - dy))
        page.paste(im, (px, py))
    return page, placed


def bez(t1, v1, t2, v2):
    return [t1, v1, t2, v2]


def ease(a_t, a_v, b_t, b_v):
    """Ease in and out between two keys."""
    span = b_t - a_t
    return bez(a_t + span * 0.4, a_v, b_t - span * 0.4, b_v)


def keys_rotate(points, loop_ease=True):
    out = []
    for i, (t, v) in enumerate(points):
        k = {"time": t, "value": v}
        if i < len(points) - 1 and loop_ease:
            k["curve"] = ease(t, v, points[i + 1][0], points[i + 1][1])
        out.append(k)
    return out


def rig(imgs):
    def size(name):
        im = imgs[name]
        return im.width / SCALE, im.height / SCALE

    bones = [
        {"name": "root"},
        {"name": "hip", "parent": "root", "y": 105},
        {"name": "torso", "parent": "hip", "rotation": 90, "length": 96},
        {"name": "head", "parent": "torso", "x": 98, "length": 80},
        {"name": "antenna", "parent": "head", "x": 78, "y": 10, "rotation": -18, "length": 40},
        {"name": "sparkle", "parent": "head", "x": 40, "y": -58},
        {"name": "arm-back-upper", "parent": "torso", "x": 78, "y": 4, "rotation": 180, "length": 50},
        {"name": "arm-back-lower", "parent": "arm-back-upper", "x": 50, "length": 46},
        {"name": "arm-front-upper", "parent": "torso", "x": 78, "y": -4, "rotation": 180, "length": 50},
        {"name": "arm-front-lower", "parent": "arm-front-upper", "x": 50, "length": 46},
        {"name": "leg-back-upper", "parent": "hip", "x": -6, "rotation": -90, "length": 52},
        {"name": "leg-back-lower", "parent": "leg-back-upper", "x": 52, "length": 50},
        {"name": "leg-front-upper", "parent": "hip", "x": 6, "rotation": -90, "length": 52},
        {"name": "leg-front-lower", "parent": "leg-front-upper", "x": 52, "length": 50},
    ]
    slots = [
        {"name": "shadow", "bone": "root", "attachment": "shadow", "blend": "multiply"},
        {"name": "leg-back-upper", "bone": "leg-back-upper", "attachment": "leg-upper", "color": "c8c8d2"},
        {"name": "leg-back-lower", "bone": "leg-back-lower", "attachment": "leg-lower", "color": "c8c8d2"},
        {"name": "arm-back-upper", "bone": "arm-back-upper", "attachment": "arm-upper", "color": "c8c8d2"},
        {"name": "arm-back-lower", "bone": "arm-back-lower", "attachment": "arm-lower", "color": "c8c8d2"},
        {"name": "body", "bone": "torso", "attachment": "body"},
        {"name": "head", "bone": "head", "attachment": "head"},
        {"name": "antenna", "bone": "antenna", "attachment": "antenna"},
        {"name": "glow", "bone": "antenna", "attachment": "glow", "blend": "additive"},
        {"name": "leg-front-upper", "bone": "leg-front-upper", "attachment": "leg-upper"},
        {"name": "leg-front-lower", "bone": "leg-front-lower", "attachment": "leg-lower"},
        {"name": "arm-front-upper", "bone": "arm-front-upper", "attachment": "arm-upper"},
        {"name": "arm-front-lower", "bone": "arm-front-lower", "attachment": "arm-lower"},
        {"name": "sparkle", "bone": "sparkle", "blend": "screen"},
    ]

    def img(path, x=0.0, y=0.0, rotation=0.0):
        w, h = size(path)
        a = {"type": "image", "path": path, "width": w, "height": h}
        if x: a["x"] = x
        if y: a["y"] = y
        if rotation: a["rotation"] = rotation
        return a

    shared = {
        "shadow": {"shadow": img("shadow")},
        "leg-back-upper": {"leg-upper": img("leg-upper", x=26)},
        "leg-back-lower": {"leg-lower": img("leg-lower", x=24)},
        "arm-back-upper": {"arm-upper": img("arm-upper", x=24)},
        "arm-back-lower": {"arm-lower": img("arm-lower", x=22)},
        "antenna": {"antenna": img("antenna", x=20)},
        "glow": {"glow": img("glow", x=36)},
        "leg-front-upper": {"leg-upper": img("leg-upper", x=26)},
        "leg-front-lower": {"leg-lower": img("leg-lower", x=24)},
        "arm-front-upper": {"arm-upper": img("arm-upper", x=24)},
        "arm-front-lower": {"arm-lower": img("arm-lower", x=22)},
        "sparkle": {"sparkle": img("sparkle")},
    }
    skins = [{"name": "default", "attachments": shared}]
    for skin in SKINS:
        skins.append({"name": skin, "attachments": {
            "body": {"body": img("body-" + skin, x=46, rotation=-90)},
            "head": {"head": img("head-" + skin, x=40, y=-4, rotation=-90)},
        }})

    walk = {
        "name": "walk",
        "bones": {
            "hip": {"translate": [
                {"time": 0, "x": 0, "y": 0, "curve": ease(0, 0, 0.25, 7) * 2},
                {"time": 0.25, "x": 0, "y": 7, "curve": ease(0.25, 7, 0.5, 0) * 2},
                {"time": 0.5, "x": 0, "y": 0, "curve": ease(0.5, 0, 0.75, 7) * 2},
                {"time": 0.75, "x": 0, "y": 7, "curve": ease(0.75, 7, 1, 0) * 2},
                {"time": 1, "x": 0, "y": 0}]},
            "torso": {"rotate": [{"time": 0, "value": -6}, {"time": 1, "value": -6}]},
            "head": {"rotate": keys_rotate([(0, 3), (0.5, -2), (1, 3)])},
            "leg-front-upper": {"rotate": keys_rotate([(0, 28), (0.5, -28), (1, 28)])},
            "leg-back-upper": {"rotate": keys_rotate([(0, -28), (0.5, 28), (1, -28)])},
            "leg-front-lower": {"rotate": keys_rotate([(0, -4), (0.25, -6), (0.6, -48), (0.8, -20), (1, -4)])},
            "leg-back-lower": {"rotate": keys_rotate([(0, -48), (0.1, -20), (0.5, -4), (0.75, -6), (1, -48)])},
            "arm-front-upper": {"rotate": keys_rotate([(0, -26), (0.5, 26), (1, -26)])},
            "arm-back-upper": {"rotate": keys_rotate([(0, 26), (0.5, -26), (1, 26)])},
            "arm-front-lower": {"rotate": keys_rotate([(0, 10), (0.5, 30), (1, 10)])},
            "arm-back-lower": {"rotate": keys_rotate([(0, 30), (0.5, 10), (1, 30)])},
            "antenna": {"rotate": keys_rotate([(0, -6), (0.25, 10), (0.5, -6), (0.75, 10), (1, -6)])},
        },
        "events": [{"time": 0, "name": "step", "int": 1}, {"time": 0.5, "name": "step", "int": 0}],
    }
    idle = {
        "name": "idle",
        "bones": {
            "hip": {"translate": [
                {"time": 0, "x": 0, "y": 0, "curve": ease(0, 0, 0.8, -3) * 2},
                {"time": 0.8, "x": 0, "y": -3, "curve": ease(0.8, -3, 1.6, 0) * 2},
                {"time": 1.6, "x": 0, "y": 0}]},
            "torso": {"scaleX": [
                {"time": 0, "value": 1, "curve": ease(0, 1, 0.8, 1.04)},
                {"time": 0.8, "value": 1.04, "curve": ease(0.8, 1.04, 1.6, 1)},
                {"time": 1.6, "value": 1}]},
            "head": {"rotate": keys_rotate([(0, 0), (0.8, 4), (1.6, 0)])},
            "arm-front-upper": {"rotate": keys_rotate([(0, 0), (0.8, 4), (1.6, 0)])},
            "arm-back-upper": {"rotate": keys_rotate([(0, 0), (0.8, -4), (1.6, 0)])},
            "antenna": {"rotate": keys_rotate([(0, -8), (0.8, 8), (1.6, -8)])},
        },
        "slots": {"glow": {"alpha": [
            {"time": 0, "value": 0.55, "curve": ease(0, 0.55, 0.8, 1)},
            {"time": 0.8, "value": 1, "curve": ease(0.8, 1, 1.6, 0.55)},
            {"time": 1.6, "value": 0.55}]}},
    }
    wave = {
        "name": "wave",
        "bones": {
            "arm-front-upper": {"rotate": [{"time": 0, "value": 118}, {"time": 0.8, "value": 118}]},
            "arm-front-lower": {"rotate": keys_rotate([(0, 25), (0.4, -35), (0.8, 25)])},
        },
    }
    hit = {
        "name": "hit",
        "bones": {
            "torso": {"rotate": keys_rotate([(0, 0), (0.08, -14), (0.35, 0)])},
            "head": {"rotate": keys_rotate([(0, 0), (0.1, 12), (0.35, 0)])},
        },
        "slots": {
            "body": {"rgba2": [{"time": 0, "light": "ffffff", "dark": "ffffff"},
                               {"time": 0.06, "light": "ffffff", "dark": "ffffff"},
                               {"time": 0.3, "light": "ffffff", "dark": "000000"}]},
            "head": {"rgba2": [{"time": 0, "light": "ffffff", "dark": "ffffff"},
                               {"time": 0.06, "light": "ffffff", "dark": "ffffff"},
                               {"time": 0.3, "light": "ffffff", "dark": "000000"}]},
        },
        "drawOrder": [
            {"time": 0, "order": [s["name"] for s in slots if not s["name"].startswith("arm-front")][:5]
                + ["arm-front-upper", "arm-front-lower"]
                + [s["name"] for s in slots if not s["name"].startswith("arm-front")][5:]},
            {"time": 0.35, "order": None},
        ],
    }
    spark = {
        "name": "sparkle",
        "bones": {"sparkle": {"rotate": [{"time": 0, "value": 0}, {"time": 0.7, "value": 180}],
                              "scale": [{"time": 0, "x": 0.2, "y": 0.2, "curve": ease(0, 0.2, 0.2, 1.3) * 2},
                                        {"time": 0.2, "x": 1.3, "y": 1.3}, {"time": 0.7, "x": 0.4, "y": 0.4}]}},
        "slots": {"sparkle": {
            "attachment": [{"time": 0, "name": "sparkle"}, {"time": 0.7, "name": None}],
            "alpha": [{"time": 0, "value": 1}, {"time": 0.4, "value": 1}, {"time": 0.7, "value": 0}]}},
    }
    return {
        "format": "anim2d-rig", "version": 1, "minReader": 1,
        "skeleton": {"name": "bolt", "fps": 30},
        "bones": bones, "slots": slots, "skins": skins,
        "events": [{"name": "step"}],
        "animations": [idle, walk, wave, hit, spark],
    }


def main():
    os.makedirs(OUT, exist_ok=True)
    imgs = images()
    page, placed = pack(imgs)
    page.save(os.path.join(OUT, "hero.png"), optimize=True)
    regions = [{"name": n, "x": x, "y": y, "w": imgs[n].width, "h": imgs[n].height} for n, (x, y) in sorted(placed.items())]
    pages = {"format": "anim2d-pages", "version": 1, "minReader": 1,
             "pages": [{"image": "hero.png", "width": page.width, "height": page.height, "premultiplied": False,
                        "filter": "linear", "regions": regions}]}
    with open(os.path.join(OUT, "hero.pages.json"), "w") as f:
        json.dump(pages, f, indent=2)
    # The skeleton file is the editor's from milestone 2 on: written here only when missing (or with --rig).
    rig_path = os.path.join(OUT, "hero.rig.json")
    if not os.path.exists(rig_path) or "--rig" in sys.argv:
        with open(rig_path, "w") as f:
            json.dump(rig(imgs), f, indent=2)
    else:
        print("kept", rig_path, "(edited in the GameEditor; --rig writes it again)")
    print("page", page.size, "images", len(imgs), "->", OUT)


if __name__ == "__main__":
    main()
