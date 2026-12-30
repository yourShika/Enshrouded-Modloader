<p align="center">
  <img src="docs/images/icon.png" width="112" height="112" alt="Symbol von ESL Loader">
</p>

<h1 align="center">ESL Loader</h1>

<p align="center">
  Mods für Enshrouded unter Windows: Zip ins Fenster ziehen, einschalten, spielen.<br>
  Startet und verwaltet auch deinen eigenen Dedicated Server.
</p>

<p align="center">
  <a href="https://github.com/yourShika/Enshrouded-Modloader/releases"><b>Download</b></a> ·
  <a href="docs/README.md"><b>Dokumentation</b></a> ·
  <a href="README.md"><b>English</b></a>
</p>

<p align="center">
  <a href="https://github.com/yourShika/Enshrouded-Modloader/releases"><img alt="Neueste Version" src="https://img.shields.io/github/v/release/yourShika/Enshrouded-Modloader?label=Version&color=D09C4E"></a>
  <img alt="Windows x64" src="https://img.shields.io/badge/Plattform-Windows%20x64-3F8579">
  <img alt="Enshrouded-Build 27410447" src="https://img.shields.io/badge/Enshrouded--Build-27410447-3F8579">
  <img alt="Serverversion (Build) 27410843" src="https://img.shields.io/badge/Server--Build-27410843-3F8579">
  <a href="LICENSE"><img alt="Nicht-kommerzielle Lizenz" src="https://img.shields.io/badge/Lizenz-nicht--kommerziell-15211F"></a>
</p>

---

> [!NOTE]
> **So weit ist er getestet:** Am 30.12.2026 liefen ESL Loader 0.12.0 und Loot Magnet Server 2.1.0 auf einem echten Server in AMP
> (Linux mit Wine); laut Betreiber funktioniert es dort. Ein Server mit vielen Spielern ist nicht getestet.
> Das Fenster von 0.12.0 ist nur offline geprüft. Mit 0.11.0 wurde mehrere Stunden allein in einer Welt gespielt, mit beiden
> Mods. Das Spiel unter Linux ist nicht getestet. Bis Version 0.9.0 hieß ESL Loader „Enshrouded Modloader“.

<p align="center">
  <picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/mods-dunkel.png"><img src="docs/images/mods.png" width="49%" alt="Seite „Mods“: Loot Magnet und Minimap Plus sind an und starten mit dem Spiel"></picture>
  <picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/einstellungen-dunkel.png"><img src="docs/images/einstellungen.png" width="49%" alt="Die Einstellungen von Minimap Plus mit Schaltern, Reglern und Tasten"></picture>
  <picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/nie-einsammeln-dunkel.png"><img src="docs/images/nie-einsammeln.png" width="49%" alt="Loot Magnet, „Nie einsammeln“: Suche nach Gegenständen, die liegen bleiben"></picture>
  <picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/server-dunkel.png"><img src="docs/images/server.png" width="49%" alt="Seite „Übersicht“ eines laufenden Servers: Zustand, Spieler und wie Freunde beitreten"></picture>
</p>
<p align="center"><sub>Mods, Einstellungen, was liegen bleibt und ein laufender Server. Gezeichnet vom Fenster selbst, ohne das Spiel, mit Beispieldaten.</sub></p>

## Was er macht

ESL Loader startet Mods zusammen mit dem Spiel. Er lädt sie, bevor das Spiel seine eigene Arbeit beginnt, passt auf sie auf
und lässt eine Mod beim nächsten Start weg, wenn das Spiel mit ihr abgestürzt ist.

**Mit Mods spielen**

- **Hineinziehen, fertig.** Zieh die Zip einer Mod in das Fenster. Du siehst, was sich ändert, klickst auf „Installieren“,
  und die Mod ist an. Du kannst es zurücknehmen.
- **Eine Liste.** Jede Mod hat einen Schalter, ihre Einstellungen und einen klaren Satz zu ihrem Zustand. Im laufenden Spiel
  siehst du, ob sie wirklich läuft, und wenn nicht, warum.
- **Eigene Profile.** Ein Profil merkt sich, welche Mods an sind und wie sie eingestellt sind. Name eingeben, Mods anhaken,
  fertig.
- **Ohne Mods spielen.** Ein Knopf lässt alle Mods des ESL Loaders aus. Einstellungen und Karten bleiben.

**Dein eigener Dedicated Server**

- **Einrichten, starten, stoppen.** Das Fenster zeigt, ob er läuft, seit wann und wie viele Spieler da sind, und sagt dir,
  was deine Freunde zum Beitreten brauchen.
- **Rollen, Passwörter, Schwierigkeit und mehr**, ohne Dateien zu bearbeiten. Was der Server nicht annehmen würde, wird gar
  nicht erst gespeichert.
- **Sicherungen der Welt** vor jedem Start und wann du willst.

**Wenn etwas schiefgeht**

- **Nach einem Absturz einfach noch einmal starten.** Der Loader merkt sich, welche Mod er gerade geladen oder gestartet
  hat, und lässt sie weg. Endete das Spiel in den ersten 60 Sekunden ohne klaren Verursacher, lässt er erst seine
  Zeile im Hauptmenü weg. Hilft das nicht, nimmt er die Mods, die zuletzt gut liefen, oder keine. Die Sperre einer Mod hebst du im Fenster wieder auf.
- **Fehlende oder beschädigte Dateien** halten das Spiel nicht auf. Es startet dann ohne die Mod oder ganz ohne Mods.
- **Bericht für die Fehlersuche.** Eine Zip mit dem Zustand und den Protokollen des Loaders. Namen, Pfade, Steam-Nummern und Adressen
  werden ersetzt.

**Neben anderen**

- **Shroudtopia, Greeneye Loader und andere.** Sie werden mit ihren Mods erkannt. Auf einer Seite schaltest du sie ein und
  aus, änderst ihre Einstellungen und nimmst die letzte Änderung zurück. Keine Mod startet doppelt.
- **Mods für Shroudtopia 0.1.1** kann er auch laden, dieser Teil ist experimentell. Was sich womit verträgt:
  [Verträglichkeit](docs/compatibility.md).
- **Eine fremde `dinput8.dll`** wird nie überschrieben. Es gibt
  [einen Weg, beide zu starten](docs/loader.md#andere-mods-mit-dinput8dll).

**Was er in Ruhe lässt**

- **Keine Datei des Spiels wird geändert.** Im Spielordner kommen nur die Datei `dinput8.dll` und der Ordner `esl` dazu.
  Sicherungen liegen in `%LOCALAPPDATA%\EnshroudedModloader`. Eine Datei eines anderen Loaders ändert er nur, wenn du dort
  etwas umschaltest, und du kannst das zurücknehmen.
- **Er geht nicht ins Internet.** Er lädt nichts herunter, verschickt nichts und braucht keine Administratorrechte. Er
  bittet nur Steam, das Spiel zu starten oder den Server zu installieren, und Links öffnen sich im Browser, wenn du sie
  anklickst.

## Mods dafür

| Mod | Was sie macht | Wohin sie kommt |
| --- | --- | --- |
| [Enshrouded Minimap Plus](https://github.com/yourShika/Enshrouded-Minimap-Plus) | Eine Minimap im Spiel mit den Symbolen der Weltkarte und einer Höhlenkarte | ins Spiel |
| [Enshrouded Loot Magnet](https://github.com/yourShika/Enshrouded-Loot-Magnet) | Sammelt Beute von selbst ein, mit eigenem Menü und einer Liste für alles, was liegen bleiben soll | ins Spiel; für den Dedicated Server gibt es einen eigenen Server-Teil |

## Installieren

Du brauchst Windows 10 (ab Version 1607) oder 11, x64, Enshrouded über Steam und für die Mods die aktuelle Microsoft Visual
C++ 2015-2022 Redistributable (x64). .NET brauchst du nicht.

1. `ESL-Loader-v0.12.0-x64.msi` bei der [neuesten Version](https://github.com/yourShika/Enshrouded-Modloader/releases/latest) laden,
   doppelt anklicken und „Installieren“. ESL Loader steht danach im Startmenü.
   Ohne Installation: `ESL-Loader-v0.12.0-portable.zip` in einen eigenen Ordner entpacken, nicht in den Spielordner, und
   `EslLoader.exe` starten.
2. Enshrouded beenden. Auf der Seite **Mods** auf **ESL Loader einrichten** klicken. Den Spielordner findet er über Steam.
3. Die Zip jeder Mod in das Fenster ziehen, oder **Mod hinzufügen**. Nicht entpacken. Es müssen die mit `-esl.zip` am Ende
   sein, nicht die mit `shroudtopia` im Namen:
   - `Enshrouded-Minimap-Plus-v2.0.0-esl.zip`
   - `Enshrouded-Loot-Magnet-v2.1.0-esl.zip`
4. Benutzt du diese Mods schon mit Shroudtopia? Einstellungen und Höhlenkarten werden übernommen. Schalte danach unter
   **Andere Loader** die Mod dort oder ganz Shroudtopia aus, sonst läuft weiter die alte.
5. **Spielen**. Die Mods laufen auch, wenn du das Spiel direkt in Steam startest.

Die Dateien haben keine Signatur, deshalb fragt Windows vielleicht nach: **Weitere Informationen › Trotzdem ausführen**.
Mach das nur mit einer Datei von dieser Seite. Die ganze Anleitung, auch zum Zurücknehmen, Entfernen und Einrichten von Hand,
liegt in den Paketen ([Programm](loader/ANLEITUNG-launcher.txt), [von Hand](loader/ANLEITUNG-client.txt)).

## Dedicated Server

<p align="center">
  <picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/rollen-dunkel.png"><img src="docs/images/rollen.png" width="49%" alt="Seite „Rollen“: Jede Rolle hat einen Namen, ein Passwort und ihre Rechte"></picture>
  <picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/fuer-wen-dunkel.png"><img src="docs/images/fuer-wen.png" width="49%" alt="Loot Magnet Server, „Für wen?“: ein Schalter für alle Spieler, darunter die einzelnen"></picture>
</p>
<p align="center"><sub>Rollen mit Passwort und Rechten, und für wen Loot Magnet sammelt. Beispieldaten.</sub></p>

- Unter **Server** findet das Fenster den Dedicated Server aus Steam oder hilft dir, ihn zu bekommen. Gib ihm einen Namen,
  und er ist fertig: Die Rollen legt ESL Loader mit zufälligen Passwörtern an. Spiel und Server haben eigene Ordner. Eine
  Änderung am einen berührt den anderen nie.
- **Server stoppen** lässt den Server vorher speichern. ESL Loader beendet nur einen Server, den er selbst gestartet hat.
- Die einzige Mod für den Server ist bisher `Enshrouded-Loot-Magnet-Server-v2.1.0-esl.zip`. Zieh sie wie jede andere in das
  Fenster. Sie sammelt ohne weitere Einrichtung für alle Spieler, was am Boden liegt und was Gegner fallen lassen. Installieren
  müssen die Spieler nichts. Unter **Für wen?** änderst du, was eingesammelt wird, oder stellst einzelne Spieler anders ein.
- **Der Server läuft woanders**, zum Beispiel in AMP: Entpacke `ESL-Loader-v0.12.0-server.zip` und
  `Enshrouded-Loot-Magnet-Server-v2.1.0-esl.zip` in seinen Ordner und starte ihn. In der Konsole des Servers steht, was läuft, in
  Zeilen mit `[ESL Loader]`. Unter Linux braucht Wine eine Einstellung, siehe [Anleitung](loader/ANLEITUNG-server.txt).
- Ohne Fenster geht es auch mit [`esl.exe`](docs/launcher-cli.md).
- Die Sicherungen der Welt liegen im Serverordner in `esl\backups`. Kopiere sie, bevor du `esl` löschst.

Alles zum Server: [docs/server.md](docs/server.md).

## Gut zu wissen

- Sichere deine Welt und deinen Charakter, bevor du Mods benutzt.
- Starte das Spiel über Steam oder ESL Loader, nicht direkt über `enshrouded.exe`.
- ESL Loader hat im Spiel kein Fenster und keine Tasten. Welche Mods dieselbe Taste wollen:
  [doppelte Tasten](docs/compatibility.md#doppelte-tasten).
- Eine Mod ist Code mit denselben Rechten wie das Spiel. Eine Prüfsumme zeigt, dass eine Datei vollständig ist, nicht von
  wem sie stammt.
- Nach einem Update des Spiels bleiben diese Mods an und bekommen den Zusatz „nicht geprüft“.
- Etwas geht nicht? Sieh in die [Fehlersuche](docs/troubleshooting.md) (englisch), dann
  [öffne ein Issue](https://github.com/yourShika/Enshrouded-Modloader/issues/new/choose). Was sich geändert hat:
  [CHANGELOG.md](CHANGELOG.md) (englisch).

## Dokumentation

| | |
| --- | --- |
| [Das Fenster](docs/launcher.md) | alle Seiten, Mods hinzufügen, Profile, was die Zustände bedeuten, die Regeln beim Installieren |
| [Dedicated Server](docs/server.md) | einrichten, Freunde einladen, Rollen, Einstellungen, Sicherungen der Welt |
| [Kommandozeile `esl.exe`](docs/launcher-cli.md) | alle Befehle und Ergebniscodes |
| [Im Spiel](docs/loader.md) | Ablauf beim Start, Dateien, sicherer Start, Grenzen |
| [Verträglichkeit](docs/compatibility.md) | andere Loader und Mods, doppelte Dateinamen und Tasten |
| [Fehlersuche](docs/troubleshooting.md) | wenn das Spiel oder eine Mod nicht startet, und wo die Protokolle liegen (englisch) |
| [Selbst bauen](docs/building.md) | bauen, testen und packen (englisch) |

## Für Entwickler von Mods

Eine Mod ist eine 64-Bit-DLL mit einer exportierten Funktion, `EslModOpen`, und einer Beschreibung in `esl.mod.json`.

- [sdk/esl_sdk.h](sdk/esl_sdk.h): die Schnittstelle in reinem C, die Regeln stehen am Anfang.
- [Beispiel einer Beschreibung](tests/fixtures/contracts/examples/esl.mod.json) und das
  [Schema](tests/fixtures/contracts/schemas/esl.mod.schema.json) dazu.
- [Beispiel für Einstellungen](tests/fixtures/contracts/examples/esl.settings.json): Aus dieser Datei macht ESL Loader
  die Seite mit den Einstellungen.
- [sdk/esl_shroudtopia_shim.h](sdk/esl_shroudtopia_shim.h): für eine Mod, die schon mit Shroudtopia läuft. Dann geht
  dieselbe DLL mit beiden Loadern.
- Was der Loader prüft und was er bei einem Fehler tut: [docs/loader.md](docs/loader.md#zustände-in-statusjson).

## Selbst bauen

Mit Visual Studio 2022, Python, dem .NET SDK und WiX wird alles gebaut, getestet und nach `dist` gepackt:

```powershell
powershell -ExecutionPolicy Bypass -File build-release.ps1
```

Voraussetzungen, Schalter und was in welchem Ordner liegt: [docs/building.md](docs/building.md) (englisch).

## Dank

- [Shroudtopia](https://github.com/s0t7x/shroudtopia) von Miguel Oppermann (MIT). Der Adapter für dessen Mods benutzt
  seine Schnittstelle, siehe [include/SHROUDTOPIA-NOTICE.md](include/SHROUDTOPIA-NOTICE.md).
- Die Zeile im Hauptmenü zeichnet Code aus unseren beiden Mods. Er beruht auf
  [Enshrouded Minimap](https://github.com/elxokker/Enshrouded-minimap) von elxokker (MIT), siehe [overlay/NOTICE.md](overlay/NOTICE.md).
- Die Programme bringen die [.NET-Laufzeit](https://github.com/dotnet/runtime) (MIT) mit, siehe
  [loader/NOTICE-dotnet.txt](loader/NOTICE-dotnet.txt).

Alle Hinweise auf einen Blick: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) (englisch).

## Lizenz

Copyright (c) 2026 yourShika, [nicht-kommerzielle Lizenz](LICENSE) (englisch), ab Version 0.11.0:

- **Erlaubt:** für dich selbst kostenlos nutzen, kopieren und ändern.
- **Nur mit vorheriger schriftlicher Erlaubnis von yourShika:** Verkauf, bezahlte Produkte und Dienste, Arbeit für Kunden, SaaS und
  jede andere kommerzielle Nutzung. Zum Fragen öffne ein Issue.
- Arbeit von anderen und die Dateien in `sdk/`, mit denen du Mods für ESL Loader baust, stehen unter der MIT-Lizenz.

Dies ist ein inoffizielles Fanprojekt. Es ist kein Produkt von Keen Games und steht in keiner Verbindung zu ihnen.
Benutzung auf eigene Gefahr.
