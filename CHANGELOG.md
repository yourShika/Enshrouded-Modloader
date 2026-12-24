# Changelog

Newest first. The two mods have changelogs of their own:
[Minimap Plus](https://github.com/yourShika/Enshrouded-Minimap-Plus/blob/main/CHANGELOG.md) and
[Loot Magnet](https://github.com/yourShika/Enshrouded-Loot-Magnet/blob/main/CHANGELOG.md).

## 0.9.0 · not released yet

The first version. Made for game build 27410447 and server build 27410843.

**Loader**

- Loads mods for the game and for the dedicated server through `dinput8.dll`, before the game begins its own work, and
  starts them as soon as the game runs.
- Loads only mods that are on in the chosen profile and whose checksums fit.
- Safe start: a mod that was being loaded or started when the game ended is left out next time. After a crash in the
  first 60 seconds only the mods that worked last are used, or none.
- Recognises Shroudtopia and other known loaders and mods, and does not start the same mod twice.
- Loads mods in the format of Shroudtopia 0.1.1 through an adapter. `WriteJump`, `InjectShellcode` and `CreateDetour` are
  not supported.
- Starts other mods that need the name `dinput8.dll` through `dinput8-chain.ini`.
- Writes to `esl\state\status.json` what really runs.

**Launcher `EslLauncher.exe`**

- Installs mods from zip files with a check, a preview, a backup and undo. An installation that was cut off is taken back
  or finished at the next start.
- Profiles with their own settings, start with a profile or without mods.
- Pages for settings, exclusions (Loot Magnet), permissions (server), other loaders, logs and a diagnosis report without
  personal data.
- Copies settings and cave maps from a Shroudtopia installation, and switches Shroudtopia off and on again.
- Starts, stops and restarts a dedicated server, with one signal and time to save.
- In German, light and dark, usable with the keyboard.

**Command line `esl.exe`**

- Almost everything the window does, with result codes and `--json`.

**For mod authors**

- The interface in `sdk/esl_sdk.h` (ABI 1.0) and a shim for mods that were written for Shroudtopia.
