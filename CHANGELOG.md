# Changelog

Newest first. The two mods have changelogs of their own:
[Minimap Plus](https://github.com/yourShika/Enshrouded-Minimap-Plus/blob/main/CHANGELOG.md) and
[Loot Magnet](https://github.com/yourShika/Enshrouded-Loot-Magnet/blob/main/CHANGELOG.md).

## 0.12.0 · 2026-12-30

Full notes: [RELEASE_NOTES.md](RELEASE_NOTES.md).

A server needs no set-up any more: extract two zips into its folder, start it, and Loot Magnet collects for all players. On
30 December 2026, ESL Loader 0.12.0 and Loot Magnet Server 2.1.0 ran on a real server in AMP (Linux with Wine); its owner
reports that it works there. A server with many players is not tested. The window of 0.12.0 is only tested offline.

**Dedicated server**

- `ESL-Loader-v0.12.0-server.zip` and `Enshrouded-Loot-Magnet-Server-v2.1.0-esl.zip` go into the server folder, also in AMP. No
  profile and no other file has to be written. The ready-made package of loader and Loot Magnet is dropped.
- Without `esl\state\mode.json`, all mods for the server in `esl\mods` are on, with the profile "standard". A `mode.json` that exists
  keeps its meaning, and in the game nothing changes: without the file, no mods.
- The loader writes to the console of the server, which AMP shows, in lines with `[ESL Loader]`: which mods it starts, whether they
  run, what they say about their state, and all warnings and errors. Names, player keys and addresses are not in it.

**Window and `esl.exe`**

- **Für wen?** (for whom) has one switch for all players on top, with what is collected, from how far and what stays on the ground.
  Below it are the single players: for each one the setting for all counts until you give him his own, and one click goes back.
- Switching a player on asks nothing any more.
- A server folder without a profile is shown as it is: all mods on. The first change writes the profile and keeps what was on.
- The zip of a mod may also have its files below `esl/mods/<id>/`, ready to be extracted into the folder of a server.
- `esl players everyone on|off` and `esl players reset <key>` are new. `esl players enable` works without `--confirmed-by-player` and
  still accepts it.
- With Loot Magnet Server 2.0.0 everything stays as it was: it only collects for the players that you switch on.

## 0.11.0 · 2026-12-27

The first version with a download. It contains everything from 0.10.0 and 0.9.0 below.
Release page: [v0.11.0](https://github.com/yourShika/Enshrouded-Modloader/releases/tag/v0.11.0).

- New license: free for non-commercial use only, see [LICENSE](LICENSE). The files in `sdk/` stay under the MIT License.
- The main menu of Enshrouded shows in the upper right corner how many mods run: "ESL Loader: 2 Mods geladen". It also says
  when a mod that is switched on does not run. The line goes away when a world loads.
- It is a Vulkan layer of its own (`esl\loader\overlay`), used by this one game process only. Nothing is registered in
  Windows, no file of the game changes. After a failed start it is left out. `{ "show": false }` in `esl\state\menu_note.json`
  switches it off. Tested on a GPU without the game.
- Started without Steam, the game ends at once and Steam starts it again. Steam no longer inherits the Vulkan layers of the
  mods then, which it would have handed to other games.
- The packages of the loader for the game and for a server are told apart by their content. The wrong one is refused.

## 0.10.0 · not released

"Enshrouded Modloader" is now called **ESL Loader** and has an icon. The program is `EslLoader.exe`. Your mods, profiles,
settings and backups from 0.9.0 are taken over.

**Window**

- New layout: a list on the left with the pages of the game and of the server, and one bar at the bottom that says what is
  going on and starts or stops it.
- Drop the zip of a mod into the window, or a click on **Mod hinzufügen**. The first start leads through the set-up.
- One word per mod that fits its switch: a mod that is on never says "off" any more.
- No ready-made profiles any more. A new profile is made in one dialog: a name and the mods. The old ready-made ones are
  cleaned up at the first start: the active one stays as "Standard", changed ones stay as your own.
- The settings of a mod are on its own page, with switches, sliders and keys that you press. The exclusions of Loot Magnet
  are its tab **Nie einsammeln** (never pick up), the permissions of the server part its tab **Für wen?** (for whom).
- Light and dark, smaller windows and larger texts of Windows.

**Other loaders**

- Shroudtopia and Greeneye Loader are listed with their mods, which can be switched on and off. EML, ShroudForge and
  AutolootCoop can be switched off as a whole. Settings can be changed where the other loader allows it. The last change can be taken back.
- A mod only has a conflict if the other loader really starts it.

**Dedicated server**

- Set up with a name, start, stop, restart, and see since when it runs and how many players are there.
- What friends need to join, roles with passwords and rights, banned players, all settings and the values of the difficulty.
- Backups of the world before every start and by hand, with a way back.
- A reason, where it is known, when the server goes off by itself.

**Packages**

- An installation file (MSI) for Windows and a portable zip. Both bring everything along, .NET is not needed any more.
- `ESL-Loader-v0.10.0-server-loot-magnet.zip`: loader, Loot Magnet Server and settings for a server that runs elsewhere.
- The package of another loader is recognised, with a sentence where it belongs.
- Mods for Shroudtopia are accepted with or without the folder `mods`, with backslashes in the zip and with spaces in their
  id.
- Another mod with the id of an installed one is refused. An older version is only installed after a question
  (`esl install --older`).

**Command line `esl.exe`**

- New: `mods on|off`, `profile create --mods`, `profile delete`, `foreign on|off|mod-on|mod-off|set|undo` and `server …` for
  settings, roles, bans and backups.

## 0.9.0 · not released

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
