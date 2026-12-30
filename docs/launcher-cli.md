# Kommandozeile `esl`

```
esl <Befehl> [--install <Ordner> | --side client|server] [--json]
```

Ohne `--install` wird die Installation über Steam gesucht, Vorgabe ist das Spiel. `--steam-path
<Ordner>` nennt einen anderen Steam-Ordner. Mit `--json` kommt genau ein JSON-Objekt:
`exitCode`, `messages` (Texte), `data` (Werte) und bei einem Fehler `error`. Umgeleitete Ausgabe ist UTF-8.

Wurde eine Installation unterbrochen, räumt jeder Befehl für diesen Ordner zuerst auf und sagt es
(`data.recovered`). Geht das gerade nicht, weil das Spiel oder eine andere Installation läuft, steht der
Grund in `data.pending`. Bis dahin lädt der ESL Loader keine Mods.

Die fertigen Profile früherer Versionen („Beide“, „Nur Loot“ und so weiter) räumt der erste Befehl nach dem
Update auf und sagt es (`data.oldProfiles`): Das aktive bleibt mit Mods und Einstellungen und heißt dann „Standard“,
nie geänderte kommen in die Sicherung, geänderte bleiben als eigene Profile.

## Ergebniscodes

| Code | Bedeutung |
|---|---|
| 0 | erledigt |
| 1 | interner Fehler oder beschädigte Datei |
| 2 | falscher Aufruf, unzulässiger Wert oder fehlende Bestätigung |
| 3 | Installation oder ESL Loader nicht gefunden |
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
| `status` | ESL Loader, Profil, Zustand jeder Mod, andere Loader; `data.ledgerProblem`, wenn die Liste der installierten Dateien beschädigt ist; `data.changed`, wenn seit dem Start etwas geändert wurde; `data.coreMissing`, wenn `esl\loader\esl_core.dll` fehlt: Dann startet keine Mod |
| `verify` | vergleicht alle installierten Dateien mit den Prüfsummen; meldet auch bei einer Einrichtung von Hand, wenn `esl_core.dll` fehlt |
| `diag <zip>` | Bericht für die Fehlersuche, ohne persönliche Daten |

Zustand einer Mod in `status` (`data.mods[].status`, für Programme `data.mods[].kind`):

| Text | `kind` | Bedeutung |
|---|---|---|
| Ausgeschaltet | `Off` | im Profil ausgeschaltet |
| Startet mit dem Spiel, Startet mit dem Server | `Enabled` | eingeschaltet, läuft gerade nicht |
| Pausiert | `Paused` | eingeschaltet, startet aber nicht. Der Grund steht dabei: Mods sind insgesamt ausgeschaltet, der ESL Loader fehlt oder ist unvollständig, das Profil ist beschädigt |
| Läuft, Läuft eingeschränkt | `Loaded` | der ESL Loader im laufenden Spiel meldet die Mod als aktiv |
| Ab dem nächsten Start | `WaitingForRestart` | es läuft etwas anderes als jetzt gewählt |
| Auf diesem Server ohne Wirkung | `InactiveOnServer` | die Mod ist geladen, tut hier aber nichts |
| Konflikt | `Conflict` | eine andere Mod oder ein anderer Loader erledigt dasselbe |
| Fehler | `Error` | die Mod startet nicht; Grund und Abhilfe stehen dabei |

## Pakete

| Befehl | Wirkung |
|---|---|
| `install <zip> [--dry-run] [--older]` | prüft und installiert; mit `--dry-run` nur Vorschau. Eine ältere Version als die installierte nur mit `--older` (sonst 2). Eine andere Mod mit derselben ID wird abgelehnt (5). Das Paket eines anderen Loaders wird erkannt und abgelehnt (4). Eine neue Mod wird im aktiven Profil eingeschaltet; bei einem Konflikt bleibt sie aus und der Grund steht dabei. Ein Update lässt den Schalter, wie er ist. Ist dieselbe Version schon da und unverändert, steht das in der Ausgabe |
| `uninstall <Mod>\|loader [--dry-run]` | entfernt eigene, unveränderte Dateien; Einstellungen bleiben |
| `rollback [<Mod>\|loader]` | nimmt die letzte Änderung zurück; ein zweites Mal stellt sie wieder her |
| `import <Mod>` | wiederholt die Übernahme alter Einstellungen; vorhandene bleiben |

Liegt neben `name.zip` eine Datei `name.sha256.txt` mit der Prüfsumme der Zip-Datei, muss sie stimmen.

## Profile, Mods und Einstellungen

| Befehl | Wirkung |
|---|---|
| `profile list` | alle Profile, `*` ist das aktive; fehlende Mods haben den Zusatz „nicht installiert“ |
| `profile use <id>` | gilt ab dem nächsten Start; nennt Mods, die nicht installiert sind |
| `profile create <Name> [--mods a,b] [--settings-from <id>]` | neu; ohne Angaben mit denselben Mods und Einstellungen wie das aktive Profil |
| `profile copy <id> <Name>`, `rename <id> <Name>` | kopieren, umbenennen |
| `profile reset <id> [--mod <Mod>]` | Einstellungen aller Mods oder einer Mod auf die Vorgabe; die Schalter bleiben, der alte Stand kommt in die Sicherung. Ist eine Datei gerade offen, bleibt alles wie es war (11) |
| `profile delete <id>` | löscht das Profil mit seinen Einstellungen, beides kommt in die Sicherung. Das letzte Profil bleibt (2). War es das aktive, gilt danach ein anderes. Geht nicht, während das Spiel läuft (7) |
| `mods on\|off` | alle Mods zusammen ein- oder ausschalten; die einzelnen Schalter bleiben, wie sie sind |
| `mod list` | was mit dem aktiven Profil startet, sonst der Grund |
| `mod enable\|disable <Mod> [--profile <id>]` | ein- und ausschalten; ein Konflikt wird abgelehnt (5) |
| `mod settings <Mod>` | alle Einstellungen mit Wert |
| `mod set <Mod> <Schlüssel> <Wert>` | ändert einen Wert und prüft ihn vorher. Fehlt die Datei noch, entsteht sie; was nicht darin steht, hat die Vorgabe. Bei Loot Magnet Server ist darin noch kein Spieler eingeschaltet. Eine Taste, die dieselbe Mod schon benutzt, wird abgelehnt (2); benutzt sie eine andere eingeschaltete Mod, steht das in der Ausgabe |

## Starten und stoppen

| Befehl | Wirkung |
|---|---|
| `start [--profile <id>]` | Spiel über Steam, Server ohne Fenster |
| `start --no-mods` | ohne eigene Mods; nennt, was sonst noch aktiv ist |
| `stop [--timeout <Sekunden>]` | nur Server: genau ein Signal, dann warten (90 s) |
| `restart` | `stop`, dann `start` mit demselben Profil; wie bei jedem Start eines Servers wird vorher der Spielstand gesichert |
| `kill --confirm` | beendet den Server sofort, ohne zu speichern |

## Dedicated Server

`server …` meint ohne weitere Angabe den Server, `--side server` ist nicht nötig. Was die Werte bedeuten:
[server.md](server.md).

| Befehl | Wirkung |
|---|---|
| `server info` | läuft er, seit wann, wie viele Spieler, Port, und wie Freunde beitreten |
| `server config list` | alle Einstellungen mit Vorgabe |
| `server config set <Schlüssel> <Wert>` | ändert eine, zum Beispiel `slotCount 8`, `gameSettingsPreset Eigene`, `playerHealthFactor 150`, `dayTimeDuration 45`, `tags Deutsch,Basenbau` |
| `server config create <Name>` | legt die Einstellungen an, wenn es noch keine gibt: vier Rollen mit zufälligen Passwörtern |
| `server role list [--show-passwords]` | Rollen und Rechte; Passwörter nur auf Verlangen |
| `server role add admin\|friend\|guest\|visitor\|own` | neue Rolle mit zufälligem Passwort |
| `server role set <Name> …` | `--name <Neu>`, `--password-stdin` oder `--new-password`, `--reserved <Zahl>`, und mit `on` oder `off`: `--kick-ban`, `--inventories`, `--world`, `--base`, `--altars` |
| `server role move <Name> up\|down`, `server role remove <Name>` | verschieben, entfernen. Heißen zwei Rollen gleich, lehnen `set`, `move` und `remove` ab |
| `server ban list`, `server ban remove <Nummer>` | gebannte Spieler (persönliche Daten), Bann aufheben |
| `server backup list\|create` | Sicherungen des Spielstands |
| `server backup restore <id> --confirm` | holt eine zurück; der jetzige Stand wird vorher gesichert |

Ändern und Zurückholen gehen nur, wenn der Server aus ist (sonst Code 7). Ein Passwort steht nie in der Befehlszeile,
sondern kommt über die Eingabe, als UTF-8: `esl server role set Admin --password-stdin < passwort.txt`.

## Nie einsammeln

`exclusions list | add <Nummer|Name> [--all-with-name] | remove <Nummer> | reset [--profile <id>]`

Die Liste von Loot Magnet, nur für das Spiel. Auf dem Server gibt es eine Liste für alle und eigene für einzelne Spieler, siehe `players exclude`.
Hat ein Profil noch keine eigenen Einstellungen, zeigt `list` die übernommenen, die es beim nächsten Start bekommt.

Namen kennt das Programm erst, wenn das Spiel einmal mit Loot Magnet gestartet wurde. Heißen mehrere
Gegenstände gleich, nennt es alle Nummern. `--all-with-name` nimmt sie zusammen auf. Höchstens 1.024
Einträge. Ist die Liste mitsamt ihrer Kopie beschädigt, sammelt Loot Magnet nichts von selbst, bis du
sie mit `reset` leerst.

## Für wen der Server sammelt

Nur mit `--side server` oder dem Serverordner.

| Befehl | Wirkung |
|---|---|
| `players list` | was für alle gilt, Spieler mit eigenen Einstellungen und gesehene Spieler (persönliche Daten) |
| `players everyone on\|off [--categories a,b] [--radius enemy_corpses=6,…]` | für alle Spieler ein- oder ausschalten, die nichts Eigenes haben |
| `players enable <Schlüssel> [--categories a,b]` | für einen Spieler einschalten. Er bekommt eigene Einstellungen und beginnt mit denen für alle |
| `players disable <Schlüssel>` | für einen Spieler ausschalten, egal was für alle gilt |
| `players reset <Schlüssel>` | eigene Einstellungen entfernen: Für ihn gilt wieder, was für alle gilt |
| `players set <Schlüssel> [--categories a,b] [--radius enemy_corpses=6,…] [--label <Text>]` | ändern; `enemy_corpses=` ohne Wert löscht die eigene Reichweite |
| `players exclude <Schlüssel>\|everyone add\|remove <Nummer>` | Gegenstand für diesen Spieler oder für alle liegen lassen oder nicht mehr |
| `players limits [--enabled on\|off] [--observe-only on\|off] [--categories a,b] [--max-radius <Meter>]` | Grenzen für alle. `--observe-only on` heißt „Nur prüfen, nichts einsammeln“ |
| `players validate` | prüft die Datei |

Arten von Beute: `ground_pickables`, `enemy_corpses`, `world_chests`. `mined_drops` ist erlaubt, der
Server wertet es aber nicht aus und die Ausgabe sagt es. Eine Reichweite hat höchstens 12 m, bei Truhen 8 m.
Ist die Grenze des Servers (`--max-radius`) kleiner, gilt sie; auch das steht in der Ausgabe.

Ohne `loot_server_settings.json` gelten die Vorgaben der Mod: Sie sammelt für alle Spieler vom Boden und bei Gegnern, Truhen sind
aus. Ist Loot Magnet Server 2.0.0 installiert, sammelt er dann für niemanden, und `everyone` und `reset` gibt es nicht.
`--confirmed-by-player` ist seit 0.12.0 nicht mehr nötig. Alte Skripte dürfen es weiter angeben.

Ist die Datei beschädigt, wird sie nicht geändert. Ein laufender Server nutzt so lange die letzte gültige Fassung, nach einem
Neustart sammelt er für niemanden. Berichtige die Datei oder lösche sie: Dann legt die Mod sie neu an und sammelt wieder für alle.
Ist nur ein Eintrag falsch, lässt der Server nur diesen aus, alles andere gilt.

## Fremde Dateien und gesperrte Mods

| Befehl | Wirkung |
|---|---|
| `foreign list` | andere Loader mit ihren Mods und Einstellungen, unbekannte DLLs. In Klammern steht die ID |
| `foreign on\|off <Loader>` | Loader ein- oder ausschalten, zum Beispiel `foreign off shroudtopia` |
| `foreign mod-on\|mod-off <Loader> <Mod>` | eine seiner Mods ein- oder ausschalten |
| `foreign set <Loader> <Mod> <Schlüssel> <Wert> [--section <Abschnitt>] [--file <Datei>]` | eine Einstellung ändern; Abschnitt oder Datei nur, wenn es den Schlüssel mehrmals gibt. Ein `-` statt der Mod meint den Loader selbst, zum Beispiel `foreign set shroudtopia - bootDelay 500`. Unpassende Werte werden schon in der Vorschau abgelehnt |
| `foreign shroudtopia-off` | alter Name für `foreign off shroudtopia` |
| `foreign undo` | nennt die letzte Änderung und die Dateien, die zurückgeholt würden |
| `foreign undo --allow-foreign-edit` | nimmt die letzte Änderung an fremden Dateien zurück, ganz oder gar nicht. Ist eine Datei im Weg, wird sie genannt, und der Befehl endet mit Code 6 |
| `foreign undo --forget` | vergisst die letzte Änderung; die Dateien bleiben, wie sie sind |
| `export-legacy minimap_mod` | nennt die neueren Höhlenkarten |
| `export-legacy minimap_mod --allow-foreign-edit` | kopiert neuere Höhlenkarten zur alten Minimap zurück; `foreign undo` nimmt es zurück |
| `quarantine list`, `quarantine release <Mod>` | nach einem Absturz gesperrte Mods anzeigen, Sperre aufheben. Ist eine ganze Auswahl gesperrt, genügt eine der installierten Mods; `list` sagt, ob es die jetzige ist. Ist `mode.json` beschädigt, zuerst ein Profil wählen |

Ohne `--allow-foreign-edit` zeigen die Befehle, die fremde Dateien ändern, nur, was sie tun würden, und enden mit Code 2.
Welche Loader sich umschalten lassen, steht unter [Verträglichkeit](compatibility.md#andere-loader-ein--und-ausschalten).
Ausnahme: Gibt es nichts zu kopieren, sagt `export-legacy` das und endet mit 0.
