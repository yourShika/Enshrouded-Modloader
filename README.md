# Enshrouded Modloader

Ein kleiner Modloader für Enshrouded (Windows, x64), für den Spielclient und den Dedicated Server.
Er startet Mods, bevor das Spiel seine eigene Arbeit beginnt, passt auf sie auf und lässt einen Mod
beim nächsten Start weg, wenn das Spiel mit ihm abgestürzt ist.

**Stand:** Version 0.9.0, eine Vorabversion. Am 24.12.2026 lief sie im echten Spiel (Build 27410447) mit
Minimap Plus und Loot Magnet bis ins Hauptmenü und auf einer Kopie des Dedicated Servers (Build 27410843),
ohne Mod und mit Loot Magnet Server, aber ohne Spieler. **Noch nicht geprüft:** das Spielen in einer Welt, der
Server-Teil von Loot Magnet mit echten Spielern, Linux und AMP.

- [Launcher: das Fenster und seine Regeln](docs/launcher.md)
- [Kommandozeile `esl.exe`](docs/launcher-cli.md)
- [Installation und Verhalten des Loaders](docs/loader.md)
- [Verträglichkeit mit anderen Mods und Loadern](docs/kompatibilitaet.md)
- Für Entwickler von Mods: [sdk/esl_sdk.h](sdk/esl_sdk.h)

## Der Launcher

![Seite „Mods“: beide Mods sind im Profil „Beide“ eingeschaltet](docs/images/mods.png)

1. `Enshrouded-Launcher-v0.9.0.zip` in einen eigenen Ordner entpacken und `EslLauncher.exe` starten. Nötig
   ist die .NET Desktop Runtime 8 (x64) von Microsoft, für Minimap Plus und Loot Magnet außerdem die
   Microsoft Visual C++ 2015-2022 Redistributable (x64) in der aktuellen Version.
2. Unter „Pakete“ zuerst die Zip des Modloaders installieren, dann die Zip jeder Mod. Es muss die mit
   `-esl.zip` am Ende sein, zum Beispiel `Enshrouded-Minimap-Plus-v2.0.0-esl.zip` und
   `Enshrouded-Loot-Magnet-v2.0.0-esl.zip`, nicht die mit „shroudtopia“ im Namen.
3. Profil wählen und „Mit Profil starten“. „Ohne Mods starten“ lässt alles Eigene weg.

Die ganze Anleitung, auch zum Rückgängigmachen und Entfernen, liegt als `ANLEITUNG.txt` in der Zip
([Quelle](loader/ANLEITUNG-launcher.txt)).

| | |
|---|---|
| ![Seite „Einstellungen“ der Minimap](docs/images/einstellungen.png) Einstellungen je Mod und Profil | ![Seite „Ausschlüsse“ mit Suche](docs/images/ausschluesse.png) Gegenstände, die Loot Magnet liegen lässt |
| ![Seite „Freigaben“ des Servers](docs/images/freigaben.png) Für wen der Server sammelt | ![Laufender Dedicated Server](docs/images/server.png) Dedicated Server starten und geordnet stoppen |

Die Bilder zeigen Beispieldaten.

## Was er tut

- Liegt als `dinput8.dll` neben dem Spiel und reicht DirectInput an Windows weiter. Fehlt etwas oder
  ist etwas beschädigt, startet das Spiel wie ohne Loader.
- Lädt nur Mods, die im gewählten Profil eingeschaltet sind und deren Prüfsummen stimmen.
- Erkennt Shroudtopia und andere bekannte Mods und startet nichts doppelt.
- Lädt Mods im Format von Shroudtopia 0.1.1 über einen Adapter.
- Schreibt in `esl\state\status.json`, was wirklich läuft.

Er ändert keine Datei des Spiels, verbindet sich nicht mit dem Internet und schreibt nur in den Ordner
`esl`.

## Selbst bauen

Nötig: Visual Studio 2022 mit „Desktopentwicklung mit C++“ (v143), für die Tests Python 3.8 oder neuer,
für den Launcher das .NET SDK aus `launcher/global.json`. Ohne dieses SDK entsteht gar kein Paket, auch
nicht die Zips des Modloaders. Nur `-NoZip` geht ohne.

```powershell
powershell -ExecutionPolicy Bypass -File build-release.ps1                 # alles, Pakete in dist
powershell -ExecutionPolicy Bypass -File build-release.ps1 -LowPriority    # ein Prozess, niedrigste Priorität
```

`-SkipTests` lässt die Tests weg, `-NoZip` die Pakete und den Launcher. Es wird nichts heruntergeladen.
Dieselben Quellen und Werkzeuge ergeben Byte für Byte dieselben Pakete, auch ohne Git.

| Ordner | Inhalt |
|---|---|
| `proxy` | `dinput8.dll` |
| `core` | `esl_core.dll`: Auswahl der Mods, sicherer Start, Status |
| `adapter` | `esl_shroudtopia.dll`: Mods im Format von Shroudtopia |
| `loader` | Tabelle fremder Mods, Anleitungen, Versionsangaben |
| `launcher` | `EslLauncher.exe` und `esl.exe` (.NET 8), [bauen und testen](docs/launcher.md#bauen-und-testen) |
| `sdk` | Schnittstelle für Mods |
| `tests` | Tests ohne das Spiel, [gemeinsame Fälle](tests/fixtures/resolve/README.md) mit dem Launcher |

## Lizenz

MIT, siehe [LICENSE](LICENSE). Der Adapter benutzt die Schnittstelle von Shroudtopia (MIT), siehe
[include/SHROUDTOPIA-NOTICE.md](include/SHROUDTOPIA-NOTICE.md). Dies ist kein Produkt von Keen Games.
