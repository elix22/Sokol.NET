# Build sokol_gamepad.dll for Windows — standalone Gamepad plugin library.
# Output: plugins\Gamepad\libs\windows\<arch>\release\sokol_gamepad.dll
#
# Usage: .\plugins\Gamepad\scripts\build-windows.ps1 [-BuildType Release] [-Architecture x64]

param(
    [string]$BuildType    = "Release",
    [string]$Architecture = "x64"
)

$ErrorActionPreference = "Stop"

$ScriptDir    = Split-Path -Parent $MyInvocation.MyCommand.Path
$RepoRoot     = Resolve-Path (Join-Path $ScriptDir "..\..\..")
$PluginNative = Join-Path $RepoRoot "plugins\Gamepad\native"
$BuildDir     = Join-Path $RepoRoot "build-sokol-gamepad-windows-$Architecture"

Write-Host "=========================================" -ForegroundColor Cyan
Write-Host "sokol_gamepad — Windows ($Architecture / $BuildType)" -ForegroundColor Cyan
Write-Host "=========================================" -ForegroundColor Cyan

if (Test-Path $BuildDir) { Remove-Item -Recurse -Force $BuildDir }

# Don't pin the Visual Studio generator: let CMake pick the installed one; -A selects the platform.
cmake -S $PluginNative -B $BuildDir -A $Architecture
cmake --build $BuildDir --config $BuildType

Remove-Item -Recurse -Force $BuildDir

Write-Host "  -> plugins\Gamepad\libs\windows\$Architecture\$($BuildType.ToLower())\sokol_gamepad.dll"
