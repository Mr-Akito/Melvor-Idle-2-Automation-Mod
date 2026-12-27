# Release Notes - v1.0.0

First public release, verified on **Melvor Idle 2 Steam build 27559172** (`GamesByMalcs.Melvor2.dll`).

## Highlights

- **Multi-Skill Training & Helper Drafting:** Run multiple unlocked skills concurrently, toggle **Auto On / Multi On / Pause**, or assign individual skills to `Helper` mode so they gather, smelt, cook, brew, or runeforge supplies needed by your Focus skill.
- **Focus Planner, Upgrades, Quests & Mastery:** Automated Focus planning for skill shop upgrades, prerequisite craft chains, Mastery goals, Completion Log hunting, and active Journal quests without starving independent skills.
- **Combat, Slayer & Auto-Refill Prayer:** Threat- and HP/s-aware Combat target, stance, gear, healing food, potion, and Slayer automation with unified **Auto-Refill Prayer** across bones and blessed fuels.
- **Farming & Ranching Automation:** Hands-off allotment/herb/flower/tree planting, Compost/Coal shielding, bank capacity checks, Grain Mill stocking, and Ranching enclosure/animal/feeding upkeep.
- **Themeable Native-Styled HUD (`Settings > Graphics`):**
  - Four built-in themes (**Melvor Dark**, **Parchment Light**, **Glacier Winter** with 3-depth vector snowfall, frost edges, icicles, holly, and twinkling string lights, plus **Custom** palettes).
  - Smooth GPU transitions, **Performance / Balanced / Quality** presets, smooth 60 FPS progress bars, background FPS caps, UI scaling (`Match display DPI`), and draggable pinned Focus & Skill cards.
- **Save Safety, Auto-Updates & Clean Installation:**
  - Verified hourly backups plus synchronous hard-saves on exit in `Melvor2Mods\SaveBackups` (SHA-256 checksums + `.sav` header validation).
  - Built-in GitHub release checker (**Settings > Basic > Mod Updates**) with a theme-matched confirmation dialog, `SHA256SUMS.txt` verification on the release archive and extracted binaries, synchronous backup before quit, and guided one-click upgrade via `Install-Melvor2Mod.ps1`.
  - Open-source native proxy loader (`avrt.dll`), `0Harmony.dll` (Lib.Harmony 2.4.3), `Melvor2MultiSkillMod.runtimeconfig.json`, guided `Install-Mod.cmd` / `Install-Melvor2Mod.ps1` (Steam auto-detect + `-VerifyOnly` + `-Uninstall`), and open-source `GeistMono` (`SIL OFL 1.1`) typography.

## Package Verification

- Verify SHA-256 hashes against `SHA256SUMS.txt`.
- Both `avrt.dll` and `Melvor2MultiSkillMod.dll` compile cleanly from source in this repository; see `VERIFICATION.md` and `DEVELOPER.md`.

## Disclaimer

This mod is fan-made, open-source, and provided free of charge. Not affiliated with, endorsed, sponsored, or approved by Games By Malcs.
