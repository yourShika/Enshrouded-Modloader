# Building

Nothing is downloaded and no window opens. The results are written inside the repository folder; the launcher tests also
use a folder in your temp folder and delete it at the end.

## What you need

- Visual Studio 2022 with "Desktop development with C++" (toolset v143).
- Python 3.8 or newer for the tests with the fake game. Without Python they are skipped with a warning.
- The .NET SDK named in [launcher/global.json](../launcher/global.json), exactly this version. Without it there are no
  packages at all, not even the zips of the modloader. Only `-NoZip` works without it.

## Build, test and pack

```powershell
powershell -ExecutionPolicy Bypass -File build-release.ps1                 # everything, packages in dist
powershell -ExecutionPolicy Bypass -File build-release.ps1 -LowPriority    # one process, lowest priority
```

| Option | Effect |
| --- | --- |
| `-LowPriority` | one compiler process at the lowest priority, for example while a game runs |
| `-SkipTests` | builds, checks and packs without the tests |
| `-NoZip` | no packages and no launcher |

The script checks the frozen copy of the SDK (`sdk/SHA256SUMS`), builds the three DLLs, checks their imports, exports and
version, runs the tests, builds the launcher and packs these files into `dist`, each with a `.sha256.txt`:

- `Enshrouded-Launcher-v<version>.zip`
- `Enshrouded-Modloader-v<version>-client.zip`
- `Enshrouded-Modloader-v<version>-server.zip`

The version comes from [version.txt](../version.txt). The same sources and tools give the same packages byte for byte,
also without Git.

Only the launcher: see [launcher.md](launcher.md#bauen-und-testen) (German).

## Tests

All tests run without the game.

| Test | What it checks |
| --- | --- |
| `tests/core_test.cpp` | files, JSON, checksums, choice of the mods, safe start |
| `tests/fakegame_test.py` | starts a small stand-in for the game with the real DLLs |
| `launcher/tests/Esl.Tests` | the rules, the command line and the window without a user interface |
| `launcher/tests/Esl.Views` | draws every page of the window in memory and checks it |

Single tests with the fake game, after a build:

```powershell
python -I tests\fakegame_test.py row_ chain
```

With `ESL_TEST_SHROUDTOPIA_MODS=<folder>` published Shroudtopia mods are tested too, as a copy.

## Folders

| Folder | Content |
| --- | --- |
| `proxy` | `dinput8.dll`: passes DirectInput on to Windows and loads the core |
| `core` | `esl_core.dll`: choice of the mods, safe start, status |
| `adapter` | `esl_shroudtopia.dll`: mods in the format of Shroudtopia |
| `loader` | table of other mods, install guides, version details |
| `launcher` | `EslLauncher.exe` and `esl.exe` (.NET 8), [build and test](launcher.md#bauen-und-testen) (German) |
| `sdk` | interface for mods |
| `include` | mod interface of Shroudtopia with its [notice](../include/SHROUDTOPIA-NOTICE.md) |
| `tests` | tests without the game, [shared cases](../tests/fixtures/resolve/README.md) with the launcher |
