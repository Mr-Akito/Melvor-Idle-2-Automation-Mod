# Verification Report - v1.0.0

Target game build: **Melvor Idle 2 Steam build 27559172** (`Melvor2.exe` SHA-256 `067E46AAA00F85EE08BD354896548DB189501E7AB9F3D22F6524EC0B1C3A4CAD`, `GamesByMalcs.Melvor2.dll` SHA-256 `DE76D7E447CA080229CAEB2C31643B0693E57104BAD68782E332354BC58080F8`).

## 1. Build & API Compatibility

- **Native proxy loader (`tools\Build-Loader.ps1`):** `avrt.dll` compiled cleanly (`58,524` bytes, zero warnings).
- **Managed mod (`Build-Managed.ps1`):** `Melvor2MultiSkillMod.dll` compiled cleanly (`Warnings: 0. Errors: 0.`).
- **API & Harmony compatibility (`tools\Test-Compatibility.ps1`):**
  - Hooks checked: `35/35` ok
  - Reflected members checked: `15/15` ok
  - Reset/prestige/gamemode watch types: `6` inspected
  - Result: `PASS`

## 2. Offline Automated Test Suites (`16/16` Passed)

All `16` test scripts under `tests\` passed (`809` individual checks, zero failures):

- `Check-Automation.py`: `49/49`
- `Check-BuildTracker.py`: `7/7`
- `Check-CharacterProfiles.ps1`: `48/48`
- `Check-Combat.ps1`: `18/18`
- `Check-CombatPlanning.ps1`: `54/54`
- `Check-ControlPolicy.ps1`: `13/13`
- `Check-CoreFixes.ps1`: `349/349`
- `Check-Crafting.ps1`: `22/22`
- `Check-HelperQueue.ps1`: `22/22`
- `Check-NativeWallet.ps1`: `79/79`
- `Check-PlannerInsights.ps1`: `26/26`
- `Check-RareEvents.ps1`: `8/8`
- `Check-Section4.ps1`: `22/22`
- `Check-Section5.ps1`: `29/29`
- `Check-SkillStatus.ps1`: `41/41`
- `Check-Updater.ps1`: `22/22`

## 3. Godot 4.8 HUD Rendering & Motion Verification (`verify-hud`, `5/5` Passed)

Executed against `GamesByMalcs.Melvor2.dll` using bundled `GeistMono` under `--rendering-driver opengl3` (`563` checks total):

- `default`: `283/283` passed (including Settings `Mod Updates` card & dark/light/glacier `ModUpdateDialog` visual & download flow checks)
- `motion`: `129/129` passed
- `theme-gallery`: `117/117` passed
- `frame-stability`: `5/5` passed
- `section4`: `29/29` passed

## 4. Clean-Install, Native Boot, Upgrade & Uninstall Test (`Melvor2-MultiSkillMod-v1.0.0-win64.zip`)

Tested end-to-end from the extracted release `.zip` on an isolated clean copy of vanilla `Melvor2.exe` + `data_GamesByMalcs.Melvor2_windows_x86_64` (no pre-existing `avrt.dll` or `Melvor2Mods`):

- **Windows PowerShell 5.1 (`-VerifyOnly`):** detected unmodded state (`installed mod=none, loader ready=False, package=v1.0.0`) and installed state (`installed mod=v1.0.0, loader ready=True, package=v1.0.0`).
- **Fresh install via `Install-Melvor2Mod.ps1`:** deployed `avrt.dll`, `0Harmony.dll`, `Melvor2MultiSkillMod.dll`, and `Melvor2MultiSkillMod.runtimeconfig.json` with exact SHA-256 verification.
- **Native `Melvor2.exe --headless` boot with proxy `avrt.dll`:** `loader.log` reported `NativeEntry returned 0`; `mod.log` verified `DE76D7E4 (verified build)` at `Mod v1.0.0`, patched all hooks cleanly (`All patches active. MultiSkillEnabled=True`) with zero errors.
- **Clean `-Uninstall`:** removed `avrt.dll`, `Melvor2MultiSkillMod.dll`, `Melvor2MultiSkillMod.runtimeconfig.json`, and `0Harmony.dll` cleanly while preserving logs and backup folders.
