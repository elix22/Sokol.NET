#!/usr/bin/env python3
"""Paints scene 8 as two layered OpenRaster files, made for this project from simple shapes, free to ship:

card.ora (160 x 200): one team member's card - a frame, a selection ring, three portraits (cat, bunny, robot) in a "face"
    group, a score bar whose fill pivots at its left end, and 1 to 3 level stars in a "stars" group.
team.ora (640 x 360): the team panel - a banner in three colours, a + and a - button. The row of cards is not painted:
    the editor repeats the card once per team member.

Output: ../Editor/anim2d/card.ora, team.ora (the editor maps canvas x - W/2 to world x and H - y to world y).
Run:  python3 examples/anim2d_showcase/art/make_team.py
"""
import math
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import make_kit  # noqa: E402

OUT = os.path.normpath(os.path.join(HERE, "..", "Editor", "anim2d"))
CARD_W, CARD_H = 160, 200
BAR = (26, 140, 134, 154)
TEAM_W, TEAM_H = 640, 360
BANNER = (200, 28, 440, 76)
PLUS, MINUS, BTN_Y, BTN_R = (585, 52), (530, 52), 52, 22
BANNER_COLOURS = {"red": (214, 72, 82, 255), "blue": (70, 120, 220, 255), "green": (70, 176, 110, 255)}


def star(L, cx, cy, r, fill):
    s = make_kit.s
    pts = []
    for i in range(10):
        a = -math.pi / 2 + i * math.pi / 5
        rr = r if i % 2 == 0 else r * 0.45
        pts.append((s(cx + rr * math.cos(a)), s(cy + rr * math.sin(a))))
    L.d.polygon(pts, fill=fill, outline=(90, 60, 20, 255), width=s(2))


def card():
    make_kit.W, make_kit.H = CARD_W, CARD_H
    from make_kit import Layer, pivot, s, LINE
    frame = Layer("frame")
    frame.d.rounded_rectangle([s(10), s(10), s(150), s(190)], radius=s(18), fill=(44, 50, 76, 255), outline=(130, 140, 190, 255), width=s(3))
    frame.d.rounded_rectangle([s(22), s(22), s(138), s(130)], radius=s(12), fill=(64, 74, 108, 255))
    ring = Layer("ring")
    ring.d.rounded_rectangle([s(4), s(4), s(156), s(196)], radius=s(22), outline=(255, 214, 90, 255), width=s(6))

    cx, cy = 80, 78
    cat = Layer("cat")
    for dx in (-1, 1):
        cat.d.polygon([(s(cx + dx * 34), s(cy - 46)), (s(cx + dx * 12), s(cy - 30)), (s(cx + dx * 38), s(cy - 14))], fill=(232, 160, 92, 255), outline=LINE, width=s(3))
    cat.d.ellipse([s(cx - 40), s(cy - 36), s(cx + 40), s(cy + 38)], fill=(232, 160, 92, 255), outline=LINE, width=s(3))
    cat.d.ellipse([s(cx - 22), s(cy - 2), s(cx + 22), s(cy + 32)], fill=(252, 236, 212, 255))
    bunny = Layer("bunny")
    for dx in (-1, 1):
        bunny.d.ellipse([s(cx + dx * 18 - 9), s(cy - 64), s(cx + dx * 18 + 9), s(cy - 16)], fill=(244, 244, 250, 255), outline=LINE, width=s(3))
        bunny.d.ellipse([s(cx + dx * 18 - 4), s(cy - 56), s(cx + dx * 18 + 4), s(cy - 24)], fill=(240, 160, 172, 255))
    bunny.d.ellipse([s(cx - 36), s(cy - 30), s(cx + 36), s(cy + 38)], fill=(244, 244, 250, 255), outline=LINE, width=s(3))
    robot = Layer("robot")
    robot.d.line([s(cx), s(cy - 50), s(cx), s(cy - 34)], fill=LINE, width=s(4))
    robot.d.ellipse([s(cx - 7), s(cy - 58), s(cx + 7), s(cy - 44)], fill=(250, 90, 90, 255))
    robot.d.rounded_rectangle([s(cx - 38), s(cy - 34), s(cx + 38), s(cy + 36)], radius=s(12), fill=(150, 170, 190, 255), outline=LINE, width=s(3))
    robot.d.rounded_rectangle([s(cx - 26), s(cy - 18), s(cx + 26), s(cy + 6)], radius=s(6), fill=(40, 50, 70, 255))
    for L, eye in ((cat, (30, 30, 30, 255)), (bunny, (30, 30, 30, 255)), (robot, (120, 230, 255, 255))):
        for dx in (-1, 1):
            L.d.ellipse([s(cx + dx * 13 - 5), s(cy - 11), s(cx + dx * 13 + 5), s(cy - 1)], fill=eye)
    for L in (cat, bunny):
        L.d.polygon([(s(cx - 5), s(cy + 6)), (s(cx + 5), s(cy + 6)), (s(cx), s(cy + 12))], fill=(200, 90, 110, 255))

    x0, y0, x1, y1 = BAR
    track = Layer("track")
    track.d.rounded_rectangle([s(x0 - 3), s(y0 - 3), s(x1 + 3), s(y1 + 3)], radius=s(9), fill=(16, 18, 28, 255))
    fill = Layer("fill")
    fill.d.rounded_rectangle([s(x0), s(y0), s(x1), s(y1)], radius=s(7), fill=(110, 214, 126, 255))
    fill.d.rounded_rectangle([s(x0 + 4), s(y0 + 2), s(x1 - 4), s(y0 + 5)], radius=s(2), fill=(200, 255, 210, 160))

    stars = []
    for n in (1, 2, 3):
        L = Layer(str(n))
        for i in range(n):
            star(L, 80 + (i - (n - 1) / 2) * 26, 172, 11, (255, 210, 80, 255))
        stars.append(L)

    return ("card", pivot(80, 100), [
        ring, frame,
        ("face", pivot(cx, cy), [cat, bunny, robot]),
        track,
        ("bar", pivot(x0, (y0 + y1) / 2), [fill]),
        ("stars", pivot(80, 172), stars),
    ])


def team():
    make_kit.W, make_kit.H = TEAM_W, TEAM_H
    from make_kit import Layer, pivot, s
    panel = Layer("panel")
    panel.d.rounded_rectangle([s(20), s(20), s(620), s(340)], radius=s(26), fill=(26, 30, 46, 240), outline=(90, 100, 140, 255), width=s(3))
    banners = []
    for name, col in BANNER_COLOURS.items():
        L = Layer(name)
        x0, y0, x1, y1 = BANNER
        L.d.polygon([(s(x0 - 18), s(y0 + 8)), (s(x0), s(y0 + 8)), (s(x0), s(y1 + 6)), (s(x0 - 18), s(y1 + 6)), (s(x0 - 8), s((y0 + y1) / 2 + 7))], fill=tuple(int(c * 0.7) for c in col[:3]) + (255,))
        L.d.polygon([(s(x1 + 18), s(y0 + 8)), (s(x1), s(y0 + 8)), (s(x1), s(y1 + 6)), (s(x1 + 18), s(y1 + 6)), (s(x1 + 8), s((y0 + y1) / 2 + 7))], fill=tuple(int(c * 0.7) for c in col[:3]) + (255,))
        L.d.rounded_rectangle([s(x0), s(y0), s(x1), s(y1)], radius=s(10), fill=col, outline=(255, 255, 255, 200), width=s(3))
        # A shield on the banner: the team's mark.
        mx, my = (x0 + x1) / 2, (y0 + y1) / 2
        L.d.polygon([(s(mx - 14), s(my - 14)), (s(mx + 14), s(my - 14)), (s(mx + 14), s(my + 2)), (s(mx), s(my + 16)), (s(mx - 14), s(my + 2))], fill=(255, 255, 255, 230))
        banners.append(L)
    plus = Layer("plus")
    plus.d.ellipse([s(PLUS[0] - BTN_R), s(BTN_Y - BTN_R), s(PLUS[0] + BTN_R), s(BTN_Y + BTN_R)], fill=(80, 190, 110, 255), outline=(220, 255, 230, 255), width=s(3))
    plus.d.rectangle([s(PLUS[0] - 12), s(BTN_Y - 3), s(PLUS[0] + 12), s(BTN_Y + 3)], fill=(255, 255, 255, 255))
    plus.d.rectangle([s(PLUS[0] - 3), s(BTN_Y - 12), s(PLUS[0] + 3), s(BTN_Y + 12)], fill=(255, 255, 255, 255))
    minus = Layer("minus")
    minus.d.ellipse([s(MINUS[0] - BTN_R), s(BTN_Y - BTN_R), s(MINUS[0] + BTN_R), s(BTN_Y + BTN_R)], fill=(210, 84, 90, 255), outline=(255, 220, 220, 255), width=s(3))
    minus.d.rectangle([s(MINUS[0] - 12), s(BTN_Y - 3), s(MINUS[0] + 12), s(BTN_Y + 3)], fill=(255, 255, 255, 255))
    return ("team", pivot(320, 180), [panel, ("banner", pivot(320, 52), banners), minus, plus])


if __name__ == "__main__":
    make_kit.write_ora(os.path.join(OUT, "card.ora"), card())
    make_kit.write_ora(os.path.join(OUT, "team.ora"), team())
    print("wrote card.ora, team.ora")
