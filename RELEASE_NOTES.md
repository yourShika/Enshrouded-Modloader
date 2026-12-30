# ESL Loader v0.12.0

A dedicated server needs no set-up any more: extract two zips into the server folder, start the server, and Loot Magnet collects
for all players. The window has one switch for all players, and the console of the server says what runs.

**Deutsch:** Anleitung und Bilder auf der [deutschen Seite](https://github.com/yourShika/Enshrouded-Modloader/blob/main/README.de.md).

**How far it is tested:** On 30 December 2026, ESL Loader 0.12.0 and Loot Magnet Server 2.1.0 ran on a real server in AMP (Linux
with Wine); its owner reports that it works there. A server with many players is not tested. On a copy of the server
program under Windows without players, the start on a clean server, the update from 0.11.0 with the old settings kept, the loader
lines in the console and a clean stop are proven too. The window of 0.12.0 is only tested offline. The game on Linux is not
tested. Back up your world and your character first.

## What is new

**Dedicated server**

- `ESL-Loader-v0.12.0-server.zip` and `Enshrouded-Loot-Magnet-Server-v2.1.0-esl.zip` go into the server folder, also in AMP. No
  profile and no other file has to be written.
- Without `esl\state\mode.json`, all mods for the server in `esl\mods` are on, with the profile "standard". A `mode.json` that
  exists keeps its meaning, and in the game nothing changes: without the file, no mods.
- The loader writes to the console of the server, which AMP shows, in lines with `[ESL Loader]`: which mods it starts, whether
  they run, what they say about their state, and all warnings and errors. Names, player keys and addresses are not in it.

**Window and `esl.exe`**

- **Für wen?** (for whom) has one switch for all players on top, with what is collected, from how far and what stays on the
  ground. Below it are the single players: for each one the setting for all counts until you give him his own, and one click goes
  back.
- Switching a player on asks nothing any more.
- A server folder without a profile is shown as it is: all mods on. The first change writes the profile and keeps what was on.
- The zip of a mod may also have its files below `esl/mods/<id>/`, ready to be extracted into the folder of a server.
- `esl players everyone on|off` and `esl players reset <key>` are new. `esl players enable` works without
  `--confirmed-by-player` and still accepts it.
- With Loot Magnet Server 2.0.0 everything stays as it was: it only collects for the players that you switch on.

## Install

You need Windows 10 (version 1607 or newer) or 11, x64, Enshrouded from Steam, and for the mods the current Microsoft Visual
C++ 2015-2022 Redistributable (x64).

1. Double-click `ESL-Loader-v0.12.0-x64.msi` and press **Installieren**. The file is not signed, so Windows may ask first:
   **More info › Run anyway**. .NET is not needed.
2. Close Enshrouded, open ESL Loader and press **ESL Loader einrichten** on the page **Mods**.
3. Drop the zips of the mods into the window. Take the ones that end in `-esl.zip`:
   [Minimap Plus 2.0.0](https://github.com/yourShika/Enshrouded-Minimap-Plus/releases/tag/v2.0.0) and
   [Loot Magnet 2.1.0](https://github.com/yourShika/Enshrouded-Loot-Magnet/releases/tag/v2.1.0).
4. Press **Spielen**. The upper right corner of the main menu then says how many mods run.

If the mods still run with Shroudtopia, switch them off there on the page **Andere Loader**.

## Install on a server

For a server that runs elsewhere, for example in AMP. If the server runs on your PC, use the program above.

1. Stop the server and back up its world.
2. Extract `ESL-Loader-v0.12.0-server.zip` and `Enshrouded-Loot-Magnet-Server-v2.1.0-esl.zip` (from the
   [Loot Magnet release](https://github.com/yourShika/Enshrouded-Loot-Magnet/releases/tag/v2.1.0)) into the server folder, where
   `enshrouded_server.exe` is.
3. Only on Linux, also in AMP: Wine needs one setting, see the
   [guide](https://github.com/yourShika/Enshrouded-Modloader/blob/main/loader/ANLEITUNG-server.txt) (German), step 4.
4. Start the server. The console says what runs, in lines with `[ESL Loader]`.

## Coming from 0.11.0

- **Program:** run the new MSI, or extract the new portable zip. Your mods, profiles and settings stay. If the window says that
  the game or server folder still has an older ESL Loader, press **Aktualisieren** (update).
- **Server by hand:** stop the server and extract the new zips over the old files.
- **From the server package with Loot Magnet inside:** your profile and settings stay, so Loot Magnet keeps collecting only for
  the players you listed. How to collect for everybody is in the
  [guide](https://github.com/yourShika/Enshrouded-Modloader/blob/main/loader/ANLEITUNG-server.txt) (German).

All changes: [CHANGELOG.md](https://github.com/yourShika/Enshrouded-Modloader/blob/main/CHANGELOG.md).

## Files

| File | For |
|---|---|
| `ESL-Loader-v0.12.0-x64.msi` | most people: installs the program |
| `ESL-Loader-v0.12.0-portable.zip` | the same without an installation: extract into a folder of its own, not into the game folder |
| `ESL-Loader-v0.12.0-client.zip` | only the loader for the game, to set up by hand |
| `ESL-Loader-v0.12.0-server.zip` | only the loader for a dedicated server, to set up by hand |

The server package with Loot Magnet inside no longer exists, because each mod now has its own zip in its own repository.

The SHA-256 of each file is in the `.sha256.txt` file next to it.

## License

Free for non-commercial use. Selling it or any other commercial use needs the prior written permission of yourShika, see
[LICENSE](https://github.com/yourShika/Enshrouded-Modloader/blob/main/LICENSE). An unofficial fan project, not affiliated with
Keen Games. Use it at your own risk.
