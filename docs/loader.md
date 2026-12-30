# Loader

Installation von Hand: `loader/ANLEITUNG-client.txt` und `loader/ANLEITUNG-server.txt`. Mit dem Programm
ESL Loader geht es einfacher, siehe [launcher.md](launcher.md).

## Ablauf beim Start

1. Das Spiel lädt `dinput8.dll` aus seinem Ordner. Das ist unser Proxy. Er reicht alle sechs Funktionen an
   die echte DLL von Windows weiter.
2. Noch vor dem ersten Befehl des Spiels lädt er `esl\loader\esl_core.dll`. Der Kern liest Modus, Profil,
   Mods und den Merker des letzten Starts und lädt die gewählten DLLs.
3. Sobald das Spiel läuft (es hat `winmm.dll` geladen, sonst nach 3 Sekunden), startet ein eigener Thread die
   Mods, eine nach der anderen, und ruft sie danach regelmäßig auf.
4. Nach 60 Sekunden ohne Fehler gilt der Start als geschafft. Als letzte gute Auswahl merkt sich der Loader
   genau die Mods, die dann laufen. Eine ausgefallene Mod gehört nicht dazu.

Fehlt der Kern oder ist er beschädigt, startet das Spiel ohne unsere Mods, und es entsteht kein neues Log.
In allen anderen Fällen steht der Grund im Log. Schaltet das Profil eine Mod ein, die nicht installiert ist,
steht dort eine Zeile `WARN` mit ihrer Kennung; in `status.json` kommt sie nicht vor. Ein Fenster mit einer Fehlermeldung öffnet der Loader nie.

## Dateien

| Datei | Inhalt |
|---|---|
| `esl\state\mode.json` | Modus (`profile` oder `off`) und Profil. Fehlt sie, laufen im Spiel keine Mods und auf einem Server alle, siehe unten |
| `esl\profiles\<Profil>.json` | welche Mods an sind |
| `esl\state\status.json` | was in diesem Start wirklich passiert ist |
| `esl\state\session.json` | Merker: Was tut der Loader gerade? |
| `esl\state\last_good.json` | die Mods, die zuletzt 60 Sekunden gelaufen sind |
| `esl\state\quarantine.json` | was nach Abstürzen wegbleibt |
| `esl\state\menu_note.json` | Zeile im Hauptmenü: an oder aus, und ob das Spiel mit ihr abgebrochen ist. Fehlt sie, ist die Zeile an |
| `esl\logs\esl-client.log`, `esl-server.log` | Log dieses Starts; ältere mit `.1` bis `.9`, je höchstens 8 MB |

Programme, die `session.json` lesen: Beim normalen Ende schreibt der Loader ein letztes Mal direkt in die
Datei. Wer genau dann liest, sieht eventuell halben Text und muss noch einmal lesen. Alle anderen Dateien
werden immer als Ganzes ersetzt.

## Auf einem Server

**Ohne `mode.json` sind alle Mods an**, die in `esl\mods` liegen und für den Server gemacht sind. Das Profil heißt dann
`standard`, die Einstellungen liegen in `esl\config\standard`. Der Loader legt dafür weder `mode.json` noch ein Profil an. Alle anderen
Regeln gelten wie sonst, auch der sichere Start. Gibt es `mode.json`, gilt genau das, was darin steht. Ist sie beschädigt oder fehlt
ihr Profil, laufen keine Mods.

**Konsole:** Der Loader schreibt auch in die Ausgabe des Servers, also dorthin, wo zum Beispiel AMP seine Konsole hernimmt.
Jede Zeile beginnt mit `[ESL Loader]`:

- Version und Stand des Servers, Modus und Profil, jede gefundene Mod
- jede Änderung am Zustand einer Mod und an dem Text, den sie über sich meldet
- alle Zeilen mit `WARN` und `ERROR`, auch die der Mods

Alles andere steht nur in `esl-server.log`. Lange Zahlen wie Schlüssel von Spielern und Adressen im Speicher erscheinen in der
Konsole als `0x...`. Die Ausgabe ist UTF-8. `logLevel` in `mode.json` gilt auch hier: Mit `warn` bleiben nur Warnungen und Fehler.

Hat der Server keine Ausgabe oder liest sie niemand, läuft er trotzdem normal weiter. Ein eigener Thread schreibt die Zeilen. Kommt er
nicht voran, warten höchstens 256 Zeilen, weitere fallen weg. Unter Windows lässt er in einer Pipe die Hälfte für die Ausgabe des
Servers selbst frei und versucht es dann nur noch selten, jedes Mal nach der doppelten Pause. Endet der Server,
können die letzten Zeilen in der Konsole fehlen. Im Log stehen sie.

## Zeile im Hauptmenü

Oben rechts im Hauptmenü steht, was läuft: „ESL Loader: 2 Mods geladen“. Läuft eine eingeschaltete Mod nicht, steht
das dahinter, auch wenn sie im Profil steht, aber gar nicht installiert ist. Beim Laden einer Welt verschwindet die Zeile.

- Gezeichnet wird sie von `esl\loader\overlay\esl_overlay.dll`, einer Vulkan-Schicht. Der Loader gibt sie nur diesem
  einen Spielprozess mit (`VK_ADD_IMPLICIT_LAYER_PATH`), in Windows wird nichts eingetragen. Läuft das Spiel als
  Administrator oder ist der Grafiktreiber sehr alt, beachtet Vulkan diese Angabe nicht, und die Zeile fehlt.
- Ob das Hauptmenü offen ist, liest der Loader aus `enshrouded.log` im Spielordner, also aus dem Log des Spiels.
- Es gibt sie nicht auf einem Server, nicht mit `"mode": "off"` und nicht, wenn das Spiel ohne Steam gestartet wird: Dann
  beendet es sich sofort, und Steam startet es neu.
- Bricht das Spiel mit ihr in der ersten Minute ab und keine Mod ist als Ursache bekannt, laufen im nächsten Start
  dieselben Mods ohne die Zeile. Hält das Spiel dann durch, lag es an ihr. Beim zweiten Mal lässt diese Version des
  Loaders sie weg, bis du `esl\state\menu_note.json` löschst. Bricht es wieder ab, gelten die Regeln für die Mods.
- Geht beim Zeichnen etwas schief, zeigt das Spiel sein Bild ohne die Zeile. Der Grund steht im Log. Steht dort
  `main menu: drawn`, wurde sie gezeichnet.
- Nicht gewünscht? In `esl\state\menu_note.json` `{ "show": false }` eintragen. Gibt es die Datei schon, nur `show` ändern.

## Zustände in `status.json`

Die Prüfungen laufen in dieser Reihenfolge, die erste zählt. `reason` erklärt den Grund auf Deutsch.

| `state` | Bedeutung | Was tun? |
|---|---|---|
| `loaded` | DLL geladen, noch nicht gestartet | kurz warten |
| `active` | läuft | |
| `disabled` | im Profil aus oder nicht eingetragen | einschalten |
| `bad_manifest` | `esl.mod.json` fehlt, ist beschädigt oder für einen neueren Loader; oder der Ordner heißt anders als die Mod | neu installieren |
| `duplicate_id` | dieselbe Mod liegt in zwei Ordnern | einen Ordner löschen |
| `wrong_side` | Client-Mod auf dem Server oder umgekehrt | aus diesem Profil nehmen |
| `bad_file` | Datei fehlt, wurde geändert oder ist keine 64-Bit-DLL | neu installieren |
| `quarantined` | das Spiel endete, während diese Version geladen oder gestartet wurde | Sperre aufheben; passiert es wieder, aktualisieren |
| `skipped_foreign` | Shroudtopia lädt diese Mod schon | nur einen der beiden Wege benutzen |
| `conflict` | verträgt sich nicht mit einer anderen aktiven Mod | eine ausschalten |
| `missing_dep` | benötigte Mod, passende Loader-Version oder geprüfter Spielstand fehlt | nachinstallieren oder aktualisieren |
| `cycle` | Mods brauchen sich gegenseitig | Fehler im Paket, bitte melden |
| `fallback_off` | bleibt nur in diesem Start aus, siehe unten | |
| `failed` | Mod konnte nicht starten oder ist abgestürzt; das Spiel läuft weiter | Log ansehen |

## Sicherer Start

Vor jedem Aufruf in eine Mod schreibt der Loader ihren Namen in `session.json`. Beim nächsten Start weiß
er dadurch, was zuletzt passiert ist:

| Letzter Start | Dieser Start |
|---|---|
| normal beendet, oder länger als 60 Sekunden gelaufen | normal |
| endete, während eine Mod geladen oder gestartet wurde | diese Mod kommt in Quarantäne, die anderen laufen |
| endete dreimal hintereinander ordentlich, während dieselbe Mod geladen oder gestartet wurde | diese Mod kommt in Quarantäne, die anderen laufen |
| endete, als die Mods geladen, aber noch nicht gestartet waren | ohne Mods |
| endete in den ersten 60 Sekunden, mit der Zeile im Hauptmenü | dieselben Mods, ohne die Zeile |
| endete in den ersten 60 Sekunden, ohne die Zeile | nur Mods der letzten guten Auswahl; gibt es keine: ohne Mods |
| genau diese letzte gute Auswahl hat die ersten 60 Sekunden nicht geschafft | ohne Mods |
| endete im Loader selbst oder in einer fremden DLL aus `dinput8-chain.ini` | ohne Mods, die fremden DLLs werden genannt |
| Merker beschädigt | ohne Mods |
| läuft noch (zweites Spielfenster) | normal, der Merker bleibt beim ersten |

- Das gilt für einen Start. Scheitert dieselbe Auswahl ein zweites Mal, bleibt es dabei, bis du die Auswahl
  änderst oder ihre Sperre aufhebst.
- Fällt nur eine Mod aus und das Spiel läuft weiter, zählen die 60 Sekunden ab dem letzten Fehler. Ein Absturz
  Stunden später sperrt also nichts.
- Das Spiel fängt eigene Abstürze oft selbst ab und beendet sich dann ordentlich, mit dem Code 42, 41 oder 23. In
  den ersten 60 Sekunden zählt auch das als Absturz, ebenso jeder Fehlercode von Windows (ab 0xC0000000). Nur
  Strg+C und das Schließen des Konsolenfensters (0xC000013A) sind ein normales Ende.
- **Starte das Spiel über Steam oder ESL Loader, nicht direkt über `enshrouded.exe`.** Sonst beendet es sich
  sofort wieder und Steam startet es neu. Den Mods schadet das nicht: Ein ordentliches Ende während eines
  Modstarts zählt nicht als Absturz, außer die aufgerufene Mod selbst hat das Spiel beendet. Erst wenn dasselbe
  dreimal hintereinander bei derselben Mod passiert, bleibt sie weg: Vielleicht beendet ein Thread der Mod das
  Spiel, oder es hängt dort, und du schließt es jedes Mal.
- Die Quarantäne einer Mod endet mit einer neuen Version oder mit „Sperre aufheben“ im ESL Loader. Von Hand:
  `"clearQuarantine": ["<Mod>"]` in `mode.json` eintragen. Das hebt auch die Sperre ganzer Auswahlen auf; der Loader
  entfernt den Eintrag danach.
- Wer das Spiel in den ersten 60 Sekunden mit dem Task-Manager beendet, sieht dasselbe wie nach einem Absturz.
- Fehler beim Starten und im Betrieb fängt der Loader ab: Die Mod ist dann `failed`, die anderen laufen weiter.
  Fehler in einem eigenen Thread der Mod und beim Laden ihrer DLL kann er nicht abfangen. Beim Laden kann das
  Spiel dann eine Minute hängen, weil Windows erst einen Fehlerbericht erstellt. Du kannst es beenden; beim
  nächsten Start fehlt diese Mod.
- Lässt sich `quarantine.json` nicht lesen, weil ein anderes Programm sie festhält, startet das Spiel ohne Mods.
  Sonst könnte eine gesperrte Mod laufen.
- Liegt `esl\state\journal.json` da oder installiert ESL Loader gerade etwas, starten keine Mods:
  „Installation nicht abgeschlossen“.

## Andere Mods mit `dinput8.dll`

Den Namen kann es nur einmal geben. Eine fremde `dinput8.dll` wird nie überschrieben. Damit beide laufen,
trägst du die andere DLL unter neuem Namen in `dinput8-chain.ini` neben dem Spiel ein:

```ini
[Chain]
; ein Eintrag je Zeile, Pfad ab dem Spielordner
andere.dll
```

Kommentare beginnen mit `;`, `#` oder `//`. Volle Pfade und `..` sind nicht erlaubt, höchstens 32 Einträge.
Diese DLLs werden immer geladen, auch wenn unsere Mods aus sind. Umgekehrt geht es auch: Unsere `dinput8.dll`
funktioniert unter einem anderen Namen, zum Beispiel `esl-loader.dll`, in der Kette eines anderen Loaders.

## Mods für Shroudtopia

Pakete mit `"type": "shroudtopia"` startet der Adapter `esl_shroudtopia.dll`. Er verhält sich wie Shroudtopia
0.1.1: `Load`, dann `Activate`, danach alle 500 ms `Update`. Er braucht die Microsoft Visual C++ Runtime (x64).
Fehlt sie, bleiben nur diese Mods aus. Nicht unterstützt sind `WriteJump`, `InjectShellcode` und `CreateDetour`:
Sie melden einen Fehler und stehen einmal im Log. Die Einstellungen kommen aus dem Profil; der Adapter schreibt
sie nach `esl\state\adapter\shroudtopia.json`.

## Grenzen

- Geprüft mit einem nachgebauten Spielprogramm und im echten Spiel (Build 27410447, mit Minimap Plus und Loot
  Magnet): mehrere Stunden allein in einer Welt gespielt, am 25. und 26.12.2026. Auf einer Kopie des Dedicated
  Servers (Build 27410843) lief Version 0.9.0 ohne Mod, 0.11.0 mit Loot Magnet Server, aber ohne Spieler. Am 29.12.2026
  startete 0.11.0 auf einem echten Server in AMP (Linux mit Wine).
- **Am 30.12.2026 liefen ESL Loader 0.12.0 und Loot Magnet Server 2.1.0 auf einem echten Server in AMP (Linux mit Wine); laut Betreiber
  funktioniert es dort.** Ein Server mit vielen Spielern ist nicht getestet.
- Auf einer Kopie des Serverprogramms unter Windows, ohne Spieler, sind am 30.12.2026 außerdem belegt: der Start auf einem
  sauberen Server, das Update von ESL Loader 0.11.0 mit den alten Einstellungen, die Zeilen des Loaders in der Konsole und ein
  sauberes Beenden.
- Die Zeile im Hauptmenü ist auf einer Grafikkarte geprüft (GTX 1660, mit und ohne HDR), im echten Spiel noch nicht.
- Dateien über 1 MB (Profile, Einstellungen, Listen) liest der Loader nicht. Sie gelten als beschädigt.
- Linux: Der Server in AMP oben ist der einzige Beleg. Das Spiel unter Wine oder Proton ist **nicht getestet.**
- Eine Mod ist fremder Code mit allen Rechten des Spiels. Prüfsummen zeigen, dass eine Datei unverändert ist,
  nicht, dass sie harmlos ist.
- Der Loader liest den Spielstand (`gameBuild`) aus Steams `appmanifest`, bei einem Server von steamcmd auch aus
  dessen eigenem Ordner `steamapps`. In einer Kopie ohne diese Datei erkennt
  er nur die Stände 27410447 (Spiel) und 27410843 (Server); sonst steht dort `unknown`, und jede Mod gilt als
  „nicht geprüft“.

## Tests

`build-release.ps1` baut und startet alles Folgende ohne Fenster und nur in `build\tests`:

- `core_test.exe`: Dateien, JSON, Prüfsummen, Auswahl der Mods, jede Zeile der Tabelle oben.
- `tests\fakegame_test.py`: startet ein nachgebautes Spiel mit den echten DLLs. Einzelne Tests:
  `python -I tests\fakegame_test.py row_ chain`. Mit `ESL_TEST_SHROUDTOPIA_MODS=<Ordner>` werden auch
  veröffentlichte Shroudtopia-Mods geprüft (als Kopie).
