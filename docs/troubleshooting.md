# Troubleshooting

The window of ESL Loader is in German. This page uses its labels as you see them, with the English meaning in brackets.

- [ESL Loader does not start](#esl-loader-does-not-start)
- [ESL Loader does not find the game](#esl-loader-does-not-find-the-game)
- [A package is refused](#a-package-is-refused)
- [The game starts, but a mod does not](#the-game-starts-but-a-mod-does-not)
- [The game crashes](#the-game-crashes)
- [Dedicated server](#dedicated-server)
- [Undo and remove](#undo-and-remove)
- [Logs and the report](#logs)

## ESL Loader does not start

- It needs Windows 10 version 1607 or newer, x64. It brings .NET along, you do not have to install it.
- With the portable zip: extract the whole zip into a folder of its own first, then start `EslLoader.exe` there.
- Windows warns about an unknown program because it is not signed: **More info › Run anyway**. Only do that if the file is
  from the page of this project.
- Do not run it as administrator. It then refuses to start the game, because the game must not get those rights.

## ESL Loader does not find the game

Press **Ordner wählen …** (choose folder) and take the folder with `enshrouded.exe`, or with `enshrouded_server.exe` for a
server. The button is also under **Hilfe › Installation** (help). The version of a copy outside Steam is only recognised for the tested builds 27410447 (game) and 27410843
(server).

## A package is refused

| What it is about | What to do |
| --- | --- |
| the package of Minimap Plus or Loot Magnet for Shroudtopia | take the zip that ends in `-esl.zip` |
| the zip was extracted, or a folder was dropped | drop the zip file itself |
| the package of another loader, for example Shroudtopia | extract it into the folder of the game or server; it then appears under **Andere Loader** (other loaders) |
| another mod with the same id is installed | remove that one first, if you want to change |
| an older version than the installed one | not refused, but you are asked: **Trotzdem installieren** (install anyway) |
| the checksum does not fit | download the zip again; a `.sha256.txt` next to it must belong to it |
| the game or the server is running | close it first |
| a mod for the wrong side | a mod for the game does not go on the server, and the other way round |
| a `dinput8.dll` of another mod is in the way | see below |

**Another `dinput8.dll`:** it belongs to another mod and is never overwritten. To use both, rename it, for example to
`other.dll`, and put a text file `dinput8-chain.ini` next to it with these two lines:

```ini
[Chain]
other.dll
```

Then set ESL Loader up again (**Hilfe › Installation**). Whether the other mod works that way is not tested. More:
[loader.md](loader.md#andere-mods-mit-dinput8dll) (German).

## The game starts, but a mod does not

Look at the page **Mods** while the game runs. It names the state of each mod, the reason and what helps.

- **Pausiert** (paused): the mod is on, but no mod starts at the moment. After **Ohne Mods spielen** (play without mods)
  this stays so until you press **Mit Mods spielen** (play with mods), switch a mod on or choose another profile. Without the
  window: `esl mods on`.
- **Ab dem nächsten Start** (from the next start on): you switched this mod while the game was running. Restart the game.
- **Konflikt** (conflict): another mod or loader does the same. If Shroudtopia still loads the old copy, open **Andere
  Loader** (other loaders) and switch the mod or Shroudtopia off there. You can take that back. Only one mod may collect loot
  by itself.
- **Fehler** (error): often a file is missing or was changed. Install the mod again. Minimap Plus, Loot Magnet and mods
  in the format of Shroudtopia also need the current Microsoft Visual C++ 2015-2022 Redistributable (x64).
- **nicht geprüft** (not tested): the mod was not tested with your game version. That alone does not stop it.
- **No new log at all?** Then the loader did not run. `dinput8.dll` or `esl\loader\esl_core.dll` is missing or damaged.
  Press **Reparieren** (repair) under **Hilfe › Installation**.
- **A key does nothing or does two things:** another mod may use the same key, see the
  [list of keys](compatibility.md#doppelte-tasten) (German). You can change the key with **Einstellungen** (settings) next to the mod.
- **Settings are not accepted:** settings, profiles and lists may be 1 MB at most.

All states with their meaning: [launcher.md](launcher.md#was-neben-einer-mod-steht) and, for `status.json`,
[loader.md](loader.md#zustände-in-statusjson) (both German).

## The game crashes

1. Start it once more. The loader leaves out the mod that was being loaded or started.
2. The page **Mods** names the reason. **Sperre aufheben** (release) tries the mod again. A new version of the mod is
   also tried again.
3. If that does not help: **Ohne Mods spielen**.

Good to know:

- If the game ends in its first 60 seconds without a clear culprit, the next start uses only the mods that worked last,
  or none. Ending it with the Task Manager in that time looks the same to the loader.
- Start through Steam or ESL Loader. If you start `enshrouded.exe` directly, the game quits at once and Steam starts it
  again.
- If a mod fails while its DLL is loaded, the game can hang for about a minute. You may end it; the next start leaves the
  mod out.
- Still trouble without mods? EML and ShroudForge change the game file `enshrouded.kfc`, and this stays when their DLLs
  are gone. Only the file check of Steam restores it.

Every case of the safe start: [loader.md](loader.md#sicherer-start) (German).

## Dedicated server

- **It goes off by itself.** The page **Übersicht** (overview) of the server names the reason if it is known. More:
  [server.md](server.md#wenn-der-server-gleich-wieder-ausgeht) (German).
- **Loot Magnet collects for nobody.** From version 2.1.0 on it collects for all players by itself. If it does not, open
  **Einstellungen** (settings) next to the mod, tab **Für wen?** (for whom): the switch **Für alle Spieler** (for all players) has to
  be on, and a notice on top says if something else is in the way. Settings of 2.0.0 keep their meaning, so there the switch is off.
  Without the window, look for the line `Sammelt für ...` in the console of the server, or delete
  `esl\config\standard\loot_mod_server\loot_server_settings.json` while the server is off: the mod then makes a new one for everybody.
- **It collects for one player, but not for another.** Loose items only come to players who have the automatic pickup of the game
  switched on. For enemies, chests and plants, the role of the player needs the
  rights to use chests and workstations, to change the world and to build in bases. Guests and visitors do not have them.
- **Nothing about ESL Loader in the console.** From 0.12.0 on, a server prints lines with `[ESL Loader]`, also in AMP. If there are
  none and `esl\logs\esl-server.log` is missing, the loader did not start. On Linux, Wine needs one setting for that:
  [guide](../loader/ANLEITUNG-server.txt) (German), step 4.
- **Server startet …** (starting): the world is loading, so it cannot be stopped yet. Wait a moment.
- **Stopping takes a while.** The server gets one signal and 90 seconds to save. **Sofort beenden …** (end at once) does
  not save, the last changes can be lost.
- **ESL Loader cannot stop the server.** It only stops a server that it started itself.
- **One server profile per world.** Otherwise the settings of Loot Magnet also apply in the other world.
- **AMP and Linux:** On 30 December 2026, ESL Loader 0.12.0 and Loot Magnet Server 2.1.0 ran on a real server in AMP (Linux with
  Wine); its owner reports that it works there. A server with many players is not tested. Wine loads a `dinput8.dll` of
  a program only with the setting `native,builtin` for `dinput8`, see the guide above.

## Undo and remove

- **Last installation or removal:** **Hilfe › Installation**, **Zurücknehmen …** (take back). Pressed again, it brings the
  change back.
- **Shroudtopia on again:** switch it on under **Andere Loader**.
- **Remove everything:** close the game. If you switched Shroudtopia off here and want it back, do the step above first.
  Then **Hilfe › Installation**, **Entfernen …** (remove) for each mod, and for ESL Loader last. Close the window and delete
  the folder `esl` in the game folder. It only holds your profiles, settings, maps and logs. Uninstall the program under
  "Apps" in the settings of Windows, or delete the extracted folder. The backups are in
  `%LOCALAPPDATA%\EnshroudedModloader`.
- **Installed by hand:** delete `dinput8.dll` and the folder `esl`. Copy `esl\config` and `esl\data` before that if you
  want to keep your settings and maps.

> [!IMPORTANT]
> On a server, the folder `esl` also holds the backups of your world, in `esl\backups`. Copy them somewhere else before you
> delete it.

## Logs

| File in the game or server folder | Content |
| --- | --- |
| `esl\logs\esl-client.log`, `esl-server.log` | every step of the last start; older ones end in `.1` to `.9` |
| `esl\state\status.json` | what this start really did, with the state of each mod |

**Hilfe › Protokoll** (log) shows the logs. **Hilfe › Bericht**, **Bericht speichern …** (save report) packs the state, the profiles
and the logs of the loader into one zip and replaces names, paths, Steam names and numbers, addresses, the server name,
passwords and player keys. Without the window: `esl diag report.zip`.

**Before you post a log or a report, look into it** and remove personal data: your Windows user name in paths, names of
players, server names, addresses and Steam numbers.

Then open an issue: [bug report](https://github.com/yourShika/Enshrouded-Modloader/issues/new/choose).
