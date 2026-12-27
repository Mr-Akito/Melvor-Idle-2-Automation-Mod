# Melvor Idle 2 Automation Mod

Created by: Akito

[![Buy Me a Coffee](https://img.shields.io/badge/Buy%20Me%20a%20Coffee-yellow?style=flat&logo=buy-me-a-coffee&logoColor=black)](https://buymeacoffee.com/mr.akito)

A quality-of-life automation, multi-skill training, planning, and HUD mod for **Melvor Idle 2** (Steam / .NET 10 Windows x64).

> Release: **v1.0.0**, verified on **Melvor Idle 2 Steam build 27559172**.

## Overview

Melvor Idle 2 normally stops your active skill when you start another. This mod lets multiple unlocked skills train side-by-side cleanly while tracking per-skill actions, GP budgets, Focus supply planning, Combat and Slayer progression, Farming and Ranching cycles, and verified save backups inside the in-game **Melvor Automation** overlay.

### Demo Video & Screenshots

https://github.com/user-attachments/assets/856502b6-a91f-4543-a805-5556c0e07dce

*[Download original 1080p 60 FPS MP4](https://github.com/Mr-Akito/Melvor-Idle-2-Automation-Mod/releases/download/v1.0.0/Melvor2-MultiSkillMod-v1.0.0-Demo.mp4) (also attached to the `v1.0.0` Release assets)*

| Melvor Dark (Skills & Pinned Windows) | Glacier Winter (Snowfall & Festive Lights) |
| :---: | :---: |
| ![Melvor Dark HUD](docs/media/01-skills-melvor-dark.png) | ![Glacier Winter Theme](docs/media/02-glacier-winter-lights.png) |

| Focus Supply Planner | Combat, Slayer & Auto-Refill Prayer |
| :---: | :---: |
| ![Focus Supply Plan](docs/media/03-focus-and-supply-plan.png) | ![Combat & Prayer HUD](docs/media/04-combat-and-prayer.png) |

| Passives (Farming & Ranching) | Parchment Light Theme (Graphics) |
| :---: | :---: |
| ![Passives Tab](docs/media/05-passives-farming-ranching.png) | ![Parchment Light Theme](docs/media/06-graphics-parchment-light.png) |

### Key Features

- **Multi-Skill Execution & Helper Modes:** Run multiple unlocked skills concurrently, pause/resume cleanly (`Auto On` / `Multi On` / `Pause`), or designate individual skills as `Helper` workers that gather, smelt, cook, or runeforge supplies needed by your active **Focus** goal.
- **Focus Planner & Mastery/Quest Automation:** Pick a Focus skill, Mastery completion target, or active Quest objective and let the planner reserve shop upgrades, craft prerequisite items, batch-mine ores/bars, cook healing food, brew potions, and source Prayer fuel without starving other skills.
- **Combat, Slayer & Passive Skills:** Threat-aware Combat target/gear/stance/prayer selection with Auto-Eat safety across Combat, Thieving, and Agility, plus automated Farming (composting, planting, watering, harvesting, Grain Mill) and Ranching (enclosure building/upgrades, animals, maintenance, feeding).
- **Themeable Native-Styled HUD (`Skills`, `Focus`, `Combat`, `Passives`, `Settings`):**
  - Four built-in color themes under **Settings > Graphics**: **Melvor Dark**, **Parchment Light**, **Glacier Winter** (3-depth wind-driven snowfall, frost caps, icicles, holly, and twinkling colored string lights), and **Custom** palettes.
  - Smooth GPU/UI transitions with **Performance**, **Balanced**, and **Quality** presets, adjustable scaling (`Match display DPI` or fixed percentages), background FPS caps, collapsible/draggable main window, and pinned Focus & Skill cards.
  - Uses bundled open-source **Geist Mono** (`SIL OFL 1.1`) by default; players wishing to use their own `.ttf` may optionally drop one at `Melvor2Mods/fonts/handwritten.ttf`.
- **Save Protection, Auto-Updates & Compatibility Guard:**
  - Hourly verified backups plus synchronous hard-saves on game exit/quit stored in `Melvor2Mods\SaveBackups` with SHA-256 manifests and `.sav` header validation (plus optional external mirror if `MELVOR2_BACKUP_DIR` is set).
  - Automatic GitHub release check (toggleable under **Settings > Basic > Mod Updates**) that shows a theme-matched in-game prompt when a newer `v*` release is published, verifies `SHA256SUMS.txt` hashes for both the release archive and extracted files, saves synchronously, and restarts cleanly via `Install-Melvor2Mod.ps1`.
  - Automatic startup check against `GamesByMalcs.Melvor2.dll`: if a future Steam update changes any hooked game API, the mod switches safely to reduced mode (disabling automated spending and auto-selling) and reports exact hook status in **Settings > Basic > Mod health**.

## Installation (Windows x64)

### Option 1: Guided Installer (Recommended)

1. Close **Melvor Idle 2** completely.
2. Download **`Melvor2-MultiSkillMod-v1.0.0-win64.zip`** from the GitHub Release assets and extract it to any folder.
3. Double-click **`Install-Mod.cmd`** (or run `.\Install-Melvor2Mod.ps1`).
   - The installer automatically discovers your Steam **Melvor Idle 2** directory (or pass `-GameDirectory "<path>"`), validates SHA-256 checksums, backs up any older mod DLL under `Melvor2Mods\Backups`, and installs the open-source native proxy loader (`avrt.dll`) alongside the managed mod files.
4. Launch **Melvor Idle 2** through Steam. Once you load a character save, the **Melvor Automation** HUD appears automatically.

### Option 2: Manual Installation

Copy the extracted files directly into your `Melvor Idle 2` installation directory (next to `Melvor2.exe`):

```text
Melvor Idle 2/
  avrt.dll
  Melvor2Mods/
    0Harmony.dll
    Melvor2MultiSkillMod.dll
    Melvor2MultiSkillMod.runtimeconfig.json
```

### Troubleshooting & Uninstalling

- **Read-only installation check:** `.\Install-Melvor2Mod.ps1 -VerifyOnly`
- **Temporarily launch vanilla without uninstalling:** set Steam Launch Options to `MELVOR2_NO_MODS=1 %command%`.
- **Uninstall cleanly:** close the game and run `.\Install-Melvor2Mod.ps1 -Uninstall` (or delete `avrt.dll` and remove `Melvor2MultiSkillMod.dll`, `Melvor2MultiSkillMod.runtimeconfig.json`, and `0Harmony.dll` from `Melvor2Mods\`). Player settings, logs, and `Melvor2Mods\SaveBackups` are preserved.
- **Logs:** startup and runtime logs are written to `Melvor2Mods\loader.log` and `Melvor2Mods\mod.log`.

## Building from Source

Both binaries (`avrt.dll` and `Melvor2MultiSkillMod.dll`) compile directly from source in this repository. See [DEVELOPER.md](DEVELOPER.md) for prerequisites, build commands, and the offline/Godot verification suites.

## License & Third-Party Notices

- Mod source code & native proxy loader: [MIT License](LICENSE)
- Third-party notices (Lib.Harmony 2.4.3 MIT, Geist Mono OFL 1.1, Handwritten Symbols OFL 1.1): [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt)

## Legal Disclaimer

This mod is fan-made, open-source, and provided **free of charge**.

- Not affiliated with, endorsed, sponsored, or approved by **Games By Malcs**.
