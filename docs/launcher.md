# ESL Loader: das Programm

`EslLoader.exe` installiert Mods, schaltet sie ein und aus, startet das Spiel und verwaltet deinen Dedicated Server. Fast
alles geht auch ohne Fenster mit `esl.exe`, siehe [launcher-cli.md](launcher-cli.md). Alles zum Server steht in
[server.md](server.md), was sich mit anderen Loadern verträgt in [compatibility.md](compatibility.md).

- [Installieren](#installieren)
- [Das Fenster](#das-fenster)
- [Eine Mod hinzufügen](#eine-mod-hinzufügen)
- [Profile](#profile)
- [Was neben einer Mod steht](#was-neben-einer-mod-steht)
- [Ohne Mods spielen](#ohne-mods-spielen)
- [Sammeln auf dem Server](#sammeln-auf-dem-server)
- [Bericht für die Fehlersuche](#bericht-für-die-fehlersuche)
- [Was wo liegt](#was-wo-liegt)
- [Regeln beim Installieren](#regeln-beim-installieren)
- [Bauen und testen](#bauen-und-testen)
- [Stand](#stand)

## Installieren

Nötig ist Windows 10 (ab Version 1607) oder 11, x64. .NET und Administratorrechte brauchst du nicht. Das Programm lädt von
sich aus nichts aus dem Internet.

- **Mit der MSI:** `ESL-Loader-v0.12.0-x64.msi` doppelt anklicken, „Installieren“. Das Programm steht danach im Startmenü.
- **Ohne Installation:** `ESL-Loader-v0.12.0-portable.zip` in einen eigenen Ordner entpacken, nicht in den Spielordner,
  und `EslLoader.exe` starten.

Beim ersten Start führt dich die Seite „Mods“ durch zwei Schritte: „ESL Loader einrichten“ kopiert den Loader in den
Spielordner, danach ziehst du die Zip-Datei einer Mod in das Fenster.

## Das Fenster

| Seite | Was du dort tust |
|---|---|
| **Spiel:** Mods | Mods hinzufügen, ein- und ausschalten, einstellen, entfernen; Profil wählen |
| **Spiel:** Andere Loader | Shroudtopia, Greeneye Loader und andere mit ihren Mods sehen, ein- und ausschalten, einstellen und die letzte Änderung zurücknehmen |
| **Server:** Übersicht | den Server einrichten, sehen, ob er läuft und wer da ist, Freunde einladen, Spielstände sichern |
| **Server:** Mods | wie beim Spiel, für die Mods auf dem Server |
| **Server:** Rollen | Rollen, Passwörter und Rechte; gebannte Spieler |
| **Server:** Einstellungen | Name, Plätze, Chat, Schwierigkeit, Netzwerk |
| **Hilfe** | Installation (Ordner, Loader, installierte Mods, letzte Änderung zurücknehmen), Protokoll, Bericht. Oben rechts wählst du Spiel oder Server |

Unten steht immer, was gerade los ist und was als Nächstes startet, daneben der Knopf dafür: „Spielen“ oder „Server
starten“, und solange der Server läuft „Server stoppen“ und „Neu starten“.

- „Einstellungen“ neben einer Mod öffnet ihre eigene Seite. Bei Loot Magnet gibt es dort auch „Nie einsammeln“, bei
  Loot Magnet Server „Für wen?“.
- Hell oder dunkel richtet sich nach Windows.
- Alles geht mit der Tastatur: Tab und Pfeiltasten, Leertaste zum Schalten, Alt mit dem unterstrichenen Buchstaben, Alt +
  Pfeil links zurück, Esc schließt eine Rückfrage, F5 liest neu ein.
- Änderungen von außen, etwa durch das Menü im Spiel, erscheinen nach etwa zwei Sekunden.
- Das Schließen des Fensters beendet weder das Spiel noch den Server.

## Eine Mod hinzufügen

Zieh die Zip-Datei der Mod in das Fenster oder klicke auf „Mod hinzufügen“. Nicht entpacken. Es erscheint, was sich
ändert, „Installieren“ führt es aus. Eine neue Mod ist danach an. Steht ihr etwas im Weg, bleibt sie aus und der Grund
steht dabei. Bei einem Update bleibt der Schalter, wie er war.

| Was du hineinziehst | Was passiert |
|---|---|
| eine Mod mit `-esl.zip` am Ende | wird installiert. Das gilt auch für eine zum Entpacken in den Serverordner, in der alles unter `esl/mods/<Kennung>` liegt |
| eine Mod für Shroudtopia (mit `mod.json`) | geht auch. Es steht „Herkunft nicht geprüft“ dabei |
| Minimap Plus oder Loot Magnet ab 2.0.0 für Shroudtopia | wird abgelehnt: Nimm die Datei mit `-esl.zip`. Mit der anderen fände der ESL Loader ihre Einstellungen nicht |
| ein anderer Loader, zum Beispiel Shroudtopia oder Greeneye Loader | wird erkannt und nicht installiert. ESL Loader sagt, wohin er gehört. Entpackt im Spielordner erscheint er unter „Andere Loader“ |
| eine ältere Version als die installierte | ESL Loader fragt nach |
| eine andere Mod mit derselben Kennung | wird abgelehnt, beide Namen stehen dabei |
| ein Ordner oder eine andere Datei | ein Satz sagt, was gebraucht wird |

Hattest du die Mod vorher in Shroudtopia, werden ihre Einstellungen und Höhlenkarten übernommen. Die alten Dateien bleiben
unverändert, und was im neuen Ordner schon liegt, bleibt auch. Lädt Shroudtopia dieselbe Mod noch, startet der ESL Loader
sie nicht ein zweites Mal: Schalte sie unter „Andere Loader“ aus.

Unter **Hilfe > Installation** nimmst du die letzte Änderung zurück, reparierst den Loader oder entfernst alles.

## Profile

Ein Profil merkt sich, welche Mods an sind und wie sie eingestellt sind. Am Anfang gibt es nur „Standard“.

- **Neues Profil:** Name eingeben, Mods anhaken, fertig. Es beginnt mit den Mods und Einstellungen des jetzigen Profils.
- **Bearbeiten:** Name und Mods ändern oder das Profil löschen.
- Das gewählte Profil gilt für jeden Start, auch direkt aus Steam.

Spiel und Server haben eigene Profile. Eine Änderung am einen ändert nie das andere.

Hast du ESL Loader und Mods von Hand in einen Serverordner entpackt, gibt es noch kein Profil. Dort sind dann alle Mods an, und das
Fenster zeigt das als „Standard“. Änderst du etwas an Mods oder Profilen, schreibt es das Profil auf. Was an war, bleibt an.

## Was neben einer Mod steht

| Anzeige | Bedeutung |
|---|---|
| Ausgeschaltet | im Profil aus |
| Startet mit dem Spiel, Startet mit dem Server | an, läuft gerade nicht |
| Läuft | der ESL Loader im laufenden Spiel meldet die Mod als aktiv |
| Läuft eingeschränkt | aktiv, aber ein Teil fehlt; der Grund steht dabei |
| Ab dem nächsten Start | du hast diese Mod umgeschaltet, während das Spiel oder der Server läuft |
| Pausiert | an, startet aber nicht: Mods sind insgesamt ausgeschaltet, oder der Loader fehlt oder ist unvollständig |
| Auf diesem Server ohne Wirkung | die Mod läuft, kann hier aber nichts tun |
| Konflikt | eine andere Mod oder ein anderer Loader erledigt dasselbe |
| Fehler | Grund und Abhilfe stehen dabei |
| nicht geprüft (Zusatz) | mit dieser Version des Spiels noch nicht getestet |

Die Spielversion kommt von Steam oder steamcmd. Bei einer Kopie außerhalb von Steam erkennt ESL Loader nur die geprüften
Versionen, an Größe und Zeitstempel des Programms.

## Ohne Mods spielen

„Ohne Mods spielen“ schaltet alle Mods zusammen aus. Dafür wird unsere `dinput8.dll` umbenannt. Hängen andere DLLs daran
(`dinput8-chain.ini`), bleibt sie liegen, und nur unsere Mods bleiben aus. Das gilt, bis du „Mit Mods spielen“ drückst, eine
Mod einschaltest oder ein anderes Profil wählst. Andere Loader laufen weiter; die Meldung nennt sie.

## Sammeln auf dem Server

Loot Magnet Server sammelt ab Version 2.1.0 von Anfang an für alle Spieler, nur Truhen sind aus. Unter „Für wen?“ steht oben,
was für alle gilt: an oder aus, was eingesammelt wird, aus welcher Entfernung und was liegen bleibt.

Darunter steht jeder Spieler, der schon einmal auf dem Server war. Zuerst gilt für ihn, was für alle eingestellt ist. Schaltest du ihn
aus oder gibst ihm eigene Einstellungen, gelten nur noch diese. „Wieder einstellen wie alle“ nimmt das zurück. Ein eigener Name
für ihn ändert daran nichts.

Läuft der Server mit diesem Profil und der Mod, gilt eine Änderung innerhalb von zwei Sekunden. Läuft er noch mit einem anderen
Profil, steht das oben auf der Seite. Dann gilt eine Änderung ab dem nächsten Start. Nur was du ausschaltest, geht auch in dem
Profil aus, mit dem der Server gerade läuft. Kann ESL Loader nicht sehen, mit welchem Profil der Server läuft, steht auch das
dort. Dann ändert es nur das gewählte Profil.

- **Eine Datei von 2.0.0** behält ihre Bedeutung: Gesammelt wird nur für die Spieler darin, bis du „Für alle Spieler“ einschaltest.
- **Ist Loot Magnet Server 2.0.0 installiert,** gibt es „Für alle Spieler“ nicht. Dann sammelt er nur für die Spieler, die du einschaltest.
- **Ist die Datei beschädigt,** nutzt ein laufender Server die letzte gültige Fassung, nach einem Neustart sammelt er für niemanden.
  Löschst du sie, legt die Mod sie neu an und sammelt wieder für alle. Ist nur ein Eintrag falsch, gilt nur der nicht.
- **Hast du mehrere Welten,** nimm für jede ein eigenes Profil.
- Die Schlüssel der Spieler sind persönliche Daten. Sie stehen nur auf dem Server und nie im Bericht.

## Bericht für die Fehlersuche

**Hilfe > Bericht > „Bericht speichern …“** oder `esl diag bericht.zip` sammelt Zustand, Profile, Beschreibungen der Mods,
Dateiliste und Protokolle. Benutzer- und Computername, Pfade, Steam-Namen und -Nummern, Adressen, Name des Servers,
Passwörter und Spielerschlüssel werden ersetzt. Die Einstellungen des Servers und die Liste der Spieler kommen gar nicht
hinein. Schau trotzdem kurz hinein, bevor du ihn weitergibst.

„Installierte Dateien prüfen“ auf derselben Seite vergleicht alles, was ESL Loader installiert hat, mit den Prüfsummen.

## Was wo liegt

Alles Eigene liegt im Ordner vom Spiel oder Server unter `esl`, dazu kommt nur `dinput8.dll`. Dateien anderer Loader ändert
ESL Loader nur, wenn du unter „Andere Loader“ etwas umschaltest. Vorher sichert er sie.

| Ort | Inhalt |
|---|---|
| `esl\mods\<Mod>` | installierte Mods, werden nur gelesen |
| `esl\profiles` | Profile: welche Mods an sind |
| `esl\config\<Profil>\<Mod>` | Einstellungen, je Profil getrennt |
| `esl\config\_vorlage` | Einstellungen aus der alten Installation; ein Profil ohne eigene beginnt damit |
| `esl\data\<Mod>` | Daten für alle Profile, zum Beispiel die Höhlenkarte |
| `esl\backups\welten` | nur beim Server: Sicherungen der Spielstände |
| `%LOCALAPPDATA%\EnshroudedModloader` | Sicherungen, Kopie der Liste installierter Dateien, was sich das Fenster merkt. Der Ordner heißt noch wie in Version 0.9.0, damit nichts verloren geht |

> [!IMPORTANT]
> Löschst du beim Server den Ordner `esl`, sind auch die Sicherungen der Welt weg. Kopiere vorher `esl\backups`.

## Regeln beim Installieren

1. Zuerst wird das ganze Paket geprüft: erlaubte Namen, keine Verknüpfungen, keine doppelten oder ungelisteten Dateien,
   Prüfsummen, 64-Bit-DLL mit passendem Einstieg, höchstens 5.000 Dateien und 512 MB. Aus dem Paket wird dabei nichts
   ausgeführt.
2. Prüfsummen zeigen, dass ein Paket vollständig ist. Sie beweisen nicht, von wem es stammt.
3. Vor jeder Änderung entsteht eine Sicherung. Bricht etwas ab, auch durch einen Stromausfall, gilt beim nächsten Start von
   ESL Loader oder `esl` wieder der alte oder schon der neue Stand, nie eine Mischung. Du bekommst eine Meldung. Was du
   inzwischen selbst gespeichert hast, bleibt.
4. Ersetzt und entfernt werden nur Dateien, die ESL Loader selbst angelegt hat und die unverändert sind. Geänderte, fremde
   und eigene Dateien bleiben liegen, ebenso alle Einstellungen.
5. Eine fremde `dinput8.dll` wird nie überschrieben.
6. Solange das Spiel oder der Server aus diesem Ordner läuft, wird nichts installiert oder entfernt.
7. Installiert wird genau das Paket aus der Vorschau. Ist die Datei inzwischen eine andere, gibt es eine neue Vorschau.
8. Einstellungen, Profile und Listen dürfen höchstens 1 MB groß werden, denn Loader und Mods lesen nicht mehr. Würde eine
   Änderung die Datei größer machen, wird sie abgelehnt und die alte bleibt.
9. Ist die Liste der installierten Dateien (`esl\state\ledger.json`) beschädigt, gilt ihre Kopie. Fehlt auch die, richtest du
   den ESL Loader neu ein und installierst die Mods noch einmal.

## Bauen und testen

Alles zusammen baut `build-release.ps1`, siehe [building.md](building.md). Nur das Programm und seine Tests, ohne Pakete:

```powershell
powershell -ExecutionPolicy Bypass -File launcher\run-tests.ps1                      # bauen, alle Tests, alle Bilder
powershell -ExecutionPolicy Bypass -File launcher\run-tests.ps1 -Filter ProfileTests # nur ein Teil der Tests
powershell -ExecutionPolicy Bypass -File launcher\run-tests.ps1 -Scenes "mods,help"  # nur diese Bilder
```

Zu den Tests gehört ein Durchgang, der jede Seite im Speicher zeichnet und als Bild nach `launcher\out\previews` legt.
Dabei öffnet sich kein Fenster. Er meldet falsche Bindungen, Knöpfe ohne Funktion, Befehle ohne Knopf, fehlende Namen für
Vorleseprogramme, schwache Kontraste und abgeschnittene Texte. `-Baseline <Ordner>` zeigt auf Kopien alter Dateien
(`shroudtopia.json`, `mods\…`); ohne sie werden einige Tests übersprungen und als `SKIP` gemeldet.

Die Bilder der README zeigen Beispieldaten und einen Beispielordner. So entstehen sie neu, jedes hell (`mods.png`) und
dunkel (`mods-dunkel.png`):

```
launcher\tests\Esl.Views\bin\Release\net10.0-windows\Esl.Views.exe --readme docs\images <esl.settings.json der Minimap>
```

| Projekt | Inhalt |
|---|---|
| `launcher/Esl.Core` | alle Regeln, ohne Fenster |
| `launcher/Esl.ViewModels` | was das Fenster zeigt und was seine Knöpfe tun, ohne Oberfläche |
| `launcher/Esl.Launcher` | `EslLoader.exe`, die Oberfläche (WPF). Wie Seiten aufgebaut sind: [DESIGN.md](../launcher/DESIGN.md) (englisch) |
| `launcher/Esl.Cli` | `esl.exe` |
| `launcher/tests/Esl.Tests` | Tests. `WindowTests.*.cs` bedienen das Fenster ohne Oberfläche, je Bereich eine Datei |
| `launcher/tests/Esl.Views` | zeichnet und prüft alle Seiten im Speicher |
| `launcher/tests/FakeServer` | Ersatz für den Server, zählt die Signale |

Zwei Tests halten Fenster und Regeln zusammen: `EveryCommandWasPressedByATest` schlägt fehl, sobald ein Befehl von keinem
Test ausgelöst wird, und `Esl.Views`, sobald ein Befehl an keinem Bedienelement hängt.

## Stand

| Teil | Stand |
|---|---|
| Regeln und Kommandozeile | fertig, geprüft mit Testordnern und einem Ersatzserver |
| Fenster | Befehle geprüft und alle Seiten im Speicher gezeichnet; 0.12.0 nur offline geprüft, Bedienung mit Maus und Tastatur ist noch offen |
| Installation mit der MSI | Inhalt geprüft; die MSI von 0.10.0 wurde unter Windows 11 wirklich installiert |
| Start des Spiels über Steam | im echten Spiel geprüft |
| Dedicated Server | mit einer Kopie des Servers ohne Spieler geprüft |
| Spielen in einer Welt | mit 0.11.0 und beiden Mods mehrere Stunden allein gespielt, am 25. und 26.12.2026 |
| 0.12.0 auf einem echten Server | lief am 30.12.2026 mit Loot Magnet Server 2.1.0; laut Betreiber funktioniert es dort. Ein Server mit vielen Spielern ist nicht getestet |
| Server in AMP (Linux mit Wine) | 0.11.0 startete dort am 29.12.2026, 0.12.0 lief dort am 30.12.2026 |
| Spiel unter Linux, Wine, Proton | nicht geprüft |
