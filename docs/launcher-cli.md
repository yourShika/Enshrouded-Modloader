# Kommandozeile `esl`

```
esl <Befehl> [--install <Ordner> | --side client|server] [--json]
```

Ohne `--install` wird die Installation über Steam gesucht, Vorgabe ist der Spielclient. `--steam-path
<Ordner>` nennt einen anderen Steam-Ordner. Mit `--json` kommt genau ein JSON-Objekt:
`exitCode`, `messages` (Texte), `data` (Werte) und bei einem Fehler `error`. Umgeleitete Ausgabe ist UTF-8.

Wurde eine Installation unterbrochen, räumt jeder Befehl für diesen Ordner zuerst auf und sagt es
(`data.recovered`). Geht das gerade nicht, weil das Spiel oder eine andere Installation läuft, steht der
Grund in `data.pending`. Bis dahin lädt der Modloader keine Mods.

## Ergebniscodes

| Code | Bedeutung |
|---|---|
| 0 | erledigt |
| 1 | interner Fehler oder beschädigte Datei |
| 2 | falscher Aufruf, unzulässiger Wert oder fehlende Bestätigung |
| 3 | Installation oder Modloader nicht gefunden |
| 4 | Paket ungültig; bei `verify`: eigene Dateien fehlen oder sind verändert |
| 5 | Abhängigkeit fehlt oder Konflikt |
| 6 | fremde Datei im Weg (`dinput8.dll`) |
| 7 | Spiel oder Server läuft |
| 8 | Start fehlgeschlagen |
| 9 | Server startet noch (nichts gesendet) oder hat sich nicht rechtzeitig beendet |
| 10 | der Server wurde nicht mit diesem Programm gestartet |
| 11 | Fehler, alter Stand wiederhergestellt |
| 12 | erledigt, gilt aber erst nach einem Neustart |
| 13 | eine andere Installation läuft gerade oder die Datei ist belegt |

Bei jedem Code außer 0 und 12 ist die verlangte Änderung nicht erfolgt. Ausnahme ist Code 9 nach
Ablauf der Wartezeit: Der Server hat sein Signal dann schon bekommen und speichert vielleicht noch.

## Überblick

| Befehl | Wirkung |
|---|---|
| `detect` | gefundene Installationen mit Build |
| `status` | Modloader, Profil, Zustand jeder Mod, andere Loader; `data.ledgerProblem`, wenn die Liste der installierten Dateien beschädigt ist; `data.coreMissing`, wenn `esl\loader\esl_core.dll` fehlt: Dann startet keine Mod |
| `verify` | vergleicht alle installierten Dateien mit den Prüfsummen; meldet auch bei einer Einrichtung von Hand, wenn `esl_core.dll` fehlt |
| `diag <zip>` | Diagnosebericht ohne persönliche Daten |

## Pakete

| Befehl | Wirkung |
|---|---|
| `install <zip> [--dry-run]` | prüft und installiert; mit `--dry-run` nur Vorschau. Ist dieselbe Version schon da und unverändert, steht das in der Ausgabe |
| `uninstall <Mod>\|loader [--dry-run]` | entfernt eigene, unveränderte Dateien; Einstellungen bleiben |
| `rollback [<Mod>\|loader]` | nimmt die letzte Änderung zurück; ein zweites Mal stellt sie wieder her |
| `import <Mod>` | wiederholt die Übernahme alter Einstellungen; vorhandene bleiben |

Liegt neben `name.zip` eine Datei `name.sha256.txt` mit der Prüfsumme der Zip-Datei, muss sie stimmen.

## Profile, Mods und Einstellungen

| Befehl | Wirkung |
|---|---|
| `profile list` | alle Profile, `*` ist das aktive; fehlende Mods haben den Zusatz „nicht installiert“ |
| `profile use <id>` | gilt ab dem nächsten Start; nennt Mods, die nicht installiert sind |
| `profile create <Name> [--template <id>]` | neu; Vorlagen: `vanilla`, `nur-minimap`, `nur-loot`, `beide`, `dedicated-server` |
| `profile copy <id> <Name>`, `rename <id> <Name>` | kopieren, umbenennen |
| `profile reset <id>` | zurück zur Vorlage; der alte Stand kommt in die Sicherung. Ist eine Datei gerade offen, bleibt alles wie es war (11) |
| `mod list` | was mit dem aktiven Profil startet, sonst der Grund |
| `mod enable\|disable <Mod> [--profile <id>]` | ein- und ausschalten; ein Konflikt wird abgelehnt (5) |
| `mod settings <Mod>` | alle Einstellungen mit Wert |
| `mod set <Mod> <Schlüssel> <Wert>` | ändert einen Wert und prüft ihn vorher. Fehlt die Datei noch, entsteht sie; was nicht darin steht, hat die Vorgabe. Bei Loot Magnet Server ist darin niemand freigegeben. Eine Taste, die derselbe Mod schon benutzt, wird abgelehnt (2); benutzt sie ein anderer eingeschalteter Mod, steht das in der Ausgabe |

## Starten und stoppen

| Befehl | Wirkung |
|---|---|
| `start [--profile <id>]` | Client über Steam, Server ohne Fenster |
| `start --no-mods` | ohne eigene Mods; nennt, was sonst noch aktiv ist |
| `stop [--timeout <Sekunden>]` | nur Server: genau ein Signal, dann warten (90 s) |
| `restart` | `stop`, dann `start` mit demselben Profil |
| `kill --confirm` | beendet den Server sofort, ohne zu speichern |

## Ausschlussliste

`exclusions list | add <Nummer|Name> [--all-with-name] | remove <Nummer> | reset [--profile <id>]`

Nur für den Spielclient. Auf dem Server hat jeder Spieler eine eigene Liste, siehe `players exclude`.
Hat ein Profil noch keine eigenen Einstellungen, zeigt `list` die übernommenen, die es beim nächsten Start bekommt.

Namen kennt das Programm erst, wenn das Spiel einmal mit Loot Magnet gestartet wurde. Heißen mehrere
Gegenstände gleich, nennt es alle Nummern. `--all-with-name` nimmt sie zusammen auf. Höchstens 1.024
Einträge. Ist die Liste mitsamt ihrer Kopie beschädigt, sammelt Loot Magnet nichts von selbst, bis du
sie mit `reset` leerst.

## Freigaben auf dem Server

Nur mit `--side server` oder dem Serverordner.

| Befehl | Wirkung |
|---|---|
| `players list` | Freigaben mit eigenen Radien und Zahl der ausgenommenen Gegenstände, dazu gesehene Spieler (persönliche Daten) |
| `players enable <Schlüssel> --confirmed-by-player [--categories a,b]` | freigeben, wenn der Spieler zugestimmt hat; die erste Freigabe schaltet den Server-Teil mit ein |
| `players disable <Schlüssel>` | ausschalten |
| `players set <Schlüssel> [--categories a,b] [--radius enemy_corpses=6,…] [--label <Text>]` | ändern; `enemy_corpses=` ohne Wert löscht den eigenen Radius |
| `players exclude <Schlüssel> add\|remove <Nummer>` | Gegenstand für diesen Spieler ausnehmen |
| `players limits [--enabled on\|off] [--observe-only on\|off] [--categories a,b] [--max-radius <Meter>]` | Grenzen für alle |
| `players validate` | prüft die Datei |

Kategorien: `ground_pickables`, `enemy_corpses`, `world_chests`. `mined_drops` ist erlaubt, der
Server wertet es aber nicht aus und die Ausgabe sagt es. Ein Radius hat höchstens 12 m, bei Truhen 8 m.
Ist die Grenze des Servers (`--max-radius`) kleiner, gilt sie; auch das steht in der Ausgabe.

Ist `loot_server_settings.json` beschädigt, wird sie nicht geändert. Ein laufender Server nutzt so lange die
letzten gültigen Freigaben. Berichtige die Datei oder lösche sie: Dann ist niemand mehr freigegeben.
Ist nur der Eintrag eines Spielers falsch, lässt der Server nur diesen Spieler aus, alles andere gilt.

## Fremde Dateien und gesperrte Mods

| Befehl | Wirkung |
|---|---|
| `foreign list` | andere Loader, bekannte Mods, unbekannte DLLs; ein ausgeschaltetes Shroudtopia „lädt keine Mods“ |
| `foreign shroudtopia-off` | zeigt die Änderung an `shroudtopia.json` |
| `foreign shroudtopia-off --allow-foreign-edit` | führt sie nach einer Sicherung aus |
| `foreign undo` | nennt die Dateien, die zurückgeholt würden |
| `foreign undo --allow-foreign-edit` | nimmt die letzte Änderung an fremden Dateien zurück |
| `export-legacy minimap_mod` | nennt die neueren Höhlenkarten |
| `export-legacy minimap_mod --allow-foreign-edit` | kopiert neuere Höhlenkarten zur alten Minimap zurück; `foreign undo` nimmt es zurück |
| `quarantine list`, `quarantine release <Mod>` | nach einem Absturz gesperrte Mods anzeigen, freigeben. Ist eine ganze Auswahl gesperrt, genügt eine der installierten Mods; `list` sagt, ob es die jetzige ist. Ist `mode.json` beschädigt, zuerst ein Profil wählen |

Ohne `--allow-foreign-edit` zeigen diese Befehle nur, was sie tun würden, und enden mit Code 2.
Ausnahme: Gibt es nichts zu kopieren, sagt `export-legacy` das und endet mit 0.
