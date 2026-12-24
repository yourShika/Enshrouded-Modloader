# Enshrouded Modloader

Ein kleiner Modloader für Enshrouded (Windows, x64), für den Spielclient und den Dedicated Server.
Er startet Mods, bevor das Spiel seine eigene Arbeit beginnt, passt auf sie auf und lässt einen Mod
beim nächsten Start weg, wenn das Spiel mit ihm abgestürzt ist.

**Stand:** Version 0.9.0. Der Loader ist mit einem nachgebauten Spielprogramm geprüft
(`tests/fakegame`). Der Test im echten Spiel und auf einem echten Server steht noch aus.

- [Installation und Verhalten des Loaders](docs/loader.md)
- Launcher und Kommandozeile: `docs/launcher.md` und `docs/launcher-cli.md`
- Für Entwickler von Mods: `sdk/esl_sdk.h`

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

Nötig: Visual Studio 2022 mit „Desktopentwicklung mit C++“ (v143), für die Tests Python 3.8 oder neuer.

```powershell
powershell -ExecutionPolicy Bypass -File build-release.ps1                 # alles, Pakete in dist
powershell -ExecutionPolicy Bypass -File build-release.ps1 -LowPriority    # ein Prozess, niedrigste Priorität
```

`-SkipTests` lässt die Tests weg, `-NoZip` die Pakete. Es wird nichts heruntergeladen.

| Ordner | Inhalt |
|---|---|
| `proxy` | `dinput8.dll` |
| `core` | `esl_core.dll`: Auswahl der Mods, sicherer Start, Status |
| `adapter` | `esl_shroudtopia.dll`: Mods im Format von Shroudtopia |
| `loader` | Tabelle fremder Mods, Anleitungen, Versionsangaben |
| `sdk` | Schnittstelle für Mods |
| `tests` | Tests ohne das Spiel, [gemeinsame Fälle](tests/fixtures/resolve/README.md) mit dem Launcher |

## Lizenz

MIT, siehe [LICENSE](LICENSE). Der Adapter benutzt die Schnittstelle von Shroudtopia (MIT), siehe
[include/SHROUDTOPIA-NOTICE.md](include/SHROUDTOPIA-NOTICE.md). Dies ist kein Produkt von Keen Games.
