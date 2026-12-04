---
name: sokol-external-modules
description: >
  Add a new external native (C/C++) library to Sokol.NET as a git submodule under ext/ that points at the owner's fork
  on github.com/elix22 (branch sokol-dev): fork layout, per-platform build scripts (macOS, iOS, Android 16 KB, Linux,
  Windows, web), the CI that builds and commits libs/, generating the C# bindings in the fork with copies of Sokol.NET's
  bindgen (gen_<lib>.py overrides, WASM struct-return wrappers), the struct/export checks, and how an example consumes
  the libs and bindings. Use for "add library X / integrate X / new ext module / bind X to C#" and for updating such a
  fork from upstream. Reference implementation: ext/box3d (elix22/box3d, sokol-dev).
---

# External native modules (ext/<name>)

## The rule (owner, 2026-12-04)

Every native library under `ext/` is a **git submodule that points at a fork on github.com/elix22**:

- `main`/`master` in the fork **mirrors upstream**, untouched.
- Branch **`sokol-dev`** holds everything Sokol.NET needs: the CMake tweaks, build scripts, CI, bindgen, the generated C#
  bindings and the CI-built `libs/`.
- **Never copy upstream sources into Sokol.NET's own tree** (no `ext/<name>/vendor/`). Every deviation from upstream
  lives in the fork.
- C# bindings are **generated in the fork**. Libraries are **built by the fork's CI**, never committed from a local
  build.

Reference: `ext/box3d` (fork of erincatto/box3d). Read `ext/box3d/sokol/README.md` first. Copy its files rather than
inventing new ones.

## 0. Before starting: ask the owner

- **The owner creates the fork** on elix22 (or says yes to `gh repo fork`). Never create repos, branches or settings
  on their GitHub without that yes. Once the fork exists, pushing `sokol-dev` to it is part of the work.
- **Which upstream to fork.** Pick the repo whose code you build. When it nests another repo as a submodule with a
  **relative URL** (`url = ../Other.git`), fork both. The nested one then resolves to `elix22/Other` by itself.
  Example: `EffekseerForUnity` has `Dev/Effekseer → ../Effekseer.git`, so the owner forked `elix22/EffekseerForUnity`
  and `elix22/Effekseer`.
- **The licence** (MIT/BSD/zlib fine; check any separate runtime licence file, such as DirectX, and the licence of any
  sample assets before shipping them).

## 1. Fork layout (on `sokol-dev`)

```
<fork>/
  CMakeLists.txt / src/CMakeLists.txt      upstream's, touched minimally and GUARDED (see §2)
  scripts/common.sh                        shared CMake flags; <LIB>_DIR
  scripts/build-<lib>-{macos,ios,android,android-all,linux,web}.sh, build-<lib>-windows.ps1, build-all.sh
  scripts/generate-bindings.sh             runs sokol/bindgen/gen_<lib>.py
  sokol/README.md                          what this branch adds (copy box3d's table)
  sokol/bindgen/gen_csharp.py gen_ir.py gen_util.py   COPIES of Sokol.NET/bindgen (unchanged)
  sokol/bindgen/gen_<lib>.py               everything library-specific
  sokol/bindgen/c/<lib>.c                  just #includes the public headers (what clang parses)
  sokol/<lib>_csharp_internal_wrappers.h   GENERATED: web struct-return wrappers
  sokol/<lib>_csharp_extension.c           #includes the headers + the wrappers; compiled into the library
  sokol/checks/structcheck.py exportcheck.py (+ probe/ csprobe/ when determinism matters)
  bindings/csharp/<Lib>.cs                 GENERATED bindings (namespace Sokol, class <Lib>)
  libs/<platform>/...                      CI ONLY
  .github/workflows/build-libs.yml, generate-bindings.yml
```

Set it up:
```bash
git clone https://github.com/elix22/<repo>.git /tmp/<repo> && cd /tmp/<repo>   # or work in ext/<name> after step 5
git remote add upstream https://github.com/<owner>/<repo>.git
git checkout -b sokol-dev            # from the commit you build on (master, or the tag/commit a wrapper repo pins)
```

## 2. Upstream files: minimal, guarded edits

Each edit is a few lines with a `# Sokol.NET:` comment, and leaves upstream's default behaviour unchanged. This keeps
upstream merges easy. box3d's whole diff to upstream:

```cmake
# src/CMakeLists.txt: the web wrappers, only if the file exists
if(EXISTS "${CMAKE_CURRENT_SOURCE_DIR}/../sokol/<lib>_csharp_extension.c")
    target_sources(<lib> PRIVATE "${CMAKE_CURRENT_SOURCE_DIR}/../sokol/<lib>_csharp_extension.c")
endif()
# iOS: a framework, loaded as @rpath/<lib>.framework/<lib>
if(CMAKE_SYSTEM_NAME STREQUAL "iOS")
    set_target_properties(<lib> PROPERTIES FRAMEWORK TRUE FRAMEWORK_VERSION A
        MACOSX_FRAMEWORK_IDENTIFIER com.<lib>.<lib> XCODE_ATTRIBUTE_IPHONEOS_DEPLOYMENT_TARGET "15.0")
endif()
# install(... FRAMEWORK DESTINATION ${CMAKE_INSTALL_LIBDIR})   if upstream has install() rules
```

Upstream options that clash with .NET get an **option that defaults to upstream's value**. Example: emscripten
pthreads, since the .NET wasm module has no threads (`option(BOX3D_EMSCRIPTEN_PTHREADS ... ON)`, built with `OFF`).

When upstream has no usable CMake target, or the library needs glue (a C++ library, a plugin layer), put the build in
**`sokol/CMakeLists.txt`**. It globs upstream's sources by path and adds `sokol/*.cpp` glue, and upstream's files stay
untouched.

## 3. Per-platform builds (scripts/)

Every script: `set -e`, sources `common.sh`, takes `[arch] [Release|Debug]`, builds out-of-tree in `build-<plat>*/`
(gitignored), and copies one file to the fixed `libs/` path:

| Platform | Output | Must-haves |
|---|---|---|
| macOS | `libs/macos/{arm64,X64}/release/lib<lib>.dylib` | `-DCMAKE_OSX_ARCHITECTURES=<arch>`, deployment 11.0; then `install_name_tool -id @loader_path/lib<lib>.dylib` and `codesign --force --sign -` |
| iOS | `libs/ios/release/<lib>.framework` | `-G Xcode -DCMAKE_SYSTEM_NAME=iOS -DCMAKE_OSX_ARCHITECTURES=arm64 -DCMAKE_OSX_DEPLOYMENT_TARGET=15.0 -DCMAKE_XCODE_ATTRIBUTE_CODE_SIGNING_ALLOWED=NO`; set `MinimumOSVersion` 15.0 in the framework's Info.plist (PlistBuddy). Without it the App Store rejects the app |
| Android | `libs/android/{arm64-v8a,armeabi-v7a,x86_64}/release/lib<lib>.so` | NDK **27.2.12479018**, `-DANDROID_PLATFORM=android-26 -DANDROID_SUPPORT_FLEXIBLE_PAGE_SIZES=ON -DCMAKE_SHARED_LINKER_FLAGS="-Wl,-z,max-page-size=16384"`, `-DCMAKE_PLATFORM_NO_VERSIONED_SONAME=ON` (SONAME `lib<lib>.so`, no `.so.1`). ⛔ **every** Android lib 16 KB aligned (Play rejects otherwise) |
| Linux | `libs/linux/X64/release/lib<lib>.so` | ubuntu-22.04 runner (older glibc = runs on more distros) |
| Windows | `libs/windows/x64/release/<lib>.dll` | `-A x64`, MSVC (CI: `ilammy/msvc-dev-cmd@v1`); the symbols must really be exported (`__declspec(dllexport)` / upstream's export macro) |
| Web | `libs/emscripten/x86/release/<lib>.a` (static, **no `lib` prefix**) | **emsdk 3.1.56** (.NET 10's wasm version), `emcmake cmake -DBUILD_SHARED_LIBS=OFF`, **no pthreads**, no SIMD unless the app enables it, no sockets (disable networking code) |

Copy box3d's scripts and rename (`scripts/build-box3d-*.sh`, `common.sh`, `build-all.sh`). Local builds are for
debugging only. Run them, but never commit their `libs/` output (§6).

## 4. C# bindings (generated in the fork)

Bindgen parses **C** headers with clang. For a **C++ library**, write or use a plain C API header: `extern "C"`
functions, C structs and enums only, plus an export macro. Bind that header, not the C++ classes.

1. **Copy** `gen_csharp.py`, `gen_ir.py`, `gen_util.py` from `Sokol.NET/bindgen/` into `sokol/bindgen/` unchanged.
   Later generator fixes are copied in the same way.
2. **`sokol/bindgen/c/<lib>.c`**: only `#include`s of the public headers.
3. **`sokol/bindgen/gen_<lib>.py`**: copy `ext/box3d/sokol/bindgen/gen_box3d.py` and change:
   - `gen_csharp.module_names['<prefix>'] = '<Lib>'`, `library_names[...] = '<lib>'` (the DllImport name),
     `c_source_paths`, `output_dirs` (→ `bindings/csharp`), `extra_include_dirs`.
   - `name_ignores`: functions declared but not in a release library (asserts, declared-never-defined).
     `exportcheck` finds them.
   - `as_csharp_arg_type` override: opaque handles and callback pointers become `IntPtr`; also by-value const structs.
     ⛔ **Every parameter blittable: the generator does it, never a hand edit of the C header.** `bool` → `byte`
     (C bool is 1 byte; a marshalled C# bool is a 4-byte BOOL); UTF-16 `const uint16_t*` → `char*`; callbacks → `IntPtr`.
     After writing the .cs, fail the generation if any `static extern` line still has `bool` / `string`
     (see `ext/effekseer/sokol/bindgen/gen_effekseer.py`). The C header keeps the C/C++ types exactly.
   - `struct_field_overrides` + `struct_type_preambles`: **anonymous unions** (the generic emitter skips them and
     shifts every later field) and nested structs it can't express.
   - The `gen_struct` wrapper that makes **every struct blittable**: `bool` → private `byte` + property;
     `const char*` → private `IntPtr` + property (a native-string cache in a preamble). Otherwise `&def` and
     `in arr[0]` silently pass marshalled copies.
   - `gen_csharp.prepare()`, reset `web_wrapper_struct_return_functions = {}`, `gen(header, prefix, [])`, then
     write `sokol/<lib>_csharp_internal_wrappers.h` from `web_wrapper_struct_return_functions`.
     **WASM can't return structs by value through P/Invoke**, so on WEB the C# calls `<name>_internal(T* result, …)`.
     The wrappers use `EMSCRIPTEN_KEEPALIVE` on the web and the library's export macro elsewhere.
   - Fail (exit 1) if the output contains `// FIXME` or `???` (an untranslated type).
4. **`sokol/<lib>_csharp_extension.c`**: the headers + `#include "<lib>_csharp_internal_wrappers.h"`; compiled into the
   library (§2).
5. `scripts/generate-bindings.sh`: runs `python3 sokol/bindgen/gen_<lib>.py` and removes `__pycache__` and `*.json`.

The output has `#if __IOS__ [DllImport("@rpath/<lib>.framework/<lib>")] #else [DllImport("<lib>")]` on every
function. The namespace is `Sokol`, the class `<Lib>`.

## 5. Checks (copy from ext/box3d/sokol/checks, rename the prefix)

- **`structcheck.py`**: every C# struct has the same size as in C. Run on 64-bit, 64-bit `--web`, 32-bit
  (`--rid win-x86`, MSVC x86) and 32-bit `--web`. Also requires blittable structs and no FIXME. Before it existed, box3d
  had 7 of 116 structs the wrong size while still compiling cleanly.
- **`exportcheck.py <lib file>`**: every DllImport `EntryPoint` is exported by the built library (nm, nm -D for .so,
  dumpbin for .dll; `NM=llvm-nm` for Android).
- Optional `probe/` + `csprobe/` + `expected_hashes.txt` when the library must be deterministic (physics). Use them
  for the same hashes in C on every OS, in wasm (Node) and through the C# bindings.

## 6. CI in the fork (copy box3d's two workflows)

**`.github/workflows/build-libs.yml`**: on push to `sokol-dev` (paths: sources, CMake, scripts, sokol, bindings), on PR
and on `workflow_dispatch`. `permissions: contents: write`.
- `bindings`: regenerate; then `git diff --exit-code -- bindings/ sokol/<lib>_csharp_internal_wrappers.h` (the committed
  bindings must equal a fresh generation); then structcheck 64-bit and `--web`.
- `structs-32bit` (windows-latest, msvc x86).
- One build job per platform. Each runs its `exportcheck` and uploads `libs/<plat>/**` as an artifact:
  - Android also checks `llvm-readelf -l`: **every LOAD segment of every ABI (armeabi-v7a too) is `0x4000`** (16 KB), and SONAME `lib<lib>.so`.
  - Web uses `mymindstorm/setup-emsdk@v14` version `3.1.56`.
  - Android uses `android-actions/setup-android@v3` + `sdkmanager --install "ndk;27.2.12479018"`.
- **`commit-libs`**: `needs:` every job, only on `refs/heads/sokol-dev` push/dispatch. Add a workflow `concurrency:` group (one run a branch at a time, `cancel-in-progress: false`) and `git pull --rebase` before its push: otherwise a source push during a run makes the libs push fail. Downloads the artifacts,
  rebuilds `libs/`, then `git add -f libs/`, commit `"Auto-update <lib> libraries [skip ci]"`, push.
- A fork whose code nests a submodule: `actions/checkout@v4` with `submodules: recursive`.

**`.github/workflows/generate-bindings.yml`**: `workflow_dispatch` only, `permissions: contents+actions: write`.
Regenerates, runs structcheck, commits the bindings, then `gh workflow run build-libs.yml --ref <branch>`. A push made
with GITHUB_TOKEN starts no workflow by itself.

Flow: edit → generate the bindings locally (or dispatch generate-bindings) → push `sokol-dev` → watch
`gh run watch <id> -R elix22/<repo> --exit-status` → CI commits `libs/` → `git pull` in the fork.

## 7. Into Sokol.NET

```bash
git submodule add -b sokol-dev https://github.com/elix22/<repo>.git ext/<name>
git submodule update --init --recursive ext/<name>      # nested submodules too
```
The `.gitmodules` entry is then: `path = ext/<name>`, `url = https://github.com/elix22/<repo>.git`, `branch = sokol-dev`.
Bump it later with `git -C ext/<name> pull origin sokol-dev`, then commit the pointer, **after** CI committed the
libs. The pointer must reference a commit that has CI-built libs.

The example (copy from `examples/box3dPhysics/`):
- **Bindings**: `<Compile Include="../../ext/<name>/bindings/csharp/<Lib>.cs"><Link><Lib>\<Lib>.cs</Link></Compile>`
  in both the desktop and the Web csproj.
- **Desktop csproj**: `<LibsPath>$(SokolNetHome)/ext/<name>/libs/</LibsPath>`, plus one Copy target per OS for
  build and publish: `windows/x64/release/<lib>.dll`, `macos/$(OSArch)/release/lib<lib>.dylib`,
  `linux/X64/release/lib<lib>.so`. Add an `<Error Condition="!Exists(...)">` that says to run
  `git submodule update --init ext/<name>`.
- **Web csproj**: `<NativeFileReference Include="$(SokolNetHome)/ext/<name>/libs/emscripten/x86/release/<lib>.a">`.
- **Directory.Build.props** (the builder reads these generically):
  ```xml
  <AndroidNativeLibrary_<Lib>Path>../../ext/<name>/libs/android</AndroidNativeLibrary_<Lib>Path>
  <IOSNativeLibrary_<Lib>Path>../../ext/<name>/libs/ios/release</IOSNativeLibrary_<Lib>Path>
  ```
  The Android builder looks for `<path>/<abi>/release/lib<lower(Lib)>.so`. Add
  `AndroidNativeLibrary_<Lib>LibraryName` when the file name isn't the lowercased property name.

## 8. Updating from upstream

```bash
cd ext/<name>                      # or a clone of the fork
git fetch upstream && git checkout master && git merge --ff-only upstream/master && git push origin master
git checkout sokol-dev && git merge master     # conflicts only in the guarded edits
./scripts/generate-bindings.sh && python3 sokol/checks/structcheck.py --cc clang   # then push; CI rebuilds libs
```

## Rules recap

- ⛔ No upstream code copied into Sokol.NET; all deviations in the fork on `sokol-dev`.
- ⛔ `libs/` is committed **only by the fork's CI**; local builds are for debugging.
- ⛔ **No network code in what games ship.** Dev-only networking (live links, remote tools) goes in a separate editor
  library variant (`libs/<desktop>/<arch>/editor`, a CMake option OFF by default); CI checks every game library imports no
  socket function (see `ext/effekseer/sokol/checks/nonetwork.py`).
- ⛔ **The binding generator must generate blittable parameters** (and blittable structs): `bool` → `byte`, strings →
  `char*` / `IntPtr`, callbacks → `IntPtr`, done in `gen_<lib>.py`, checked at the end of generation. Never edit the
  C header's types to get there.
- ⛔ Android: every `.so` 16 KB aligned (+ CI readelf check). iOS: a framework with MinimumOSVersion.
- ⛔ Ask the owner before creating a fork or repo, or changing settings, on their GitHub.
- Bindings regenerated + structcheck + exportcheck green before "done". Then the example runs on macOS, the web
  (WebGL2), Android and iOS (see the sokol-build and sokol-deploy-devices skills).
- Sokol.NET side (`.gitmodules`, pointer, example): the usual commit rules: `git diff --cached --stat` first, named
  paths only.
