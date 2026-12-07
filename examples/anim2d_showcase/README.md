# Anim2D Showcase

The showcase for **Anim2D** (`src/Anim2D`), the 2D skeletal animation runtime of Sokol.NET. It has twenty live scenes,
each showing one feature area:

- skeletons, meshes, constraints and physics
- state machines, data binding and touch
- vector shapes, SVG drawings, text and layout
- C# scripts, particle effects, glow and 2D lights

It runs on Desktop (macOS Metal, Windows D3D11, Linux OpenGL), Web (WebGL2), Android (GLES3) and iOS (Metal).

[← Back to Sokol.NET](../../README.md) · 📘 **[Anim2D documentation](../../docs/ANIM2D.md)**

## Overview

- **The runtime is plain Sokol.NET.** The animation runtime has no dependency on the Framework or Sokol.GUI. The app
  takes it in with one source glob (see `Directory.Build.props`) and draws it with `Anim2D.Render.SkeletonRenderer`
  inside its own pass.
- **The scene picker is Sokol.GUI.** Only the list of scenes and each scene's buttons use it.
- **The characters are made in the GameEditor's Skeleton panel.** It imports layered paintings, rigs and animates
  them, and exports the game files the scenes load from `Assets/anim2d`.
- **One file per scene.** Each scene is a single file in `Source/Scenes/` and is the best code reference for its
  feature.

## Scenes

| # | Scene | What it shows | Source |
|---|-------|---------------|--------|
| 1 | Skeleton basics | Bones, images, skin swaps, mixing on tracks, events, two-colour tint, blend modes | `BasicsScene.cs` |
| 2 | From a painting | A character imported from a layered image and animated in the editor | `PaintingScene.cs` |
| 3 | Meshes | A bending limb, a cape, linked meshes, an image sequence | `MeshScene.cs` |
| 4 | Constraints | Feet planted by IK, aiming, a path follower, a clipped window, touchable hit shapes | `ConstraintScene.cs` |
| 5 | Physics | Floppy ears and a scarf that swing with every hop, walk and gust of wind | `PhysicsScene.cs` |
| 6 | State machine | A robot driven by data values only: speed blends idle and walk, a trigger, a layer that waves | `StateMachineScene.cs` |
| 7 | Data and touch | A health bar and a menu bound to game values; the buttons answer touch | `HudScene.cs` |
| 8 | Lists and parts | A team repeated from a list: each card is a nested part with its own state machine and data | `TeamScene.cs` |
| 9 | Vector | A landscape of vector shapes: gradients, a soft glow, curved paths, dashes, a trimmed ring | `VectorScene.cs` |
| 10 | Crowd (stress) | Many characters and vector props in one scene; add more and watch the frame time | `CrowdScene.cs` |
| 11 | Drawings (SVG) | Drawings imported from SVG: blur, style sheets, 303 shapes, a clip path, an embedded photo | `DrawingsScene.cs` |
| 12 | In a 3D world | Characters standing in a 3D scene: hidden behind boxes, facing the orbiting camera, a sign on a wall, a 2D overlay | `World3DScene.cs` |
| 13 | Living shapes | Tentacles bent by bone chains, a breathing head, a blob that turns into a star, marching dashes | `LivingScene.cs` |
| 14 | Blend modes | Thirteen glass discs over a sunset, each in a layered blend mode (overlay … luminosity) | `BlendScene.cs` |
| 15 | Text | Hebrew and Arabic mixed with English and numbers, a wave through a title, words round a wheel, shrink-to-fit, ellipsis | `TextScene.cs` |
| 16 | Layout | One file laid out on a phone and a tablet: a carousel, wrapping tags, a grid, a 1,000-row list that scrolls | `LayoutScene.cs` |
| 17 | Scripting | A part driven by C# scripts of all seven hook kinds | `ScriptingScene.cs`, `Source/Scripts/` |
| 18 | Effects | Particle effects made in the Effekseer editor on a character's bones, in front of and behind the body | `EffectsScene.cs` |
| 19 | Beam, lightning, trail | The effects built into Anim2D on a walking hero | `BuiltInEffectsScene.cs` |
| 20 | 2D lights | A torch that swings with the arm and a spot from the antenna, lighting a dark room | `LightsScene.cs` |

**Using the app:**

- Pick a scene from the list. Its buttons drive it: Walk, Wave, Hit, Swap skins, Add, Zoom, Phone / Tablet, and so on.
- Touch or click the characters in the interactive scenes (4, 7, 8, 16, 17).
- The status line shows live numbers: frame time, layer rounds, copies drawn.

## Running

The app needs the Effekseer libraries (`ext/effekseer`). If the build says they are missing, fetch the submodule:

```bash
git submodule update --init --recursive ext/effekseer
```

### Desktop

```bash
cd examples/anim2d_showcase
dotnet run --project anim2d_showcase.csproj
```

VS Code has ready-made tasks (`prepare-anim2d_showcase`, `prepare-anim2d_showcase-web`, …); see the
[VS Code Run Guide](../../docs/VSCODE_RUN_GUIDE.md).

### Android, iOS and Web

```bash
dotnet run --project tools/SokolApplicationBuilder -- --task build --architecture android --type release --path examples/anim2d_showcase
dotnet run --project tools/SokolApplicationBuilder -- --task build --architecture ios     --type release --path examples/anim2d_showcase
dotnet run --project tools/SokolApplicationBuilder -- --task build --architecture web     --path examples/anim2d_showcase
```

See [SOKOL_APPLICATION_BUILDER.md](../../docs/SOKOL_APPLICATION_BUILDER.md) for the options.

### Switches for checks and profiling

Read from environment variables on desktop:

| Switch | What it does |
|--------|--------------|
| `ANIM2D_SCENE=<n>` | Open scene *n* at start |
| `ANIM2D_CLICKS=<frame:label,…>` | Press the scene's button *label* at a given frame |
| `ANIM2D_TAPS=<frame:fx:fy,…>` | Tap the scene area at a given frame (0…1 fractions, origin bottom-left) |
| `ANIM2D_STEP=<seconds>` | A fixed time step, so pictures are the same on every run |
| `ANIM2D_SHOT=<file>` | Write the app's own picture after `ANIM2D_FRAMES` frames (default 30); on desktop, then quit |
| `ANIM2D_FPS=<seconds>` | After 2 s of warm-up, log the frame interval and CPU time (average, 95th percentile, worst), also to `fps.txt` |
| `ANIM2D_SOAK=<seconds>` | A leak soak: every scene in turn with random button presses, logging memory every 10 s |

```bash
ANIM2D_SCENE=10 ANIM2D_FPS=20 dotnet run --project anim2d_showcase.csproj   # the crowd scene's frame time for 20 s
```

On other platforms the switches come from elsewhere:

- **Web:** the page address, e.g. `?ANIM2D_SCENE=14`.
- **Android:** system properties, e.g. `adb shell setprop debug.anim2d.scene 14`.
- **iOS:** a file `Documents/anim2d_test.txt` with `KEY=VALUE` lines.

See `Source/TestHook.cs` for details.

## Folder layout

```
anim2d_showcase/
├── Source/
│   ├── anim2d_showcase-app.cs   the app: scene picker (Sokol.GUI), the renderer, the frame
│   ├── Scenes/                  one file per scene (IShowcaseScene, in BasicsScene.cs)
│   ├── Scripts/                 the C# scripts of scene 17
│   └── TestHook.cs              the switches above
├── Assets/anim2d/               what ships: .rigb game files, .pages.json + .png texture pages,
│   ├── drawings/                SVG drawings converted to rigs (scene 11)
│   └── effects/                 Effekseer effects (scene 18) and their licence
├── Editor/anim2d/               the editable sources: .rig.json project files, layered .ora paintings,
│                                a DragonBones sample - not shipped
└── art/                         Python scripts that make the art:
                                   make_*.py    paint the layered images (PIL)
                                   author_*.py  drive the GameEditor over its automation port to rig,
                                                animate and export each character into Assets/anim2d
```

## Using Anim2D in your own project

The minimum: the source glob, the two text-direction files and the three embedded fonts from this example's
`Directory.Build.props`, and then:

```csharp
var renderer = new Anim2D.Render.SkeletonRenderer();
var pages = TexturePages.Read(pagesJson);
PageTextures.Load(pages.Pages[0], png);
var data = RigBinary.Read(rigb, pages);
var hero = new SkeletonInstance(data);
hero.Tracks.Play(0, data, "walk", loop: true);

// each frame, inside your pass
hero.Update(dt);
renderer.Begin(viewProjection);
renderer.Draw(hero);
renderer.End();
```

Everything else is in **[docs/ANIM2D.md](../../docs/ANIM2D.md)**.

## Tests

The runtime's headless tests are in `tests/Anim2D.Tests`. They need no window and no native code. One of them loads
the showcase's characters from `Assets/anim2d`, plays each for 600 frames and checks that nothing is allocated per frame.

```bash
dotnet test tests/Anim2D.Tests
```

## Credits

| Component | Licence |
|-----------|---------|
| Built-in fonts: Roboto (Apache 2.0); Noto Sans Hebrew and Noto Sans Arabic (SIL OFL 1.1) | `src/Anim2D/Fonts/` |
| Clipper2 (Boost Software License 1.0) | `src/Anim2D/Core/ThirdParty/Clipper2/` |
| Effekseer runtime and sample effects | `Assets/anim2d/effects/LICENSE_Effekseer.txt` |
