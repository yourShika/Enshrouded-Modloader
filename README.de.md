<p align="center">
  <img src="docs/images/icon.png" width="112" height="112" alt="Symbol des Enshrouded Modloaders">
</p>

<h1 align="center">Enshrouded Modloader</h1>

<p align="center">
  Ein kleiner Modloader für Enshrouded unter Windows, für das Spiel und für den Dedicated Server.<br>
  Mit einem Launcher für Mods, Profile und Einstellungen und einer Kommandozeile.
</p>

<p align="center">
  <a href="https://github.com/yourShika/Enshrouded-Modloader/releases"><b>Download</b></a> ·
  <a href="docs/README.md"><b>Dokumentation</b></a> ·
  <a href="README.md"><b>English</b></a>
</p>

<p align="center">
  <a href="CHANGELOG.md"><img alt="Version 0.9.0" src="https://img.shields.io/badge/Version-0.9.0-D09C4E"></a>
  <img alt="Windows x64" src="https://img.shields.io/badge/Plattform-Windows%20x64-3F8579">
  <img alt="Spielversion (Build) 27410447" src="https://img.shields.io/badge/Spiel--Build-27410447-3F8579">
  <img alt="Serverversion (Build) 27410843" src="https://img.shields.io/badge/Server--Build-27410843-3F8579">
  <a href="LICENSE"><img alt="MIT-Lizenz" src="https://img.shields.io/badge/Lizenz-MIT-15211F"></a>
</p>

---

> [!NOTE]
> **Noch nicht veröffentlicht.** Version 0.9.0 des Modloaders und Version 2.0.0 seiner beiden Mods liegen auf `main`,
> bisher ohne Download. Die Tests ohne das Spiel laufen durch, und das Spiel wurde damit bis ins Hauptmenü gestartet. Das
> Spielen in einer Welt ist noch offen. Der Server-Teil lief noch nie mit echten Spielern. Linux, Wine, Proton und AMP
> sind nicht getestet. Der neueste Download der Mods ist 1.0.0, nur für Shroudtopia 0.1.1:
> [Minimap Plus](https://github.com/yourShika/Enshrouded-Minimap-Plus/releases/tag/v1.0.0) und
> [Loot Magnet](https://github.com/yourShika/Enshrouded-Loot-Magnet/releases/tag/v1.0.0).

<p align="center">
  <picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/mods-dunkel.png"><img src="docs/images/mods.png" width="49%" alt="Launcher, Seite „Mods“: Loot Magnet und Minimap Plus sind im Profil „Beide“ eingeschaltet"></picture>
  <picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/einstellungen-dunkel.png"><img src="docs/images/einstellungen.png" width="49%" alt="Launcher, Seite „Einstellungen“: die Werte von Minimap Plus für ein Profil"></picture>
  <picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/ausschluesse-dunkel.png"><img src="docs/images/ausschluesse.png" width="49%" alt="Launcher, Seite „Ausschlüsse“: Suche nach Gegenständen, die Loot Magnet liegen lässt"></picture>
  <picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/server-dunkel.png"><img src="docs/images/server.png" width="49%" alt="Launcher mit laufendem Dedicated Server und den Knöpfen zum Neustarten und Stoppen"></picture>
</p>
<p align="center"><sub>Mods, Einstellungen, Ausschlüsse und ein laufender Server. Gezeichnet vom Fenster des Launchers selbst, ohne das Spiel, mit Beispieldaten.</sub></p>

## Was er macht

Ein Modloader startet Mods zusammen mit dem Spiel. Dieser hier lädt sie, bevor das Spiel seine eigene Arbeit beginnt,
passt auf sie auf und lässt eine Mod beim nächsten Start weg, wenn das Spiel mit ihr abgestürzt ist.

**Mit Mods spielen**

- **Launcher.** Mods aus ihrer Zip installieren, an- und ausschalten, einstellen und das Spiel starten. Vor jeder
  Installation siehst du eine Vorschau, und du kannst sie rückgängig machen.
- **Profile.** Ein Profil merkt sich, welche Mods an sind und wie sie eingestellt sind. Schon dabei sind
  „Beide“, „Nur Minimap“, „Nur Loot“ und „Vanilla“ (keine Mod).
- **Ohne Mods starten.** Ein Knopf lässt alles weg, was der Loader mitbringt. Einstellungen und Karten bleiben. Ist noch
  ein anderer Loader aktiv, sagt es dir der Launcher.
- **Was wirklich läuft.** Während des Spiels zeigt der Launcher bei jeder Mod, ob sie geladen ist, und wenn nicht, warum.

**Wenn etwas schiefgeht**

- **Nach einem Absturz einfach noch einmal starten.** Der Loader merkt sich, welche Mod er gerade geladen oder gestartet
  hat, und lässt sie weg. Endete das Spiel in den ersten 60 Sekunden ohne klaren Verursacher, nimmt er die Mods, die
  zuletzt gut liefen, oder keine. Eine gesperrte Mod gibst du im Launcher wieder frei.
- **Fehlende oder beschädigte Dateien** halten das Spiel nicht auf. Es startet dann ohne die Mod oder ganz ohne Mods.
- **Diagnosebericht.** Eine Zip mit dem Zustand und den Protokollen des Loaders. Namen, Pfade, Steam-Nummern und Adressen
  werden ersetzt.

**Neben anderen**

- **Shroudtopia und andere Mods.** Der Loader erkennt Shroudtopia und andere bekannte Mods und startet keine Mod doppelt.
  Mods im Format von Shroudtopia 0.1.1 kann er auch laden, dieser Teil ist experimentell. Was sich womit verträgt:
  [Verträglichkeit](docs/kompatibilitaet.md).
- **Eine fremde `dinput8.dll`** wird nie überschrieben. Es gibt
  [einen Weg, beide zu starten](docs/loader.md#andere-mods-mit-dinput8dll).

**Was er in Ruhe lässt**

- **Keine Datei des Spiels wird geändert.** Im Spielordner kommen nur die Datei `dinput8.dll` und der Ordner `esl` dazu.
  Sicherungen legt der Launcher in `%LOCALAPPDATA%\EnshroudedModloader` ab. Eine Datei eines anderen Loaders ändert er
  nur, wenn du zustimmst, und kann das zurücknehmen.
- **Er geht nicht ins Internet.** Er lädt nichts herunter, verschickt nichts und braucht keine Administratorrechte.

## Mods dafür

| Mod | Was sie macht | Wohin sie kommt |
| --- | --- | --- |
| [Enshrouded Minimap Plus](https://github.com/yourShika/Enshrouded-Minimap-Plus) | Eine Minimap im Spiel mit den Symbolen der Weltkarte und einer Höhlenkarte | ins Spiel |
| [Enshrouded Loot Magnet](https://github.com/yourShika/Enshrouded-Loot-Magnet) | Sammelt Beute von selbst ein, mit eigenem Menü und Ausschlussliste | ins Spiel; für den Dedicated Server gibt es einen eigenen Server-Teil |

## Installieren

Du brauchst Windows 10 oder 11 (x64), Enshrouded über Steam, für den Launcher die
[.NET Desktop Runtime 8 (x64)](https://dotnet.microsoft.com/download/dotnet/8.0) und für die Mods die aktuelle Microsoft
Visual C++ 2015-2022 Redistributable (x64).

1. Enshrouded beenden. `Enshrouded-Launcher-v0.9.0.zip` in einen eigenen Ordner entpacken, nicht in den Spielordner, und
   `EslLauncher.exe` starten, nicht als Administrator.
2. Oben **Spielclient** wählen. Der Launcher zeigt den Spielordner, den er über Steam gefunden hat.
3. Unter **Pakete** auf **Paket installieren …** drücken. Zuerst `Enshrouded-Modloader-v0.9.0-client.zip` installieren,
   dann die Zip jeder Mod. Diese Dateien nicht entpacken. Es müssen die mit `-esl.zip` am Ende sein, nicht die mit
   `shroudtopia` im Namen:
   - `Enshrouded-Minimap-Plus-v2.0.0-esl.zip`
   - `Enshrouded-Loot-Magnet-v2.0.0-esl.zip`
4. Benutzt du diese Mods schon mit Shroudtopia? Einstellungen und Höhlenkarten werden übernommen. Drücke danach unter
   **Andere Loader** auf **Shroudtopia ausschalten …**. Das schaltet alle Mods aus, die Shroudtopia lädt. Du kannst es
   dort zurücknehmen.
5. Profil wählen und **Mit Profil starten**. Danach gilt das Profil auch, wenn du das Spiel direkt in Steam startest.

Der Launcher hat keine Signatur, deshalb fragt Windows vielleicht nach: **Weitere Informationen › Trotzdem ausführen**.
Mach das nur mit einer Zip von dieser Seite. Die ganze Anleitung, auch zum Rückgängigmachen, Entfernen und Einrichten von
Hand, liegt in den Zip-Dateien ([Launcher](loader/ANLEITUNG-launcher.txt), [von Hand](loader/ANLEITUNG-client.txt)).

## Dedicated Server

<p align="center">
  <picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/freigaben-dunkel.png"><img src="docs/images/freigaben.png" width="70%" alt="Launcher, Seite „Freigaben“: was der Server sammeln darf und für welche Spieler"></picture>
</p>
<p align="center"><sub>Für wen der Server sammelt. Gezeichnet vom Fenster des Launchers selbst, mit Beispieldaten.</sub></p>

- Oben im Launcher **Dedicated Server** wählen und `Enshrouded-Modloader-v0.9.0-server.zip` in den Ordner mit
  `enshrouded_server.exe` installieren. Spiel und Server haben eigene Ordner. Eine Änderung am einen berührt den anderen
  nie.
- Die einzige Mod für den Server ist `Enshrouded-Loot-Magnet-Server-v2.0.0-esl.zip`. Sie sammelt für niemanden, bis du
  unter **Freigaben** einen Spieler freigibst, der zugestimmt hat.
- Starte ihn das erste Mal mit **Server starten**. Bis dahin sind die Mods aus. Danach gilt das Profil auch, wenn du den
  Server anders startest.
- **Geordnet stoppen** lässt den Server speichern und gibt ihm dafür 90 Sekunden. Der Launcher beendet nur einen Server,
  den er selbst gestartet hat.
- Ohne Fenster geht es mit [`esl.exe`](docs/launcher-cli.md), oder du kopierst die Dateien von Hand, dann brauchst du auch
  kein .NET ([Anleitung für den Server](loader/ANLEITUNG-server.txt)).

## Gut zu wissen

- Sichere deine Welt und deinen Charakter, bevor du Mods benutzt.
- Starte das Spiel über Steam oder den Launcher, nicht direkt über `enshrouded.exe`.
- Der Loader selbst hat im Spiel kein Fenster und keine Tasten. Welche Mods dieselbe Taste wollen:
  [doppelte Tasten](docs/kompatibilitaet.md#doppelte-tasten).
- Eine Mod ist Code mit denselben Rechten wie das Spiel. Eine Prüfsumme zeigt, dass eine Datei vollständig ist, nicht von
  wem sie stammt.
- Nach einem Update des Spiels bleiben diese Mods an und bekommen den Zusatz „nicht geprüft“.
- Etwas geht nicht? [docs/troubleshooting.md](docs/troubleshooting.md) (englisch). Was sich geändert hat:
  [CHANGELOG.md](CHANGELOG.md) (englisch).

## Dokumentation

| | |
| --- | --- |
| [Der Launcher](docs/launcher.md) | alle Seiten des Fensters, die Regeln beim Installieren, was die Zustände bedeuten |
| [Kommandozeile `esl.exe`](docs/launcher-cli.md) | alle Befehle und Ergebniscodes |
| [Der Loader](docs/loader.md) | Ablauf beim Start, Dateien, sicherer Start, Grenzen |
| [Verträglichkeit](docs/kompatibilitaet.md) | andere Loader und Mods, doppelte Dateinamen und Tasten |
| [Fehlersuche](docs/troubleshooting.md) | wenn das Spiel oder eine Mod nicht startet, und wo die Protokolle liegen (englisch) |
| [Selbst bauen](docs/building.md) | bauen, testen und packen (englisch) |

## Für Entwickler von Mods

Eine Mod ist eine 64-Bit-DLL mit einer exportierten Funktion, `EslModOpen`, und einer Beschreibung in `esl.mod.json`.

- [sdk/esl_sdk.h](sdk/esl_sdk.h): die Schnittstelle in reinem C, die Regeln stehen am Anfang.
- [Beispiel einer Beschreibung](tests/fixtures/contracts/examples/esl.mod.json) und das
  [Schema](tests/fixtures/contracts/schemas/esl.mod.schema.json) dazu.
- [Beispiel für Einstellungen](tests/fixtures/contracts/examples/esl.settings.json): Aus dieser Datei macht der Launcher
  die Seite mit den Einstellungen.
- [sdk/esl_shroudtopia_shim.h](sdk/esl_shroudtopia_shim.h): für eine Mod, die schon mit Shroudtopia läuft. Dann geht
  dieselbe DLL mit beiden Loadern.
- Was der Loader prüft und was er bei einem Fehler tut: [docs/loader.md](docs/loader.md#zustände-in-statusjson).

## Selbst bauen

Mit Visual Studio 2022, Python und dem .NET SDK wird alles gebaut, getestet und nach `dist` gepackt:

```powershell
powershell -ExecutionPolicy Bypass -File build-release.ps1
```

Voraussetzungen, Schalter und was in welchem Ordner liegt: [docs/building.md](docs/building.md) (englisch).

## Dank

- [Shroudtopia](https://github.com/s0t7x/shroudtopia) von Miguel Oppermann (MIT). Der Adapter für dessen Mods benutzt
  seine Schnittstelle, siehe [include/SHROUDTOPIA-NOTICE.md](include/SHROUDTOPIA-NOTICE.md).
- Der Launcher enthält Teile der [.NET-Laufzeit](https://github.com/dotnet/runtime) (MIT), siehe
  [loader/NOTICE-dotnet.txt](loader/NOTICE-dotnet.txt).

## Lizenz

MIT, © 2026 yourShika, siehe [LICENSE](LICENSE).

Dies ist ein inoffizielles Fanprojekt. Es ist kein Produkt von Keen Games und steht in keiner Verbindung zu ihnen.
Benutzung auf eigene Gefahr.
