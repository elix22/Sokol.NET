---
name: sokol-build
description: >
  Build a Sokol.NET example or project for desktop (macOS/Windows/Linux), WebAssembly, Android (APK/AAB) or iOS (.app/
  .ipa) with tools/SokolApplicationBuilder: the tasks, the --type values (debug, release, release-harness), the flags,
  where each output lands, and the traps. Use for any "build / compile / package / make an APK / make the iOS app /
  web build" request. Installing and launching on phones is in the sokol-deploy-devices skill.
---

# Building Sokol.NET apps

One orchestrator for every platform, run from the repo root:

```bash
dotnet run --project tools/SokolApplicationBuilder -- --task <task> --architecture <arch> [--type <type>] --path <project folder> [flags]
```

⚠️ Give `--path` as an ABSOLUTE path for iOS/Android builds. A relative one breaks in the shader step
(`MSB1009: Project file does not exist`).

## Tasks

| Task | Does |
|---|---|
| `prepare` | compiles shaders + copies assets (before the first desktop `dotnet run`) |
| `build` | the full build for `--architecture`; with `--install` also installs (and launches) on a device |
| `clean` / `cleanall` | remove build output |
| `listdevices` | the attached Android / iOS devices (`docs/DEVICE_LISTING.md`) |
| `create` / `createproject` / `delete` | see the `sokol-create-example` skill |

Architectures: `desktop` (host RID), `web`, `android`, `ios`.

## Types

| `--type` | Codegen | Use |
|---|---|---|
| `debug` | Debug | stepping through code; NativeAOT Debug is MUCH slower, so a perf problem seen only here is usually codegen |
| `release` | Release | what users get, store builds |
| `release-harness` | Release + `HARNESS` defined | device tests: fast like release, but the app's `#if DEBUG \|\| HARNESS` test code is compiled in |

After editing anything under `#if DEBUG || HARNESS`, also compile a plain release
(`dotnet build <proj>.csproj -c Release`): a store build can break without any harness build noticing.

## Per platform

**Desktop**
```bash
dotnet run --project tools/SokolApplicationBuilder -- --task prepare --architecture desktop --path examples/cube
dotnet run --project examples/cube/cube.csproj                 # JIT dev loop
dotnet build examples/cube/cube.csproj -c Release              # → examples/cube/bin/Release/net10.0/<Name>
```

**Web (WASM)**: prepare, then publish the project's `<Name>Web.csproj` (verified 2026-12-04 on anim2d_showcase):
```bash
dotnet run --project tools/SokolApplicationBuilder -- --task prepare --architecture web --path /ABS/PATH/examples/cube
cd examples/cube && dotnet publish cubeWeb.csproj -c Release   # → bin/Release/net10.0/browser-wasm/AppBundle
cd bin/Release/net10.0/browser-wasm/AppBundle && python3 -m http.server 8731 --bind 127.0.0.1
# or: dotnet serve --directory <AppBundle>   (needs `dotnet tool install -g dotnet-serve`)
```
- ⛔ `--task build --architecture web` does NOT work: the legacy `WebBuildTask` (`WebAppBuilder.cs`) wants
  `<project>/script/project_vars.sh`, which no example has ("project_vars.sh not found"). Use prepare + publish.
- `prepare` compiles the shaders into `shaders/compiled/web`; after a shader change run it again before publishing.
- Open `http://127.0.0.1:8731/index.html`. An app's test switches can go in the query string
  (e.g. `index.html?ANIM2D_SCENE=12`), when the app reads them there.
- Headless check: start Chrome with `--headless=new --remote-debugging-port=9333 --user-data-dir=<scratch dir>
  --mute-audio`, open the page over CDP (`/json/new?<url>`, PUT), wait for the app to load, then
  `Page.captureScreenshot`. Stop the server and Chrome when done.

Stale page after a rebuild: `docs/Browser-Cache-Issues.md`. A C function returning a struct by value can't be
P/Invoked from WASM (generated `*_internal` wrappers; `docs/C-Internal-Wrappers-Auto-Generation.md`).

**Android**
```bash
dotnet run --project tools/SokolApplicationBuilder -- --task build --architecture android --type release \
  --path /ABS/PATH/examples/cube [--orientation landscape] [--device-archs] [--install --device <serial>]
```
- Output: `<project>/output/Android/<type>/<Name>-<type>.apk`. A `release-harness` build rides the debug Gradle
  variant, so it lands in `output/Android/debug/<Name>-debug.apk`.
- `--subtask aab` builds the Play bundle. `--device-archs` builds only the ABIs of the attached phones (faster;
  needs `adb install -t`, which the builder adds).
- Needs JDK 17+ and NDK 27+ (the builder says which is missing).
- Signing: `--keystore` / the project's settings. Never create, replace or move a release keystore without the owner.
- ⛔ No `System.Security.Cryptography`, `ClientWebSocket` or TLS `HttpClient` in the app: under NativeAOT Android
  they abort the process. Use the Net plugin and BouncyCastle (sokol-net skill, hard rule 6).
- ⛔ Name every native library the app P/Invokes (miniaudio, sokol_net, ...) in `Directory.Build.props` as
  `AndroidNativeLibrary_<lib>Path` / `IOSNativeLibrary_<lib>Path`. A desktop csproj copy does not reach the phone, and a
  missing library is a `DllNotFoundException` that aborts the app the first time it is used. Check the bundle:
  `unzip -l <aab> | grep lib/`.
- `Console.Write*` shows nothing on Android: log through `Sokol.SLog.slog_func_native(...)` (`adb logcat -s SOKOL`), and
  wrap the frame callback so an exception is logged before it ends the app.
- To test on phones, install from the AAB: `--subtask aab` gives a bundle about 40 % of the all-ABI APK's size. For
  each phone, `tools/bundletool.jar` makes only that phone's parts:
  `java -jar tools/bundletool.jar build-apks --bundle=<aab> --output=<x>.apks --connected-device --device-id=<serial>`,
  then `install-apks --apks=<x>.apks --device-id=<serial>`. The parts are signed with the debug key, so uninstall a
  release-signed copy first. A Xiaomi phone asks on its screen before a USB install.

**iOS** (macOS only)
```bash
dotnet run --project tools/SokolApplicationBuilder -- --task build --architecture ios --type release \
  --path /ABS/PATH/examples/cube --orientation landscape [--development-team <TEAM>] [--install --ios-device <UDID>]
```
- Output: `<project>/output/iOS/release/<Name>-release.app` (a `release-harness` build too).
- `--orientation portrait|landscape|both` (default both). Bundle id, team, icons: `docs/IOS_PROPERTIES.md`.
- `--subtask ipa [--export-method app-store-connect|release-testing|debugging|enterprise]` archives an .ipa. Never
  upload to App Store Connect / TestFlight without the owner's yes.

## Shaders and native libraries

- Shaders: `dotnet build <proj>.csproj -t:CompileShaders` (sokol-shdc for every backend); `docs/SHADER_GUIDE.md`.
- Native libs in `libs/` are rebuilt only when C/C++ in `ext/` changes (`docs/BUILD_SYSTEM.md`); after a push, use
  the CI-built libs, not local ones.

## Before saying "built"

Run the build to the end and read its last lines. MSBuild prints `Build succeeded` with warnings, and the builder
prints its own ❌ lines. Name the platforms you actually built. Then deploy and look at it (`sokol-deploy-devices`):
a build that compiles is not a build that works.
