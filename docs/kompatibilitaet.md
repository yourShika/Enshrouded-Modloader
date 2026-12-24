# Verträglichkeit mit anderen Mods und Loadern

Stand: 24.12.2026. Spielclient Build 27410447, Dedicated Server Build 27410843.

## Wie die Tabelle zu lesen ist

| Ergebnis | Bedeutung |
|---|---|
| praktisch bestätigt | lief hier so, belegt durch ein Protokoll, nur für die genannte Version und den genannten Build |
| nur dokumentiert | steht in einer Quelle des Projekts, hier nicht ausprobiert |
| Konflikt | nicht zusammen benutzen |
| teilweise | ein Teil geht, der Rest steht in der Zeile |
| nicht geprüft | weder Beleg noch Test |

- Bestätigte Zeilen gelten für die **bisherigen Ausgaben unserer Mods unter Shroudtopia**, wenn dort
  nichts anderes steht.
- Der neue Enshrouded Modloader startete am 24.12.2026 als Vorabversion im echten Spiel mit Minimap Plus und
  Loot Magnet 2.0.0 **bis ins Hauptmenü** und auf einer Kopie des Dedicated Servers **ohne eine Mod von uns**.
  In einer Welt wurde er noch nicht gespielt. Andere Kombinationen mit den Mods 2.0.0 sind **nicht geprüft**.
- Fremde Mods sind auf dem Dedicated Server nicht praktisch bestätigt.
- Für diese Liste wurde keine fremde Mod heruntergeladen. (N) heißt: Angabe aus einem Suchauszug der
  Nexus-Seite, nicht von der Seite selbst. Vor einer Entscheidung bitte dort nachsehen.

## Loader

| Quelle, genaue Version | Build | Seite | Kombination | Ergebnis | Abhilfe |
|---|---|---|---|---|---|
| [Shroudtopia](https://github.com/s0t7x/shroudtopia) 0.1.1 | 27410447, 27234833, 27093864 | Client | Minimap Plus und Loot Magnet, allein gespielt | praktisch bestätigt | keine nötig |
| Shroudtopia 0.1.1 | 27410447, 27234833, 26430625 | Client | dieselben Mods, als Gast auf einem Server | teilweise | Minimap läuft; gesammelt wird nur dort, wo die Welt läuft |
| Enshrouded Modloader, Vorabversion, zusammen mit Shroudtopia 0.1.1 und Greeneye Loader 1.2.5 | 27410447 | Client | alle drei Loader, dazu Minimap Plus und Loot Magnet unter Shroudtopia | teilweise | Start bis ins Hauptmenü ist belegt, das Spielen in einer Welt nicht |
| Enshrouded Modloader, Vorabversion | 27410447 | Client | Minimap Plus 2.0.0 und Loot Magnet 2.0.0, Shroudtopia ausgeschaltet | teilweise | beide Mods aktiv bis ins Hauptmenü; das Spielen in einer Welt ist nicht geprüft |
| Enshrouded Modloader, Vorabversion | 27410843 | Server | allein, leeres Profil | praktisch bestätigt | Start und geordnetes Beenden; keine Mod geprüft |
| Shroudtopia 0.1.1 | 27410843 | Server | Laden auf dem Dedicated Server | nur dokumentiert | erst mit einer Testwelt ausprobieren |
| Shroudtopia 0.1.1 | 27410447 | Client | dieselbe Mod in `mods` und im Enshrouded Modloader | nicht geprüft | der Modloader lässt seine Kopie weg; `esl foreign shroudtopia-off` schaltet Shroudtopia ab |
| [Shroudtopia 1.0 compatibility](https://github.com/Aerox912/shroudtopia-1.0-compatibility) r2 | 25966634 laut Autor | Client | statt Shroudtopia 0.1.1 | nicht geprüft | nicht nötig, 0.1.1 läuft |
| [Greeneye Loader](https://github.com/Greeneye0/greeneye-loader-enshrouded) 1.2.5 (`dbgcore.dll`) | 27410447 | Client | neben Shroudtopia 0.1.1 mit beiden Mods, ohne eigene aktive Mod | praktisch bestätigt | keine nötig |
| Greeneye Loader 1.2.4 | keine Angabe | Server | allein | nur dokumentiert | vorher testen |
| [EML](https://brabb3l.github.io/kfc-parser/eml/usage.html) 0.2.0 (`dbghelp.dll`) | keine Angabe | Client | neben Shroudtopia | nur dokumentiert | EML lädt unsere Mods nicht; es ändert `enshrouded.kfc` auf der Platte |
| EML aus ShroudForge 1.7.5 | Client vom Oktober 2026, Build nicht notiert | Client | mit dem Minimap-Ordner in `mods` | teilweise | startet ohne Fehler, lädt die Minimap aber nicht |
| [ShroudForge](https://github.com/bonsaibauer/shroudforge) 1.7.5 (`winmm.dll`, `dbghelp.dll`, `dinput8.dll`) | Client vom November 2026, Build nicht notiert | Client | mit Shroudtopia oder dem Enshrouded Modloader | Konflikt | nur einen Loader installieren: beide wollen dieselben Dateinamen |
| ShroudForge 1.9.0 | keine Angabe | Client und Server | mit unseren Mods | nicht geprüft | F9 und F10 sind doppelt belegt |
| [Kiln](https://github.com/frostdev-ops/kiln) 0.2.0-dev.33.30 (`dinput8.dll`) | keine Angabe | Client und Server | lädt Shroudtopia-Mods selbst | nur dokumentiert | nur einen Loader benutzen; `dinput8.dll` und F7 sind doppelt belegt |
| [EMF](https://github.com/matenm/emf-enshrouded) 0.6.25 (`dinput8.dll`) | bis Hotfix 9 laut Autor | Client und Server | mit dem Enshrouded Modloader | nicht geprüft | gleicher Dateiname, siehe unten |
| [Enshwick](https://github.com/enshwick/enshwick) 1.0 (`powrprof.dll`) | keine Angabe | Client und Server | mit unseren Mods | nicht geprüft | teilt sich den Ordner `mods` mit Shroudtopia |
| XHL-Core 2.1.0 (N) (`dinput8.dll`) | keine Angabe | Client und Server | mit Minimap Plus | Konflikt | F10 ist doppelt belegt; Taste der Minimap ändern |
| ModLoader Proxy, Shroudscaler (N) | keine Angabe | Client | mit Shroudtopia | nur dokumentiert | beide bringen eigene Loader-Dateien mit |

## Automatisches Sammeln

Nur eine Mod darf automatisch sammeln. Der Launcher lehnt zwei davon ab, und der Modloader lässt
Loot Magnet weg, wenn er eine der ersten drei findet.

| Quelle, genaue Version | Build | Seite | Kombination | Ergebnis | Abhilfe |
|---|---|---|---|---|---|
| AutolootCoop 1.6.0 (`powrprof.dll`, `plugins\AutolootCoop.dll`) | 26430625 | Client | neben Shroudtopia und Minimap Plus, ohne Loot Magnet | praktisch bestätigt | Version 1.6.0 ist seit Spielversion 1.0.2.0 veraltet (N) |
| AutolootCoop 1.6.0 und 1.6.1 (N) | alle | Client und Server | mit Loot Magnet | Konflikt | nur eine der beiden Mods; auf einem Server sammelt AutolootCoop für alle Spieler |
| [Greeneye's Autoloot](https://github.com/Greeneye0/greeneyes-autoloot-enshrouded) 1.2.0 | keine Angabe | wo die Welt läuft | mit Loot Magnet | Konflikt | nur eine der beiden Mods |
| Auto Loot Plus 1.1.8 (N) und [fix5](https://github.com/AKJama/auto-loot-plus-patch) | 27093864, vom Autor nicht im Spiel getestet | Client und Host | mit Loot Magnet | Konflikt | nur eine der beiden Mods |
| Auto Loot, XHL-Auto-Loot, Loot Auto, Kiln Auto Loot (N) | keine Angabe | keine Angabe | mit Loot Magnet | Konflikt | gleiche Aufgabe; der Modloader erkennt diese vier nicht von selbst |

## Karten und Anzeige

| Quelle, genaue Version | Build | Seite | Kombination | Ergebnis | Abhilfe |
|---|---|---|---|---|---|
| [Enshrouded-minimap](https://github.com/elxokker/Enshrouded-minimap) von elxokker 0.4.46 | Client vom Mai 2026 | Client | mit Minimap Plus | Konflikt | gleicher Ordner und gleiche Kennung; nur eine installieren, nie übereinander entpacken |
| [The Worst Map Mod](https://github.com/Greeneye0/worst-map-mod-enshrouded) 1.4.6 | keine Angabe | Client | mit Minimap Plus | nicht geprüft | nur eine Minimap einblenden |
| HD Map 1.3.0 (N) | keine Angabe | Client | mit Minimap Plus | nicht geprüft | einzeln testen |
| Minimap and Weather Clock (N) (`winmm.dll`) | keine Angabe | Client | mit Shroudtopia oder Minimap Plus | Konflikt | gleicher Dateiname wie Shroudtopia, zweite Minimap |
| ShroudHud 1.1 (N) | Hotfix 1.0.0.2 und 1.0.0.3 | Client | mit unseren Mods | nicht geprüft | für ältere Spielversionen gemacht |
| EnshroudedVRM 0.3.1 (`vulkan-1.dll`) | 26082781 | Client | mit Minimap Plus | nicht geprüft | beide zeichnen über Vulkan; einzeln testen |

## Übrige Mods

| Quelle, genaue Version | Build | Seite | Kombination | Ergebnis | Abhilfe |
|---|---|---|---|---|---|
| [Town Portals](https://github.com/Greeneye0/town-portals-enshrouded) 2.0.10 | 27410447 | Client | neben Shroudtopia, Minimap Plus und Loot Magnet | teilweise | Laden und Laufen ist belegt, die Portale selbst nicht |
| Town Portals 2.0.14 | 27410447 laut Autor für 2.0.12 | Client und Server | auf einem Server | nur dokumentiert | laut Autor brauchen es alle Mitspieler und der Server |
| [Quick Deposit](https://github.com/Greeneye0/enshrouded-quick-deposit) 1.3.36 | Client vom November 2026 | Client | neben Shroudtopia | nur dokumentiert | keine bekannt |
| [Shared XP](https://github.com/oggii/enshrouded-shared-xp) 1.1.9 (`powrprof.dll`) | bis 27235125 | Server | mit Loot Magnet Server | nicht geprüft | bleibt auf Build 27410843 laut Autor inaktiv |
| [shroudlink](https://github.com/bjck/shroudlink) 0.9.0 (`steam_api64.dll`, `dinput8.dll`) | 27093864, Server 27094742 | Client und Server | mit unseren Mods | nicht geprüft | Absturz mit Mods des Greeneye Loaders ist beschrieben (N) |

## Drei Dinge, die oft verwechselt werden

| Fremdes Format | Paket verwalten | nebeneinander betreiben | im Enshrouded Modloader laden |
|---|---|---|---|
| Mod für Shroudtopia | ja, `esl install` | praktisch bestätigt | über den Adapter, nicht geprüft |
| Mod für den Greeneye Loader | nein, nur erkennen | praktisch bestätigt | nein |
| AutolootCoop | nein, nur erkennen | praktisch bestätigt ohne Loot Magnet | nein |
| EML und ShroudForge | nein, nur erkennen | siehe Tabelle | nein |
| Kiln, EMF, Enshwick, XHL-Core, shroudlink | nein, nur erkennen | nicht geprüft | nein |

## Doppelte Dateinamen

Loader hängen sich über Dateien im Spielordner ein. Jeder Name geht nur einmal:

| Datei | wer sie benutzt |
|---|---|
| `dinput8.dll` | **Enshrouded Modloader**, Kiln, EMF, XHL-Core, Auto Loot Plus, ShroudForge bis 1.7.5 |
| `winmm.dll` | Shroudtopia, Minimap and Weather Clock, ShroudForge bis 1.7.5, OptiScaler |
| `dbghelp.dll` | EML, ShroudForge |
| `dbgcore.dll` | Greeneye Loader |
| `powrprof.dll` | AutolootCoop, Enshwick, Shared XP |
| `vulkan-1.dll` | EnshroudedVRM |
| `steam_api64.dll` | gehört zum Spiel; shroudlink ersetzt sie |

Liegt schon eine fremde `dinput8.dll` im Ordner, bricht `esl install` mit Code 6 ab. Du kannst sie
umbenennen und ihren neuen Namen in `dinput8-chain.ini` im Abschnitt `[Chain]` eintragen. Dann startet
unsere Datei sie mit. Ob die andere Mod das verträgt, ist nicht geprüft.

## Doppelte Tasten

| Taste | bei uns | bei anderen |
|---|---|---|
| F7 | Höhlenansicht | Kiln, World Editor von ShroudForge |
| F8 | Ersatz für das Loot-Menü | Auto Loot Plus, EnshroudedVRM |
| F9 | Loot-Menü | ShroudForge |
| F10 | Minimap | ShroudForge, XHL-Core |

## Warum „Ohne Mods“ nicht immer „Vanilla“ heißt

EML und ShroudForge ändern `enshrouded.kfc` auf der Platte und legen `enshrouded.kfc.bak` daneben. Diese
Änderung bleibt, auch wenn alle DLLs weg sind. Nur die Dateiprüfung von Steam stellt das Original her.
