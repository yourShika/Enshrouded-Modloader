# Troubleshooting

The launcher window is in German. This page uses its labels as you see them, with the English meaning in brackets.

- [The launcher does not start](#the-launcher-does-not-start)
- [The launcher does not find the game](#the-launcher-does-not-find-the-game)
- [A package is refused](#a-package-is-refused)
- [The game starts, but a mod does not](#the-game-starts-but-a-mod-does-not)
- [The game crashes](#the-game-crashes)
- [Dedicated server](#dedicated-server)
- [Undo and remove](#undo-and-remove)
- [Logs and the report](#logs)

## The launcher does not start

- Mostly the [.NET Desktop Runtime 8 (x64)](https://dotnet.microsoft.com/download/dotnet/8.0) is missing.
- Windows warns about an unknown program because the launcher is not signed: **More info › Run anyway**. Only do that if
  the zip is from the page of this project.
- Do not run it as administrator. It then refuses to start the game, because the game must not get those rights.

## The launcher does not find the game

Press **Ordner wählen …** (choose folder) and take the folder with `enshrouded.exe`, or with `enshrouded_server.exe` for a
server. The version of a copy outside Steam is only recognised for the tested builds 27410447 (game) and 27410843
(server).

## A package is refused

| What it is about | What to do |
| --- | --- |
| the package of Minimap Plus or Loot Magnet for Shroudtopia | take the zip that ends in `-esl.zip` |
| the zip was extracted, or a folder was chosen | choose the zip file itself |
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

Then install the modloader again. Whether the other mod works that way is not tested. More:
[loader.md](loader.md#andere-mods-mit-dinput8dll) (German).

## The game starts, but a mod does not

Look at the page **Mods** while the game runs. It names the state of each mod, the reason and what helps.

- **First start.** After the installation the mods are off. Press **Mit Profil starten** (start with profile), or **Server
  starten** (start server) for a server, once. After that the profile also applies when you start in Steam or start the
  server another way. Without the window, `esl profile use <id>` switches them on; add `--side server`
  for a server.
- **Ohne Mods starten** (start without mods) stays that way until you press **Mit Profil starten** or choose another
  profile.
- **wartet auf Neustart** (waits for a restart): something else is running than what is chosen now. Restart the game.
- **Konflikt** (conflict): another mod or loader does the same. If Shroudtopia still loads the old copy, open **Andere
  Loader** (other loaders) and press **Shroudtopia ausschalten …**. This switches off all mods of Shroudtopia and can be
  undone there. Only one mod may collect loot by itself.
- **Fehler** (error): often a file is missing or was changed. Install the mod again. Minimap Plus, Loot Magnet and mods
  in the format of Shroudtopia also need the current Microsoft Visual C++ 2015-2022 Redistributable (x64).
- **nicht geprüft** (not tested): the mod was not tested with your game version. That alone does not stop it.
- **No new log at all?** Then the loader did not run. `dinput8.dll` or `esl\loader\esl_core.dll` is missing or damaged.
  **Diagnose** checks the installed files; install the modloader again.
- **A key does nothing or does two things:** another mod may use the same key, see the
  [list of keys](kompatibilitaet.md#doppelte-tasten) (German). You can change the key under **Einstellungen** (settings).
- **Settings are not accepted:** settings, profiles and lists may be 1 MB at most.

All states with their meaning: [launcher.md](launcher.md#was-die-zustände-bedeuten) and, for `status.json`,
[loader.md](loader.md#zustände-in-statusjson) (both German).

## The game crashes

1. Start it once more. The loader leaves out the mod that was being loaded or started.
2. The page **Mods** names the reason. **Sperre aufheben** (release) tries the mod again. A new version of the mod is
   also tried again.
3. If that does not help: **Ohne Mods starten**.

Good to know:

- If the game ends in its first 60 seconds without a clear culprit, the next start uses only the mods that worked last,
  or none. Ending it with the Task Manager in that time looks the same to the loader.
- Start through Steam or the launcher. If you start `enshrouded.exe` directly, the game quits at once and Steam starts it
  again.
- If a mod fails while its DLL is loaded, the game can hang for about a minute. You may end it; the next start leaves the
  mod out.
- Still trouble without mods? EML and ShroudForge change the game file `enshrouded.kfc`, and this stays when their DLLs
  are gone. Only the file check of Steam restores it.

Every case of the safe start: [loader.md](loader.md#sicherer-start) (German).

## Dedicated server

- **It collects for nobody.** That is the default. Allow it for a player who agreed, under **Freigaben** (permissions). It
  also collects nothing while its server part is off or set to **Nur beobachten** (only watch).
- **Server startet noch** (still starting): the world is loading, so no stop signal is sent yet. Wait and try again.
- **Stopping takes a while.** The server gets one signal and 90 seconds to save. **Sofort beenden …** (end at once) does
  not save, the last changes can be lost.
- **The launcher cannot stop the server.** It only stops a server that it started itself.
- **One server profile per world.** Otherwise the permissions also apply in the other world.
- **Linux, Wine, Proton and AMP are not tested.** Wine loads a `dinput8.dll` of a program only with
  `WINEDLLOVERRIDES="dinput8=n,b"`.

## Undo and remove

- **Last installation or removal:** **Pakete** (packages), **Rückgängig …** (undo). Pressed again, it brings the change
  back.
- **Shroudtopia on again:** **Andere Loader**, **Änderung zurücknehmen …** (take the change back).
- **Remove everything:** close the game. If you switched Shroudtopia off here and want it back, do the step above first.
  Then **Pakete**, **Entfernen …** (remove) for each mod, and for the modloader last. Close the launcher and delete the
  folder `esl` in the game folder. It only holds your profiles, settings, maps and logs. The backups are in
  `%LOCALAPPDATA%\EnshroudedModloader`.
- **Installed by hand:** delete `dinput8.dll` and the folder `esl`. Copy `esl\config` and `esl\data` before that if you
  want to keep your settings and maps.

## Logs

| File in the game or server folder | Content |
| --- | --- |
| `esl\logs\esl-client.log`, `esl-server.log` | every step of the last start; older ones end in `.1` to `.9` |
| `esl\state\status.json` | what this start really did, with the state of each mod |

The page **Protokoll** (log) shows the logs. **Diagnose**, **Bericht speichern …** (save report) packs the state, the profiles
and the logs of the loader into one zip and replaces names, paths, Steam names and numbers, addresses, the server name,
passwords and player keys. Without the window: `esl diag report.zip`.

**Before you post a log or a report, look into it** and remove personal data: your Windows user name in paths, names of
players, server names, addresses and Steam numbers.

Then open an issue: [bug report](https://github.com/yourShika/Enshrouded-Modloader/issues/new/choose).
