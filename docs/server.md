# Einen Dedicated Server mit dem ESL Loader betreiben

Der Dedicated Server von Enshrouded ist ein eigenes, kostenloses Programm bei Steam. Er läuft ohne Bildschirm und hält
eure Welt, auch wenn du selbst nicht spielst. Diese Seite erklärt, was ESL Loader dabei übernimmt.
Alle Befehle für die Eingabeaufforderung stehen in [launcher-cli.md](launcher-cli.md#dedicated-server).

- [Einrichten](#einrichten)
- [Der Server läuft woanders](#der-server-läuft-woanders)
- [Starten und stoppen](#starten-und-stoppen)
- [Sammeln für alle](#sammeln-für-alle)
- [Freunde einladen](#freunde-einladen)
- [Rollen und Passwörter](#rollen-und-passwörter)
- [Einstellungen](#einstellungen)
- [Spielstände sichern](#spielstände-sichern)
- [Wenn der Server gleich wieder ausgeht](#wenn-der-server-gleich-wieder-ausgeht)

## Einrichten

1. In Steam den „Enshrouded Dedicated Server“ installieren. Er steht in der Bibliothek unter „Tools“. In die Adresszeile
   eines Browsers eingegeben, öffnet `steam://install/2278520` das Fenster dafür direkt.
   Auf der Seite **Server > Übersicht** macht das der Knopf „Über Steam installieren“. Ist Steam fertig, erscheint der Server
   dort von selbst. Liegt er schon auf dem PC, aber nicht in Steam, hilft „Ordner wählen …“.
2. Dem Server auf derselben Seite einen Namen geben und auf „Einrichten“ klicken. ESL Loader legt dann `enshrouded_server.json` an, so wie der Server es beim ersten Start
   selbst täte: mit vier Rollen und einem zufälligen Passwort für jede.
   In der Eingabeaufforderung: `esl server config create "Mein Server"`
3. Für Mods auf dem Server den ESL Loader im Serverordner einrichten und die Server-Mod installieren. Ohne Mods geht es auch.

Gibt es die Datei schon, bleibt sie, wie sie ist.

## Der Server läuft woanders

In AMP, gemietet oder auf einem anderen PC geht es ohne das Fenster:

1. Den Server beenden und ein Backup machen.
2. `ESL-Loader-v0.12.0-server.zip` und `Enshrouded-Loot-Magnet-Server-v2.1.0-esl.zip` in den Ordner entpacken, in dem
   `enshrouded_server.exe` liegt.
3. Nur unter Linux: Wine nimmt sonst seine eigene `dinput8.dll`. Die [Anleitung](../loader/ANLEITUNG-server.txt) zeigt die eine
   Einstellung dafür.
4. Den Server starten.

Mehr ist nicht nötig. Gibt es `esl\state\mode.json` nicht, sind auf einem Server alle Mods an, die in `esl\mods` liegen. In der
Konsole des Servers, auch in der von AMP, stehen dann Zeilen mit `[ESL Loader]`: welche Mods starten, ob sie laufen und für wen
Loot Magnet sammelt. Neue Versionen entpackst du bei beendetem Server einfach darüber. Deine Einstellungen bleiben.

Öffnest du so einen Ordner im Fenster, zeigt es dasselbe: Profil „Standard“ mit allen Mods an. Erst wenn du dort Mods oder
Profile änderst, legt ESL Loader Dateien für das Profil an. Was an war, bleibt an.

## Starten und stoppen

Unten im Fenster stehen immer der Zustand des Servers, wie lange er schon läuft und wie viele Spieler da sind, daneben
„Server starten“ oder „Server stoppen“ und „Neu starten“. „Ohne Mods starten“ und „Sofort beenden …“ sind auf der Seite
Übersicht oben rechts im Menü.

Der Server startet ohne Fenster und braucht etwa eine Viertelminute, bis die Welt geladen ist. Beim Stoppen bekommt er genau ein Signal,
speichert und beendet sich selbst. „Sofort beenden“ speichert nicht: Alles seit dem letzten Speichern kann dann fehlen.

Einen Server, den du auf anderem Weg gestartet hast, kann ESL Loader zeigen, aber nicht stoppen. Das gilt auch, wenn er als
Windows-Dienst oder unter einem anderen Konto läuft. Beende ihn dort, wo er gestartet wurde: Vorher ändert ESL Loader weder
Einstellungen und Rollen noch den Spielstand.

## Freunde einladen

Das alles steht auch auf der Seite Übersicht, mit den Passwörtern der Rollen. Sie sind verdeckt; das Auge zeigt eines an, der
Knopf daneben kopiert es. In den Zwischenablage-Verlauf von Windows kommt es dabei nicht.

1. Enshrouded starten und beim Beitreten die Liste der Server öffnen.
2. Nach dem Namen des Servers suchen und ihn auswählen.
3. Das Passwort der eigenen Rolle eingeben.

Damit Freunde von außerhalb deines Heimnetzes beitreten können, muss dein Router **UDP-Port 15637** an den PC mit dem Server
weiterleiten (oder den Port, den du eingestellt hast). Beim ersten Start fragt Windows, ob der Server ins Netz darf: bitte
erlauben. Ob der Server von außen wirklich zu erreichen ist, kann ESL Loader nicht feststellen. Am sichersten probiert es
ein Freund aus. Beim Weiterleiten fragt der Router nach der Adresse des PCs im Heimnetz. Sie steht ebenfalls auf der Seite. Deine
öffentliche Adresse fragt ESL Loader nirgends ab und zeigt sie nicht.

Die Zahl der Spieler fragt ESL Loader beim Server auf diesem PC ab, so wie Steam es für seine Serverliste tut. Andere
Computer fragt es nie.

## Sammeln für alle

Loot Magnet Server sammelt ab Version 2.1.0 für jeden, der auf deinen Server kommt: was am Boden liegt und was Gegner fallen
lassen. Einrichten musst du nichts, und die Spieler installieren nichts.

- **Vom Boden** sammelt er nur für Spieler, die in ihrem Spiel das automatische Aufheben an haben.
- **Truhen** sind am Anfang aus. Jede gibt es nur einmal für alle: Wer zuerst in der Nähe ist, bekäme den Inhalt.
- **Gegner, Truhen und Pflanzen** brauchen drei Rechte in der [Rolle](#rollen-und-passwörter) des Spielers: Truhen und Werkstätten
  benutzen, Welt außerhalb der Basen verändern, Basen bauen und umbauen. Gäste und Besucher haben sie nicht.

Ändern kannst du das unter **Server > Mods > Einstellungen > Für wen?**, für alle oder für einzelne Spieler, siehe
[launcher.md](launcher.md#sammeln-auf-dem-server). Ohne Fenster geht es mit [`esl players`](launcher-cli.md#für-wen-der-server-sammelt)
oder von Hand in `esl\config\standard\loot_mod_server\loot_server_settings.json`.

## Rollen und Passwörter

Mit welchem Passwort jemand beitritt, bestimmt die Rolle und damit die Rechte.

| Recht | Bedeutung |
|---|---|
| Spieler kicken und bannen | andere vom Server werfen oder dauerhaft aussperren |
| Truhen und Werkstätten benutzen | nur in Basen; Schatztruhen in der Welt darf jeder öffnen |
| Welt außerhalb der Basen verändern | graben und zerstören |
| Basen bauen und umbauen | braucht auch das Recht für die Welt |
| Flammenaltäre setzen und aufwerten | neue Basen anlegen, Altäre entfernen und aufwerten |

Reservierte Plätze hält der Server für eine Rolle frei: Für alle anderen gilt er dann früher als voll.

Diese Regeln prüft der Server selbst. Ist eine verletzt, beendet er sich gleich nach dem Start. ESL Loader speichert so
etwas deshalb gar nicht erst:

- höchstens 10 Rollen, jede mit eigenem Namen und eigenem Passwort
- wer Basen umbauen darf, darf auch die Welt verändern
- höchstens eine Rolle ohne Passwort, und sie darf nicht mehr Rechte haben als eine Rolle mit Passwort
- zusammen nicht mehr reservierte Plätze, als der Server hat

Ohne Passwort kann jeder mit den Rechten der Rolle beitreten. Das ist erlaubt, ESL Loader weist aber darauf hin.

**Gebannte Spieler** trägt der Server ein, wenn jemand im Spiel gebannt wird. Den Bann kannst du hier wieder aufheben.

## Einstellungen

Ändern geht nur, wenn der Server aus ist. Er schreibt dieselbe Datei und würde deine Änderung sonst überschreiben.

| Einstellung | Bedeutung |
|---|---|
| Name | so steht der Server in der Liste, höchstens 63 Zeichen (Umlaute zählen doppelt) |
| Plätze | 1 bis 16 |
| Schlagwörter | Sprache und Spielweise, danach können Spieler die Liste filtern |
| Sprachchat, Textchat | an oder aus; der Sprachchat reicht nur in die Nähe oder über den ganzen Server |
| Schwierigkeit | Standard, Entspannt, Schwer, Überleben oder Eigene |
| Port, IP-Adresse | nur ändern, wenn du weißt, warum; üblich sind 15637 und 0.0.0.0 |

Die einzelnen Werte wie „Leben der Gegner“ oder „Länge des Tages“ benutzt der Server nur mit der Schwierigkeit
„Eigene“. Mit jeder anderen stehen sie zwar in der Datei, haben aber keine Wirkung.

Alles andere in `enshrouded_server.json` bleibt, wie es ist, auch Angaben einer neueren Version, die ESL Loader noch nicht
kennt. Vor der ersten Änderung hebt ESL Loader die alte Datei auf, die letzten 20 liegen in
`%LOCALAPPDATA%\EnshroudedModloader\<Kennung>\server-einstellungen`. Darin stehen deine Passwörter: bitte nicht weitergeben.

## Spielstände sichern

Die Sicherungen stehen auf der Seite Übersicht ganz unten. Die Überschrift einer Zeile sagt, von wann der Spielstand selbst ist,
darunter steht, wann und warum er gesichert wurde.

- **Vor jedem Start** sichert ESL Loader den Spielstand, wenn er sich geändert hat. Die letzten 10 bleiben. Klappt es nicht,
  zum Beispiel weil die Platte voll ist, kommt ein Hinweis, und der Server startet trotzdem.
- **Von Hand** mit „Jetzt sichern“ jederzeit, auch während der Server läuft. Gesichert wird dann, was er zuletzt gespeichert hat. Diese
  Sicherungen löscht ESL Loader nicht von selbst.
- **Zurückholen** geht nur, wenn der Server aus ist. Der jetzige Stand wird vorher gesichert, du kannst also wieder zurück.
  Klappt es nicht, zum Beispiel weil ein anderes Programm die Datei benutzt, gilt weiter der bisherige Stand.
- **Löschen** mit dem Papierkorb entfernt nur die Sicherung, nie den Spielstand auf dem Server.

ESL Loader sichert nur, wenn die Spielstände in einem eigenen Ordner liegen (`saveDirectory`, üblich ist `./savegame`), nicht
direkt auf einem Laufwerk oder im Serverordner selbst.

Die Sicherungen liegen im Serverordner unter `esl\backups\welten`, eine je Ordner. Von Hand geht es so: Server stoppen, den
Inhalt des Ordners `welt` nach `savegame` kopieren.

> [!IMPORTANT]
> Löschst du den Ordner `esl` im Serverordner, sind auch diese Sicherungen weg. Kopiere `esl\backups` vorher an einen anderen
> Ort. Und liegen Server und Sicherungen auf derselben Platte, helfen sie nicht, wenn die Platte kaputtgeht.

Der Server hebt zusätzlich selbst die letzten zehn Fassungen in `savegame\backup` auf. Die rührt ESL Loader nicht an.

Startest du den Server auf anderem Weg, etwa über Steam oder ein Verwaltungsprogramm wie AMP, entsteht dabei keine Sicherung.

## Wenn der Server gleich wieder ausgeht

Die Seite Übersicht sagt dann „Der Server ist von selbst ausgegangen“ und nennt den Grund, wenn ESL Loader einen erkennt.
Kennt er keinen, starte den Server einmal ohne Mods: Bleibt er dann an, liegt es an einer Mod. Den Hinweis siehst du auch,
wenn jemand den Server im Task-Manager beendet hat. Hast du den Server selbst gestartet, geht er beim Abmelden von Windows
und beim Herunterfahren mit aus. Das meldet ESL Loader nicht.

Meist gefällt ihm etwas in `enshrouded_server.json` nicht, zum Beispiel nach einer Änderung von Hand. ESL Loader nennt beim
Start, was es erkennt; `esl server info` zeigt es auch. Der Server selbst schreibt den Grund auf Englisch:

| Meldung des Servers | Bedeutung |
|---|---|
| `Failed to parse Config` | Tippfehler in der Datei oder ein Wort, das er nicht kennt |
| `user groups passwords must be unique` | zwei Rollen haben dasselbe Passwort |
| `user groups names must be unique` | zwei Rollen heißen gleich |
| `Users that are allowed to Edit the Base But not the World ?` | Bauen erlaubt, aber Welt verändern nicht |
| `Game role without password has more rights than a password protected one` | die Rolle ohne Passwort darf zu viel |
| `There are more reserved slots than overall slots` | zu viele reservierte Plätze |
| `To many user groups max is 10` | mehr als 10 Rollen |
| `Failed to parse Ip` | die IP-Adresse ist ungültig |
| `Couldn't bind dedicated server socket` | der Port ist belegt, vielleicht läuft noch ein anderer Server |
| `Server failed to connected to Steam` | keine Verbindung zu Steam, vielleicht fehlt das Internet |

Läuft er ohne Mods, aber nicht mit ihnen, hilft [troubleshooting.md](troubleshooting.md) weiter.

Geprüft mit Serverversion 1.0.2.0 unter Windows, ohne Spieler. Auf einer Kopie des Serverprogramms sind dort am 30.12.2026 auch der
Start auf einem sauberen Server, das Update von ESL Loader 0.11.0 mit den alten Einstellungen, die Zeilen in der Konsole und ein
sauberes Beenden belegt. Am 30.12.2026 liefen ESL Loader 0.12.0 und Loot Magnet Server 2.1.0 auf einem echten Server in AMP (Linux
mit Wine); laut Betreiber funktioniert es dort. Ein Server mit vielen Spielern ist nicht getestet.
