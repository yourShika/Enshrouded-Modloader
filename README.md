<p align="center">
  <img src="docs/images/icon.png" width="112" height="112" alt="Enshrouded Modloader icon">
</p>

<h1 align="center">Enshrouded Modloader</h1>

<p align="center">
  A small mod loader for Enshrouded on Windows, for the game and for the dedicated server.<br>
  With a launcher window for mods, profiles and settings, and a command line.
</p>

<p align="center">
  <a href="https://github.com/yourShika/Enshrouded-Modloader/releases"><b>Download</b></a> ·
  <a href="docs/README.md"><b>Documentation</b></a> ·
  <a href="README.de.md"><b>Deutsch</b></a>
</p>

<p align="center">
  <a href="CHANGELOG.md"><img alt="Version 0.9.0" src="https://img.shields.io/badge/version-0.9.0-D09C4E"></a>
  <img alt="Windows x64" src="https://img.shields.io/badge/platform-Windows%20x64-3F8579">
  <img alt="Game build 27410447" src="https://img.shields.io/badge/game%20build-27410447-3F8579">
  <img alt="Server build 27410843" src="https://img.shields.io/badge/server%20build-27410843-3F8579">
  <a href="LICENSE"><img alt="MIT license" src="https://img.shields.io/badge/license-MIT-15211F"></a>
</p>

---

> [!NOTE]
> **Not released yet.** Version 0.9.0 of the modloader and version 2.0.0 of its two mods are on `main`, without a
> download so far. The offline tests pass, and the game was started with them up to the main menu. Playing in a world is
> still open. The server part never ran with real players. Linux, Wine, Proton and AMP are not tested. The newest
> download of the mods is 1.0.0, for Shroudtopia 0.1.1 only:
> [Minimap Plus](https://github.com/yourShika/Enshrouded-Minimap-Plus/releases/tag/v1.0.0) and
> [Loot Magnet](https://github.com/yourShika/Enshrouded-Loot-Magnet/releases/tag/v1.0.0).

<p align="center">
  <picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/mods-dunkel.png"><img src="docs/images/mods.png" width="49%" alt="Launcher, page Mods: Loot Magnet and Minimap Plus are switched on in the profile Beide"></picture>
  <picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/einstellungen-dunkel.png"><img src="docs/images/einstellungen.png" width="49%" alt="Launcher, page Einstellungen: the settings of Minimap Plus for one profile"></picture>
  <picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/ausschluesse-dunkel.png"><img src="docs/images/ausschluesse.png" width="49%" alt="Launcher, page Ausschlüsse: search for items that Loot Magnet leaves on the ground"></picture>
  <picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/server-dunkel.png"><img src="docs/images/server.png" width="49%" alt="Launcher with a running dedicated server and the buttons to restart and stop it"></picture>
</p>
<p align="center"><sub>Mods, settings, exclusions and a running server. Drawn by the launcher's own window code without the game, with sample data. The window is in German.</sub></p>

## What it does

A mod loader starts mods together with the game. This one loads them before the game begins its own work, watches over
them, and leaves a mod out next time if the game crashed with it.

**Playing with mods**

- **Launcher window.** Install mods from their zip files, switch them on and off, change their settings and start the
  game. Every installation shows a preview first and can be undone.
- **Profiles.** A profile remembers which mods are on and how they are set. Pick one and start. Ready-made ones are
  `Beide` (both mods), `Nur Minimap`, `Nur Loot` and `Vanilla` (no mods).
- **Start without mods.** One button leaves out everything the loader brings. Your settings and maps stay. If another
  loader is still active, the launcher tells you.
- **What really runs.** During the game the launcher shows for each mod whether it is loaded, and if not, why.

**When something goes wrong**

- **After a crash, just start again.** The loader remembers which mod it was loading or starting and leaves that one out.
  If the game ended in the first 60 seconds without a clear culprit, it goes back to the mods that worked last, or to
  none. You can release a blocked mod in the launcher.
- **Missing or damaged files** do not stop the game. It then starts without the mod, or without any mods.
- **Diagnosis report.** One zip with the state and the loader's logs. Names, paths, Steam numbers and addresses are
  replaced.

**Side by side with others**

- **Shroudtopia and other mods.** The loader recognises Shroudtopia and other known mods and does not start the same mod
  twice. Mods in the format of Shroudtopia 0.1.1 can be loaded too, that part is experimental. What gets along with
  what: [compatibility list](docs/kompatibilitaet.md) (German).
- **Another `dinput8.dll`** is never overwritten. There is [a way to run both](docs/loader.md#andere-mods-mit-dinput8dll)
  (German).

**What it leaves alone**

- **No game file is changed.** In the game folder there is one new file, `dinput8.dll`, and one new folder, `esl`. The
  launcher keeps its backups in `%LOCALAPPDATA%\EnshroudedModloader`. It changes a file of another loader only after you
  agreed, and can take that back.
- **It does not go online.** It downloads nothing, sends nothing and needs no admin rights.

## Mods for it

| Mod | What it does | Where it goes |
| --- | --- | --- |
| [Enshrouded Minimap Plus](https://github.com/yourShika/Enshrouded-Minimap-Plus) | A minimap in the game with the markers of the world map and a cave map | the game |
| [Enshrouded Loot Magnet](https://github.com/yourShika/Enshrouded-Loot-Magnet) | Picks up loot by itself, with its own menu and an exclusion list | the game; a separate server part for a dedicated server |

## Install

You need Windows 10 or 11 (x64), Enshrouded from Steam, the
[.NET Desktop Runtime 8 (x64)](https://dotnet.microsoft.com/download/dotnet/8.0) for the launcher, and the current
Microsoft Visual C++ 2015-2022 Redistributable (x64) for the mods.

1. Close Enshrouded. Extract `Enshrouded-Launcher-v0.9.0.zip` into a folder of its own, not into the game folder, and
   start `EslLauncher.exe`, not as administrator.
2. Choose **Spielclient** (the game) at the top. The launcher shows the game folder it found through Steam.
3. Open **Pakete** (packages) and press **Paket installieren …**. Install `Enshrouded-Modloader-v0.9.0-client.zip` first,
   then the zip of each mod. Do not extract these. Take the ones that end in `-esl.zip`, not the ones with
   `shroudtopia` in the name:
   - `Enshrouded-Minimap-Plus-v2.0.0-esl.zip`
   - `Enshrouded-Loot-Magnet-v2.0.0-esl.zip`
4. Do you already use these mods with Shroudtopia? Their settings and cave maps are copied over. Then open
   **Andere Loader** (other loaders) and press **Shroudtopia ausschalten …**. This switches off all mods that Shroudtopia
   loads. You can undo it there.
5. Pick a profile and press **Mit Profil starten** (start with profile). After that the profile also applies when you
   start the game in Steam.

The launcher is not signed, so Windows may ask first: **More info › Run anyway**. Only do that with a zip from this page.
The whole guide, also for undoing, removing and installing by hand, is in the zip files as a German text
([launcher](loader/ANLEITUNG-launcher.txt), [by hand](loader/ANLEITUNG-client.txt)).

## Dedicated servers

<p align="center">
  <picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/freigaben-dunkel.png"><img src="docs/images/freigaben.png" width="70%" alt="Launcher, page Freigaben: what the server may collect and for which players"></picture>
</p>
<p align="center"><sub>For whom the server collects. Drawn by the launcher's own window code, with sample data.</sub></p>

- Choose **Dedicated Server** at the top of the launcher and install `Enshrouded-Modloader-v0.9.0-server.zip` into the
  folder with `enshrouded_server.exe`. Game and server have separate folders, a change to one never touches the other.
- The only mod for the server is `Enshrouded-Loot-Magnet-Server-v2.0.0-esl.zip`. It collects for nobody until you allow
  it for a player who agreed, on the page **Freigaben** (permissions).
- Start it the first time with **Server starten** (start server). Until then the mods are off. After that the profile also
  applies when you start the server another way.
- **Geordnet stoppen** (clean stop) lets the server save and gives it 90 seconds. The launcher only stops a server that it
  started itself.
- Without a window: use [`esl.exe`](docs/launcher-cli.md), or copy the files by hand, which needs no .NET
  ([server guide](loader/ANLEITUNG-server.txt), German).

## Good to know

- Back up your world and your character before you use mods.
- Start the game through Steam or the launcher, not with `enshrouded.exe` directly.
- The loader has no window and no keys of its own in the game. Which mods want the same key:
  [list of keys](docs/kompatibilitaet.md#doppelte-tasten).
- A mod is code with the same rights as the game. A checksum shows that a file is complete, not who made it.
- After a game update these mods stay on and are marked as not tested with that version.
- Something doesn't work? [docs/troubleshooting.md](docs/troubleshooting.md). What changed: [CHANGELOG.md](CHANGELOG.md).

## Documentation

| | |
| --- | --- |
| [Troubleshooting](docs/troubleshooting.md) | what to do when the game or a mod does not start, and where the logs are |
| [The launcher](docs/launcher.md) | every page of the window, the rules for installing, what the states mean (German) |
| [Command line `esl.exe`](docs/launcher-cli.md) | all commands and result codes (German) |
| [The loader](docs/loader.md) | start order, files, safe start, limits (German) |
| [Compatibility](docs/kompatibilitaet.md) | other loaders and mods, shared file names and keys (German) |
| [Building](docs/building.md) | build, test and pack it yourself |

## For mod authors

A mod is a 64-bit DLL with one exported function, `EslModOpen`, and a description in `esl.mod.json`.

- [sdk/esl_sdk.h](sdk/esl_sdk.h): the interface in plain C, with its rules at the top.
- [Example manifest](tests/fixtures/contracts/examples/esl.mod.json) and its
  [schema](tests/fixtures/contracts/schemas/esl.mod.schema.json).
- [Example settings](tests/fixtures/contracts/examples/esl.settings.json): the launcher makes the settings page from this
  file.
- [sdk/esl_shroudtopia_shim.h](sdk/esl_shroudtopia_shim.h): for a mod that already runs with Shroudtopia, so that one DLL
  works in both loaders.
- What the loader checks, and what happens when a mod fails: [docs/loader.md](docs/loader.md#zustände-in-statusjson)
  (German).

## Build

With Visual Studio 2022, Python and the .NET SDK, everything is built, tested and packed into `dist`:

```powershell
powershell -ExecutionPolicy Bypass -File build-release.ps1
```

Requirements, options and the map of the folders: [docs/building.md](docs/building.md).

## Credits

- [Shroudtopia](https://github.com/s0t7x/shroudtopia) by Miguel Oppermann (MIT). The adapter for its mods uses its
  interface, see [include/SHROUDTOPIA-NOTICE.md](include/SHROUDTOPIA-NOTICE.md).
- The launcher contains parts of the [.NET runtime](https://github.com/dotnet/runtime) (MIT), see
  [loader/NOTICE-dotnet.txt](loader/NOTICE-dotnet.txt).

## License

MIT, © 2026 yourShika, see [LICENSE](LICENSE).

This is an unofficial fan project. It is not a product of Keen Games and not affiliated with them. Use it at your own
risk.
