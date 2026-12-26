# Building

Nothing is downloaded and no window opens. The results are written inside the repository folder; the launcher tests also
use a folder in your temp folder and delete it at the end.

## What you need

- Visual Studio 2022 with "Desktop development with C++" (toolset v143).
- Python 3.8 or newer for the tests with the fake game. Without Python they are skipped with a warning.
- The .NET SDK named in [launcher/global.json](../launcher/global.json), exactly this version, for the programs.
- The packages of the .NET runtime in your NuGet folder (`%USERPROFILE%\.nuget\packages`), in the version of
  `RuntimeFrameworkVersion` in [launcher/Directory.Build.props](../launcher/Directory.Build.props):
  `microsoft.netcore.app.runtime.win-x64` and `microsoft.windowsdesktop.app.runtime.win-x64`. With
  `microsoft.netcore.app.crossgen2.win-x64` the programs start faster.
- [WiX](https://wixtoolset.org) 6.0.2 for the MSI. `-NoMsi` works without it.
- `-NoZip` builds and tests the four DLLs and needs none of the last three points.

The build itself downloads nothing. If the runtime packages are missing, publish any empty WPF project once for `win-x64`
with `--self-contained` and the SDK above, in a folder without our `NuGet.config`. WiX comes with
`dotnet tool install --global wix --version 6.0.2` and `wix extension add -g WixToolset.UI.wixext/6.0.2`.

## Build, test and pack

```powershell
powershell -ExecutionPolicy Bypass -File build-release.ps1                 # everything, packages in dist
powershell -ExecutionPolicy Bypass -File build-release.ps1 -LowPriority    # one process, lowest priority
powershell -ExecutionPolicy Bypass -File build-release.ps1 -LootMagnetServer Enshrouded-Loot-Magnet-Server-v2.0.0-esl.zip
```

| Option | Effect |
| --- | --- |
| `-LowPriority` | one compiler process at the lowest priority, for example while a game runs |
| `-SkipTests` | builds, checks and packs without the tests |
| `-NoZip` | no packages and no programs |
| `-NoMsi` | everything but the MSI |
| `-LootMagnetServer <zip>` | also packs the ready-made set for a server, with the server part of Loot Magnet from this zip |

The script checks the frozen copy of the SDK (`sdk/SHA256SUMS`), builds the four DLLs, checks their imports, exports and
version, runs the tests, builds the programs and packs these files into `dist`, each with a `.sha256.txt`:

| File | Content |
| --- | --- |
| `ESL-Loader-v<version>-x64.msi` | the programs as an installation for the current user |
| `ESL-Loader-v<version>-portable.zip` | the same files without an installation |
| `ESL-Loader-v<version>-client.zip` | the loader for the game, to copy by hand; also inside the programs |
| `ESL-Loader-v<version>-server.zip` | the loader for a server, to copy by hand; also inside the programs |
| `ESL-Loader-v<version>-server-loot-magnet.zip` | loader, Loot Magnet Server and settings, to unpack into a server folder; only with `-LootMagnetServer` |

The version comes from [version.txt](../version.txt). The same sources and tools give the same zips byte for byte, also
without Git. The MSI contains the same files, but Windows Installer writes a new number and the time into each MSI.

`installer/build-msi.ps1` checks the MSI without installing it: the rules of Windows Installer, the checksums of all files
in an unpacked copy, and `esl.exe` from this copy with no .NET to be found. The pages of the installation are not seen by
any test.

`installer/art.py` draws the icon and the pictures of the installation again (needs Python with Pillow). The results are
part of the repository.

Only the programs: see [launcher.md](launcher.md#bauen-und-testen) (German).

## Tests

All tests run without the game.

| Test | What it checks |
| --- | --- |
| `tests/core_test.cpp` | files, JSON, checksums, choice of the mods, safe start |
| `tests/fakegame_test.py` | starts a small stand-in for the game with the real DLLs, also with the files of the ready-made server set |
| `tests/overlay_gpu.cpp` | draws the line of the main menu on a real GPU and reads it back; by hand, see the top of the file |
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
| `overlay` | `esl_overlay.dll`: Vulkan layer that draws the line in the main menu. After a change of a shader run `overlay/shaders/build_shaders.py` (needs `glslc` of the Vulkan SDK) |
| `adapter` | `esl_shroudtopia.dll`: mods in the format of Shroudtopia |
| `loader` | table of other mods, install guides, version details |
| `launcher` | `EslLoader.exe` and `esl.exe` (.NET 10), [build and test](launcher.md#bauen-und-testen) (German) |
| `installer` | the MSI, its pictures, the icon and the settings of the ready-made server set |
| `sdk` | interface for mods |
| `include` | mod interface of Shroudtopia with its [notice](../include/SHROUDTOPIA-NOTICE.md) |
| `tests` | tests without the game, [shared cases](../tests/fixtures/resolve/README.md) with the launcher |
