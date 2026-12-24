# Launcher und Kommandozeile

Der Launcher `EslLauncher.exe` installiert Mods, verwaltet Profile und startet den Spielclient oder den
Dedicated Server. Fast alles geht auch mit der Kommandozeile `esl.exe`, siehe
[launcher-cli.md](launcher-cli.md). Welche fremden Mods sich vertragen, steht in
[kompatibilitaet.md](kompatibilitaet.md).

Voraussetzung: Windows 10 oder 11 (x64) mit der .NET-8-Desktoplaufzeit. Für `esl.exe` allein reicht die
.NET-8-Laufzeit. Das Programm lädt nichts aus dem
Internet und braucht keine Administratorrechte. Unter Linux, Wine, Proton oder AMP wurde es nicht getestet.

## Das Fenster

Oben wählst du das Ziel: **Spielclient** (orange) oder **Dedicated Server** (blau). Daneben startest du
es, darunter stehen Ordner, aktives Profil, Zustand, Modloader und Spielversion. Links sind die Bereiche:

| Bereich | Was du dort tust |
|---|---|
| Mods | Mods im Profil an- und ausschalten, Zustand und Abhilfe lesen |
| Einstellungen | Werte je Mod und Profil ändern, einzeln auf die Vorgabe zurücksetzen |
| Ausschlüsse | Gegenstände suchen, die Loot Magnet liegen lässt (nur Spielclient) |
| Freigaben | bestimmen, für wen der Server sammelt (nur Dedicated Server) |
| Profile | anlegen, kopieren, umbenennen, zurücksetzen, verwenden |
| Pakete | installieren mit Vorschau, entfernen, rückgängig machen |
| Andere Loader | fremde Programme sehen, Shroudtopia ausschalten und wieder einschalten |
| Protokoll | Protokolle lesen und filtern |
| Diagnose | anonymen Bericht speichern, installierte Dateien prüfen |

- Hell oder dunkel richtet sich nach Windows.
- Alles geht mit der Tastatur: Tab und Pfeiltasten, Leertaste zum Schalten, Alt mit dem unterstrichenen
  Buchstaben, Enter übernimmt ein Textfeld, Esc bricht eine Rückfrage ab, F5 liest neu ein.
- Änderungen von außen, etwa durch das Menü im Spiel, erscheinen nach etwa zwei Sekunden.
- Das Schließen beendet weder das Spiel noch den Server.
- Das Fenster merkt sich nur das Ziel und selbst gewählte Ordner, in
  `%LOCALAPPDATA%\EnshroudedModloader\launcher.json`.

## Was wo liegt

Alles Eigene liegt im Spielordner unter `esl`, dazu kommt nur `dinput8.dll`. In den Ordner `mods`
von Shroudtopia schreibt der Launcher nichts, außer du verlangst es mit „Höhlenkarten an die alte
Minimap geben“ oder `export-legacy`.

| Ort | Inhalt |
|---|---|
| `esl\mods\<Mod>` | installierte Pakete, werden nur gelesen |
| `esl\profiles` | Profile: welche Mods an sind |
| `esl\config\<Profil>\<Mod>` | Einstellungen, je Profil getrennt |
| `esl\config\_vorlage` | Stand nach der Übernahme aus der alten Installation |
| `esl\data\<Mod>` | Daten für alle Profile, zum Beispiel die Höhlenkarte |
| `%LOCALAPPDATA%\EnshroudedModloader` | Sicherungen, Kopie der Liste installierter Dateien, gemerkte Ordner des Fensters |

Spielclient und Dedicated Server haben eigene Ordner. Eine Änderung am Client ändert nie den Server.

## Regeln beim Installieren

1. Zuerst wird das ganze Paket geprüft: erlaubte Namen, keine Verknüpfungen, keine doppelten oder
   ungelisteten Dateien, Prüfsummen, 64-Bit-DLL mit passendem Einstieg, höchstens 5.000 Dateien und
   512 MB. Aus dem Paket wird dabei nichts ausgeführt.
2. Prüfsummen zeigen, dass ein Paket vollständig ist. Sie beweisen nicht, von wem es stammt.
3. Vor jeder Änderung entsteht eine Sicherung. Bricht etwas ab, auch durch einen Stromausfall, gilt
   beim nächsten Start von Launcher oder `esl` wieder der alte oder schon der neue Stand, nie eine
   Mischung. Du bekommst eine Meldung. Läuft das Spiel noch, wird erst danach aufgeräumt. Was du
   inzwischen selbst gespeichert hast, bleibt.
4. Ersetzt und entfernt werden nur Dateien, die der Launcher selbst angelegt hat und die unverändert
   sind. Geänderte, fremde und eigene Dateien bleiben liegen, ebenso alle Einstellungen.
5. Eine fremde `dinput8.dll` wird nie überschrieben.
6. Solange das Spiel oder der Server aus diesem Ordner läuft, wird nichts installiert oder entfernt.
7. Installiert wird genau das Paket aus der Vorschau. Ist die Datei inzwischen eine andere, gibt es
   zuerst eine neue Vorschau.
8. Einstellungen, Profile und Listen dürfen höchstens 1 MB groß werden, denn Modloader und Mods lesen nicht
   mehr. Würde eine Änderung die Datei größer machen, wird sie abgelehnt und die alte bleibt.
9. Ist die Liste der installierten Dateien (`esl\state\ledger.json`) beschädigt, gilt ihre Kopie. Fehlt
   auch die, installierst du den Modloader und die Mods einfach noch einmal. „Ohne Mods starten“ geht immer.

## Übernahme der alten Installation

Beim Installieren einer Mod werden vorhandene Einstellungen und Höhlenkarten kopiert. Die alten
Dateien bleiben unverändert. Gibt es im neuen Ordner schon Daten, bleiben diese.

Pakete für Shroudtopia (Ordner `mods/<Name>/` mit `mod.json`) nimmt der Launcher auch an. Er zeigt
dann „Herkunft nicht geprüft“ und behandelt sie als experimentell. Minimap Plus und Loot Magnet ab 2.0.0
nimmt er nur als `-esl.zip`: Aus der Ausgabe für Shroudtopia fände er ihre Einstellungen und Listen nicht.

Lädt Shroudtopia dieselbe Mod schon, startet der Modloader sie nicht noch einmal. „Shroudtopia
ausschalten“ unter „Andere Loader“ oder `esl foreign shroudtopia-off` stellt dessen Hauptschalter aus. Vorher siehst du, was sich
ändert, es wird gesichert, und du kannst es zurücknehmen.

## Was die Zustände bedeuten

| Anzeige | Bedeutung |
|---|---|
| aus | im Profil ausgeschaltet, oder der Modloader ist aus, fehlt oder ist unvollständig |
| aktiviert | startet beim nächsten Mal mit; läuft noch nicht nachweislich |
| tatsächlich geladen | der Modloader im laufenden Spiel meldet die Mod als aktiv |
| tatsächlich geladen, eingeschränkt | aktiv, aber ein Teil fehlt; der Grund steht dabei |
| wartet auf Neustart | es läuft etwas anderes als jetzt gewählt: anderes Profil, andere Mods oder eine aufgehobene Sperre |
| auf diesem Server inaktiv | die Mod läuft, kann hier aber nichts tun |
| Konflikt | eine andere Mod oder ein anderer Loader erledigt dasselbe |
| Fehler | Grund und Abhilfe stehen dabei |
| nicht geprüft (Zusatz) | mit dieser Spielversion nicht getestet |

Die Spielversion kommt von Steam oder steamcmd. Bei einer Kopie außerhalb von Steam erkennt der Launcher nur die
geprüften Versionen, an Größe und Zeitstempel des Programms.

## „Ohne Mods starten“

Unsere `dinput8.dll` wird dafür umbenannt, von uns läuft dann nichts. Hängen andere DLLs daran
(`dinput8-chain.ini`), wird stattdessen nur der Modloader abgeschaltet. Das bleibt so, bis du „Mit
Profil starten“ drückst oder ein anderes Profil wählst; beides schaltet die Mods wieder ein. Das Wort „Vanilla“ erscheint
nur, wenn kein anderer Loader und keine bekannte Mod gefunden wurde, auch keine ausgeschaltete. Sonst
steht dort: „Eigene Mods aus. Fremde Loader sind noch aktiv: …“ oder „Vorhanden, aber ausgeschaltet: …“.

## Dedicated Server beenden

Zum geordneten Beenden bekommt der Server genau ein Signal (Strg+Untbr) und hat dann 90 Sekunden
Zeit zum Speichern. Ein zweites Signal würde ihn hängen lassen, deshalb wird nie eins gesendet, auch
nicht bei einem zweiten Klick. Solange die Welt noch lädt, heißt es „Server startet noch“, und es wird
nichts gesendet. Beendet wird nur ein Server, den dieses Programm gestartet hat. Sofort beenden ist eine
eigene Aktion, dabei kann der letzte Spielstand fehlen.

## Automatisches Sammeln auf dem Server

Der Server-Teil sammelt nur für Spieler, die du freigibst und die zugestimmt haben. Ohne Freigabe
passiert nichts. Die erste Freigabe schaltet den Server-Teil mit ein. Ist er später ausgeschaltet oder
steht auf „Nur beobachten“, sagt es die Meldung nach der Freigabe. Läuft der Server mit diesem Profil
und der Mod, gelten Änderungen innerhalb von 2 Sekunden, sonst ab dem nächsten Start mit dem Profil. Ist die Datei
beschädigt, nutzt er die letzten gültigen Freigaben. Ist nur der Eintrag eines Spielers falsch, lässt er nur diesen
Spieler aus. Freigaben gelten für ein Profil. Jede Welt braucht ein eigenes Serverprofil.
„Spielerschlüssel“ sind persönliche Daten: Sie stehen nur auf dem Server und nie im Diagnosebericht.

## Diagnosebericht

„Bericht speichern“ oder `esl diag bericht.zip` sammelt Zustand, Profile, Paketbeschreibungen, Dateiliste und Protokolle des
Modloaders. Benutzer- und Computername, Pfade, Steam-Namen und -Nummern, Adressen, Servername,
Passwörter und Spielerschlüssel werden ersetzt. Servereinstellungen, Freigaben und die Liste gesehener
Spieler kommen gar nicht hinein. Schau trotzdem kurz hinein, bevor du ihn weitergibst.

## Bauen und testen

Nötig ist das .NET SDK aus `launcher/global.json`. Es werden keine Pakete geladen.

```
powershell -ExecutionPolicy Bypass -File launcher\build-launcher.ps1 [-LowPriority] [-SkipTests]
powershell -ExecutionPolicy Bypass -File launcher\run-tests.ps1 [-Filter criterion=2] [-Baseline <Ordner>] [-Previews <Ordner>]
```

Zu den Tests gehört ein Durchgang, der jede Seite des Fensters im Speicher zeichnet und als Bild ablegt
(`-Previews`, sonst `launcher\out\previews`). Dabei öffnet sich kein Fenster. Er meldet falsche Bindungen,
Knöpfe ohne Funktion, Befehle ohne Knopf, fehlende Namen für Vorleseprogramme und abgeschnittene Texte.

Die Bilder der README zeigen Beispieldaten und einen Beispielordner. So entstehen sie neu, jedes hell (`mods.png`) und
dunkel (`mods-dunkel.png`):

```
launcher\tests\Esl.Views\bin\Release\net8.0-windows\Esl.Views.exe --readme docs\images <esl.settings.json der Minimap>
```

`-Baseline` zeigt auf Kopien der alten Dateien (`shroudtopia.json`, `mods\…`). Ohne sie werden drei
Tests übersprungen und als `SKIP` gemeldet. Das Ergebnis liegt in `launcher\out`.

| Projekt | Inhalt |
|---|---|
| `launcher/Esl.Core` | alle Regeln, ohne Fenster |
| `launcher/Esl.ViewModels` | was das Fenster zeigt und was seine Knöpfe tun, ohne Oberfläche |
| `launcher/Esl.Launcher` | `EslLauncher.exe`, die Oberfläche (WPF) |
| `launcher/Esl.Cli` | `esl.exe` |
| `launcher/tests/Esl.Tests` | Testprogramm; die Zahl in Klammern ist das Abnahmekriterium |
| `launcher/tests/Esl.Views` | zeichnet und prüft alle Seiten im Speicher |
| `launcher/tests/FakeServer` | Ersatz für den Server, zählt die Signale |
| `launcher/tests/resolve` | eigene Fälle für die Modauswahl; die gemeinsamen liegen in `tests/fixtures/resolve` |

## Prüfliste: Anforderungen, Ort im Fenster, Test

Die Tests stehen in `launcher/tests/Esl.Tests/WindowTests.cs`, wenn nichts anderes dabeisteht. Zu jedem
Fehler aus der unabhängigen Prüfung gibt es einen Test in `RegressionTests.cs`. Der Test
`EveryCommandWasPressedByATest` schlägt fehl, sobald ein Befehl von keinem Test ausgelöst wird.
`Esl.Views` schlägt fehl, sobald ein Befehl an keinem Bedienelement hängt.

| Anforderung | Ort und Befehl | Test |
|---|---|---|
| Ziel „Spielclient“ oder „Dedicated Server“ | Kopf: `SelectClientCommand`, `SelectServerCommand` | `FindsTheTargetsAndSwitchesBetweenThem` |
| Pfad, Build, aktives Profil | Kopf: `Folder`, `BuildText`, `SelectedProfile`; `ChooseFolderCommand`, `UseSteamFolderCommand`, `ShowFolderCommand` | `SteamFolderAndOwnFolder`, `NothingFound` |
| „Ohne Mods starten“, ehrliches „Vanilla“ | Kopf: `StartWithoutModsCommand` | `StartWithProfileAndWithoutMods` |
| „Mit Profil starten“, Hinweis auf die Gegenseite vor dem Start | Kopf: `StartCommand` | `StartWithProfileAndWithoutMods`, `RemarksComeBeforeTheStart` |
| „Server starten“, „Geordnet stoppen“, „Neu starten“, „Server startet noch“ | Kopf: `StartCommand`, `StopCommand`, `RestartCommand` | `ServerStartStopRestartKill` |
| nur selbst gestartete Server beenden, Doppelklick sendet ein Signal | Kopf: `StopCommand` | `ServerStartStopRestartKill`; `ServerTests` |
| sofort beenden, getrennt und mit Rückfrage | Kopf: `KillCommand` | `ServerStartStopRestartKill` |
| Schließen beendet nichts | `PrepareToCloseAsync` | `ServerStartStopRestartKill` |
| Name, Version, Seite, Schalter, Zustand und Abhilfe je Mod | Mods: `ToggleCommand`, `ReleaseCommand` | `ModSwitchesAndLinks`; `StatusTests` |
| Wege zu Einstellungen, Ausschlüssen, Freigaben | Mods: `SettingsCommand`, `PanelCommand` | `ModSwitchesAndLinks` |
| Einstellungen ohne JSON, aus `esl.settings.json` erzeugt | Einstellungen: `ToggleCommand`, `ResetCommand`, `Text` | `SettingsPageIsGenerated` |
| Ausschlussliste | Ausschlüsse: `AddCommand`, `AddAllCommand`, `RemoveCommand`, `ResetCommand` | `ExclusionsInTheWindow` |
| Freigaben: Zustimmung, Schalter, Arten, Reichweiten, Ausschlüsse, gesehene Spieler | Freigaben: `EnableCommand`, `DisableCommand`, `EnabledCommand`, `ObserveCommand`, `ToggleCommand` | `PermissionsInTheWindow` |
| „Verwaltung nur auf dem Server möglich“ | Freigaben am Client: `ServerCommand` | `PermissionsInTheWindow` |
| Profile anlegen, kopieren, umbenennen, zurücksetzen; Client ändert Server nicht | Profile: `CreateCommand`, `CopyCommand`, `EditedName`, `ResetCommand`, `UseCommand` | `ProfilesInTheWindow` |
| Paket: Vorschau, Konflikte, Sicherung, Rückgängig | Pakete: `OpenCommand`, `ExecuteCommand`, `CloseCommand`, `RemoveCommand`, `UndoCommand`, `ImportCommand` | `InstallConflictRemoveUndo`, `EmptyInstallationLeadsToThePackages`, `PackageThatWasExchangedAfterThePreviewIsNotInstalled` |
| unterbrochene Installation beim Start zurücknehmen und melden | Meldung und Hinweis über „Mods“ | `WindowTakesACutOffInstallationBackAndSaysSo`, `WindowNamesACutOffInstallationWhileTheGameRuns` |
| Doppelklick löst nichts zweimal aus | alle Knöpfe zum Starten, Installieren, Anlegen | `DoubleClickOnInstallKeepsTheWayBack`, `DoubleClickStartsAndCreatesOnce` |
| Dateien fremder Programme nur nach Rückfrage ändern | Andere Loader: `SwitchOffCommand`, `UndoCommand`, `ExportCommand` | `OtherLoaders` |
| Protokollansicht | Protokoll: `ProblemsCommand`, `FolderCommand`, `Filter` | `LogView` |
| anonymer Diagnosebericht | Diagnose: `ExportCommand`, `ShowReportCommand`, `VerifyCommand` | `DiagnosisAndVerify`; `DiagnosisTests` |
| Änderungen während das Spiel läuft: „Neustart erforderlich“ | Meldung | `RunningClient` |
| Kommandozeile mit Rückgabewerten | [launcher-cli.md](launcher-cli.md) | `Esl.Tests` |

## Stand

| Teil | Stand |
|---|---|
| Regeln und Kommandozeile | fertig, geprüft mit Testordnern und einem Ersatzserver |
| Start des Spiels über Steam | am 24.12.2026 im echten Spiel geprüft, bis ins Hauptmenü, mit `esl` |
| Start und Stopp des echten Dedicated Servers | am 24.12.2026 mit einer Kopie des Servers ohne Spieler geprüft, ohne Mod und mit Loot Magnet Server, mit `esl` |
| Zustand aus dem laufenden Spiel | am 24.12.2026 im Fenster gesehen, Seite „Mods“ |
| Fenster | Befehle geprüft und Seiten im Speicher gezeichnet; Bedienung mit Maus und Tastatur: Live-Test offen |
| Freigaben im laufenden Betrieb | am 24.12.2026 auf einer Kopie des Servers ohne Spieler geprüft |
| Spielen in einer Welt, Server mit echten Spielern | nicht geprüft |
| Linux, Wine, Proton, AMP | nicht geprüft |
