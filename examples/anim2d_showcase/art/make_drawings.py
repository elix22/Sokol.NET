#!/usr/bin/env python3
"""Scene 11's drawings: SVG files imported and exported to game files (.rigb, and a texture page for pictures) with the
GameEditor's command line - the same import its Skeleton panel's Import... button runs.
    python3 make_drawings.py [path to the GameEditor executable]
Sources: eight public-domain drawings of the NanoSVGDemo example (openclipart), and art/photo.svg (a framed photo whose
picture is an embedded JPEG). Out: Assets/anim2d/drawings/<name>.rigb (+ photo.pages.json, photo.png).
"""
import os
import shutil
import subprocess
import sys
import tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, "..", "..", ".."))
EDITOR = sys.argv[1] if len(sys.argv) > 1 else os.path.join(ROOT, "examples", "GameEditor", "bin", "Debug", "net10.0", "GameEditor")
NANOSVG = os.path.join(ROOT, "examples", "NanoSVGDemo", "Assets", "svg")
DRAWINGS = {   # game name: source
    "penguin": os.path.join(NANOSVG, "Little-funny-penguin.svg"),       # a blurred belly
    "clown": os.path.join(NANOSVG, "Clown-Illustration-6.svg"),         # colours from a style sheet, 105 shapes
    "owl": os.path.join(NANOSVG, "owl-punk.svg"),                       # 303 shapes
    "sweet": os.path.join(NANOSVG, "Sweet2.svg"),                       # a clip path
    "leopard": os.path.join(NANOSVG, "StudioFibonacci-Cartoon-leopard.svg"),
    "parrot": os.path.join(NANOSVG, "parrot.svg"),
    "donut": os.path.join(NANOSVG, "donut.svg"),
    "tomato": os.path.join(NANOSVG, "tomato.svg"),
    "photo": os.path.join(HERE, "photo.svg"),                           # an embedded picture
}
OUT = os.path.join(HERE, "..", "Assets", "anim2d", "drawings")


def run(*args):
    r = subprocess.run([EDITOR, "skeleton", *args], capture_output=True, text=True)
    if r.returncode != 0 or '"ok":true' not in r.stdout:
        sys.exit("failed: skeleton %s\n%s%s" % (" ".join(args), r.stdout, r.stderr))
    return r.stdout


def main():
    os.makedirs(OUT, exist_ok=True)
    with tempfile.TemporaryDirectory() as work:
        for name, src in DRAWINGS.items():
            svg = os.path.join(work, name + ".svg")
            shutil.copy(src, svg)
            out = run("import", svg, "--to", work, "--name", name)
            print(name, out.strip()[:160])
            run("export", os.path.join(work, name + ".rig.json"), "--to", OUT)
    for f in sorted(os.listdir(OUT)):
        print("  ", f, os.path.getsize(os.path.join(OUT, f)))


if __name__ == "__main__":
    main()
