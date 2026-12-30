<p align="center">
  <img src="docs/images/icon.png" width="112" height="112" alt="Icon of ESL Loader">
</p>

<h1 align="center">ESL Loader</h1>

<p align="center">
  Mods for Enshrouded on Windows: drop the zip into the window, switch it on, play.<br>
  Also runs and manages your own dedicated server.
</p>

<p align="center">
  <a href="https://github.com/yourShika/Enshrouded-Modloader/releases"><b>Download</b></a> ·
  <a href="docs/README.md"><b>Documentation</b></a> ·
  <a href="README.de.md"><b>Deutsch</b></a>
</p>

<p align="center">
  <a href="https://github.com/yourShika/Enshrouded-Modloader/releases"><img alt="Latest release" src="https://img.shields.io/github/v/release/yourShika/Enshrouded-Modloader?label=release&color=D09C4E"></a>
  <img alt="Windows x64" src="https://img.shields.io/badge/platform-Windows%20x64-3F8579">
  <img alt="Enshrouded build 27410447" src="https://img.shields.io/badge/Enshrouded%20build-27410447-3F8579">
  <img alt="Server build 27410843" src="https://img.shields.io/badge/server%20build-27410843-3F8579">
  <a href="LICENSE"><img alt="Non-commercial license" src="https://img.shields.io/badge/license-non--commercial-15211F"></a>
</p>

---

> [!NOTE]
> **How far it is tested:** On 30 December 2026, ESL Loader 0.12.0 and Loot Magnet Server 2.1.0 ran on a real server in AMP
> (Linux with Wine); its owner reports that it works there. A server with many players is not tested. The window of
> 0.12.0 is only tested offline. With 0.11.0 the game was played for several hours alone in a world, with both mods. The game on
> Linux is not tested. ESL Loader was called "Enshrouded Modloader" up to version 0.9.0.

<p align="center">
  <picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/mods-dunkel.png"><img src="docs/images/mods.png" width="49%" alt="Page Mods: Loot Magnet and Minimap Plus are switched on and start with the game"></picture>
  <picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/einstellungen-dunkel.png"><img src="docs/images/einstellungen.png" width="49%" alt="The settings of Minimap Plus with switches, sliders and keys"></picture>
  <picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/nie-einsammeln-dunkel.png"><img src="docs/images/nie-einsammeln.png" width="49%" alt="Loot Magnet, tab Nie einsammeln: search for items that stay on the ground"></picture>
  <picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/server-dunkel.png"><img src="docs/images/server.png" width="49%" alt="Page Übersicht of a running dedicated server: state, players and how friends join"></picture>
</p>
<p align="center"><sub>Mods, settings, items to leave behind and a running server. Drawn by the window's own code without the game, with sample data. The window is in German.</sub></p>

## What it does

ESL Loader starts mods together with the game. It loads them before the game begins its own work, watches over them, and
leaves a mod out next time if the game crashed with it.

**Playing with mods**

- **Drag and drop.** Drop the zip of a mod into the window. You see what will change, press **Installieren** (install), and
  the mod is on. You can take it back.
- **One list.** Every mod has a switch, its settings and a plain word about its state. During the game you see whether it
  really runs, and if not, why.
- **Your own profiles.** A profile remembers which mods are on and how they are set. Name it, tick the mods, done.
- **Play without mods.** One button leaves out all mods of ESL Loader. Your settings and maps stay.

**Your own dedicated server**

- **Set up, start and stop it.** The window shows whether it runs, for how long and how many players are there, and tells
  you what your friends need to join.
- **Roles, passwords, difficulty and more** without editing files. What the server would not accept is not saved.
- **Backups of the world** before every start and whenever you like.

**When something goes wrong**

- **After a crash, just start again.** The loader remembers which mod it was loading or starting and leaves that one out.
  If the game ended in the first 60 seconds without a clear culprit, it first leaves out its line in the main menu. If
  that does not help, it goes back to the mods that worked last, or to none. You can unlock a blocked mod in the window.
- **Missing or damaged files** do not stop the game. It then starts without the mod, or without any mods.
- **Report.** One zip with the state and the loader's logs. Names, paths, Steam numbers and addresses are
  replaced.

**Side by side with others**

- **Shroudtopia, Greeneye Loader and others.** They are recognised with their mods. On one page you switch them on and off,
  change their settings and take the last change back. No mod is started twice.
- **Mods for Shroudtopia 0.1.1** can be loaded too, that part is experimental. What gets along with what:
  [compatibility list](docs/compatibility.md) (German).
- **Another `dinput8.dll`** is never overwritten. There is [a way to run both](docs/loader.md#andere-mods-mit-dinput8dll)
  (German).

**What it leaves alone**

- **No game file is changed.** In the game folder there is one new file, `dinput8.dll`, and one new folder, `esl`. Backups
  are kept in `%LOCALAPPDATA%\EnshroudedModloader`. A file of another loader is changed only when you switch something there,
  and you can take that back.
- **It does not go online.** It downloads nothing, sends nothing and needs no admin rights. Only Steam is asked to start the
  game or to install the server, and links open in your browser when you click them.

## Mods for it

| Mod | What it does | Where it goes |
| --- | --- | --- |
| [Enshrouded Minimap Plus](https://github.com/yourShika/Enshrouded-Minimap-Plus) | A minimap in the game with the markers of the world map and a cave map | the game |
| [Enshrouded Loot Magnet](https://github.com/yourShika/Enshrouded-Loot-Magnet) | Picks up loot by itself, with its own menu and a list of items to leave behind | the game; a separate server part for a dedicated server |

## Install

You need Windows 10 (version 1607 or newer) or 11, x64, Enshrouded from Steam, and for the mods the current Microsoft Visual
C++ 2015-2022 Redistributable (x64). You do not need .NET.

1. Get `ESL-Loader-v0.12.0-x64.msi` from the [latest release](https://github.com/yourShika/Enshrouded-Modloader/releases/latest),
   double-click it and press **Installieren**. ESL Loader is then in the start menu.
   Without an installation: extract `ESL-Loader-v0.12.0-portable.zip` into a folder of its own, not into the game folder, and
   start `EslLoader.exe`.
2. Close Enshrouded. On the page **Mods** press **ESL Loader einrichten** (set up). It finds the game folder through Steam.
3. Drop the zip of each mod into the window, or press **Mod hinzufügen** (add mod). Do not extract it. Take the ones that end
   in `-esl.zip`, not the ones with `shroudtopia` in the name:
   - `Enshrouded-Minimap-Plus-v2.0.0-esl.zip`
   - `Enshrouded-Loot-Magnet-v2.1.0-esl.zip`
4. Do you already use these mods with Shroudtopia? Their settings and cave maps are copied over. Then open
   **Andere Loader** (other loaders) and switch the mod or Shroudtopia off there, otherwise the old one keeps running.
5. Press **Spielen** (play). The mods also run when you start the game in Steam.

The files are not signed, so Windows may ask first: **More info › Run anyway**. Only do that with a file from this page.
The whole guide, also for undoing, removing and installing by hand, is in the packages as a German text
([program](loader/ANLEITUNG-launcher.txt), [by hand](loader/ANLEITUNG-client.txt)).

## Dedicated servers

<p align="center">
  <picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/rollen-dunkel.png"><img src="docs/images/rollen.png" width="49%" alt="Page Rollen: every role has a name, a password and its rights"></picture>
  <picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/fuer-wen-dunkel.png"><img src="docs/images/fuer-wen.png" width="49%" alt="Loot Magnet Server, tab Für wen: one switch for all players, and below it the single players"></picture>
</p>
<p align="center"><sub>Roles with their passwords and rights, and for whom Loot Magnet collects. Sample data.</sub></p>

- The part **Server** in the window finds the dedicated server that Steam installed, or helps you to get it. Give it a name,
  and it is ready: ESL Loader creates the roles with random passwords. Game and server have separate folders, a change to one
  never touches the other.
- **Server stoppen** (stop server) lets the server save first. ESL Loader only stops a server that it started itself.
- The only mod for the server so far is `Enshrouded-Loot-Magnet-Server-v2.1.0-esl.zip`. Drop it into the window like any other
  mod. It collects ground items and enemy corpses for all players, without any set-up, and they install nothing. Under **Für wen?**
  (for whom) you change what it collects, or set single players differently.
- **The server runs somewhere else**, for example in AMP: extract `ESL-Loader-v0.12.0-server.zip` and
  `Enshrouded-Loot-Magnet-Server-v2.1.0-esl.zip` into its folder and start it. The console of the server says what runs, in lines
  with `[ESL Loader]`. On Linux, Wine needs one setting: see the [guide](loader/ANLEITUNG-server.txt) (German).
- Without a window there is also [`esl.exe`](docs/launcher-cli.md) (German).
- The backups of the world are in `esl\backups` in the server folder. Copy them before you delete `esl`.

Everything about the server: [docs/server.md](docs/server.md) (German).

## Good to know

- Back up your world and your character before you use mods.
- Start the game through Steam or ESL Loader, not with `enshrouded.exe` directly.
- ESL Loader has no window and no keys of its own in the game. Which mods want the same key:
  [list of keys](docs/compatibility.md#doppelte-tasten).
- A mod is code with the same rights as the game. A checksum shows that a file is complete, not who made it.
- After a game update these mods stay on and are marked as not tested with that version.
- Something does not work? Try [Troubleshooting](docs/troubleshooting.md), then
  [open an issue](https://github.com/yourShika/Enshrouded-Modloader/issues/new/choose). What changed: [CHANGELOG.md](CHANGELOG.md).

## Documentation

| | |
| --- | --- |
| [Troubleshooting](docs/troubleshooting.md) | what to do when the game or a mod does not start, and where the logs are |
| [The window](docs/launcher.md) | every page, adding mods, profiles, what the states mean, the rules for installing (German) |
| [Dedicated server](docs/server.md) | set up, invite friends, roles, settings, backups of the world (German) |
| [Command line `esl.exe`](docs/launcher-cli.md) | all commands and result codes (German) |
| [Inside the game](docs/loader.md) | start order, files, safe start, limits (German) |
| [Compatibility](docs/compatibility.md) | other loaders and mods, shared file names and keys (German) |
| [Building](docs/building.md) | build, test and pack it yourself |

## For mod authors

A mod is a 64-bit DLL with one exported function, `EslModOpen`, and a description in `esl.mod.json`.

- [sdk/esl_sdk.h](sdk/esl_sdk.h): the interface in plain C, with its rules at the top.
- [Example manifest](tests/fixtures/contracts/examples/esl.mod.json) and its
  [schema](tests/fixtures/contracts/schemas/esl.mod.schema.json).
- [Example settings](tests/fixtures/contracts/examples/esl.settings.json): ESL Loader makes the settings page from this
  file.
- [sdk/esl_shroudtopia_shim.h](sdk/esl_shroudtopia_shim.h): for a mod that already runs with Shroudtopia, so that one DLL
  works in both loaders.
- What the loader checks, and what happens when a mod fails: [docs/loader.md](docs/loader.md#zustände-in-statusjson)
  (German).

## Build

With Visual Studio 2022, Python, the .NET SDK and WiX, everything is built, tested and packed into `dist`:

```powershell
powershell -ExecutionPolicy Bypass -File build-release.ps1
```

Requirements, options and the map of the folders: [docs/building.md](docs/building.md).

## Credits

- [Shroudtopia](https://github.com/s0t7x/shroudtopia) by Miguel Oppermann (MIT). The adapter for its mods uses its
  interface, see [include/SHROUDTOPIA-NOTICE.md](include/SHROUDTOPIA-NOTICE.md).
- The line in the main menu is drawn by code from our two mods, which is based on
  [Enshrouded Minimap](https://github.com/elxokker/Enshrouded-minimap) by elxokker (MIT), see [overlay/NOTICE.md](overlay/NOTICE.md).
- The programs bring the [.NET runtime](https://github.com/dotnet/runtime) (MIT) along, see
  [loader/NOTICE-dotnet.txt](loader/NOTICE-dotnet.txt).

All notices at a glance: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## License

Copyright (c) 2026 yourShika, [non-commercial license](LICENSE), from version 0.11.0 on:

- **Allowed:** use, copy and change it for yourself, free of charge.
- **Only with prior written permission of yourShika:** selling it, paid products or services, work for clients, SaaS and every
  other commercial use. To ask, open an issue.
- Work of others and the files in `sdk/`, with which you make mods for ESL Loader, are under the MIT License.

This is an unofficial fan project. It is not a product of Keen Games and not affiliated with them. Use it at your own
risk.
