---
name: sokol-create-example
description: >
  Create a new Sokol.NET example (inside examples/) or a standalone Sokol.NET project (anywhere on disk) from the
  built-in templates, and get it running on desktop first. Use when asked to make, scaffold, start or add a new
  example, demo, sample, app or game project in Sokol.NET, or to delete an example.
---

# Creating a Sokol.NET example or project

Two templates, two tasks of `tools/SokolApplicationBuilder` (run every command from the repo root):

| You want | Task | Template | Lands in |
|---|---|---|---|
| An example inside this repo | `--task create --project <name>` | `templates/template_example` | `examples/<name>/` |
| A standalone app outside the repo | `--task createproject --project <name> --destination <dir>` | `templates/template_app` | `<dir>/<name>/` |

Both read the Sokol.NET home from `~/.sokolnet_config/sokolnet_home`, so run `./register.sh` once on a new machine
(and `git submodule update --init --recursive`).

## 1. Create

```bash
# an example in examples/
dotnet run --project tools/SokolApplicationBuilder -- --task create --project my_example

# a standalone project
dotnet run --project tools/SokolApplicationBuilder -- --task createproject --project my_game --destination /path/to/projects
```

Name rules: starts with a letter; letters, digits and `_` only (`my_example` yes, `my-example` / `123x` no). An
existing folder of that name is an error, never overwritten.

`create` also registers the example: both csprojs in `Sokol.NET.sln`, Desktop + Browser debug entries in
`.vscode/launch.json`, prepare tasks for Desktop / Web / Android / iOS in `.vscode/tasks.json`. Those four files are
shared with everyone: when committing, stage only the new example's lines you mean to add (never `git add -A`).

## 2. What you get

```
examples/my_example/
├── Source/Program.cs            entry for every platform
├── Source/my_example-app.cs     the app: sokol_main() → sapp_desc with Init / Frame / Event / Cleanup
├── shaders/                     .glsl in the sokol-shdc dialect (compiled into shaders/compiled/)
├── Assets/                      textures, models, sounds (copied into every platform's bundle)
├── wwwroot/                     the web page shell
├── my_example.csproj            desktop + Android + iOS
├── my_exampleWeb.csproj         WebAssembly
├── Directory.Build.props        per-app options: Android/iOS ids, icons, orientation, optional native libs, NuGet
├── Directory.Build.targets
└── runtimeconfig.template.json
```

`TemplateApp` is renamed to the PascalCase of the name. NuGet packages go in an `<ItemGroup>` in
`Directory.Build.props` so every platform's project sees them. Platform settings:
`docs/ANDROID_PROPERTIES.md`, `docs/IOS_PROPERTIES.md`, `docs/APP_ICON.md`, `docs/ANDROID_SCREEN_ORIENTATION.md`.

## 3. First run: desktop, then web, then a phone

```bash
dotnet run --project tools/SokolApplicationBuilder -- --task prepare --architecture desktop --path examples/my_example
dotnet run --project examples/my_example/my_example.csproj          # JIT, breakpoints work
```

Then the web build (it breaks most often) and a real phone; see the `sokol-build` and `sokol-deploy-devices` skills.
Shaders compile through MSBuild only: `dotnet build examples/my_example/my_example.csproj -t:CompileShaders`
(never call sokol-shdc by hand; `docs/SHADER_GUIDE.md`).

Look at what it draws with the app's own screenshots (Sokol.NET `ScreenCapture`, see the sokol-net skill), never an
OS screenshot.

Done = it builds and draws on desktop and web, and on at least one Android or iOS device if it has UI or input. Any
UI must fit a phone (~360 logical px wide; overflow in a `ScrollView`; root `CLAUDE.md` §5).

## Deleting an example (irreversible)

```bash
dotnet run --project tools/SokolApplicationBuilder -- --task delete --project my_example
```

It asks you to type the name back, then removes the folder and its sln / launch.json / tasks.json entries. There is
no undo: only on the user's explicit request.

Full guides: `docs/CREATE_EXAMPLE.md`, `docs/CREATE_PROJECT.md`, `docs/PROJECT_TEMPLATE.md`.
