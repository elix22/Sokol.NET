#!/usr/bin/env python3
"""Paints scene 7's game HUD as a layered OpenRaster file: a health bar (its fill in a group whose pivot is the bar's left
end, so scaling the bone fills from the left), a heart, and a menu of three picture buttons (play, shop, quit) with a
selector under the chosen one. Made for this project from simple shapes, free to ship.

Output: ../Editor/anim2d/hud.ora (canvas 640 x 360; the editor maps canvas x - 320 to world x and 360 - y to world y).
Run:  python3 examples/anim2d_showcase/art/make_hud.py
"""
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import make_kit  # noqa: E402

make_kit.W, make_kit.H = 640, 360
from make_kit import Layer, pivot, write_ora, s, LINE  # noqa: E402

OUT = os.path.normpath(os.path.join(HERE, "..", "Editor", "anim2d", "hud.ora"))
BAR = (130, 68, 510, 92)          # the bar: left, top, right, bottom
BUTTONS = [200, 320, 440]         # button centres (x); y 230; 100 x 70
BUTTON_Y, BW, BH = 230, 100, 70
SELECT_Y = 280


def paint():
    panel = Layer("panel")
    panel.d.rounded_rectangle([s(30), s(30), s(610), s(330)], radius=s(26), fill=(28, 32, 48, 235), outline=(90, 100, 140, 255), width=s(3))

    track = Layer("track")
    x0, y0, x1, y1 = BAR
    track.d.rounded_rectangle([s(x0 - 4), s(y0 - 4), s(x1 + 4), s(y1 + 4)], radius=s(16), fill=(12, 14, 22, 255), outline=(70, 76, 100, 255), width=s(3))

    fill = Layer("fill")
    fill.d.rounded_rectangle([s(x0), s(y0), s(x1), s(y1)], radius=s(12), fill=(255, 255, 255, 255))   # white: tinted by data
    fill.d.rounded_rectangle([s(x0 + 6), s(y0 + 3), s(x1 - 6), s(y0 + 9)], radius=s(3), fill=(255, 255, 255, 120))

    heart = Layer("heart")
    hx, hy = 90, 80
    heart.d.ellipse([s(hx - 22), s(hy - 18), s(hx + 1), s(hy + 4)], fill=(232, 72, 86, 255))
    heart.d.ellipse([s(hx - 1), s(hy - 18), s(hx + 22), s(hy + 4)], fill=(232, 72, 86, 255))
    heart.d.polygon([(s(hx - 21), s(hy - 2)), (s(hx + 21), s(hy - 2)), (s(hx), s(hy + 24))], fill=(232, 72, 86, 255))

    buttons = []
    for i, (cx, name) in enumerate(zip(BUTTONS, ["play", "shop", "quit"])):
        b = Layer("btn-" + name)
        b.d.rounded_rectangle([s(cx - BW / 2), s(BUTTON_Y - BH / 2), s(cx + BW / 2), s(BUTTON_Y + BH / 2)], radius=s(16),
                              fill=(64, 74, 110, 255), outline=(140, 150, 200, 255), width=s(3))
        if name == "play":
            b.d.polygon([(s(cx - 14), s(BUTTON_Y - 20)), (s(cx - 14), s(BUTTON_Y + 20)), (s(cx + 20), s(BUTTON_Y))], fill=(120, 230, 140, 255))
        elif name == "shop":
            b.d.rounded_rectangle([s(cx - 20), s(BUTTON_Y - 10), s(cx + 20), s(BUTTON_Y + 22)], radius=s(5), fill=(250, 200, 90, 255))
            b.d.arc([s(cx - 12), s(BUTTON_Y - 26), s(cx + 12), s(BUTTON_Y - 2)], 180, 360, fill=(250, 200, 90, 255), width=s(5))
        else:
            for dx in (1, -1):
                b.d.line([s(cx - 16 * dx), s(BUTTON_Y - 16), s(cx + 16 * dx), s(BUTTON_Y + 16)], fill=(240, 110, 110, 255), width=s(8))
        buttons.append(b)

    selector = Layer("selector")
    cx = BUTTONS[0]
    selector.d.rounded_rectangle([s(cx - 40), s(SELECT_Y - 5), s(cx + 40), s(SELECT_Y + 5)], radius=s(5), fill=(255, 220, 120, 255))

    # The stack: groups are bones; bottom first in each list.
    return ("hud", pivot(320, 180), [
        panel, track,
        ("fill", pivot(BAR[0], (BAR[1] + BAR[3]) / 2), [fill]),
        heart,
        *buttons,
        ("selector", pivot(BUTTONS[0], SELECT_Y), [selector]),
    ])


if __name__ == "__main__":
    write_ora(OUT, paint())
