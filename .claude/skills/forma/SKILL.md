---
name: forma
description: >
  Make, change, check, preview and export 3D models from code with Forma, a headless native (Rust) solid modeler: props,
  mechanical parts, gears, enclosures, threads, lofts, booleans, text; watertight checks; .glb / .obj / .stl / .3mf /
  .step / .blend export; PNG studio previews (quad / iso / top ...) and SVG blueprints. Use when a Sokol.NET example or
  game needs a procedural or mechanical 3D asset, a quick placeholder model, or a model preview, and for any "forma"
  request. Not for organic characters (those come from the art pipeline).
---

# Forma in Sokol.NET

Forma (https://github.com/wrong-nebula/forma) evaluates a small declarative script language (Forma-Pipe) into
watertight polyhedral solids in milliseconds, with no GPU and no Blender. It is a separate project (GPL-3.0-or-later),
used here as an external **tool** only: none of its sources or docs are copied into this repo, and the models you make
with it are yours.

## Where it is

- Binaries on `PATH`: `forma` (CLI) and `forma-mcp` (MCP server, stdio JSON-RPC). Check: `forma --version`.
  They come from a local clone of the Forma repository built with `cargo build --release` (binaries in
  `target/release/`, which goes on `PATH`). A shell started before the PATH change does not see them: reload the shell
  profile or use the full path.
- The full upstream reference lives in the Forma checkout (the directory two levels above that `target/release`):
  `SKILL.md` (language + recipes), `AGENTS.md` (agent loop, pitfalls), `docs/tutorials/first-part.md`. Read them there.
- `forma spec` prints the core language (~500 tokens); `forma spec --topic deform|curves|uv|remesh|scene` the extras.
- ⛔ Never `npx forma-3d` / `npm install` / download a release (CLAUDE.md rule 6): use the local native build only.
  If `forma` is missing, stop and ask the user where it is (or whether to build it); never fetch it yourself.

## Two ways to drive it

1. **CLI (one shot, any shell):**
   ```bash
   forma eval --strict --critique --scene --out model.glb --render preview.png --view iso --size 900 model.forma
   forma render --scene --view quad --size 700 --out quad.png model.forma     # Front / Right / Top / Iso
   forma inspect model.glb                                                     # read back an exported / foreign mesh
   ```
   `--scene` is required for multi-part scripts: without it only the last-modified part is exported / rendered.
2. **MCP (stateful, iterative):** register the server once per machine (local scope, nothing committed):
   `claude mcp add forma -- forma-mcp`. Tools: `eval` (transactional;
   `strict` rolls back non-manifold results; `out: [...]` builds + renders + exports in one call), `inspect`
   (`part:`, `lint: true`, `topic:`), `tx` (checkpoint / rollback / undo / reset), `export` (`paths: [...]`,
   `scene: true`, `view:`). A new or changed MCP server needs a Claude Code restart before its tools appear.

## Working loop

1. Write the whole part / assembly in one script: scalars for parameters, `def f(a, b=1) = expr` macros,
   `[expr for i in range(n)]` lists, `_name` for helpers (kept out of the scene and the export).
2. Units: Forma is **Z-up**, numbers are metres by default; `units("mm")` for millimetre parts. `.glb` is always written
   in metres and **Y-up** (glTF), with PBR materials (`mat("name", color=(r,g,b) sRGB, metallic=, roughness=, ...)`).
3. Check the printed observation, not the picture first: every part `WT=ok NM=0 B=0`; `size`, `vol`, genus `g` (one per
   through-hole); `clearance(a, b)` and `section(part, z)` for fits. `--critique` reports interpenetrating parts,
   floating shells and thin walls — fix them (e.g. seat an axle in a drilled hole slightly larger than it).
4. Then LOOK at the render (`--view quad` once, `iso` / `top` as needed) before handing anything over.
5. Never pass `--no-strict` to make a model pass.

Pitfalls (verified): cutters must be taller than the solid they cut (no coplanar caps); overlap joined solids a little
(~0.02 units) instead of touching; batch many holes in one `cut(cyl(...), at=[...])`; bevel before shell.

## Using a model in a Sokol.NET example

- Export `.glb` with `--scene` into the example's `Assets/` folder; the glTF loaders (cgltf, SharpGLTF — see
  `examples/GltfViewer`, `examples/CGltfViewer`) read it like any other glTF. Scale is metres: a 96 mm part is 0.096
  units — scale it in the scene, or model in metres from the start for game props.
- Keep the `.forma` source next to the asset (it is the editable original; the `.glb` is generated from it).
- Mobile budgets still apply: check the face count in the observation (`F=`), lower `segs=` on cylinders / spheres
  or use `decimate(ratio=)` for props that must run on low-end phones.

## Example (verified 6 Dec 2026, 36 ms, 9 watertight parts)

```forma
units("mm")
m = 2.0
z1 = 12
z2 = 24
h = 8.0
cd = m * (z1 + z2) / 2
def ring(n, r, z=0) = [(r * cos(2 * pi * i / n), r * sin(2 * pi * i / n), z) for i in range(n)]

base = box(cd + 60, 62, 6, z0=-6) | bevel(vertical, 6, segs=4) | move(cd / 2, 0, 0)
  | cut(cyl(2.6, 20), at=[(-21, -23, 0), (-21, 23, 0), (cd + 21, -23, 0), (cd + 21, 23, 0)])
  | cut(cyl(3.05, 20, segs=48), at=[(0, 0, 0)])
  | cut(cyl(4.05, 20, segs=48), at=[(cd, 0, 0)])
  | mat("anodized_slate", color=(0.22, 0.30, 0.40), metallic=0.8, roughness=0.35)
axle1 = cyl(2.9, 22, segs=48, z0=-1) | mat("steel", color=(0.80, 0.82, 0.86), metallic=0.95, roughness=0.2)
axle2 = cyl(3.9, 22, segs=48, z0=-1) | move(cd, 0, 0) | mat("steel", color=(0.80, 0.82, 0.86), metallic=0.95, roughness=0.2)
pinion = gear(z1, module=m, h=h, bore=3, z0=4) | mat("brass", color=(0.85, 0.66, 0.26), metallic=0.9, roughness=0.28)
wheel = gear(z2, module=m, h=h, bore=4, z0=4) | cut(cyl(3.0, h + 4), at=ring(6, 13, 8))
  | rot(0, 0, 180 / z2) | move(cd, 0, 0) | mat("copper", color=(0.80, 0.42, 0.26), metallic=0.9, roughness=0.3)
_head = cyl(4.5, 3, segs=6, z0=0)
_shank = thread(2.0, 2.5, 1.0, 8) | align_z0(2.6)
_bolt = _head | add(_shank) | rot(180, 0, 0)
def bolt_at(x, y) = _bolt | move(x, y, 3.2) | mat("titanium", color=(0.74, 0.78, 0.84), metallic=0.92, roughness=0.22)
bolt1 = bolt_at(-21, -23)
bolt2 = bolt_at(-21, 23)
bolt3 = bolt_at(cd + 21, -23)
bolt4 = bolt_at(cd + 21, 23)
clearance(pinion, wheel)
```
Meshing gears: centre distance `m * (z1 + z2) / 2`, the second gear turned `180 / z2` degrees when `z2` is even.
