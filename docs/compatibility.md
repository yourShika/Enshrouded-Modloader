# Verträglichkeit mit anderen Mods und Loadern

Stand: 30.12.2026. Spiel Build 27410447, Dedicated Server Build 27410843.

ESL Loader hieß bis Version 0.9.0 „Enshrouded Modloader“.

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
- ESL Loader 0.11.0 wurde am 25. und 26.12.2026 mit Minimap Plus und Loot Magnet 2.0.0 **mehrere Stunden allein in
  einer Welt gespielt**. Auf einer Kopie des Dedicated Servers lief er mit Loot Magnet Server 2.0.0, dort
  aber nur kurz und **ohne Spieler**. Am 29.12.2026 startete er auf einem echten Server in AMP (Linux mit Wine). Andere
  Kombinationen mit den Mods 2.0.0 sind **nicht geprüft**.
- Am 30.12.2026 liefen ESL Loader 0.12.0 und Loot Magnet Server 2.1.0 auf einem echten Server in AMP (Linux mit Wine); laut Betreiber
  funktioniert es dort. **Ein Server mit vielen Spielern ist nicht getestet.** Das Fenster von
  0.12.0 ist nur offline geprüft.
- Auf dem Dedicated Server ist bei fremden Mods nur das Laden, Starten und Beenden belegt, nicht ihre Wirkung mit Spielern.
- Auf dem Server liefen Shroudtopia 0.1.1, Greeneye Loader 1.2.5 (beide mit den Mods aus der Tabelle unten),
  AutolootCoop 1.6.0 und EML 0.2.0. Alle anderen fremden Mods wurden nicht
  ausprobiert. (N) heißt: Angabe nur aus einem Suchauszug der
  Nexus-Seite. Die Seite selbst lässt keinen automatischen Abruf zu, die Angabe ist also **nicht nachprüfbar**.
  Vor einer Entscheidung bitte dort nachsehen. Alle anderen Versionen und Daten stammen vom Projekt selbst,
  Stand 24.12.2026.

## Loader

| Quelle, genaue Version | Build | Seite | Kombination | Ergebnis | Abhilfe |
|---|---|---|---|---|---|
| [Shroudtopia](https://github.com/s0t7x/shroudtopia) 0.1.1 vom 16.02.2026 (`winmm.dll`) | 27410447, 27234833, 27093864 | Client | Minimap Plus und Loot Magnet, allein gespielt | praktisch bestätigt | keine nötig |
| Shroudtopia 0.1.1 | 27410447, 27234833, 26430625 | Client | dieselben Mods, als Gast auf einem Server | teilweise | Minimap läuft; gesammelt wird nur dort, wo die Welt läuft |
| ESL Loader, Vorabversion, zusammen mit Shroudtopia 0.1.1 und Greeneye Loader 1.2.5 | 27410447 | Client | alle drei Loader, dazu Minimap Plus und Loot Magnet unter Shroudtopia | teilweise | Start bis ins Hauptmenü ist belegt, das Spielen in einer Welt nicht |
| ESL Loader 0.9.0 | 27410843 | Server | allein, ohne Mods | praktisch bestätigt | Start und geordnetes Beenden |
| ESL Loader 0.9.0 | 27410843 | Server | mit Loot Magnet Server 2.0.0 | teilweise | Start, Änderungen der Rechte im laufenden Betrieb und geordnetes Beenden sind belegt; mit echten Spielern nicht geprüft |
| ESL Loader 0.11.0 | 27410843 | Server | das fertige Paket mit Loot Magnet Server 2.0.0 | teilweise | Start, Mod aktiv, Welt gespeichert und geordnetes Beenden am 27.12.2026; mit echten Spielern nicht geprüft |
| ESL Loader 0.11.0 | 27410843 | Server in AMP (Linux mit Wine) | mit Loot Magnet Server 2.0.0 | teilweise | Start und Mod aktiv am 29.12.2026; das Sammeln ist nicht belegt. Wine braucht für `dinput8` die Einstellung `native,builtin`, siehe [Anleitung](../loader/ANLEITUNG-server.txt) |
| ESL Loader 0.12.0 | 27410843 | Server | Kopie des Serverprogramms unter Windows | teilweise | am 30.12.2026 ohne Spieler: Start auf einem sauberen Server, Update von ESL Loader 0.11.0 mit den alten Einstellungen, Zeilen in der Konsole, sauberes Beenden |
| ESL Loader 0.12.0 | 27410843 | Server in AMP (Linux mit Wine) | mit Loot Magnet Server 2.1.0 | teilweise | funktioniert laut Betreiber des Servers (30.12.2026); ein Server mit vielen Spielern ist nicht getestet. Wine braucht für `dinput8` die Einstellung `native,builtin`, siehe [Anleitung](../loader/ANLEITUNG-server.txt) |
| ESL Loader 0.11.0 | 27410447 | Client | Minimap Plus und Loot Magnet 2.0.0, neben Greeneye Loader 1.2.5, die Mods von Shroudtopia ausgeschaltet | praktisch bestätigt | mehrere Stunden allein gespielt am 25. und 26.12.2026 |
| Shroudtopia 0.1.1 | 27410447 | Client | dieselbe Mod in `mods` und im ESL Loader | nicht geprüft | ESL Loader lässt seine Kopie weg; unter „Andere Loader“ lässt sich die Mod oder ganz Shroudtopia ausschalten |
| [Shroudtopia 1.0 compatibility](https://github.com/Aerox912/shroudtopia-1.0-compatibility) r2 vom 16.10.2026 (`winmm.dll`) | 25966634 laut Autor | Client | statt Shroudtopia 0.1.1 | nicht geprüft | nicht nötig, 0.1.1 läuft; gleicher Dateiname, nie beide |
| [Shroudweave](https://www.nexusmods.com/enshrouded/mods/216) 0.2.1 (N) (`winmm.dll`) | keine Angabe | Client | statt oder neben Shroudtopia 0.1.1 | Konflikt | Abwandlung von Shroudtopia mit gleichem Dateinamen; nur eines von beiden |
| [Greeneye Loader](https://github.com/Greeneye0/greeneye-loader-enshrouded) 1.2.5 (`dbgcore.dll`), liegt nur in Mod-Paketen | 27410447 | Client | neben Shroudtopia 0.1.1 mit beiden Mods, ohne eigene aktive Mod | praktisch bestätigt | keine nötig |
| Greeneye Loader 1.2.4 vom 25.11.2026, letzte einzelne Ausgabe | keine Angabe | Client und Server | allein | nur dokumentiert | unter Linux und Wine heißt er `dinput8.dll`, dann gleicher Dateiname wie der ESL Loader |
| [EML](https://brabb3l.github.io/kfc-parser/eml/usage.html) [0.2.0](https://github.com/Brabb3l/kfc-parser/releases) vom 16.10.2026 (`dbghelp.dll`, ersatzweise `dinput8.dll`) | Spielversion 1.0 | Client und Server | neben Shroudtopia | nur dokumentiert | EML lädt unsere Mods nicht; es ändert `enshrouded.kfc` auf der Platte. Neben dem ESL Loader die Ausgabe mit `dbghelp.dll` nehmen |
| EML aus ShroudForge 1.7.5 | Client vom Oktober 2026, Build nicht notiert | Client | mit dem Minimap-Ordner in `mods` | teilweise | startet ohne Fehler, lädt die Minimap aber nicht |
| [EML-Revamped](https://github.com/CanisDirusPrime/EnshroudedModLoader-Revamped) 1.0 vom 23.11.2026 (`dbghelp.dll`) | keine Angabe | Client | mit unseren Mods | nicht geprüft | nicht zusammen mit EML oder ShroudForge, gleicher Dateiname |
| [ShroudForge](https://github.com/bonsaibauer/shroudforge) 1.7.5 (`winmm.dll`, `dbghelp.dll`, `dinput8.dll`) | Client vom November 2026, Build nicht notiert | Client | mit Shroudtopia oder dem ESL Loader | Konflikt | nur einen Loader installieren: beide wollen dieselben Dateinamen |
| ShroudForge [1.8.5](https://github.com/bonsaibauer/shroudforge/releases/latest) vom 16.12.2026, aktuelle feste Ausgabe (nur noch `dbghelp.dll`) | 27410447, Server 27410843 laut Autor | Client und Server | mit unseren Mods | nicht geprüft | Dateinamen überschneiden sich nicht mehr. Alte `winmm.dll` und `dinput8.dll` von ShroudForge vorher entfernen. F9 und F10 sind doppelt belegt |
| ShroudForge 1.9.0, nur Vorabversionen, letzte vom 18.12.2026 (`dbghelp.dll`) | keine Angabe | Client und Server | mit unseren Mods | nicht geprüft | F9 und F10 sind doppelt belegt |
| [Kiln](https://github.com/frostdev-ops/kiln) 0.2.0-dev.33.30 vom 24.12.2026, Vorabversion, oft mehrere am Tag (`dinput8.dll`) | 27410447, Server 27410843 laut Autor | Client und Server | lädt Shroudtopia-Mods selbst | nur dokumentiert | nur einen Loader benutzen; `dinput8.dll` und F7 sind doppelt belegt |
| [EMF](https://github.com/matenm/emf-enshrouded) 0.6.25 vom 15.12.2026, laut Autor die letzte Ausgabe (`dinput8.dll`) | bis Hotfix 9 laut Autor | Client und Server | mit dem ESL Loader | nicht geprüft | gleicher Dateiname, siehe unten; der Autor empfiehlt den Umstieg auf Kiln |
| [Enshwick](https://github.com/enshwick/enshwick) 1.0.0 vom 21.12.2026, laut Autor vorerst die letzte Ausgabe (`powrprof.dll`) | Server 27410843 laut Autor | Client und Server | mit unseren Mods | nicht geprüft | teilt sich den Ordner `mods` mit Shroudtopia |
| [XHL-Core](https://www.nexusmods.com/enshrouded/mods/236) 2.1.0 (`dinput8.dll`), Version laut Kiln, Pflege läuft laut Autor aus (N) | keine Angabe | Client und Server | mit Minimap Plus | Konflikt | F10 ist doppelt belegt (N); Taste der Minimap ändern. Gleicher Dateiname wie der ESL Loader |
| [Shrouded Engine Tweaks](https://github.com/Cacaida/Shrouded-Engine-Tweaks) 0.2.0 vom 09.11.2026 (`powrprof.dll`) | keine Angabe | Client, nur eigene Welten | mit unseren Mods | nicht geprüft | zeichnet ebenfalls über eine Vulkan-Ebene; die Taste wählt man beim ersten Start, F9 und F7 dort nicht nehmen |
| [Enshrouded ModLoader von aebischer](https://github.com/aebischer/Enshrouded-ModLoader) 0.6.18 vom 04.12.2026, Vorabversion (`dinput8.dll`) | 27093864 laut Autor | Client | mit dem ESL Loader | nicht geprüft | fast gleicher Name, gleicher Dateiname, aber ein **anderes Projekt**; nicht verwechseln |
| [Dream-Loader](https://github.com/kurumiht/Dream-Loader) 3.9.2 vom 04.11.2026 (`dinput8.dll`) | keine Angabe | Client | mit dem ESL Loader | nicht geprüft | gleicher Dateiname, siehe unten |
| [ModLoader Proxy](https://github.com/Entrodor/modloader-proxy) 1.1.0 vom 20.10.2026 (meist `dinput8.dll`, auf Servern `powrprof.dll` (N)) | keine Angabe | Client und Server | mit dem ESL Loader | nicht geprüft | gleicher Dateiname, siehe unten; liest seine eigene `chainloader.ini` |
| [Shroudscaler](https://github.com/C1yHAX/Shroudscaler) 1.0.0 vom 21.06.2026 (`winmm.dll`) | keine Angabe | Client | statt der `winmm.dll` von Shroudtopia | nur dokumentiert | lädt Shroudtopia und OptiScaler zusammen; ersetzt die Datei von Shroudtopia |

## Auf dem Dedicated Server ausprobiert

Server Build 27410843, 25.12.2026, ohne Spieler. Der Loader war immer Version 0.9.0. Mit diesen fremden Mods sind 0.10.0 bis 0.12.0 noch nicht geprüft.

| Quelle, genaue Version | Build | Seite | Kombination | Ergebnis | Abhilfe |
|---|---|---|---|---|---|
| Shroudtopia 0.1.1 mit `basics_mod` 1.0.0 und `flight_mod` 1.0.0 | 27410843 | Server | allein | teilweise | Laden, Starten und Beenden sind belegt. `basics_mod` findet zwei Stellen nicht (Bauen ohne Kosten, Gegenstände teilen). Wirkung mit Spielern nicht geprüft |
| Shroudtopia 0.1.1 | 27410843 | Server | Mod mit `active=false` in `shroudtopia.json` | praktisch bestätigt | Die DLL wird trotzdem geladen, nur nicht aktiviert. Zum Ausschalten `mod.json` umbenennen |
| Shroudtopia 0.1.1 | 27410843 | Server | `mod.json` in `mod.json.esl-aus` umbenannt | praktisch bestätigt | Die Mod wird nicht geladen |
| Shroudtopia 0.1.1 | 27410843 | Server | `active=false` ganz oben in `shroudtopia.json` | praktisch bestätigt | Keine Mod wird geladen; `winmm.dll` und `shroudtopia.dll` bleiben im Prozess |
| Greeneye's Autoloot 1.4.0 (Greeneye Loader 1.2.5, `dbgcore.dll`) | 27410843 | Server | allein | teilweise | Laden und Starten sind belegt, das Sammeln nicht. Die Mod ist für alle Spieler vorgegeben an, Radius 5 m |
| Town Portals 2.0.14 (Greeneye Loader 1.2.5) | 27410843 | Server | allein | teilweise | Laden und Starten sind belegt, die Portale nicht. Das Protokoll warnt, dass die Ausgabe nicht für diesen Build gemacht ist |
| Greeneye's Autoloot 1.4.0 und Town Portals 2.0.14 | 27410843 | Server | `"enabled": false` in `mod.json` | praktisch bestätigt | Die Mod wird nicht geladen, auch wenn ESL Loader den Schalter gesetzt hat |
| Greeneye Loader 1.2.5 | 27410843 | Server | `dbgcore.dll` in `dbgcore.dll.esl-aus` umbenannt | praktisch bestätigt | Loader und Mod werden nicht geladen |
| AutolootCoop 1.6.0 (`powrprof.dll`, `plugins\AutolootCoop.dll`) | 27410843 | Server | allein | teilweise | Wird geladen, schaltet seine Funktionen laut Protokoll nach etwa einer Minute aber ab („game version does not match?“). Nicht benutzen; eine neuere Ausgabe ist nicht geprüft |
| AutolootCoop 1.6.0 | 27410843 | Server | `powrprof.dll` umbenannt | praktisch bestätigt | Plugin-Loader und Plugin werden nicht geladen |
| EML 0.2.0 (`dbghelp.dll`) | 27410843 | Server | allein, ohne Mods | teilweise | Startet, ändert aber auch ohne Mods `enshrouded_server.kfc` und `enshrouded_server.kfc_resources`. Vorher sichern |
| EML 0.2.0 | 27410843 | Server | danach `dbghelp.dll` umbenannt | teilweise | EML ist aus und der Server startet; die geänderten Spieldateien bleiben |
| EML 0.2.0 | 27410843 | Server | danach `enshrouded_server.kfc.bak` zurückkopiert | teilweise | Der Server startet. `kfc_resources` bleibt geändert, sechs leere `.dat`-Dateien bleiben liegen. Die Dateiprüfung in Steam ist dafür nicht geprüft |
| ESL Loader 0.9.0 mit Loot Magnet Server 2.0.0 | 27410843 | Server | neben Shroudtopia 0.1.1 mit beiden Mods | teilweise | Start, Laden und Beenden nebeneinander sind belegt. Loot Magnet war dabei für alle Spieler ausgeschaltet |
| ESL Loader 0.9.0 mit Loot Magnet Server 2.0.0 | 27410843 | Server | neben Town Portals 2.0.14 | teilweise | wie oben |
| ESL Loader 0.9.0 mit Loot Magnet Server 2.0.0 | 27410843 | Server | neben EML 0.2.0 ohne Mods | teilweise | wie oben; EML ändert dieselben Spieldateien |
| ESL Loader 0.9.0 mit Loot Magnet Server 2.0.0 | 27410843 | Server | mit Greeneye's Autoloot 1.4.0 | Konflikt | Loot Magnet wird mit Begründung weggelassen. Nur eine der beiden Mods benutzen |
| ESL Loader 0.9.0 mit Loot Magnet Server 2.0.0 | 27410843 | Server | mit Greeneye's Autoloot 1.4.0, dort `"enabled": false` | praktisch bestätigt | Loot Magnet wird geladen. Danach musst du das Sammeln noch für die Spieler erlauben |
| ESL Loader 0.9.0 mit Loot Magnet Server 2.0.0 | 27410843 | Server | mit Greeneye's Autoloot 1.4.0, nur `dbgcore.dll` umbenannt | Konflikt | Loot Magnet blieb in 0.9.0 trotzdem aus. Ab 0.10.0 zählt eine Mod nur, wenn ihr Loader startet; im Spiel nicht geprüft |
| ESL Loader 0.9.0 mit Loot Magnet Server 2.0.0 | 27410843 | Server | mit AutolootCoop 1.6.0 | Konflikt | Loot Magnet wird weggelassen. In 0.9.0 reichte es nicht, `powrprof.dll` umzubenennen; ab 0.10.0 genügt das, im Spiel nicht geprüft |
| ShroudForge 1.7.5 | 27410843 | Client und Server | allein | nicht geprüft | Das Paket enthält Laufzeitprofile nur bis Client 26082781 und Server 26083076 |

## Automatisches Sammeln

Nur eine Mod darf automatisch sammeln. ESL Loader lehnt zwei davon ab und lässt Loot Magnet weg, wenn AutolootCoop,
Greeneye's Autoloot oder Auto Loot Plus mitstartet. Ist deren Loader ausgeschaltet, stören sie nicht.

| Quelle, genaue Version | Build | Seite | Kombination | Ergebnis | Abhilfe |
|---|---|---|---|---|---|
| AutolootCoop 1.6.0 (`powrprof.dll`, `plugins\AutolootCoop.dll`) | 26430625 | Client | neben Shroudtopia und Minimap Plus, ohne Loot Magnet | praktisch bestätigt | gilt nur für diesen alten Build; seit Spielversion 1.0.2.0 braucht es eine neuere Ausgabe (N) |
| [AutolootCoop](https://www.nexusmods.com/enshrouded/mods/266), letzte Änderung 01.12.2026 (N), genaue Version nicht nachprüfbar | ab Spielversion 1.0.2.0 (N) | Client, Host und Server (N) | mit Loot Magnet | Konflikt | nur eine der beiden Mods; auf einem Server sammelt AutolootCoop für alle Spieler, auch ohne Mod (N) |
| [Greeneye's Autoloot](https://github.com/Greeneye0/greeneyes-autoloot-enshrouded) 1.3.0 vom 24.12.2026 (`dbgcore.dll`, Ordner `greeneye\auto-loot`) | keine Angabe | wo die Welt läuft, auch Server | mit Loot Magnet | Konflikt | nur eine der beiden Mods; Tasten Umschalt+L und Alt+L stören nicht |
| [Auto Loot Plus](https://www.nexusmods.com/enshrouded/mods/170) 1.1.8 und [fix5](https://github.com/AKJama/auto-loot-plus-patch) vom 05.12.2026 (`dinput8.dll`, dazu EML) | 27093864, vom Autor nicht im Spiel getestet | Client und Host | mit Loot Magnet | Konflikt | nur eine der beiden Mods; F9 schaltet dort das Sammeln (N), bei uns öffnet F9 das Menü |
| [Auto Loot Plus, Client-Ausgabe](https://github.com/emmveepee/enshrouded-auto-loot-plus) 0.1.3 Build 169 vom 27.10.2026, Vorabversion (ASI-Loader) | anderer Build wird abgelehnt | Client | mit Loot Magnet | Konflikt | nur eine der beiden Mods; Menü auf F8. Ordner `mods\auto-loot-plus`; ob ESL Loader sie erkennt, ist nicht geprüft |
| [Kiln Auto Loot](https://github.com/frostdev-ops/kiln-auto-loot) 0.2.36 vom 12.12.2026 (nur mit Kiln) | keine Angabe | wo die Welt läuft, auch Server | mit Loot Magnet | Konflikt | nur eine der beiden Mods; F8 und F9 sind doppelt belegt; ESL Loader erkennt sie nicht von selbst |
| [XHL-Auto-Loot](https://www.nexusmods.com/enshrouded/mods/130) 2.0.0 (N) (mit XHL-Core oder Kiln) | keine Angabe | Client und Server (N) | mit Loot Magnet | Konflikt | nur eine der beiden Mods; Menü auf F10 (N); ESL Loader erkennt sie nicht von selbst |
| [Loot Auto](https://www.nexusmods.com/enshrouded/mods/343) 1.0.2 (N) | Patch 2 (N) | laut Seite nur allein getestet (N) | mit Loot Magnet | Konflikt | nur eine der beiden Mods; F9 schaltet dort das Sammeln (N); ESL Loader erkennt sie nicht von selbst |
| [Auto Loot](https://www.nexusmods.com/enshrouded/mods/116) 2.1.0 (N) | keine Angabe | keine Angabe | mit Loot Magnet | Konflikt | nur eine der beiden Mods; ESL Loader erkennt sie nicht von selbst |
| [Native Tweaks](https://www.nexusmods.com/enshrouded/mods/455) (N) (`dinput8.dll`), Version nicht nachprüfbar | keine Angabe | keine Angabe | mit Loot Magnet | Konflikt | Sammeln dort ausgeschaltet lassen, es ist ab Werk aus (N). Gleicher Dateiname wie der ESL Loader |

## Karten und Anzeige

| Quelle, genaue Version | Build | Seite | Kombination | Ergebnis | Abhilfe |
|---|---|---|---|---|---|
| [Enshrouded-minimap](https://github.com/elxokker/Enshrouded-minimap) von elxokker 0.4.46 vom 06.05.2026 | Client vom Mai 2026 | Client | mit Minimap Plus | Konflikt | gleicher Ordner und gleiche Kennung `minimap_mod`; nur eine installieren, nie übereinander entpacken |
| Embervale Minimap 0.4.46 von elxokker | nicht im Spiel gestartet | Client | im ESL Loader über Minimap Plus 2.0.0 installiert | Konflikt | Gleiche Kennung `minimap_mod`: Sie ersetzt Minimap Plus. `esl rollback` holt den vorigen Stand zurück |
| [Minimap and Weather Clock](https://github.com/Aerox912/Enshrouded-minimap) („Shroudweave Minimap“) von Aerox912 0.5.17, Quelltext vom 30.10.2026 (mit Shroudweave) | keine Angabe | Client | mit Minimap Plus | Konflikt | auch hier Ordner und Kennung `minimap_mod` und F10; nur eine installieren, nie übereinander entpacken |
| Weitere Abwandlungen davon: [Clear View](https://github.com/Aringarosaa/Enshrouded-minimap) 0.5.15-clearview.13 vom 06.11.2026, [Melhorias Enshrouded](https://github.com/Ericklucenaa/Enshrouded-minimap) 1.6.5 vom 05.11.2026 | keine Angabe | Client | mit Minimap Plus | Konflikt | zweite Minimap aus derselben Quelle; Melhorias belegt F8, F9, F10, + und - und bringt einen eigenen Shroudtopia-Loader mit |
| [The Worst Map Mod](https://github.com/Greeneye0/worst-map-mod-enshrouded) 1.4.6 vom 23.12.2026 (`dbgcore.dll`) | keine Angabe | Client | mit Minimap Plus | nicht geprüft | nur eine Minimap einblenden; + und - auf dem Ziffernblock zoomen in beiden Mods |
| [HD Map](https://github.com/Greeneye0/hd-map-addon-enshrouded) 1.3.1 vom 23.12.2026 (`dbgcore.dll`, Ordner `greeneye\hd-map`) | keine Angabe | Client | mit Minimap Plus | nicht geprüft | läuft auch ohne The Worst Map Mod und hat eine eigene Minimap; nur eine einblenden |
| [Embervale Minimap](https://github.com/sdfox945/Enshrouded-Mods/tree/main/mods/embervale-minimap) 1.3.3 vom 22.12.2026 (nur mit Kiln) | 27410447 laut Autor | Client, Server freiwillig | mit Minimap Plus | nicht geprüft | zweite Minimap; Tasten F6, Bild auf und Bild ab stören nicht |
| [FlameKit](https://github.com/9chars/FlameKit), ohne feste Ausgabe, letzte Änderung 14.12.2026 (nur mit EMF) | keine Angabe | Client, für manche Teile auch Server | mit Minimap Plus | Konflikt | F7, F10 und + und - auf dem Ziffernblock sind doppelt belegt; zweite Minimap |
| [ShroudHud](https://www.nexusmods.com/enshrouded/mods/154) (N) (`dinput8.dll`), Version nicht nachprüfbar (Auszüge nennen 1 und 1.8) | Hotfix 1.0.0.2 und 1.0.0.3 (N) | Client | mit Minimap Plus | Konflikt | F7 öffnet dort den Editor; für ältere Spielversionen gemacht; gleicher Dateiname wie der ESL Loader |
| [EnshroudedVRM](https://github.com/lightnill/EnshroudedVRM) 0.7.0 vom 16.12.2026 (`dinput8.dll`) | 27410447 laut Autor | Client | mit Minimap Plus | nicht geprüft | beide zeichnen über eine Vulkan-Ebene; einzeln testen. Gleicher Dateiname wie der ESL Loader; laut Autor lässt sich die Datei als `EnshroudedVRM.dll` in `dinput8-chain.ini` eintragen, bei uns nicht geprüft |
| [EnshroudedFG](https://github.com/lostsanctuary/EnshroudedFG) 0.8.6 vom 18.10.2026 (`winmm.dll`) | keine Angabe | Client | mit Shroudtopia | Konflikt | gleicher Dateiname wie Shroudtopia |
| EnshroudedFG 0.8.6 | keine Angabe | Client | mit Minimap Plus ohne Shroudtopia | nicht geprüft | der Autor verlangt, andere eingehängte Programme wie ReShade zu entfernen |
| [ens-fg](https://github.com/david-dorner/ens-fg) 1.2.3 vom 22.12.2026 (`vulkan-1.dll`) | keine Angabe | Client | mit Loot Magnet oder Minimap Plus | Konflikt | F9 zeigt dort die Bildrate und öffnet bei uns das Loot-Menü; eine Taste ändern. Zeichnen neben unseren Mods nicht geprüft |
| [DLSS Frame Generation](https://www.nexusmods.com/enshrouded/mods/141) (N) (`winmm.dll`) | keine Angabe | Client | mit Shroudtopia oder Minimap Plus | Konflikt | gleicher Dateiname wie Shroudtopia; F7 ist doppelt belegt laut [EnshroudedFPSCap](https://github.com/Mycellius/EnshroudedFPSCap) 1.1.0, das selbst F9 und F11 belegt |
| [OptiScaler](https://github.com/optiscaler/OptiScaler/wiki/Enshrouded) (`winmm.dll`, `dbghelp.dll` oder `version.dll`) | keine Angabe | Client | mit Shroudtopia | nur dokumentiert | als `winmm.dll` nicht neben Shroudtopia; laut Projekt gehen auch die beiden anderen Namen |
| [ENSHROUDED VR](https://github.com/momotori01/ENSHROUDED-VR-MOD) 0.9.37 vom 16.12.2026 (`dinput8.dll`) | keine Angabe | Client | mit unseren Mods | nicht geprüft | gleicher Dateiname wie der ESL Loader |
| [EnshroudedVR](https://github.com/ivannikoffm/EnshroudedVR) 1.3.1 vom 29.11.2026 (`dinput8.dll`) | keine Angabe | Client | mit Minimap Plus | Konflikt | *, + und - auf dem Ziffernblock sind doppelt belegt; gleicher Dateiname wie der ESL Loader |

## Übrige Mods

| Quelle, genaue Version | Build | Seite | Kombination | Ergebnis | Abhilfe |
|---|---|---|---|---|---|
| [Town Portals](https://github.com/Greeneye0/town-portals-enshrouded) 2.0.10 vom 12.12.2026 | 27410447 | Client | neben Shroudtopia, Minimap Plus und Loot Magnet | teilweise | Laden und Laufen ist belegt, die Portale selbst nicht |
| Town Portals 2.0.14 vom 18.12.2026 | 27410447 laut Autor für 2.0.12 | Client und Server | auf einem Server | nur dokumentiert | laut Autor brauchen es alle Mitspieler und der Server |
| [Quick Deposit](https://github.com/Greeneye0/enshrouded-quick-deposit) 1.3.36 vom 18.12.2026 (`dbgcore.dll`) | Client vom November 2026 laut README | Client | neben Shroudtopia | nur dokumentiert | keine bekannt |
| [Radiance](https://github.com/Greeneye0/radiance-enshrouded) 1.3.2 vom 18.12.2026 (`dbgcore.dll`) | keine Angabe | Client | mit Loot Magnet | nicht geprüft | F8 schaltet dort das Licht; bei uns ist F8 nur die Ersatztaste |
| [Creative Mode](https://www.nexusmods.com/enshrouded/mods/146) [3.2.0](https://winternode.com/help/games/enshrouded/mods) vom 05.11.2026 (Client `dinput8.dll` (N), Server `powrprof.dll`) | keine Angabe | Client und Server | mit dem ESL Loader | nicht geprüft | auf dem Client gleicher Dateiname, siehe unten |
| [Flameforger](https://github.com/TobasFR/flameforger) 1.0.11 vom 24.12.2026 (`winmm.dll`) | keine Angabe | Client | mit Shroudtopia | Konflikt | gleicher Dateiname wie Shroudtopia |
| [Cheatmenü für ShroudForge](https://github.com/adromir/enshrouded-cheatmenu) 0.0.3 vom 01.11.2026 (`powrprof.dll`) | keine Angabe | Client | mit Loot Magnet | Konflikt | F9 ist doppelt belegt |
| [Shared XP](https://github.com/oggii/enshrouded-shared-xp) 1.1.9 vom 10.12.2026 (`powrprof.dll`) | bis 27235125 | Server | mit Loot Magnet Server | nicht geprüft | bleibt auf Build 27410843 laut Autor inaktiv |
| [Quest Catch-Up](https://github.com/oggii/enshrouded-quest-catchup) 1.0.3 vom 10.12.2026 (`dinput8.dll`) | bis 27235125 | Server | mit dem ESL Loader | nicht geprüft | gleicher Dateiname, siehe unten; bleibt auf Build 27410843 laut Autor inaktiv |
| [Live Map](https://github.com/oggii/enshrouded-livemap) 1.10.2 vom 10.12.2026 (`iphlpapi.dll`) | keine Angabe | Server | mit Loot Magnet Server | nicht geprüft | Dateinamen überschneiden sich nicht |
| [Takaro-Anbindung](https://github.com/mad-001/Enshrouded-Server-Manager-Takaro) 0.8.0 vom 11.11.2026 (`dbghelp.dll`) | keine Angabe | Server | mit Loot Magnet Server | nicht geprüft | Dateinamen überschneiden sich nicht; nicht zusammen mit EML oder ShroudForge |
| [shroudlink](https://github.com/bjck/shroudlink) 0.9.0 vom 08.12.2026 (Server `steam_api64.dll`, Client `dinput8.dll`) | 27093864, Server 27094742 | Client und Server | mit unseren Mods | nicht geprüft | auf dem Client gleicher Dateiname wie der ESL Loader. Absturz beim Betreten der Welt mit Mods des Greeneye Loaders ist [beschrieben](https://github.com/GronGM/enshrouded-expeditions), dort steht auch die Abhilfe |

## Drei Dinge, die oft verwechselt werden

| Fremdes Format | Paket installieren | nebeneinander betreiben | im ESL Loader laden |
|---|---|---|---|
| Mod für Shroudtopia | ja, `esl install` | praktisch bestätigt | über den Adapter, nicht geprüft |
| Mod für den Greeneye Loader | nein | praktisch bestätigt | nein |
| AutolootCoop | nein | praktisch bestätigt ohne Loot Magnet | nein |
| EML und ShroudForge | nein | siehe Tabelle | nein |
| Kiln, EMF, Enshwick, XHL-Core, shroudlink | nein | nicht geprüft | nein |

## Andere Loader ein- und ausschalten

Auf der Seite „Andere Loader“ oder mit `esl foreign` schaltest du andere Loader und ihre Mods um, ohne etwas zu löschen.
Das geht nur, solange das Spiel oder der Server nicht läuft. Vorher legt ESL Loader eine Sicherung an.

| Loader | Loader umschalten | einzelne Mods | Einstellungen |
|---|---|---|---|
| Shroudtopia | ja, `active` in `shroudtopia.json` | ja, `mod.json` der Mod heißt ausgeschaltet `mod.json.esl-aus` | Shroudtopia selbst und seine Mods, alle in `shroudtopia.json` |
| Greeneye Loader | ja, `dbgcore.dll` heißt ausgeschaltet `dbgcore.dll.esl-aus` | ja, `enabled` in der `mod.json` der Mod | `.ini`-Dateien im Ordner der Mod |
| AutolootCoop | ja, `plugins\AutolootCoop.dll` bekommt die Endung `.esl-aus` | keine | `AutolootCoop.ini` |
| ShroudForge, EML | ja, ihre Dateien bekommen die Endung `.esl-aus` | nein | nein |
| Loader, die ESL Loader über `dinput8-chain.ini` mitstartet | nein, lösche dort die Zeile | wie oben | wie oben |
| Kiln, EMF | nein, `dinput8.dll` ist ihnen nicht sicher zuzuordnen | nein | nein |
| unbekannte Dateien | nein, nur anzeigen | nein | nein |

- **Zurücknehmen:** Jede Änderung lässt sich zurücknehmen, die letzte zuerst, und immer ganz oder gar nicht. Hat ein anderes
  Programm eine der Dateien inzwischen geändert, bleibt alles, wie es ist, und die Seite nennt die Datei. „So lassen“ vergisst
  diese Änderung. Danach kannst du die davor zurücknehmen.
- **EML und ShroudForge:** Vor dem Einschalten fragt ESL Loader nach, denn sie ändern Spieldateien. EML 0.2.0 tut das auch ohne Mods.
- **Werte:** ESL Loader nimmt nur Werte an, die zur Einstellung passen. Grenzen und Auswahl stammen aus den Anleitungen der Mods
  und den Erklärungen in ihren Dateien. Zu unbekannten Einstellungen zeigt er den Namen aus der Datei.
- **Geprüft** ist das Umschalten an Kopien der echten Dateien von Shroudtopia 0.1.1, Greeneye Loader 1.2.5, ShroudForge 1.7.5,
  AutolootCoop 1.6.0 und EML 0.2.0. Auf dem Server starteten Shroudtopia, Greeneye Loader und EML ausgeschaltet
  wirklich nicht mehr mit. Mit AutolootCoop, ShroudForge und im Spiel ist das noch **nicht geprüft**.
- ESL Loader erkennt die Dateien an Texten darin; andere Versionen können anders aussehen. Dann bietet er keinen Schalter an.
- Der eigene Schalter von Shroudtopia für eine Mod (`active` der Mod) genügt nicht: Shroudtopia lädt ihre DLL trotzdem.
  Einen Ordner ohne `mod.json` überspringt es.
- Bringt ein Update die umbenannte Datei neu mit, ist die Mod oder der Loader wieder an.
- Die Einstellungen einer Mod erscheinen oft erst, wenn sie einmal gelaufen ist. Vorher gibt es die Werte oder die Datei nicht.
- Die Mods von ShroudForge zeigt ESL Loader nicht einzeln an.

## Doppelte Dateinamen

Loader hängen sich über Dateien im Spielordner ein. Jeder Name geht nur einmal:

| Datei | wer sie benutzt |
|---|---|
| `dinput8.dll` | **ESL Loader**, Kiln, EMF, XHL-Core, Auto Loot Plus, ModLoader Proxy, Creative Mode (Client), EnshroudedVRM ab 0.7.0, ShroudHud, Native Tweaks, shroudlink (Client), Quest Catch-Up (Server), Dream-Loader, Enshrouded ModLoader von aebischer, beide VR-Mods, ShroudForge vor 1.8.5, EML (Ersatzname), Greeneye Loader unter Linux |
| `winmm.dll` | Shroudtopia, Shroudweave, Shroudscaler, EnshroudedFG, DLSS Frame Generation, Flameforger, OptiScaler, ShroudForge vor 1.8.5 |
| `dbghelp.dll` | EML, EML-Revamped, ShroudForge, Takaro-Anbindung (Server), OptiScaler (Ersatzname) |
| `dbgcore.dll` | Greeneye Loader |
| `powrprof.dll` | AutolootCoop, Enshwick, Shared XP, Shrouded Engine Tweaks, Cheatmenü für ShroudForge, Creative Mode (Server), ModLoader Proxy (Server) |
| `iphlpapi.dll` | Live Map (Server) |
| `vulkan-1.dll` | ens-fg, ältere Ausgaben von EnshroudedVRM (0.3.1) |
| `steam_api64.dll` | gehört zum Spiel; shroudlink ersetzt sie auf dem Server |

Liegt schon eine fremde `dinput8.dll` im Ordner, bricht `esl install` mit Code 6 ab. Gehört sie zu einem Loader, den du
unter „Andere Loader“ ausschalten kannst, wird der Name damit frei. Sonst kannst du sie
umbenennen und ihren neuen Namen in `dinput8-chain.ini` im Abschnitt `[Chain]` eintragen. Dann startet
unsere Datei sie mit. Ob die andere Mod das verträgt, ist nicht geprüft.

## Doppelte Tasten

| Taste | bei uns | bei anderen |
|---|---|---|
| F7 | Höhlenansicht | Kiln, FlameKit, ShroudHud (N), DLSS Frame Generation, World Editor von ShroudForge |
| F8 | Ersatz für das Loot-Menü | Auto Loot Plus, Kiln Auto Loot, EnshroudedVRM, Radiance, FlameKit, Melhorias Enshrouded, Dream-AoE-Harvest, DLSS Frame Generation |
| F9 | Loot-Menü | ShroudForge, Kiln Auto Loot, Auto Loot Plus (N), Loot Auto (N), ens-fg, EnshroudedFPSCap, Cheatmenü für ShroudForge, Melhorias Enshrouded |
| F10 | Minimap | ShroudForge, XHL-Core (N), FlameKit, die Minimaps von elxokker und Aerox912 samt Abwandlungen |
| * auf dem Ziffernblock | Minimap | Minimap von Aerox912, EnshroudedVR von ivannikoffm |
| + und - | Zoom der Minimap | The Worst Map Mod (Ziffernblock), FlameKit (Ziffernblock), EnshroudedVR von ivannikoffm (Ziffernblock), Minimaps von elxokker und Aerox912 |

## Warum das Spiel ohne Mods trotzdem geändert sein kann

EML und ShroudForge ändern Spieldateien auf der Platte: `enshrouded.kfc` und `enshrouded.kfc_resources`, auf dem Server
`enshrouded_server.kfc` und `enshrouded_server.kfc_resources`. EML 0.2.0 tat das auf dem Server auch ohne eine einzige Mod.
Die Änderung bleibt, auch wenn du den Loader ausschaltest oder alle DLLs weg sind. Die `.bak`-Datei zurückzukopieren reicht nicht:
Sie enthält nur die `.kfc`, nicht `kfc_resources`. Der vorgesehene Weg zum Original ist die Dateiprüfung von Steam. Wir haben
ihn nicht getestet.
