# Anim2D — 2D Skeletal Animation Runtime

Anim2D (`src/Anim2D`, assembly `Sokol.Anim2D`, namespace `Anim2D`) is a 2D animation runtime for Sokol.NET games.
It plays characters built from bones, images and meshes, and it can also play interactive parts: state machines
driven by game values, touchable hit shapes, data binding, vector shapes, text, layout boxes, C# scripts, particle
effects, glow and 2D lights.

It is written in plain C#, compiled ahead of time with NativeAOT, and runs on desktop (Metal / D3D11 / OpenGL),
Android and iOS (GLES3 / Metal) and WebAssembly (WebGL2) from one code base.

- **Example:** `examples/anim2d_showcase` (20 scenes, one per feature area).
- **Tests:** `tests/Anim2D.Tests` (headless, no window, no native code).
- **Authoring:** characters are made in the GameEditor's Skeleton panel. It imports layered paintings (PSD /
  OpenRaster), DragonBones JSON and SVG, and exports the game files described in [§4](#4-files-on-disk).

---

## Contents

1. [What it does](#1-what-it-does)
2. [How the code is organised](#2-how-the-code-is-organised)
3. [Adding Anim2D to a project](#3-adding-anim2d-to-a-project)
4. [Files on disk](#4-files-on-disk)
5. [Quick start](#5-quick-start)
6. [Core concepts](#6-core-concepts)
7. [Loading](#7-loading)
8. [Playing animations](#8-playing-animations)
9. [The frame: animate, override, pose](#9-the-frame-animate-override-pose)
10. [Skins and attachments](#10-skins-and-attachments)
11. [Constraints](#11-constraints)
12. [Physics](#12-physics)
13. [Hit testing](#13-hit-testing)
14. [State machines](#14-state-machines)
15. [Pointer, keyboard and gamepad input](#15-pointer-keyboard-and-gamepad-input)
16. [Data binding](#16-data-binding)
17. [Nested parts and lists](#17-nested-parts-and-lists)
18. [Vector shapes](#18-vector-shapes)
19. [SVG import](#19-svg-import)
20. [Text](#20-text)
21. [Layout and scrolling](#21-layout-and-scrolling)
22. [Scripting](#22-scripting)
23. [Effects, glow, lights and blend modes](#23-effects-glow-lights-and-blend-modes)
24. [Rendering](#24-rendering)
25. [Skeletons in a 3D scene](#25-skeletons-in-a-3d-scene)
26. [Many characters: SkeletonBatch and culling](#26-many-characters-skeletonbatch-and-culling)
27. [The Framework adapter](#27-the-framework-adapter)
28. [Performance rules](#28-performance-rules)
29. [Platform notes](#29-platform-notes)
30. [The showcase and the tests](#30-the-showcase-and-the-tests)
31. [Third-party code and licences](#31-third-party-code-and-licences)
32. [Enum reference](#32-enum-reference)

---

## 1. What it does

| Area | Features |
| --- | --- |
| **Skeleton** | Bones (translate, rotate, scale, shear, four inherit switches), slots, draw order, skins (combinable at run time), two-colour tint |
| **Attachments** | Images, weighted meshes, linked meshes, image sequences, hit shapes, clip polygons, Bezier paths, points, nested skeletons, vector shapes, text, beam / lightning / trail effects, particle effects |
| **Animation** | Typed timelines relative to the setup pose; stepped, linear, Bezier, ease and elastic curves; a track player with crossfades, queues, additive tracks, bone masks, groups and events |
| **Constraints** | IK (one bone, two bones, FABRIK chains), transform, path, distance, animation slider, spring physics |
| **Interaction** | State machines with layers, 1D / 2D / direct blend states, transitions and conditions; pointer, key and gamepad listeners on hit shapes |
| **Data** | Data models (numbers, booleans, text, colours, triggers, choices, images, lists) bound to bones, slots, constraints, machine values, text and nested parts, with converters |
| **Vector** | Paths, rectangles, ellipses, polygons and stars; solid, linear and radial fills; strokes with caps, joins, trim and dashes; feather and blur; shape and path keys; bones bending paths; path booleans; SVG import |
| **Text** | C# TrueType reader (including variable fonts), SDF glyph atlas, Hebrew and Arabic (bidi and letter joining), wrap, shrink-to-fit, ellipsis, text on a path, animated letter / word / line modifiers |
| **Layout** | Flex-like boxes on bones (row, column, grid, stack, wrap), hug / fill / fixed sizes, scrolling with fling and snap, carousels, virtual lists |
| **Scripting** | C# classes compiled into the game, with seven hook kinds; no interpreter and no reflection in a built game |
| **Rendering** | One Sokol renderer: premultiplied alpha, 17 blend modes (13 through layers), CPU clipping, view culling, glow (bloom), up to 8 2D lights, static vector shapes kept on the GPU, perspective (3D) placement |
| **Scale** | Zero allocation per frame; `SkeletonBatch` updates many characters on all cores (serial in the browser) |

---

## 2. How the code is organised

```
src/Anim2D/
  Core/          pure C#: data, posing, timelines, track player, constraints, physics, state machines,
                 data binding, nested parts, draw list, binary reader/writer (RigBinary)
    Vector/      vector shapes, tessellation, shape keys, static blocks, path booleans
    Text/        TrueType reader, font subsetting, glyph atlas, text layout, text attachments
    Layout/      layout boxes and scrolling
    Effects/     beam / lightning / trail, particle-effect attachments, 2D lights
    ThirdParty/Clipper2/   polygon clipping (vendored unchanged, Boost licence)
  Json/          the readable project file reader/writer (RigJson)
  Import/        SVG import
  Script/        the scripting hooks, registry, ScriptCanvas
  Render/        SkeletonRenderer, PageTextures, Placement (namespace Anim2D.Render) + the shader
  Fonts/         built-in fonts (Roboto, Noto Sans Hebrew, Noto Sans Arabic), embedded as resources
```

These dependency rules hold everywhere:

- **Core, Json, Import and Script** use only the .NET base library and `System.Numerics`. They make no graphics calls,
  so they run headless in tests.
- **Render** additionally needs the Sokol bindings (`src/sokol`).
- **Anim2D does not depend on `src/Framework`, Sokol.GUI or Render2D.** It borrows only two source files from
  Sokol.GUI's folder: BidiSharp and `ArabicShaper.cs`, for text direction and Arabic joining.
- **Particle effects** come in through an interface (`IParticleEffectHost`). The Effekseer bridge in
  `src/Effekseer/Anim2D/EffekseerAnim2D.cs` depends on Anim2D, not the other way round.
- **No reflection and no run-time code generation.** All file readers are hand-written.

The core turns a skeleton into a **draw list** (`DrawList`): world-space vertices, 16-bit indices, and runs that share
a texture page and blend state. `SkeletonRenderer` draws that list with Sokol. A game with its own renderer can read
the same list and draw it itself ([§24.6](#246-drawing-the-draw-list-yourself)).

---

## 3. Adding Anim2D to a project

Games take Anim2D in as **source** (a glob), the same way they take in `src/Render2D`. There is no native library to
ship. Add the following to the project's `Directory.Build.props` (or `.csproj`):

```xml
<ItemGroup>
  <!-- The 2D animation runtime -->
  <Compile Include="../../src/Anim2D/**/*.cs"><Link>Anim2D\%(RecursiveDir)%(Filename)%(Extension)</Link></Compile>
  <Compile Remove="../../src/Anim2D/obj/**/*.cs" />
  <Compile Remove="../../src/Anim2D/bin/**/*.cs" />

  <!-- Text direction and Arabic joining (skip these two lines if the game already globs src/GUI/**/*.cs) -->
  <Compile Include="../../src/GUI/BidiSharp/BidiSharp/Source/*.cs" Link="Anim2D/Core/Text/Bidi/%(Filename)%(Extension)" />
  <Compile Include="../../src/GUI/Core/Rendering/ArabicShaper.cs" Link="Anim2D/Core/Text/Bidi/ArabicShaper.cs" />

  <!-- The built-in fonts: the LogicalNames must be exactly these -->
  <EmbeddedResource Include="../../src/Anim2D/Fonts/Roboto-Regular.ttf" LogicalName="Anim2D.Fonts.Roboto-Regular.ttf" />
  <EmbeddedResource Include="../../src/Anim2D/Fonts/NotoSansHebrew-Regular.ttf" LogicalName="Anim2D.Fonts.NotoSansHebrew-Regular.ttf" />
  <EmbeddedResource Include="../../src/Anim2D/Fonts/NotoSansArabic-Regular.ttf" LogicalName="Anim2D.Fonts.NotoSansArabic-Regular.ttf" />
</ItemGroup>
```

**Shaders.** `src/Anim2D/Render/shaders/skeleton.glsl` is compiled by `src/Anim2D/Anim2D.csproj` (target
`CompileAnim2DSkeletonShader`, module `a2d`). One `sokol-shdc` call writes all five back ends (`glsl430`, `hlsl5`,
`metal_macos`, `metal_ios`, `glsl300es`) into `Render/shaders/compiled/skeleton_shader.cs`. That file is committed and
comes along with the source glob, so **games need no shader step**. Rebuild `src/Anim2D/Anim2D.csproj` only after
editing `skeleton.glsl`.

**Effekseer (optional).** Particle-effect attachments need the Effekseer bridge:

- `src/Effekseer/**/*.cs`
- `ext/effekseer/bindings/csharp/Effekseer.cs`
- the Effekseer native library (see `examples/anim2d_showcase/anim2d_showcase.csproj` and its `Directory.Build.props`)

Without the bridge, a particle slot simply shows nothing.

**Framework games** get Anim2D automatically: `src/Framework/Framework.csproj` compiles it in as source, together with
the fonts ([§27](#27-the-framework-adapter)).

---

## 4. Files on disk

| File | Written by | Read by | What it is |
| --- | --- | --- | --- |
| `hero.rig.json` | Editor (project file) | Editor, and the runtime if wanted | Readable JSON (`"format": "anim2d-rig"`). It is the one source of truth and is kept in git. |
| `hero.rigb` | Editor export | Runtime | Compact binary game data |
| `hero.pages.json` | Texture packer | Runtime | Texture pages and regions (`"format": "anim2d-pages"`) |
| `hero.png` (one or more) | Texture packer | Runtime (`PageTextures`) | The page images, PNG or JPEG |

Rigs made only of vector shapes or text need no pages file.

### The binary file (`.rigb`)

```
"A2DB"  u16 version  u16 minReader  u32 sectionCount  { u32 tag, u32 offset, u32 length } × sectionCount
```

- **Sections:** `STRS` (the shared string table), `SKEL` (the skeleton), and the optional `LITE` (lights) and `GLOW`.
  Unknown sections are skipped.
- **Number blocks** (vertices, weights, UVs, indices, key data) are stored as the runtime uses them in memory.
- **Versions:** `RigBinary.FormatVersion` is 1. A reader refuses a file whose `minReader` is newer than itself, with a
  clear message; it never misreads one.
- **Defaults:** every property has a default, so a newer editor can add properties without breaking older readers of
  the same major version.

### Which to ship

Both formats load the same `SkeletonData`, and both can be written by the runtime:

- `RigBinary.Write(data)`
- `RigJson.Write(data)`
- `TexturePages.Write()`

Ship `.rigb` for size and load speed. `.rig.json` is handy while iterating, for example with hot reload. Some data
lives only in the project file: editor guide lines and state-machine graph positions.

The showcase keeps its sources apart from what it ships:

| Folder | Holds | Shipped |
| --- | --- | --- |
| `examples/anim2d_showcase/Editor/anim2d/` | Project files and layered `.ora` paintings | No |
| `examples/anim2d_showcase/Assets/anim2d/` | The exported `.rigb`, `.pages.json` and `.png` | Yes |
| `examples/anim2d_showcase/art/` | Python scripts that paint the layered images and drive the editor's automation port to rig, animate and export them | No |

---

## 5. Quick start

```csharp
using System.Numerics;
using Anim2D;
using Anim2D.Render;
using static Sokol.SG;

static SkeletonRenderer renderer = null!;
static TexturePages pages = null!;
static SkeletonInstance hero = null!;

// ---- Init (after sg_setup) ----
renderer = new SkeletonRenderer();                       // swap-chain format; new SkeletonRenderer(PassFormat) for an offscreen pass
pages = TexturePages.Read(pagesJsonBytes);               // hero.pages.json
foreach (var p in pages.Pages)
    PageTextures.Load(p, ReadFile(p.ImagePath));          // decodes PNG/JPEG (stb_image), premultiplies, makes the sg_image + view
SkeletonData data = RigBinary.Read(rigbBytes, pages);    // hero.rigb   (or RigJson.Read(rigJsonBytes, pages))

hero = new SkeletonInstance(data);
hero.X = 400; hero.Y = 120; hero.ScaleX = hero.ScaleY = 0.5f;   // a negative ScaleX flips the character
hero.Tracks.Mixes = new MixTable { DefaultMix = 0.2f };
hero.Tracks.Play(0, data, "walk", loop: true);

// ---- Frame ----
hero.Update(dt);                                         // animation, constraints, physics, world transforms

sg_begin_pass(/* the game's pass */);
renderer.Begin(Matrix4x4.CreateOrthographicOffCenter(0, width, 0, height, -1, 1));
renderer.Draw(hero);
renderer.End();                                          // uploads and draws into the open pass
sg_end_pass();

// ---- Cleanup (before sg_shutdown) ----
foreach (var p in pages.Pages) PageTextures.Unload(p);
renderer.Dispose();
```

How the pieces fit:

- **Units and axes:** y points up, and units are the rig's own (pixels of the painting, usually).
- **`renderer.Begin`:** takes any view-projection matrix, which is how cameras, zoom and 3D placement work.
- **`renderer.End`:** draws into whatever pass the game has open and clears nothing.

---

## 6. Core concepts

### Data and instances

| Type | What it is |
| --- | --- |
| `SkeletonData` | Everything loaded from one file: bones, slots, skins, constraints, animations, events, state machines, data models, layouts, lights, scripts. **Read-only after loading and shared.** |
| `SkeletonInstance` | One character on screen: its pose, skin, playing tracks, physics state, script instances and live shape / text copies. Small; make as many as you need from one `SkeletonData`. |

### The objects in a skeleton

| Object | Data type | Instance type | Notes |
| --- | --- | --- | --- |
| Bone | `BoneData` | `Bone` | Position, rotation, scale X/Y, shear X/Y and length, relative to the parent. Parents come before children (index 0 is the root). Four inherit switches: translation, rotation, scale, reflection. |
| Slot | `SlotData` | `SkeletonSlot` | A place in the draw order, fixed to one bone, showing one attachment at a time. It has a colour, an optional dark colour (two-colour tint), a blend mode, glow and a "lit" flag. |
| Attachment | `Attachment` subclasses | (shared) | What a slot shows ([§10](#10-skins-and-attachments)) |
| Skin | `SkinData` | — | Maps (slot, placeholder name) to an attachment. A skin can also bring bones and constraints that are active only while it is worn. |
| Constraint | `ConstraintData` subclasses | `Constraint` subclasses | Adjusts bones after animation ([§11](#11-constraints)) |
| Animation | `AnimationData` | — | A named set of timelines and a duration |
| Event | `EventData` → `AnimEvent` | — | A named signal with an int, a float, a string and an audio path, volume and balance. **The runtime never plays sound**; the game does. |

### The three poses

| Pose | Where | Set by | Used for |
| --- | --- | --- | --- |
| Setup | `BoneData` | The file | The rest pose. Animations are stored relative to it. |
| Animated | `Bone.Pose` | Animations and game code | What the game reads and overrides |
| Final | `Bone.Applied` plus the world matrix (`A, B, C, D, WorldX, WorldY`) | Constraints and physics | Drawing and hit tests |

Keeping the animated and final poses apart means a constraint never corrupts a value that an animation or the game
set.

### Colour

`Rgba` is straight alpha with components from 0 to 1. It has these helpers:

- `Rgba.White`, `Black`, `Clear`
- `*`, `Lerp`
- `Pack()` (to 0xAABBGGRR)
- `FromHex`, `ToHex`

The drawn tint is `instance.Color × slot.Color × attachment.Color`. The slot's dark colour, when it has one, feeds the
two-colour tint in the shader.

### Asking an instance about itself

| Question | API |
| --- | --- |
| Where is this bone? | `FindBone(name)`, then `bone.WorldX/WorldY`, `WorldRotationX`, `WorldScaleX/Y` |
| Convert between spaces | `bone.LocalToWorld(v)`, `bone.WorldToLocal(v)`, `bone.LocalToWorldRotation(deg)`, `bone.WorldToLocalRotation(deg)` |
| Where is this point attachment? | `PointAttachment.WorldPosition(bone)`, `WorldRotation(bone)` |
| World vertices of an attachment | `WorldVertices.Region(...)`, `MeshAttachment.ComputeWorldVertices(...)`, `PolygonAttachment.ComputeWorldVertices(...)` |
| Bounding box | `GetBounds(out minX, out minY, out maxX, out maxY)`; `DrawnBounds` (the box from the last draw) |
| What is under the pointer? | `SkeletonHits` ([§13](#13-hit-testing)) |
| How heavy is it? | `Cost()` returns counts of bones, constraints, vertices, triangles, clipped triangles and timelines |

---

## 7. Loading

```csharp
TexturePages pages = TexturePages.Read(utf8Json);
SkeletonData data  = RigBinary.Read(bytes, pages, options);     // .rigb
SkeletonData data2 = RigJson.Read(utf8Json, pages, options);    // .rig.json
```

### `TexturePages`

`TexturePages` holds `Pages` (a list of `TexturePage`) and `Regions`.

- **Lookup:** `Find(name)`, and `Find(name, index)` for image-sequence frames.
- **Adding:** `Add(region)`.
- **Saving:** `Write()`.

Each `TexturePage` has these fields:

| Field | Meaning |
| --- | --- |
| `ImagePath` | The page image's file name, relative to the pages file |
| `Width`, `Height` | Size in pixels |
| `Premultiplied` | Default `true` |
| `Linear` | Default `true`; `"filter": "nearest"` in the file makes it `false` |
| `RendererHandle` | An opaque `uint` that the renderer owns (for `SkeletonRenderer`, an `sg_view` id) |

### Uploading pages (`Anim2D.Render.PageTextures`)

| Call | Use |
| --- | --- |
| `PageTextures.Load(page, encodedBytes)` | Decodes PNG or JPEG with stb_image and premultiplies unless the page is marked premultiplied |
| `PageTextures.LoadRgba8(page, rgba, width, height, premultiplied)` | Pixels the game decoded or changed itself (for example a recolour made on a worker thread) |
| `PageTextures.Unload(page)` | Frees the image and view, for example on hot reload |

A custom renderer loads `page.ImagePath` itself and stores its own handle in `page.RendererHandle`.

### `ReadOptions`

| Field | Use |
| --- | --- |
| `Scale` | Load the rig at another size. `ReadOptionsExtensions.Scale(data, s)` scales data that is already loaded. |
| `FindRegion` | `Func<string, TextureRegion?>`: find images in the game's own atlas instead of the pages. A null answer keeps the pages' answer. |
| `OnAttachment` | `Func<string slot, Attachment, Attachment?>`: replace or drop attachments as they load |

### Nested skeletons and fonts are supplied by the game

- **Nested skeletons:** a nested-skeleton attachment names a key. The game fills `data.Nested[key]` with that
  skeleton's `SkeletonData` before making instances:

  ```csharp
  data.Nested["hero"] = RigBinary.Read(heroRigb, heroPages);
  ```
- **Fonts:** a rig lists its font files in `data.FontFiles` (name → file). The game loads them into `data.Fonts`, or
  calls `Fonts.Register`. The built-in fonts need nothing ([§20](#20-text)).

---

## 8. Playing animations

Every instance has a `TrackPlayer` in `instance.Tracks`.

### Tracks

- Tracks are numbered and applied lowest first.
- A higher track overrides only the properties it keys. For example, track 0 plays `walk` and track 1 plays `wave`,
  which keys only the arm.
- An **additive** entry adds on top of the tracks below it.

```csharp
var t = hero.Tracks;
TrackEntry e = t.Play(0, data, "run", loop: true);        // replace what track 0 plays (crossfades from it)
t.Queue(0, data, "jump", loop: false, delay: 0f);         // after the current entry has played once (minus the crossfade)
t.Play(1, data, "wave", loop: true).MixDuration = 0.3f;    // a second track on top
t.PlayEmpty(1, 0.3f);                                      // fade track 1 out to what lies below
t.QueueEmpty(2, 0.05f);                                    // fade out after the queued entry
t.Clear(1); t.ClearAll();                                  // stop at once, no fade
t.FadeOutGroup("emotes", 0.2f);                            // fade every entry of a group
TrackEntry? now = t.GetCurrent(0);
```

### Crossfades (`MixTable`)

```csharp
var mixes = new MixTable { DefaultMix = 0.25f };           // seconds; the field default is 0
mixes.Set(data, "idle", "walk", 0.35f);                    // one pair
hero.Tracks.Mixes = mixes;                                 // one table can be shared by many instances
```

`TrackEntry.MixDuration` overrides the table for one entry. A negative value means "take it from the table". The fade
shape is `MixEase`: `Linear`, `Smooth`, `EaseIn` or `EaseOut`.

During a fade:

- Rotation takes the short way and keeps its direction.
- A fade between two animations that both key a property never dips toward the setup pose.

### `TrackEntry` settings

| Field | Meaning |
| --- | --- |
| `Loop`, `Reverse` | Loop or play backwards |
| `Additive` | `MixMode.Add` instead of `Replace` |
| `TimeScale`, `Alpha` | Speed, and strength from 0 to 1 |
| `Delay`, `TrackTime`, `TrackEnd` | Timing on the track |
| `AnimationStart`, `AnimationEnd` | Play only part of the animation |
| `MixDuration`, `MixTime`, `MixEase` | Crossfade |
| `EventThreshold`, `AttachmentThreshold`, `DrawOrderThreshold` | At what point of a fade events, attachments and draw order switch over |
| `SetBoneMask(data, bones, withChildren)` | Limit the entry to some bones (`BoneMask`) |
| `Group` | A named group, for `FadeOutGroup` |
| `FrameRate` | When above 0, the entry is shown at whole frames of that rate (a stop-motion look) |
| `AnimationTime`, `AnimationLength`, `IsComplete`, `MixingFrom`, `MixingTo`, `Next` | Read-only state |

Speeds multiply together: `SkeletonInstance.TimeScale` × `TrackPlayer.TimeScale` × `TrackEntry.TimeScale`.

### Events and listeners

There are six notifications, available on the player for all tracks, and on each `TrackEntry` for that entry only:

- `Started`
- `Interrupted`
- `Ended`
- `Completed` (a loop finished)
- `Disposed`
- `EventFired`, which passes `(TrackEntry, AnimEvent)`

```csharp
hero.Tracks.EventFired += (entry, ev) =>
{
    if (ev.Data.Name == "step") PlayFootstep(ev.Data.AudioPath, ev.Volume, ev.Balance);
};
```

- **When they fire:** listener calls are queued during the update and made **after** the pose is applied, so a listener
  may safely start another animation.
- **Which events fire:** events fire once for each key that playback passes, including across a loop and in reverse.
- **Pooling:** track entries are pooled. Once an entry's `Disposed` has been raised it goes back to the pool, and a
  later `Play` may hand it out again, so **do not keep a `TrackEntry` past `Disposed`**.

### Timelines and curves

An `AnimationData` holds typed timelines. Bone values are relative to the setup pose: translation and shear are
added, scale is multiplied and rotation is added. So one animation works on skeletons with different proportions.

| Target | Timelines |
| --- | --- |
| Bone | `BoneTimeline` (`Rotate`, `Translate`, `TranslateX/Y`, `Scale`, `ScaleX/Y`, `Shear`, `ShearX/Y`), `InheritTimeline` |
| Slot | `AttachmentTimeline`, `SlotColorTimeline` (`Rgba`, `Rgb`, `Alpha`, `RgbaDark`, `RgbDark`), `DeformTimeline` (mesh vertex offsets), `SequenceTimeline` |
| Skeleton | `DrawOrderTimeline`, `DrawOrderGroupTimeline`, `EventTimeline`, `SoloTimeline` |
| Constraint | `ConstraintTimeline` (every constraint value), `PhysicsResetTimeline` |
| Nested part | `NestedTimeline` (`Play`, `Stop`, `Seek`) |
| Vector shape | `ShapeTimeline`, `ShapePathTimeline` ([§18](#18-vector-shapes)) |
| Text | `TextTimeline` ([§20](#20-text)) |
| Script | `ScriptSettingTimeline` ([§22](#22-scripting)) |

**Curves between keys** (`CurveType`):

- `Linear`, `Stepped`
- `Bezier`: two handles per key, separate for each channel
- `EaseIn`, `EaseOut`, `EaseInOut`
- `ElasticIn`, `ElasticOut`, `ElasticInOut`
- `Script`: a curve script

A Bezier segment is sampled into a small table at load time, so playing it costs a table lookup.

If you build an animation in code, call `AnimationData.Seal()` after adding its timelines. The loaders do this for
you.

---

## 9. The frame: animate, override, pose

`instance.Update(dt)` is the same as `Animate(dt)` followed by `UpdateWorldTransform()`. Split them when game code must
change the pose:

```csharp
hero.Animate(dt);                                   // tracks → animated pose (Bone.Pose), scripts, layout step, nested parts
if (hero.FindBone("aim") is Bone aim && aim.Parent is Bone parent)
{
    var local = parent.WorldToLocal(targetWorld);   // world point → the parent's space
    aim.Pose.X = local.X; aim.Pose.Y = local.Y;     // override the animated pose
}
if (hero.FindConstraint("orbit") is PathConstraint pc) pc.Position = orbit;   // constraint values are settable too
hero.UpdateWorldTransform();                        // world transforms, constraints, physics → final pose
```

What `UpdateWorldTransform()` does, in order:

1. Runs layout.
2. Gives every active bone `Applied = Pose` and its world matrix, parents first.
3. Applies each active constraint in order, recomputing the bones it moved and their children.
4. Steps physics and places nested parts.

**Instance transform.** `X`, `Y`, `ScaleX`, `ScaleY` place the whole skeleton; a negative scale flips it. `Color`
tints all of it.

**Resetting.** These calls put the instance back to the setup pose:

- `SetToSetupPose()`: everything
- `SetBonesToSetupPose()`
- `SetSlotsToSetupPose()`: draw order, colours, attachments, deform and sequences

---

## 10. Skins and attachments

### Attachment types

| Type | Class | Notes |
| --- | --- | --- |
| Image | `RegionAttachment` | A textured rectangle with its own offset, rotation, scale, size and tint. Optional `Sequence`. Optional 9-slice (`Slice`) when it fits a layout box. Call `UpdateGeometry()` after changing fields. |
| Mesh | `MeshAttachment` | A textured triangle mesh. Its vertices can be weighted to bones (`Bones` is not null) and moved by deform keys. |
| Linked mesh | `MeshAttachment` with `ParentMesh` | Shares another mesh's shape and weights but shows its own image. `InheritDeform` shares the parent's vertex keys. |
| Image sequence | `Sequence` on an image or mesh | Numbered frames (`name#index` in the pages), played by `SequenceTimeline` in the modes `Hold`, `Once`, `Loop`, `PingPong` and their reverses |
| Hit shape | `HitShapeAttachment` | Polygon, rectangle or ellipse; used only for hit tests and listeners, never drawn |
| Clip | `ClipAttachment` | Cuts everything drawn from its slot up to `EndSlot`; can be `Inverse`. Clipping is done on the CPU (no stencil). |
| Path | `PathAttachment` | A Bezier path that bones can follow (path constraint) |
| Point | `PointAttachment` | A position and angle, for spawning effects or aiming |
| Nested skeleton | `NestedSkeletonAttachment` | Another skeleton inside a slot, with its own animation, machine and data ([§17](#17-nested-parts-and-lists)) |
| Vector shape | `ShapeAttachment` | [§18](#18-vector-shapes) |
| Text | `TextAttachment` | [§20](#20-text) |
| Beam / lightning / trail | `EffectAttachment` | [§23](#23-effects-glow-lights-and-blend-modes) |
| Particle effect | `ParticleEffectAttachment` | [§23](#23-effects-glow-lights-and-blend-modes) |

Meshes, hit polygons, clip polygons and paths share one vertex model. Each vertex is either a plain point on the slot's
bone, or a list of bones with weights.

### Skins

```csharp
hero.SetSkin("blue");              // or SetSkin(SkinData)
hero.SetSlotsToSetupPose();        // show the new skin's setup attachments everywhere

// Mix and match: build a skin from others at run time
var outfit = new SkinData("outfit");
outfit.AddSkin(data.FindSkin("body-blue")!);
outfit.AddSkin(data.FindSkin("hat-wizard")!);   // later entries replace earlier ones with the same key
hero.SetSkin(outfit);
hero.SetSlotsToSetupPose();
```

**Lookup.** `GetAttachment(slotIndex, placeholder)` looks in the current skin, then in the default skin.

**What `SetSkin` changes:**

- Slots that show an attachment of the old skin switch to the new skin's attachment for the same placeholder.
- With no old skin, only slots whose setup attachment exists in the new skin change. That is why the examples call
  `SetSlotsToSetupPose()` after it.

**Editing a skin.** `SkinData` itself has `Set`, `Get`, `Remove` and `Entries()`.

**Skin bones and constraints.** Bones and constraints marked `SkinRequired` are active only while a skin that lists
them is worn. A tail that exists only in one costume costs nothing in the others.

### Single swaps

```csharp
hero.SetAttachment("weapon", "sword");     // by name; null hides the slot; an unknown name throws ArgumentException
hero.FindSlot("weapon")!.Attachment = myAttachment;   // or set the attachment object directly
```

---

## 11. Constraints

Constraints run after animation, in the order the file gives (`ConstraintData.Order`, ties kept in list order). Every
value can be keyed (`ConstraintTimeline`) or set from code on the instance's constraint
(`instance.FindConstraint(name)`).

| Type | Data / instance | Settings |
| --- | --- | --- |
| **IK** | `IkConstraintData` / `IkConstraint` | `Bones` (1 bone, 2 bones, or a chain of 3+ solved by FABRIK), `Target`, `Mix`, `BendPositive`, `Softness`, `Stretch`, `Compress`, `KeepVolume`, `Iterations`, `Tolerance` |
| **Transform** | `TransformConstraintData` | `Source` drives `Bones` through `Maps` (`PropertyMap`: `From`, `To`, `Offset`, `Scale`, `Min`, `Max`, `Clamp` over `Rotate`, `X`, `Y`, `ScaleX`, `ScaleY`, `ShearY`), `LocalSource`, `LocalTarget`, `Additive`, one mix per property. `CopyAll()` gives the copy-transform preset. |
| **Path** | `PathConstraintData` / `PathConstraint` | `Target` (a slot showing a `PathAttachment`). Position mode: `Fixed`, `Percent`. Spacing mode: `Length`, `Fixed`, `Percent`. Rotate mode: `Tangent`, `Chain`, `ChainScale`. Also `Position`, `Spacing`, `OffsetRotation`, `MixRotate`, `MixX`, `MixY`. |
| **Distance** | `DistanceConstraintData` | Keeps `Bone` `Closer` than, `Further` than, or `Exact`ly at `Distance` from `Target`, with `Mix` |
| **Animation slider** | `SliderConstraintData` / `SliderConstraint` | Applies `Animation` at `Time`. The time can be keyed, set from code, or read from a bone property (`Bone` + `Property`, `Scale`, `Offset`). Also `Loop`, `Additive`, `Mix`. |
| **Physics** | `PhysicsConstraintData` / `PhysicsConstraint` | [§12](#12-physics) |

Documented limits:

- A two-bone IK child must be the direct child of its parent.
- An IK target must not be a descendant of the bones it drives.
- Path constraints are the most expensive kind: they measure curve lengths every frame.

```csharp
if (hero.FindConstraint("mood") is SliderConstraint mood) mood.Time = happiness;   // blend faces by a game value
```

---

## 12. Physics

A physics constraint makes a bone lag, swing and settle (ears, hair, scarves, capes). It is a damped spring integrated
at a fixed step and interpolated between steps, so **the motion is the same at 30 and 120 fps**.

`PhysicsConstraintData` has these settings:

| Setting | Meaning |
| --- | --- |
| `Bone` | The bone it moves |
| `Affects` | `PhysicsAffects` flags: `X`, `Y`, `Rotate`, `ScaleX`, `ShearX` |
| `Step` | The fixed step, default 1/60 |
| `Inertia`, `Strength`, `Damping`, `Mass` | The spring |
| `Wind`, `Gravity` | How strongly this bone feels the world forces |
| `Mix`, `Limit` | Strength of the effect, and a speed limit |

The runtime values live on the instance's `PhysicsConstraint`, and each one can be keyed.

```csharp
hero.PhysicsMove(dx, dy);       // tell the instance the character moved in the world (world units) → hair swings
hero.PhysicsTurn(degrees);      // or turned
hero.WindX = 0.7f; hero.WindY = 0f;          // wind direction and strength (default 1, 0)
hero.GravityX = 0f; hero.GravityY = -1f;     // gravity direction (default 0, -1)
hero.ResetPhysics();            // after a teleport, so nothing whips
hero.PhysicsMode = PhysicsMode.Hold;         // Run (default), Hold (paused game), Reset (settle, then Run), Skip (animation only)
```

Forces are measured against `SkeletonData.ReferenceScale`, so a rig loaded at another scale moves the same way.

> **Physics is for looks only.** In a lockstep or deterministic game, game rules must never read a physics-driven bone:
> floating-point results can differ between devices.

---

## 13. Hit testing

```csharp
var hits = new SkeletonHits();
hits.Update(hero);                                 // after the world transforms are up to date
if (hits.HitTest(x, y) is var (shape, slot))       // the topmost hit shape under the point
    Debug.Log($"hit {slot.Data.Name}");
var crossed = hits.SegmentTest(x1, y1, x2, y2);    // the first shape a line crosses
```

- **Which shapes count:** a shape counts only while it is shown, its bone is active and no solo group hides it.
- **Accuracy:** an ellipse is tested exactly, not as a polygon.
- **Coordinates:** the same world units the skeleton is drawn in.

State machines use the same shapes for their listeners ([§15](#15-pointer-keyboard-and-gamepad-input)).

---

## 14. State machines

A state machine decides which animations play, from **values** the game sets. It sits on top of the track player: each
layer drives its own tracks, layer `l` using tracks `l × 8 … l × 8 + 7`.

```csharp
var md = data.StateMachines.Find(m => m.Name == "robot")!;
var machine = new StateMachineInstance(hero, md);     // optional seed for weighted random transitions

// each frame
machine.SetNumber("speed", speed);
machine.SetBoolean("grounded", onGround);
if (hit) machine.Fire("hit");                         // a trigger: counts for the next update, then clears
machine.Update(dt);                                   // replaces hero.Update(dt): it animates and poses the skeleton
foreach (var ev in machine.Events) OnRigEvent(ev);    // names fired since the last update
```

Use either a machine or `instance.Update`, not both, for the same skeleton.

**Values** (`ValueDef`, of kind `Number`, `Boolean` or `Trigger`) are the machine's inputs:

- They are set with `SetNumber`, `SetBoolean` and `Fire`, and read with `GetNumber` and `GetBoolean`.
- Unknown names are ignored on set and read as 0 / false.

### The parts of a machine

| Piece | Behaviour |
| --- | --- |
| **Layers** (`LayerData`) | Run side by side. Later layers override earlier ones on what they both key: for example, a body layer (idle / walk / run) and a face layer (blink / talk). Every layer has an entry state. |
| **States** (`StateKind`) | `Entry`, `Exit`, `Any`, `Animation` (with `Speed` and `Loop`), `Blend1D`, `Blend2D`, `BlendDirect` |
| **1D blend** | Points along `XValue`. The two neighbours share the weight; past the ends, the end point takes it all. |
| **2D blend** | Points in (`XValue`, `YValue`), weighted by inverse squared distance |
| **Direct blend** | Each point's weight is a named value, clamped to 0…1 |
| **`SyncCycles`** | On a 1D / 2D blend, every point shares one cycle: its length is the weighted mean of theirs, and each point runs at its own length over it. Walk and run stay in step while the blend moves. |
| **Transitions** (`TransitionData`) | `Duration` and `Easing`; `ExitTime` (seconds, or a fraction with `ExitTimeIsFraction`); `PauseSource`; `Interruptible`; `Enabled`; `Weight`. When several transitions are ready and their weights differ, one is picked at random by weight. |
| **Conditions** (`ConditionData`) | `==`, `!=`, `<`, `<=`, `>`, `>=`, `true`, `false`, `triggered`, or a condition script. All conditions on one transition must hold; several transitions act as alternatives. |
| **Any state** | Its transitions are checked from every state. They ignore exit time and never go to the current state. |
| **Actions** (`ActionData`) | On entering or leaving a state, on a transition, or from a listener: `SetNumber`, `SetBoolean`, `FireTrigger`, `Event`, `MoveBoneToPointer`, or an action script |
| **Joysticks** (`JoystickData`) | Two values scrub two animations: an aim pad, or eyes that follow |

Built-in values that conditions can read:

| Name | Value |
| --- | --- |
| `@width`, `@height` | The view size, from `machine.SetViewSize(w, h)`. Use them for phone / tablet layouts. |
| `@bone.<name>.<x\|y\|rotation\|scaleX\|scaleY\|worldX\|worldY>` | A bone's pose |
| `@slot.<name>.<alpha\|red\|green\|blue>` | A slot's colour |

Reading the machine's state:

- `CurrentState(layer)`
- `ActiveTransition(layer)`
- `TimeInState(layer)`
- `Settled`: true when nothing is left to animate, so the game can stop updating and redrawing that instance

**Events.** There are no C# callbacks for state changes. Poll `machine.Events`, a list of names refilled by each
`Update`. It holds:

- action events
- animation event keys
- events from nested parts, as `"slot/event"`, or `"slot/item/event"` for a repeated part

The only push-style callback is `DataInstance.Observe` ([§16](#16-data-binding)).

---

## 15. Pointer, keyboard and gamepad input

The game forwards input to the machine in **world units** (as drawn), with one id per finger. `PointerPhase` and
`PointerResult` are nested in `StateMachineInstance` (`using static Anim2D.StateMachineInstance;`).

```csharp
PointerResult r = machine.Pointer(finger, x, y, PointerPhase.Down);              // Move / Down / Up / Cancel
PointerResult r2 = machine.Pointer(finger, x, y, PointerPhase.Down, PointerButton.Right);
bool used = machine.Key(keyCode, down: true);           // the game's own key codes (e.g. Sokol's)
bool used2 = machine.GamepadButton(button, down: true);
machine.DragThreshold = 6f;                             // world units before a press becomes a drag
```

`PointerResult` is `Miss`, `Hit` or `Blocked`. Stop passing the input on to your own UI when the answer is `Hit` or
`Blocked`.

**Listeners** (`ListenerData`) sit on a hit shape (`Target` is the slot name).

- **Kinds:** `Enter`, `Exit`, `Move`, `Down`, `Up`, `Click`, `DragStart`, `Drag`, `DragEnd`, `KeyDown`, `KeyUp`,
  `ButtonDown`, `ButtonUp`.
- **Settings:** `Button` (`Any`, `Left`, `Right`, `Middle`; touch counts as `Left`), `Capture`, `Blocks` and `Key`.
- **What they do:** they run the same actions as states.
- **Click:** down and up on the same shape without a drag.
- **Drag:** the drag events follow the shape that was pressed.

The order in which a pointer event is offered:

1. Node scripts, which may take it.
2. This machine's capture-phase listeners.
3. Nested parts, topmost first, including every copy of a repeated part.
4. This machine's normal listeners.

A blocking listener stops the event going further.

---

## 16. Data binding

A **data model** (`DataModelData`) is a set of typed values. **Bindings** connect them to anything in the rig: a
health bar's width, a colour, a label's text, a machine value, the picture a slot shows, or the number of cards in a
list.

```csharp
var hud    = new StateMachineInstance(rig, data.StateMachines.Find(m => m.Name == "menu")!);
var values = new DataInstance(rig, data.DataModels.Find(m => m.Name == "hud")!, new[] { hud });
hud.Bound = values;                          // the machine applies the values every update

values.SetNumber("health", 0.75f);
values.SetColor("tint", new Rgba(0.92f, 0.3f, 0.32f));
values.SetText("name", "Pip");
values.Fire("flash");
values.Observe("choice", path => OnChoice(values.GetNumber(path)));   // called when the value changes
```

Notes on the API:

- **Without a machine:** call `values.Apply(dt)` yourself after animation and before `UpdateWorldTransform()`.
- **Machine targets:** pass the machines to the constructor if any binding targets machine values.
- **Bad names:** bindings are resolved when the instance is made, and a bad name throws `ArgumentException`.

| | |
| --- | --- |
| **Value kinds** (`DataKind`) | `Number`, `Boolean`, `Text`, `Color`, `Trigger`, `Choice` (its number is the option index; `SetText` picks an option by name), `Image` (an attachment name), `List` |
| **Paths** | `"name"`, or `"list/index/name"` for an item of a list; lists can nest |
| **Targets** (`BindingTarget`) | `BoneX`, `BoneY`, `BoneRotation`, `BoneScaleX`, `BoneScaleY`, `SlotColor`, `SlotAlpha`, `SlotAttachment`, `SlotText`, `ConstraintValue`, `MachineNumber`, `MachineBoolean`, `MachineTrigger`, `NestedValue`, `ListRepeat`, `ListSize`, `ScriptSetting` |
| **Direction** | `ToTarget` (every frame), `ToSource` (the property is read back into the value every frame), `Once` |
| **Converters** (chained) | `Round`, `MapRange`, `Smooth`, `Add`, `Multiply`, `Toggle`, `Clamp`, `ToText`, `ToNumber`, `Pad`, `Trim`, `Template` (`{0}`), `ListLength`, or a converter script |

Text made by converters is cached, so a value that does not change allocates nothing.

**Lists.** `values.GetList("members")` returns a `DataList`:

- `Add()` and `Insert(i)` return the new item's `DataInstance`.
- `RemoveAt`, `Move`, `Resize` and `Clear` change the list.
- `Count` and `this[i]` read it.

---

## 17. Nested parts and lists

A `NestedSkeletonAttachment` shows another skeleton inside a slot. Its settings:

- `Skeleton`: a key into `data.Nested`
- `Animation` and `Skin`
- `Machine`: when given, the part makes its own state machine
- `Model`: the part's own data (the first model if none is named)
- `StepX`, `StepY`: the spacing between copies when a list repeats the part

What this gives you:

- **Reaching the part:** `slot.Part` or `instance.PartOf(slot)` returns a `NestedPart`, which has `Skeleton`,
  `Machine` and `Values`.
- **Parent → part:** bindings set or read the part's values with `NestedValue`.
- **Pointer input** reaches nested machines.
- **Part → parent:** the part's events come up named `"slot/event"`.
- **Timelines:** `NestedTimeline` keys play, stop or seek the part's animations.

**Repeating a part per list item.** A `ListRepeat` binding makes one copy of the slot's part for each item of a list.

- Each copy's values are matched by name to the item's values.
- A part value named `index` gets the item's index.
- This is how a team screen shows one card per member.

```csharp
data.Nested["card"] = RigBinary.Read(cardRigb, cardPages);
// ... make the instance, machine and DataInstance as in §16
var members = values.GetList("members");
var m = members.Add();
m.SetText("name", "Ada");
m.SetText("face", "face_3");          // an Image value: the attachment to show
m.SetNumber("stars", 4);
// events: "cards/2/picked" when the third card is tapped
```

**Virtual lists.** Inside a scrolling layout box, only the rows in sight have parts, plus one row on each side.

- `instance.RepeatWindow(slot, total)` reports the window.
- `SetRepeatWindow` and `SetRepeatCount` drive it by hand.
- Parts that scroll out are kept and reused, so scrolling a 1,000-row list makes and drops nothing.

---

## 18. Vector shapes

A `ShapeAttachment` draws resolution-independent shapes on a bone.

**Shape kinds** (`ShapeKind`):

- `Path`: any number of `ShapeContour`s, each a list of knots (in-handle, point, out-handle)
- `Rectangle`, with `CornerRadius`
- `Ellipse`
- `Polygon` and `Star`, with `Sides` and `InnerRadius`
- `Triangle`

**Fills** (`ShapeFill`):

- A `Paint` (`Solid`, `Linear` or `Radial`, with `Stops` and `Opacity`)
- A `FillRule`: `NonZero` or `EvenOdd`
- `Feather`: a soft edge, for glows and shadows
- `Blur`: a Gaussian sigma

**Strokes** (`ShapeStroke`):

- `Width`, `Cap`, `Join`, `Align` (`Center`, `Inside` or `Outside`), `MiterLimit`
- Trim: `TrimStart`, `TrimEnd`, `TrimOffset`, as fractions of the outline length
- `Dashes` and `DashOffset`

A shape can have several fills and several strokes.

**Bones on paths.** Contours can be weighted to bones, the same way as a mesh: a tentacle bent by a bone chain.

**Building one in code:**

```csharp
var flame = new ShapeAttachment("flame") { Kind = ShapeKind.Ellipse, Width = 18, Height = 26, X = 55 };
flame.Fills.Add(new ShapeFill { Paint = Paint.Solid(new Rgba(1f, 0.75f, 0.3f, 1f)), Feather = 4 });
flame.Strokes.Add(new ShapeStroke { Paint = Paint.Solid(Rgba.Black), Width = 2, Dashes = new[] { 6f, 4f } });
flame.Changed();          // after changing settings: triangles are made again on the next draw
```

`Paths` has helpers for contours: `Rectangle`, `Ellipse`, `Polygon`, `Regular` (a star when inner < 1) and `Reverse`.

**Keyable settings.** `ShapeTimeline` (`ShapeProperty`) keys these properties. Their names in the file are like
`"size"`, `"fill0.color"` and `"stroke1.trim"`.

- Whole shape: `Position`, `Rotation`, `Size`, `CornerRadius`, `InnerRadius`, `Opacity`
- Per fill: `FillColor`, `FillFeather`, `FillBlur`
- Per stroke: `StrokeColor`, `StrokeWidth`, `StrokeTrim`, `StrokeDashOffset`

A colour key on a gradient tints it.

**Morphing.** `ShapePathTimeline` keys offsets for every knot: a blob that turns into a star.

Keys change only the slot's own live copy (`slot.LiveFor(shape)`). The shared data stays as loaded.

**How shapes are drawn:**

- **Tessellation:** shapes are turned into triangles on the CPU with a thin soft fringe for smooth edges. No stencil
  is used.
- **Detail:** follows the on-screen size. A mesh is cached per pixel density, up to 8, and reused within about 1.45×.
- **Radial gradients:** worked out per pixel from a shared 256×64 gradient-ramp texture.
- **Animated shapes:** when only colours change, the cached triangles are recoloured. Otherwise they are rebuilt in
  place without allocating.
- **Static blocks:** unchanged, untinted, unclipped shapes on the same bone are merged once into a `StaticBlock`. It is
  kept in a GPU buffer and drawn with the bone's transform, so a moving prop costs no vertex work.
  `SkeletonRenderer.KeepShapesOnGpu` turns this on (the default).

**Path booleans** (`PathBoolean.Apply`) combine two outlines with `Union`, `Subtract`, `Intersect` or `Exclude`,
through Clipper2. The result is refitted to cubic curves and keeps its sharp corners. This is an editing tool, not
something to run every frame. `PathBoolean.Area` measures the result.

---

## 19. SVG import

```csharp
Svg.Result r = Svg.Read(svgText, name: "owl");
SkeletonData owl = r.Data;            // one root bone, a "default" skin, one slot per drawn element in document order
foreach (var skipped in r.Skipped) Log.Warn(skipped);   // what could not be brought across (each kind reported once)
foreach (var pic in r.Images) { /* decode pic.Bytes or pic.File, pack into a page, set pic.Attachment.Region */ }
```

The drawing is centred on the root with y pointing up. `Svg.PathData(d)` parses a single `d` attribute into contours.

| Supported | Not supported |
| --- | --- |
| `path` (all commands, including arcs), `rect` (rounded), `circle`, `ellipse`, `line`, `polyline`, `polygon` | `text`, masks, patterns, markers |
| `g`, `svg`, `a`, `symbol`, `use` (up to 16 deep), `switch` | Filters other than a single `feGaussianBlur` |
| Transforms: translate, scale, rotate (with a centre), skewX, skewY, matrix | Clip paths beyond their first shape; `objectBoundingBox` clip units |
| Presentation attributes, `<style>` sheets (simple tag / `.class` / `#id` selectors, by specificity), inline `style` | Complex selectors (descendant, `>`, `+`, `~`, pseudo-classes, attributes) |
| fill, stroke, rules, caps, joins, widths, miter limit, opacities, dashes, `display:none`, `visibility="hidden"` | Images on the web (`://`) |
| Linear and radial gradients (href inheritance, units, `gradientTransform`) | The radial focal point |
| `feGaussianBlur` → fill blur; `clip-path` → a clip slot | Elements in other namespaces (silently ignored) |
| `<image>` with a `data:` address or a relative file → an image attachment | — |

**Anim2D never decodes images.** The caller decodes each `Svg.Picture` and packs it into a texture page; the editor
does this on import.

---

## 20. Text

`TextAttachment` draws styled, wrapped, bidirectional text in a box.

### Fonts

- **The reader:** `Font.Load(ttfBytes, name)` is a C# TrueType reader with no native library. It reads:
  - character maps 4 and 12
  - metrics
  - GPOS and `kern` kerning
  - simple and composite glyphs
  - **variable fonts**: `fvar`, `gvar` and `avar` (`font.Axes`; `font.Instance(axes)` caches instances)
- **CFF / `.otf` outlines are not read.**
- **Registering:** `Fonts.Register(name, font)`. Rig styles name fonts; the rig's own fonts come first, then
  registered fonts, then the built-ins.
- **Built-in fonts** (embedded, nothing to load):

  | Name | File | Covers |
  | --- | --- | --- |
  | `default` | Roboto Regular | Latin, Greek, Cyrillic |
  | `hebrew` | Noto Sans Hebrew | Hebrew |
  | `arabic` | Noto Sans Arabic | Arabic |

- **Fallback order:** the style's font, then its `Fallbacks`, then any font that has the letter, then `default` →
  `hebrew` → `arabic`.
- **Subsetting:** `FontSubset.Make(font, FontSubset.CharactersFor(texts))` makes a smaller font with only the letters
  used.

### Layout and shaping

- **Bidi:** Hebrew and Arabic mixed with English and numbers follow UAX #9 per line, with mirrored brackets
  (BidiSharp).
- **Arabic:** letters join through their presentation forms (Sokol.GUI's `ArabicShaper`). There is no GSUB.
- **Plain text** takes a fast route that allocates nothing.

`TextAttachment` settings:

| Setting | Values |
| --- | --- |
| Content | `Text`, `Styles` (`TextStyle`: `Font`, `Fallbacks`, `Size`, `Color`, `LetterSpacing`, variable `Axes`), `Runs` (style ranges in UTF-16 positions) |
| Box | `X`, `Y`, `Rotation`, `Width`, `Height`, `FitLayout` |
| `Sizing` | `Fixed`, `AutoWidth`, `AutoHeight` |
| `Overflow` | `Visible`, `Clip`, `Ellipsis` ("…"), `Fit` (shrink to fit a fixed box) |
| Alignment | `Align` (`Start`, `Center`, `End`: Start and End follow the paragraph direction), `VAlign`, `Wrap`, `LineHeight`, `ParagraphSpacing`, `Direction` (`Auto`, `LeftToRight`, `RightToLeft`) |
| On a path | `Path`, `PathStart`: the first line follows the path and each letter turns with it |
| `Render` | `Auto`, `Atlas`, `Outline` |
| `Modifiers` | Per letter / word / line, with a range and falloff, offset X / Y, rotation, scale, opacity and tint. All keyable: sweep `Offset` for a wave. |

**How it is drawn.** Letters come from one shared signed-distance-field glyph atlas (`GlyphAtlas`, 1024 wide, grows
taller). With `Render = Auto`, letters bigger than `DrawList.OutlineTextAbove` pixels per em are drawn as vector
outlines instead.

### Setting text from code

```csharp
hero.FindSlot("counter")?.SetText($"Score {score}");   // only this slot's copy changes
values.SetText("label", "Hello");                       // or through a data binding
```

The layout is rebuilt only when the text, the attachment or the atlas changes.

`TextTimeline` keys `opacity` and every modifier value. The file names are like `"modifier0.offset"` and
`"modifier1.tint"`.

---

## 21. Layout and scrolling

A `LayoutData` turns a bone into a box. The box's top-left is at the bone's origin, and y runs down inside the box.
Children are bones with their own layout data.

**As an item in its parent:**

- `WidthMode`, `HeightMode`: `Fixed`, `Hug` or `Fill`
- `Width`, `Height`; `MinWidth`, `MaxWidth`, `MinHeight`, `MaxHeight`
- `Aspect`, `Grow`, `Margin`
- Pinning to the parent's edges: `Pinned`, `PinLeft`, `PinTop`, `PinRight`, `PinBottom`

**As a container:**

- `Direction`: `Row`, `Column`, `Grid` (with `Columns`) or `Stack`
- `Wrap`, `GapX`, `GapY`, `Padding`
- `AlignItems` (`Start`, `Center`, `End`, `Stretch`)
- `Justify` (`Start`, `Center`, `End`, `SpaceBetween`, `SpaceAround`, `SpaceEvenly`)
- `RightToLeft`, `Clip`

**Scrolling:**

- `Scroll` (`Vertical` or `Horizontal`), with fling and spring-back
- `Snap`
- `Endless`: a carousel that goes round
- `ScrollBar`: a thin bar that fades out on its own, cut to the part of its box in sight

**Fitting content to a box.** Shapes and text with `FitLayout` follow their box. An image with a `Slice` is drawn as a
9-slice.

The game feeds the view size and the input:

```csharp
ui.LayoutWidth = screenW; ui.LayoutHeight = screenH;    // the root box size (defaults 360 × 640)
ui.UpdateWorldTransform();                              // lays out
bool scrolling = ui.Layout!.Pointer(x, y, StateMachineInstance.PointerPhase.Down, clock);   // Move / Up likewise
ui.Layout.Wheel(x, y, dyLines);                         // positive = down
ui.Layout.ScrollTo(bone, offset);
ref var s = ref ui.Layout.Scroll(boneIndex); s.Velocity += 1600;   // fling from code
ref var box = ref ui.Layout.Box(boneIndex);             // the laid-out box (X, Y, Width, Height, ContentWidth, ContentHeight)
```

- **While a drag scrolls**, `Layout.Pointer` returns `true`, so the game can keep the press from the buttons under it.
- **When there is no layout**, `instance.Layout` is null.
- **Each frame**, the layout steps in `Animate` and is laid out in `UpdateWorldTransform`.
- **Clipping and layering:** layout clips use the GPU scissor, cut to the game's own scissor
  ([§24](#24-rendering)).

---

## 22. Scripting

Scripts are **C# classes compiled into the game**. There is no interpreter and no reflection in a built game.

- A rig names a class and the settings it is used with.
- The game registers the class under that name.
- An unregistered class still loads: that script does nothing, and `Scripts.Warned` reports it once.

```csharp
public sealed class Charged : ConditionScript
{
    public override void Declare(List<ScriptSetting> s) => s.Add(ScriptSetting.NumberOf("threshold", 1, 0, 10));
    public override bool Test(StateMachineInstance m) => m.GetNumber("energy") >= Number(0);
}

Scripts.Register("Showcase.Charged", () => new Charged());    // once, at start-up
Scripts.Warned += msg => Log.Warn(msg);
```

### The seven hooks

| Kind | Base class | Override |
| --- | --- | --- |
| Node | `NodeScript` | `Start()`; `Advance(float delta)` (after animation, before world transforms); `Draw(ScriptCanvas canvas)` (in bone space); `Pointer(x, y, phase)` (return `true` to take the pointer). It has `Slot` and `Bone`. |
| Layout | `LayoutScript` | `Arrange(LayoutPlacer placer)`: `Measure(child, w, h)` and `Place(child, x, y, w, h)` |
| Converter | `ConverterScript` | `Convert(float)`, `ConvertBack(float)` |
| Path effect | `PathEffectScript` | `Apply(knots, closed, PathWriter output)`. Set `Animated` to run it every frame. |
| Condition | `ConditionScript` | `Test(StateMachineInstance)` |
| Action | `ActionScript` | `Run(StateMachineInstance)` |
| Curve | `CurveScript` | `Ease(float u)`: one shared copy, used by keys whose curve is `"script:<use>"` |

### Settings

`Declare` lists the script's settings with these factories:

- `ScriptSetting.NumberOf(name, value, min, max)`
- `ToggleOf`, `ColorOf`, `TextOf`

The rig stores the values for each use. A script reads them with `Number(i | name)`, `Toggle`, `Color` and `Text`, and
writes them with `SetNumber`, `SetColor` and `SetText`. Number, toggle and colour settings can be keyed
(`ScriptSettingTimeline`, including additive keys) or bound (`ScriptSetting` binding target).

```csharp
if (hero.FindScript("sparks") is { } sp) sp.SetNumber(sp.SettingIndex("speed"), sp.Number("speed") + 1);
```

### `ScriptCanvas`

Node scripts draw into the skeleton's own draw list, in bone space with y up, allocating nothing while they draw the
same things each frame.

| Group | Calls |
| --- | --- |
| Paths | `BeginPath`, `MoveTo`, `LineTo`, `CubicTo`, `Close`, `Rect` (with a radius), `Ellipse`, `Circle` |
| Painting | `Fill(Rgba \| Paint)`, `Stroke(...)` with cap and join |
| Images and meshes | `Image(region, ...)`, `Mesh(page, positions, uvs, indices, color)` |
| Text | `MeasureText` |

### Tests and registration in different builds

- **Script tests:** `[Anim2DTest] static void Name(ScriptTest t)` methods, or `Scripts.RegisterTest`. Run them with
  `Scripts.RunTests()`.
- **Plain Sokol.NET games:** call `Scripts.Register` yourself at start-up.
- **Framework games built ahead of time** (phones, web, published desktop): `SokolApplicationBuilder` generates the
  `Scripts.Register` calls for every `Anim2D.Script` subclass. The class name is its full C# name, with nested classes
  joined by `.`.
- **The editor and JIT runs:** `Anim2DScriptsReflection.Register(assembly)` in the Framework scans an assembly instead.
  This is never compiled into phone builds.

---

## 23. Effects, glow, lights and blend modes

### Built-in effects: beam, lightning, trail

`EffectAttachment(name, EffectKind)` draws soft-edged triangles on the gradient page's white row, with nothing
allocated per frame. Each kind has its own settings, reached with `Get` / `Set(name, value)` (values are clamped to
their range) and `GetColor` / `SetColor`.

| Kind | Settings (defaults) |
| --- | --- |
| `Beam` | length 400, width 24, core 0.3, coreColor, glowColor, flicker 0.15, flickerSpeed 18, wave 0, waveLength 140, waveSpeed 6, taper 1, segments 24, progress 1 |
| `Lightning` | length 400, width 3, glowWidth 16, color, glowColor, segments 14, jag 22, branches 2, branchLength 0.35, strikes 14 per second, progress 1 |
| `Trail` | time 0.4 s, widthStart 18, widthEnd 0, colorStart, colorEnd, spacing 4 |

`Target` names a bone for a beam or lightning to reach, instead of using its length.

**Blending.** The slot's blend mode applies: `Additive` gives light. `Multiply` and `Screen` are mapped too; every
other mode is drawn as normal.

```csharp
var beam = new EffectAttachment("beam", EffectKind.Beam) { X = 50 };
beam.Set("length", 260); beam.Set("width", 26); beam.Set("wave", 6);
var slot = new SlotData(data.Slots.Count, "beam", data.FindBone("hand")!) { AttachmentName = beam.Name, Blend = SlotBlend.Additive, Glow = 0.9f, GlowRadius = 22 };
data.Slots.Add(slot);
foreach (var skin in data.Skins) skin.Set(slot.Index, beam.Name, beam);
```

### Particle effects (Effekseer)

`ParticleEffectAttachment` puts an effect file on a bone. Its settings:

- `Effect`: an `.efkefc` path
- `X`, `Y`, `Rotation`
- `Scale`: world units per effect unit
- `Speed`, `Loop`, `Color`, `ZForward`

The effect is drawn in its slot's place in the draw order: a laser in front of the body, a burst behind it.

**The hand-off.** The runtime starts, places and stops effects through `ParticleEffects.Host` (`IParticleEffectHost`),
and draws them through `SkeletonRenderer.ParticleDrawer` (`IParticleEffectDrawer`). The Effekseer bridge implements
both:

```csharp
EffekseerSystem.Init(/* ... */);
Sokol.Effects.EffekseerAnim2D.Install();     // sets the host and the drawer
// each frame: EffekseerSystem.Update(dt);
// shutdown:   EffekseerAnim2D.Uninstall(); EffekseerSystem.Shutdown();
```

To stop every effect of a skeleton at once: `instance.StopParticleEffects(immediately: true)`.

### Glow

`SlotData.Glow` (0 = none, 1 = as bright as the slot) and `GlowRadius` (screen pixels) make a bloom round a slot.

- **How:** the glowing slots are drawn into one half-size target, blurred in two passes, and added once.
- **Needs** `renderer.Prepare()` ([§24](#24-rendering)). Without it, the slot draws without its glow.

### 2D lights

`LightData(name, bone)` makes a light that moves with its bone. Its settings:

- `Kind`: `Point` or `Spot`
- `Color`, `Intensity`, `Radius`, `Falloff`, `Height`
- `X`, `Y`, `Rotation`
- For spots: `Cone` (the half angle) and `Softness`

Lights live in `data.Lights`, and `data.Ambient` sets the base light. Lighting is per pixel and touches only slots
marked `Lit`. Up to **8 lights** per batch light the lit slots of **every** skeleton in that batch, so a torch carried
by the hero lights the wall rig too.

```csharp
foreach (var s in data.Slots) s.Lit = true;
var torch = new LightData("torch", data.FindBone("hand")!) { X = 55, Color = new Rgba(1f, 0.62f, 0.3f, 1f), Intensity = 1.8f, Radius = 420, Height = 70 };
data.Lights.Add(torch);
data.Ambient = new Rgba(0.12f, 0.12f, 0.18f, 1f);
```

### Blend modes

`SlotBlend` has 17 modes:

| Modes | How they are drawn |
| --- | --- |
| `Normal`, `Additive`, `Multiply`, `Screen` | Fixed blend states, at no extra cost. Additive shares the normal state through the dark-colour alpha trick. |
| `Overlay`, `Darken`, `Lighten`, `ColorDodge`, `ColorBurn`, `HardLight`, `SoftLight`, `Difference`, `Exclusion`, `Hue`, `Saturation`, `Color`, `Luminosity` | **Through layers** (the W3C compositing formulas). They need `Prepare()`. Each costs passes of its own: slots whose boxes do not overlap share a round of three passes. |

The layered modes combine with what the **batch** drew under them, not with the game's own picture.

---

## 24. Rendering

### 24.1 `SkeletonRenderer`

```csharp
var renderer = new SkeletonRenderer();                         // pipelines for the swap chain
var offscreen = new SkeletonRenderer(new PassFormat { Color = SG.sg_pixel_format.SG_PIXELFORMAT_RGBA8, Depth = SG.sg_pixel_format.SG_PIXELFORMAT_DEPTH, Samples = 1 });
```

Make the renderer after `sg_setup`, and `Dispose()` it before `sg_shutdown`. Use it only on the thread that owns the
Sokol context.

| Member | Use |
| --- | --- |
| `Begin(viewProjection)`, `Begin(viewProjection, viewportW, viewportH)` | Starts a batch. Pass the viewport's pixel size when it is not the window, because shape and text detail follow it. |
| `Draw(instance)` | Adds a skeleton. Its world transforms must be up to date. |
| `Batch` | The batch's `DrawList`: add your own triangles (`Batch.AddTriangles(...)`) or a whole `SkeletonBatch` |
| `Prepare()` | Needed only for layered blend modes and glow. Call it after the `Draw` calls and **outside any pass**. |
| `End()` | Uploads and draws into the open pass |
| `DepthTest` | Test against the pass's depth (less-or-equal). Depth is never written. |
| `ScissorX/Y/W/H`, `ViewportX/Y` | The game's own scissor and viewport, so layout clips are cut to them |
| `KeepShapesOnGpu` | Static vector shapes in GPU buffers (default on) |
| `LastDrawCalls`, `LayerRounds`, `GlowPasses` | Statistics |
| `FreeStaticBlocks()` | Frees every cached static block (blocks are freed anyway after 180 frames unused) |

Calling `Begin` twice, or `Draw` / `End` outside a batch, throws `InvalidOperationException`.

### 24.2 The frame order with layers or glow

```csharp
// outside the pass
renderer.Begin(viewProj, w, h);
renderer.Draw(hero);
renderer.Prepare();                 // renders layers / glow into the renderer's own targets

sg_begin_pass(/* the game's pass */);
// ... the game's own drawing ...
renderer.End();                     // draws the batch and composites layers / glow
sg_end_pass();
```

Without layered slots or glow, `Begin` / `Draw` / `End` may all happen inside the pass.

### 24.3 Pipeline facts

- **Alpha:** textures are premultiplied. Normal blending is `ONE, ONE_MINUS_SRC_ALPHA`.
- **One shader** for images, meshes, shapes, text and effects. It does two-colour tint, SDF text, gradient ramps and
  lights.
- **No back-face culling, 16-bit indices.** Buffers start at 16,384 vertices and 24,576 indices and grow as needed.
  If one frame overflows them, that batch is skipped and the buffers grow before the next `Begin`.
- **Clipping** (clip attachments) is done on the CPU, so there is no stencil. Layout clips use the scissor rectangle.
- **View culling:** `Begin` works out the visible world rectangle, including for perspective views. Attachments
  outside it are skipped (`Batch.Culled` counts them), and static blocks are culled whole.

### 24.4 Interleaving with other drawing

To draw the game's own geometry between skeletons, end the batch, draw, and begin again:

```csharp
renderer.Begin(vp); renderer.Draw(back); renderer.End();
DrawMyProps(vp);
renderer.Begin(vp); renderer.Draw(front); renderer.End();
```

### 24.5 Pixel art

Set `"filter": "nearest"` on a page in the pages file to sample it with the nearest-pixel sampler.

### 24.6 Drawing the draw list yourself

A game with its own renderer can skip `SkeletonRenderer`:

```csharp
var list = new DrawList();
list.Clear();
list.Add(hero);                                     // after UpdateWorldTransform
ReadOnlySpan<DrawVertex> v = list.Vertices;         // X, Y, U, V, Light (RGBA, R in the low byte), Dark (RGB + blend flag)
ReadOnlySpan<ushort> ix = list.Indices;
foreach (ref readonly var run in list.RunSpan)
{
    // run.Page?.RendererHandle (null = untextured), run.Blend (Normal / Multiply / Screen)
    // draw run.IndexCount indices from run.IndexStart, base vertex run.VertexStart
    // run.Block (a static vector block + its transform), run.Effect (a particle effect),
    // run.Layer (a layered blend mode), run.Scissor / ScissorX0..Y1, run.Glow, run.Lit need extra handling
}
```

Things your renderer must match:

- Textures are expected premultiplied.
- `Dark`'s alpha byte is 255 for normal blending and 0 for additive.
- Set `list.SetProjection(...)` and `SetView(...)` for culling and detail.
- Leave `StaticShapes` off unless you handle `Block` runs.

---

## 25. Skeletons in a 3D scene

`Anim2D.Render.Placement` builds a model matrix that puts a skeleton's plane in a 3D world. Pass `model * view *
projection` to `Begin`.

| Call | Use |
| --- | --- |
| `Placement.Standing(feet, unitsPerSkeletonUnit, view, worldUp?)` | Upright, turned about world up to face the eye: characters standing in a 3D level |
| `Placement.Facing(at, unitsPerSkeletonUnit, view)` | A square-on billboard |
| `Placement.OnPlane(origin, right, up, unitsPerSkeletonUnit)` | Fixed on a plane: a sign on a wall, a picture on the floor |
| `Placement.Eye(view)` | The camera position |

```csharp
var inWorld = new SkeletonRenderer(PassFormat.Swapchain()) { DepthTest = true };
// draw the 3D world first (writing depth), then the characters far to near:
var model = Placement.Standing(feetPosition, 1f / 200f, view);
hero.UpdateWorldTransform();
inWorld.Begin(model * viewProj, viewportW, viewportH);
inWorld.Draw(hero);
inWorld.End();
// a mirrored one: Matrix4x4.CreateScale(-1, 1, 1) * model
```

- **Perspective** is detected from the matrix. Shape and text detail then follow each part's distance, and culling
  uses the screen corners' rays on the skeleton's plane.
- **Depth:** skeletons are tested against the scene's depth but never write it, so draw them far to near.
- **2D overlay:** draw it on top with a second renderer and an orthographic matrix.

---

## 26. Many characters: SkeletonBatch and culling

```csharp
using var batch = new SkeletonBatch();            // threads = cores (at most 8 including the caller); 0 workers in a browser
batch.Update(characters, dt);                     // Animate + UpdateWorldTransform for every character, on all cores;
                                                  // track events / listeners are then delivered on this thread, in list order

renderer.Begin(viewProj);
batch.Draw(characters, renderer.Batch, updateWorld: false);   // draw lists built in parallel, appended in order
renderer.End();
```

**How the work is split:**

- `Update` hands out chunks of 4 characters to whichever thread is free.
- `Draw` gives each thread an even, contiguous share and its own `DrawList`, then appends the lists in order, so the
  draw order is kept.

**Workers:** they are made once, so nothing is allocated per frame on any thread. In a browser, or on a one-core
device, the calling thread does all the work. This is a run-time check (`OperatingSystem.IsBrowser()`), not an `#if`.

**Not for machine-driven characters:** characters run by a `StateMachineInstance` are updated by their machine, not
by the batch.

**Culling.** Characters off screen still cost an update. Skip them with the box they covered when last drawn:

```csharp
var b = s.DrawnBounds;                            // (minX, minY, maxX, maxY) in world units
bool visible = b.Z >= viewLeft && b.X <= viewRight && b.W >= viewBottom && b.Y <= viewTop;
```

---

## 27. The Framework adapter

Framework games (ECS and the editor) use the same runtime through a component and a system.

| Piece | File | What it does |
| --- | --- | --- |
| `Skeleton2DRenderer` component | `src/Framework/ECS/ComponentsSkeleton2D.cs` | `Skeleton` (asset key, e.g. `Skeletons/pip.rigb`), `Animation` (played on track 0), `Skin`, `Loop`, `Speed`, `Color`, `Layer`, `Order`, `Visible`, `PixelsPerUnit` (default 100), `Billboard` (`Off`, `Full`, `Y`). At run time, `Instance` is the `SkeletonInstance`. |
| `Skeleton2DSystem` | `src/Framework/Scene/Skeleton2DSystem.cs` | Makes instances when their files are loaded, applies skin and animation changes, feeds entity movement to physics (`PhysicsMove`), and updates them while the game plays. A script that teleports an entity should call `Instance.ResetPhysics()`. |
| Sprite sort hook | `src/Framework/Renderer/Server/Sprites2D/SpriteRenderSystem.cs` | Each skeleton is sorted among sprites and tile layers by `Layer` / `Order`, and drawn with depth test |
| `SkeletonLibrary` | `src/Framework/Assets/SkeletonLibrary.cs` | Loads `x.rigb`, `x.pages.json` and the page images by asset key, asynchronously in a built game. It resolves nested skeletons (`hero` → `hero.rigb` in the same folder). `Find(key, out data)` answers `Missing`, `Loading` or `Ready`. |

`GameApplication` also wires two things at start-up: `Scripts.Warned` to the Framework logger, and the Effekseer bridge
(`EffekseerAnim2D.Install()`).

**Glow and layered blend modes in Framework games.** These need passes of their own before the view's pass opens.
Each frame, `GameApplication` calls `RenderingServer.PrepareView(viewProj, width, height, offscreen, viewIndex)` before
it opens the scene's pass. That call:

1. Finds the skeletons whose rigs (or nested parts) have glow or a slot past `Screen`.
2. Gives each one a renderer from a pool kept per view, so each keeps its canvas at its view's size.
3. Begins, draws and prepares each of those renderers.

The view's sprite pass then ends each one in its sorted place among the sprites. Skeletons without glow or layers are
drawn as before.

**A host that draws its own views** (like the editor's Scene and Game views) calls `PrepareView` for each view before
that view's pass. Without the call, those skeletons draw with normal blending and no glow.

> The layered picture is composited over the view without a depth test, so a mesh in front of a layered skeleton does
> not hide it. Glow is added the same way. Skeletons without layers are depth-tested as usual.

---

## 28. Performance rules

The runtime is built for low-tier phones. Frame time is measured on the device for every feature.

- **Zero allocation per frame:**
  - Instances own their arrays and draw lists are reused.
  - Track entries are pooled (up to 32 per player).
  - Glyph and gradient atlases are shared.
  - Changing animations, scrolling virtual lists and animating shapes allocate nothing.
  - `tests/Anim2D.Tests/AllocationTests.cs` plays and draws every showcase character for 600 frames and asserts 0 bytes
    allocated. `BatchTests` asserts the same on every thread.
- **Your own code:**
  - Don't format strings every frame; refresh status text a few times a second.
  - Don't hand `List.Sort` a new lambda each call: cache a `Comparer`.
  - Warm up: play each animation and state once at load, so the first switch in play makes nothing.
- **Culling:**
  - Attachments off screen are skipped automatically.
  - Skip updating characters that are off screen ([§26](#26-many-characters-skeletonbatch-and-culling)).
- **Shapes:**
  - Keep `KeepShapesOnGpu` on.
  - Prefer static (unkeyed) props: they cost no vertex work.
  - Shape and text detail follow the on-screen size, so a far or small shape is cheaper.
- **Costly features, in rough order:**
  1. Layered blend modes (passes per round).
  2. Glow (two blur passes).
  3. Path constraints.
  4. Blurred or feathered fills.
  5. Animated outlines.
  6. Lights (per pixel, only on lit slots).
- **Measuring:** `instance.Cost()` reports a rig's weight. `renderer.LastDrawCalls`, `Batch.Culled` and
  `Batch.StaticVertices` show what a frame drew. The showcase's environment switch `ANIM2D_FPS=<seconds>` logs the
  frame interval and CPU time (average, 95th percentile, worst).

---

## 29. Platform notes

| Platform | Notes |
| --- | --- |
| **All** | One committed shader file covers `glsl430`, `hlsl5`, `metal_macos`, `metal_ios` and `glsl300es` |
| **WebAssembly** | No threads: `SkeletonBatch` runs serially. Load files with `SFilesystem.LoadFileAsync`. The Effekseer web library is the static build without threads. |
| **Android / GLES 3.0** | The 2D-light shader reads each light by a constant index, unrolled, because some Adreno GLES 3.0 drivers end the whole process when uniform arrays are indexed by a loop counter. Keep it that way when editing `skeleton.glsl`. Lights are computed in light radii so half floats don't overflow. |
| **Android DPI** | `sapp_dpi_scale()` can be wrong on Android. The showcase works out its own scale for its UI. Anim2D itself works in world units and is not affected. |
| **Render targets** | The layer-combine pass flips by `sg_query_features().origin_top_left` |
| **NativeAOT** | No reflection in the runtime. Script registration is generated for ahead-of-time builds ([§22](#22-scripting)). |

---

## 30. The showcase and the tests

### `examples/anim2d_showcase`

```bash
cd examples/anim2d_showcase
dotnet run --project anim2d_showcase.csproj                 # desktop
ANIM2D_SCENE=12 dotnet run --project anim2d_showcase.csproj # open a scene directly
# Android / iOS / web: tools/SokolApplicationBuilder, as for any example (docs/SOKOL_APPLICATION_BUILDER.md)
```

The showcase needs the Effekseer libraries. If they are missing, run
`git submodule update --init --recursive ext/effekseer`.

| # | Scene | Shows |
| --- | --- | --- |
| 1 | Skeleton basics | Bones, images, skin swaps, mixing on tracks, events, two-colour tint, blend modes |
| 2 | From a painting | A character imported from a layered image and animated in the editor |
| 3 | Meshes | A bending limb, a cape, linked meshes, an image sequence |
| 4 | Constraints | Feet planted by IK, aiming, a path follower, a clipped window, touchable hit shapes |
| 5 | Physics | Floppy ears and a scarf swinging with every hop, walk and gust of wind |
| 6 | State machine | Driven by data values only: speed blends idle and walk, a trigger, a layer that waves |
| 7 | Data and touch | A health bar and a menu bound to game values |
| 8 | Lists and parts | A team repeated from a list; each card is a nested part with its own machine and data |
| 9 | Vector | Gradients, glow, curved paths, dashes, a trimmed ring, shapes on turning bones |
| 10 | Crowd (stress) | Many characters and vector props; add more and watch the frame time |
| 11 | Drawings (SVG) | SVG drawings with blur, style sheets, 303 shapes, a clip path, an embedded photo |
| 12 | In a 3D world | Characters in a 3D scene: hidden behind boxes, facing the camera, a sign on a wall, a 2D overlay |
| 13 | Living shapes | Tentacles bent by bone chains, breathing, a blob that turns into a star, marching dashes |
| 14 | Blend modes | The thirteen layered modes over a sunset |
| 15 | Text | Hebrew and Arabic mixed with English, a wave through a title, text round a wheel, shrink-to-fit, ellipsis |
| 16 | Layout | One file on a phone and a tablet: a carousel, wrapping tags, a grid, a 1,000-row virtual list |
| 17 | Scripting | All seven script hooks |
| 18 | Effects | Effekseer effects on bones, in front of and behind the body |
| 19 | Beam, lightning, trail | The built-in effects on a walking hero |
| 20 | 2D lights | A torch swinging with the arm and a spot from the antenna, in a dark room |

Each scene is one file in `examples/anim2d_showcase/Source/Scenes/` and is the best reference for its feature.
`BasicsScene.cs` also defines the small `IShowcaseScene` interface the app uses.

### `tests/Anim2D.Tests`

```bash
dotnet test tests/Anim2D.Tests
```

The tests are headless. They compile `Core`, `Json`, `Import`, `Script` and `Render/Placement.cs`, but not the Sokol
renderer.

| Test file | What it covers |
| --- | --- |
| `CoreTests` | Bone transforms |
| `MeshTests` | Meshes |
| `ConstraintTests`, `PartATests` | Constraints |
| `PhysicsTests` | Same motion at 30 and 120 fps |
| `M5Tests` | Bone masks, groups, sliders, nesting |
| `StateMachineTests` | State machines |
| `ListenerTests` | Listeners |
| `DataBindingTests`, `DataM7Tests` | Data binding |
| `VectorTests`, `ShapeTests`, `ShapeKeyTests`, `StaticBlockTests`, `PathBooleanTests` | Vector shapes |
| `SvgTests` | SVG import |
| `TextTests` | Text |
| `LayoutTests` | Layout |
| `ScriptTests` | Scripting |
| `EffectTests`, `ParticleTests`, `LightTests`, `BlendLayerTests` | Effects, lights and blend layers |
| `Mixed3DTests` | 3D placement |
| `BatchTests` | `SkeletonBatch` |
| `AllocationTests` | Zero allocation per frame |
| `BinaryAssetsTests` | Every exported showcase asset loads and plays |

---

## 31. Third-party code and licences

A game that ships Anim2D credits these on its licences screen:

| Component | Licence | Where |
| --- | --- | --- |
| Clipper2 2.0.0 (Angus Johnson), vendored unchanged | Boost Software License 1.0 | `src/Anim2D/Core/ThirdParty/Clipper2/` |
| Roboto Regular | Apache 2.0 | `src/Anim2D/Fonts/` |
| Noto Sans Hebrew, Noto Sans Arabic | SIL Open Font License 1.1 | `src/Anim2D/Fonts/` |
| BidiSharp, ArabicShaper (from Sokol.GUI's folder) | See `src/GUI` | `src/GUI/BidiSharp`, `src/GUI/Core/Rendering/ArabicShaper.cs` |
| Effekseer (only if particle effects are used) | MIT | `ext/effekseer` |

Anim2D reads only its own formats. It does not read Spine files, and it does not use Spine or Live2D runtime code.

---

## 32. Enum reference

| Enum | Values |
| --- | --- |
| `SlotBlend` | Normal, Additive, Multiply, Screen, Overlay, Darken, Lighten, ColorDodge, ColorBurn, HardLight, SoftLight, Difference, Exclusion, Hue, Saturation, Color, Luminosity |
| `BlendState` (draw runs) | Normal, Multiply, Screen |
| `CurveType` | Linear, Stepped, Bezier, EaseIn, EaseOut, EaseInOut, ElasticIn, ElasticOut, ElasticInOut, Script |
| `MixMode` | Replace, Add |
| `MixEase` | Linear, Smooth, EaseIn, EaseOut |
| `SequenceMode` | Hold, Once, Loop, PingPong, OnceReverse, LoopReverse, PingPongReverse |
| `PhysicsMode` | Run, Hold, Reset, Skip |
| `PhysicsAffects` (flags) | None, X, Y, Rotate, ScaleX, ShearX |
| `PathPositionMode` / `PathSpacingMode` / `PathRotateMode` | Fixed, Percent / Length, Fixed, Percent / Tangent, Chain, ChainScale |
| `DistanceMode` | Closer, Further, Exact |
| `HitShapeKind` | Polygon, Rectangle, Ellipse |
| `StateKind` | Entry, Exit, Any, Animation, Blend1D, Blend2D, BlendDirect |
| `ValueKind` | Number, Boolean, Trigger |
| `ConditionOp` | Equal, NotEqual, Less, LessOrEqual, Greater, GreaterOrEqual, IsTrue, IsFalse, Triggered, Script |
| `ActionKind` | SetNumber, SetBoolean, FireTrigger, Event, MoveBoneToPointer, Script |
| `ListenerKind` | Enter, Exit, Move, Down, Up, Click, DragStart, Drag, DragEnd, KeyDown, KeyUp, ButtonDown, ButtonUp |
| `PointerPhase` / `PointerResult` / `PointerButton` | Move, Down, Up, Cancel / Miss, Hit, Blocked / Any, Left, Right, Middle |
| `DataKind` | Number, Boolean, Text, Color, Trigger, Choice, Image, List |
| `BindingDirection` | ToTarget, ToSource, Once |
| `ScriptKind` | Node, Layout, Converter, PathEffect, Condition, Action, Curve |
| `ShapeKind` | Path, Rectangle, Ellipse, Polygon, Star, Triangle |
| `PaintKind` / `FillRule` | Solid, Linear, Radial / NonZero, EvenOdd |
| `StrokeCap` / `StrokeJoin` / `StrokeAlign` | Butt, Round, Square / Miter, Round, Bevel / Center, Inside, Outside |
| `PathOp` | Union, Subtract, Intersect, Exclude |
| `TextOverflow` / `TextSizing` / `TextRender` | Visible, Clip, Ellipsis, Fit / Fixed, AutoWidth, AutoHeight / Auto, Atlas, Outline |
| `LayoutDirection` / `LayoutSize` | Row, Column, Grid, Stack / Fixed, Hug, Fill |
| `LayoutJustify` | Start, Center, End, SpaceBetween, SpaceAround, SpaceEvenly |
| `EffectKind` / `LightKind` | Beam, Lightning, Trail / Point, Spot |

---

**See also:**

- [RENDER2D.md](RENDER2D.md): the GPU 2D renderer for sprites and particles, a separate component
- [SHADER_GUIDE.md](SHADER_GUIDE.md): sokol-shdc
- [SOKOL_APPLICATION_BUILDER.md](SOKOL_APPLICATION_BUILDER.md): building for phones and the web
