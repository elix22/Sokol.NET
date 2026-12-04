#!/usr/bin/env python3
"""Paints scene 3's character ("Noodle", a snake) as a layered OpenRaster file: the whole body is ONE image, so it can
only bend smoothly as a mesh weighted to a chain of bones (made in the GameEditor). Drawn here from simple shapes, made
for this project, free to ship.

Output: ../Editor/anim2d/noodle.ora     Run:  python3 examples/anim2d_showcase/art/make_noodle.py
"""
import io
import math
import os
import zipfile
from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.normpath(os.path.join(HERE, "..", "Editor", "anim2d", "noodle.ora"))
W, H = 960, 320
SS = 3
GREEN = (96, 186, 110, 255)
GREEN_DARK = (62, 140, 80, 255)
BELLY = (246, 224, 140, 255)
LINE = (34, 52, 40, 255)


def body_layer():
    im = Image.new("RGBA", (W * SS, H * SS), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    x0, x1, cy = 70, 800, 200

    def radius(x):  # thin tail, thick middle
        t = (x - x0) / (x1 - x0)
        return 10 + 40 * math.sin(min(1, t * 1.6) * math.pi / 2)

    for grow, colour in ((5, LINE), (0, GREEN)):
        for x in range(x0, x1 + 1, 2):
            r = radius(x) + grow
            d.ellipse([(x - r) * SS, (cy - r) * SS, (x + r) * SS, (cy + r) * SS], fill=colour)
    for x in range(x0 + 6, x1, 2):          # belly stripe
        r = radius(x) * 0.45
        d.ellipse([(x - r) * SS, (cy + radius(x) * 0.35 - r * 0.6) * SS, (x + r) * SS, (cy + radius(x) * 0.35 + r * 0.6) * SS], fill=BELLY)
    for i, x in enumerate(range(x0 + 60, x1 - 20, 46)):   # back spots
        r = radius(x) * 0.32
        d.ellipse([(x - r) * SS, (cy - radius(x) * 0.55 - r) * SS, (x + r) * SS, (cy - radius(x) * 0.55 + r) * SS], fill=GREEN_DARK)
    # head
    hx, hy = 850, 188
    for grow, colour in ((5, LINE), (0, GREEN)):
        d.ellipse([(hx - 70 - grow) * SS, (hy - 56 - grow) * SS, (hx + 70 + grow) * SS, (hy + 52 + grow) * SS], fill=colour)
    for ex in (840, 884):
        d.ellipse([(ex - 15) * SS, (hy - 34) * SS, (ex + 15) * SS, (hy - 4) * SS], fill=(255, 255, 255, 255), outline=LINE, width=3 * SS)
        d.ellipse([(ex - 6) * SS, (hy - 24) * SS, (ex + 8) * SS, (hy - 8) * SS], fill=LINE)
    d.arc([(hx - 10) * SS, (hy + 4) * SS, (hx + 50) * SS, (hy + 34) * SS], 10, 150, fill=LINE, width=4 * SS)
    d.line([(hx + 66) * SS, (hy + 14) * SS, (hx + 96) * SS, (hy + 18) * SS], fill=(220, 60, 80, 255), width=5 * SS)
    small = im.resize((W, H), Image.LANCZOS)
    b = io.BytesIO(); small.save(b, "PNG")
    return b.getvalue()


def pivot_layer(x, y):
    im = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    ImageDraw.Draw(im).ellipse([x - 3, y - 3, x + 3, y + 3], fill=(255, 0, 255, 255))
    b = io.BytesIO(); im.save(b, "PNG")
    return b.getvalue()


def main():
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    xml = f'''<?xml version="1.0" encoding="UTF-8"?>
<image version="0.0.5" w="{W}" h="{H}">
  <stack>
    <stack name="body">
      <layer name="pivot" src="data/pivot.png" x="0" y="0" opacity="1.0" visibility="visible"/>
      <layer name="skin" src="data/body.png" x="0" y="0" opacity="1.0" visibility="visible"/>
    </stack>
  </stack>
</image>
'''
    with zipfile.ZipFile(OUT, "w") as z:
        z.writestr(zipfile.ZipInfo("mimetype"), "image/openraster", compress_type=zipfile.ZIP_STORED)
        z.writestr("stack.xml", xml, compress_type=zipfile.ZIP_DEFLATED)
        z.writestr("data/body.png", body_layer(), compress_type=zipfile.ZIP_DEFLATED)
        z.writestr("data/pivot.png", pivot_layer(70, 200), compress_type=zipfile.ZIP_DEFLATED)
    print("wrote", OUT)


if __name__ == "__main__":
    main()
