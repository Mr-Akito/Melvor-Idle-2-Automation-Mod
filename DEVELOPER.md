# Developer Guide

## Repository Layout

- `src/` - Managed C# (.NET 10) mod implementation (`Melvor2MultiSkillMod.dll`), UI HUD, planners, skill handlers, and save backup service.
- `loader/` - Native x64 Windows proxy loader (`avrt_proxy.c`, `avrt_stubs.S`, `avrt.def`, `Melvor2MultiSkillMod.runtimeconfig.json`) compiled into `avrt.dll`.
- `assets/` - Embedded open-source fonts (`GeistMono.ttf`, `HandwrittenSymbols.ttf`) and OFL license files.
- `deps/` - Bundled `0Harmony.dll` (Lib.Harmony 2.4.3, MIT) and `Harmony-LICENSE.txt`.
- `tools/` - Build, loader, compatibility inspection, Steam auto-discovery, and release packaging scripts.
- `tests/` - Offline Roslyn/reflection unit and integration suites.
- `verify-hud/`, `verify-native/`, `verify-soak/` - Godot mono harnesses that load `GamesByMalcs.Melvor2.dll` directly for HUD rendering, live native state verification, and multi-hour headless soak runs.
- `reference/tools/` - Build-comparison utility (`melvor_build.py` / `Compare-Melvor2Build.ps1`) for auditing Steam game updates.

## Prerequisites

- **Melvor Idle 2** installed via Steam (Windows x64) or `MELVOR2_GAME_DIR` pointing to the game directory.
- **PowerShell 7+** (`pwsh`) for building (`Microsoft.CodeAnalysis` / Roslyn bundled with PowerShell 7 compiles `src/` directly against the game's .NET 10 assemblies with zero extra SDK download required).
- **MinGW-w64 / WinLibs (`gcc.exe`)** on `PATH` only if rebuilding native `loader/avrt.dll`.
- **Godot 4.8+ Mono console binary** only if running `verify-hud`, `verify-native`, or `verify-soak` harnesses.

## Build & Compatibility Check

```powershell
# Rebuild native proxy loader -> build\avrt.dll
.\tools\Build-Loader.ps1

# Rebuild managed mod assembly -> build\Melvor2MultiSkillMod.dll
.\Build-Managed.ps1

# Verify all 35 Harmony hook targets and 15 game API members
.\tools\Test-Compatibility.ps1

# Package a self-contained user release ZIP + SHA256SUMS.txt
.\tools\New-Release.ps1
```

Pass `-GameDirectory "D:\Path\To\Melvor Idle 2"` to override automatic Steam library discovery.

## Running Offline Tests

```powershell
python .\tests\Check-Automation.py .
python .\tests\Check-BuildTracker.py .
Get-ChildItem .\tests\Check-*.ps1 | ForEach-Object { pwsh -NoProfile -File $_.FullName -ProjectRoot . }
```

## External Save Mirror (Optional)

In addition to `Melvor2Mods\SaveBackups`, power users can set the environment variable `MELVOR2_BACKUP_DIR` to a second folder/drive to maintain verified backup snapshots and a rolling `Latest\` mirror on live saves and exit.
