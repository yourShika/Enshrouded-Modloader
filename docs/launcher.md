# Launcher und Kommandozeile

Der Launcher installiert Mods, verwaltet Profile und startet den Spielclient oder den Dedicated
Server. Alles, was er kann, geht auch mit der Kommandozeile `esl.exe`, siehe
[launcher-cli.md](launcher-cli.md). Welche fremden Mods sich vertragen, steht in
[kompatibilitaet.md](kompatibilitaet.md).

Voraussetzung: Windows 10 oder 11 (x64) mit der .NET-8-Laufzeit. Das Programm lädt nichts aus dem
Internet und braucht keine Administratorrechte. Unter Linux, Wine, Proton oder AMP wurde es nicht getestet.

## Was wo liegt

Alles Eigene liegt im Spielordner unter `esl`, dazu kommt nur `dinput8.dll`. In den Ordner `mods`
von Shroudtopia schreibt der Launcher nichts, außer du verlangst es mit `export-legacy`.

| Ort | Inhalt |
|---|---|
| `esl\mods\<Mod>` | installierte Pakete, werden nur gelesen |
| `esl\profiles` | Profile: welche Mods an sind |
| `esl\config\<Profil>\<Mod>` | Einstellungen, je Profil getrennt |
| `esl\config\_vorlage` | Stand nach der Übernahme aus der alten Installation |
| `esl\data\<Mod>` | Daten für alle Profile, zum Beispiel die Höhlenkarte |
| `%LOCALAPPDATA%\EnshroudedModloader` | Sicherungen |

Spielclient und Dedicated Server haben eigene Ordner. Eine Änderung am Client ändert nie den Server.

## Regeln beim Installieren

1. Zuerst wird das ganze Paket geprüft: erlaubte Namen, keine Verknüpfungen, keine doppelten oder
   ungelisteten Dateien, Prüfsummen, 64-Bit-DLL mit passendem Einstieg, höchstens 5.000 Dateien und
   512 MB. Aus dem Paket wird dabei nichts ausgeführt.
2. Prüfsummen zeigen, dass ein Paket vollständig ist. Sie beweisen nicht, von wem es stammt.
3. Vor jeder Änderung entsteht eine Sicherung. Bricht etwas ab, auch durch einen Stromausfall, gilt
   beim nächsten Aufruf wieder der alte oder schon der neue Stand, nie eine Mischung.
4. Ersetzt und entfernt werden nur Dateien, die der Launcher selbst angelegt hat und die unverändert
   sind. Geänderte, fremde und eigene Dateien bleiben liegen, ebenso alle Einstellungen.
5. Eine fremde `dinput8.dll` wird nie überschrieben.
6. Solange das Spiel oder der Server aus diesem Ordner läuft, wird nichts installiert oder entfernt.

## Übernahme der alten Installation

Beim Installieren einer Mod werden vorhandene Einstellungen und Höhlenkarten kopiert. Die alten
Dateien bleiben unverändert. Gibt es im neuen Ordner schon Daten, bleiben diese.

Pakete für Shroudtopia (Ordner `mods/<Name>/` mit `mod.json`) nimmt der Launcher auch an. Er zeigt
dann „Herkunft nicht geprüft“ und behandelt sie als experimentell.

Lädt Shroudtopia dieselbe Mod schon, startet der Modloader sie nicht noch einmal. `esl foreign
shroudtopia-off` kann den Hauptschalter von Shroudtopia ausschalten. Vorher siehst du, was sich
ändert, es wird gesichert, und du kannst es zurücknehmen.

## Was die Zustände bedeuten

| Anzeige | Bedeutung |
|---|---|
| aus | im Profil ausgeschaltet oder Modloader aus |
| aktiviert | startet beim nächsten Mal mit; läuft noch nicht nachweislich |
| tatsächlich geladen | der Modloader im laufenden Spiel meldet die Mod als aktiv |
| tatsächlich geladen, eingeschränkt | aktiv, aber ein Teil fehlt; der Grund steht dabei |
| wartet auf Neustart | nach dem Start geändert |
| auf diesem Server inaktiv | die Mod läuft, kann hier aber nichts tun |
| Konflikt | eine andere Mod oder ein anderer Loader erledigt dasselbe |
| Fehler | Grund und Abhilfe stehen dabei |
| nicht geprüft (Zusatz) | mit dieser Spielversion nicht getestet |

## „Ohne Mods starten“

Unsere `dinput8.dll` wird dafür umbenannt, von uns läuft dann nichts. Hängen andere DLLs daran
(`dinput8-chain.ini`), wird stattdessen nur der Modloader abgeschaltet. Das Wort „Vanilla“ erscheint
nur, wenn kein anderer Loader und keine bekannte Mod gefunden wurde. Sonst steht dort: „Eigene Mods
aus. Fremde Loader sind noch aktiv: …“.

## Dedicated Server beenden

Zum geordneten Beenden bekommt der Server genau ein Signal (Strg+Untbr) und hat dann 90 Sekunden
Zeit zum Speichern. Ein zweites Signal würde ihn hängen lassen, deshalb wird nie eins gesendet, auch
nicht bei einem zweiten Klick. Solange die Welt noch lädt, heißt es „Server startet noch“, und es wird
nichts gesendet. Beendet wird nur ein Server, den dieses Programm gestartet hat. Sofort beenden ist eine
eigene Aktion, dabei kann der letzte Spielstand fehlen.

## Automatisches Sammeln auf dem Server

Der Server-Teil sammelt nur für Spieler, die du freigibst und die zugestimmt haben. Ohne Freigabe
passiert nichts. Freigaben gelten für ein Profil. Jede Welt braucht ein eigenes Serverprofil.
„Spielerschlüssel“ sind persönliche Daten: Sie stehen nur auf dem Server und nie im Diagnosebericht.

## Diagnosebericht

`esl diag bericht.zip` sammelt Zustand, Profile, Paketbeschreibungen, Dateiliste und Protokolle des
Modloaders. Benutzer- und Computername, Pfade, Steam-Namen und -Nummern, Adressen, Servername,
Passwörter und Spielerschlüssel werden ersetzt. Servereinstellungen, Freigaben und die Liste gesehener
Spieler kommen gar nicht hinein. Schau trotzdem kurz hinein, bevor du ihn weitergibst.

## Bauen und testen

Nötig ist das .NET SDK aus `launcher/global.json`. Es werden keine Pakete geladen.

```
powershell -ExecutionPolicy Bypass -File launcher\build-launcher.ps1 [-LowPriority] [-SkipTests]
powershell -ExecutionPolicy Bypass -File launcher\run-tests.ps1 [-Filter criterion=2] [-Baseline <Ordner>]
```

`-Baseline` zeigt auf Kopien der alten Dateien (`shroudtopia.json`, `mods\…`). Ohne sie werden drei
Tests übersprungen und als `SKIP` gemeldet. Das Ergebnis liegt in `launcher\out`.

| Projekt | Inhalt |
|---|---|
| `launcher/Esl.Core` | alle Regeln, ohne Fenster |
| `launcher/Esl.Cli` | `esl.exe` |
| `launcher/tests/Esl.Tests` | Testprogramm; die Zahl in Klammern ist das Abnahmekriterium |
| `launcher/tests/FakeServer` | Ersatz für den Server, zählt die Signale |
| `launcher/tests/resolve` | eigene Fälle für die Modauswahl; die gemeinsamen liegen in `tests/fixtures/resolve` |

## Stand

| Teil | Stand |
|---|---|
| Regeln und Kommandozeile | fertig, geprüft mit Testordnern und einem Ersatzserver |
| Start des Spiels über Steam | implementiert, Live-Test offen |
| Start und Stopp des echten Dedicated Servers | implementiert, Live-Test offen |
| Zustand aus dem laufenden Spiel | implementiert, Live-Test offen |
| Fenster | noch nicht umgesetzt |
| Linux, Wine, Proton, AMP | nicht geprüft |
