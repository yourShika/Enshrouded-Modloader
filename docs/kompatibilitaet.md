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
  Loot Magnet 2.0.0 **bis ins Hauptmenü** und auf einer Kopie des Dedicated Servers mit Loot Magnet Server 2.0.0, dort aber
  **ohne Spieler**. In einer Welt wurde er noch nicht gespielt. Andere Kombinationen mit den Mods 2.0.0 sind **nicht geprüft**.
- Fremde Mods sind auf dem Dedicated Server nicht praktisch bestätigt.
- Für diese Liste wurde keine fremde Mod heruntergeladen. (N) heißt: Angabe nur aus einem Suchauszug der
  Nexus-Seite. Die Seite selbst lässt keinen automatischen Abruf zu, die Angabe ist also **nicht nachprüfbar**.
  Vor einer Entscheidung bitte dort nachsehen. Alle anderen Versionen und Daten stammen vom Projekt selbst,
  Stand 24.12.2026.

## Loader

| Quelle, genaue Version | Build | Seite | Kombination | Ergebnis | Abhilfe |
|---|---|---|---|---|---|
| [Shroudtopia](https://github.com/s0t7x/shroudtopia) 0.1.1 vom 16.02.2026 (`winmm.dll`) | 27410447, 27234833, 27093864 | Client | Minimap Plus und Loot Magnet, allein gespielt | praktisch bestätigt | keine nötig |
| Shroudtopia 0.1.1 | 27410447, 27234833, 26430625 | Client | dieselben Mods, als Gast auf einem Server | teilweise | Minimap läuft; gesammelt wird nur dort, wo die Welt läuft |
| Enshrouded Modloader, Vorabversion, zusammen mit Shroudtopia 0.1.1 und Greeneye Loader 1.2.5 | 27410447 | Client | alle drei Loader, dazu Minimap Plus und Loot Magnet unter Shroudtopia | teilweise | Start bis ins Hauptmenü ist belegt, das Spielen in einer Welt nicht |
| Enshrouded Modloader 0.9.0 | 27410843 | Server | allein, ohne Mods | praktisch bestätigt | Start und geordnetes Beenden |
| Enshrouded Modloader 0.9.0 | 27410843 | Server | mit Loot Magnet Server 2.0.0 | teilweise | Start, Freigaben im laufenden Betrieb und geordnetes Beenden sind belegt; mit echten Spielern nicht geprüft |
| Enshrouded Modloader, Vorabversion | 27410447 | Client | Minimap Plus und Loot Magnet 2.0.0, Shroudtopia abgeschaltet | teilweise | Start bis ins Hauptmenü ist belegt, das Spielen in einer Welt nicht |
| Shroudtopia 0.1.1 | 27410843 | Server | Laden auf dem Dedicated Server | nur dokumentiert | erst mit einer Testwelt ausprobieren |
| Shroudtopia 0.1.1 | 27410447 | Client | dieselbe Mod in `mods` und im Enshrouded Modloader | nicht geprüft | der Modloader lässt seine Kopie weg; `esl foreign shroudtopia-off` schaltet Shroudtopia ab |
| [Shroudtopia 1.0 compatibility](https://github.com/Aerox912/shroudtopia-1.0-compatibility) r2 vom 16.10.2026 (`winmm.dll`) | 25966634 laut Autor | Client | statt Shroudtopia 0.1.1 | nicht geprüft | nicht nötig, 0.1.1 läuft; gleicher Dateiname, nie beide |
| [Shroudweave](https://www.nexusmods.com/enshrouded/mods/216) 0.2.1 (N) (`winmm.dll`) | keine Angabe | Client | statt oder neben Shroudtopia 0.1.1 | Konflikt | Abwandlung von Shroudtopia mit gleichem Dateinamen; nur eines von beiden |
| [Greeneye Loader](https://github.com/Greeneye0/greeneye-loader-enshrouded) 1.2.5 (`dbgcore.dll`), liegt nur in Mod-Paketen | 27410447 | Client | neben Shroudtopia 0.1.1 mit beiden Mods, ohne eigene aktive Mod | praktisch bestätigt | keine nötig |
| Greeneye Loader 1.2.4 vom 25.11.2026, letzte einzelne Ausgabe | keine Angabe | Client und Server | allein | nur dokumentiert | unter Linux und Wine heißt er `dinput8.dll`, dann gleicher Dateiname wie unser Modloader |
| [EML](https://brabb3l.github.io/kfc-parser/eml/usage.html) [0.2.0](https://github.com/Brabb3l/kfc-parser/releases) vom 16.10.2026 (`dbghelp.dll`, ersatzweise `dinput8.dll`) | Spielversion 1.0 | Client und Server | neben Shroudtopia | nur dokumentiert | EML lädt unsere Mods nicht; es ändert `enshrouded.kfc` auf der Platte. Neben unserem Modloader die Ausgabe mit `dbghelp.dll` nehmen |
| EML aus ShroudForge 1.7.5 | Client vom Oktober 2026, Build nicht notiert | Client | mit dem Minimap-Ordner in `mods` | teilweise | startet ohne Fehler, lädt die Minimap aber nicht |
| [EML-Revamped](https://github.com/CanisDirusPrime/EnshroudedModLoader-Revamped) 1.0 vom 23.11.2026 (`dbghelp.dll`) | keine Angabe | Client | mit unseren Mods | nicht geprüft | nicht zusammen mit EML oder ShroudForge, gleicher Dateiname |
| [ShroudForge](https://github.com/bonsaibauer/shroudforge) 1.7.5 (`winmm.dll`, `dbghelp.dll`, `dinput8.dll`) | Client vom November 2026, Build nicht notiert | Client | mit Shroudtopia oder dem Enshrouded Modloader | Konflikt | nur einen Loader installieren: beide wollen dieselben Dateinamen |
| ShroudForge [1.8.5](https://github.com/bonsaibauer/shroudforge/releases/latest) vom 16.12.2026, aktuelle feste Ausgabe (nur noch `dbghelp.dll`) | 27410447, Server 27410843 laut Autor | Client und Server | mit unseren Mods | nicht geprüft | Dateinamen überschneiden sich nicht mehr. Alte `winmm.dll` und `dinput8.dll` von ShroudForge vorher entfernen. F9 und F10 sind doppelt belegt |
| ShroudForge 1.9.0, nur Vorabversionen, letzte vom 18.12.2026 (`dbghelp.dll`) | keine Angabe | Client und Server | mit unseren Mods | nicht geprüft | F9 und F10 sind doppelt belegt |
| [Kiln](https://github.com/frostdev-ops/kiln) 0.2.0-dev.33.30 vom 24.12.2026, Vorabversion, oft mehrere am Tag (`dinput8.dll`) | 27410447, Server 27410843 laut Autor | Client und Server | lädt Shroudtopia-Mods selbst | nur dokumentiert | nur einen Loader benutzen; `dinput8.dll` und F7 sind doppelt belegt |
| [EMF](https://github.com/matenm/emf-enshrouded) 0.6.25 vom 15.12.2026, laut Autor die letzte Ausgabe (`dinput8.dll`) | bis Hotfix 9 laut Autor | Client und Server | mit dem Enshrouded Modloader | nicht geprüft | gleicher Dateiname, siehe unten; der Autor empfiehlt den Umstieg auf Kiln |
| [Enshwick](https://github.com/enshwick/enshwick) 1.0.0 vom 21.12.2026, laut Autor vorerst die letzte Ausgabe (`powrprof.dll`) | Server 27410843 laut Autor | Client und Server | mit unseren Mods | nicht geprüft | teilt sich den Ordner `mods` mit Shroudtopia |
| [XHL-Core](https://www.nexusmods.com/enshrouded/mods/236) 2.1.0 (`dinput8.dll`), Version laut Kiln, Pflege läuft laut Autor aus (N) | keine Angabe | Client und Server | mit Minimap Plus | Konflikt | F10 ist doppelt belegt (N); Taste der Minimap ändern. Gleicher Dateiname wie unser Modloader |
| [Shrouded Engine Tweaks](https://github.com/Cacaida/Shrouded-Engine-Tweaks) 0.2.0 vom 09.11.2026 (`powrprof.dll`) | keine Angabe | Client, nur eigene Welten | mit unseren Mods | nicht geprüft | zeichnet ebenfalls über eine Vulkan-Ebene; die Taste wählt man beim ersten Start, F9 und F7 dort nicht nehmen |
| [Enshrouded ModLoader von aebischer](https://github.com/aebischer/Enshrouded-ModLoader) 0.6.18 vom 04.12.2026, Vorabversion (`dinput8.dll`) | 27093864 laut Autor | Client | mit dem Enshrouded Modloader | nicht geprüft | fast gleicher Name, gleicher Dateiname, aber ein **anderes Projekt**; nicht verwechseln |
| [Dream-Loader](https://github.com/kurumiht/Dream-Loader) 3.9.2 vom 04.11.2026 (`dinput8.dll`) | keine Angabe | Client | mit dem Enshrouded Modloader | nicht geprüft | gleicher Dateiname, siehe unten |
| [ModLoader Proxy](https://github.com/Entrodor/modloader-proxy) 1.1.0 vom 20.10.2026 (meist `dinput8.dll`, auf Servern `powrprof.dll` (N)) | keine Angabe | Client und Server | mit dem Enshrouded Modloader | nicht geprüft | gleicher Dateiname, siehe unten; liest seine eigene `chainloader.ini` |
| [Shroudscaler](https://github.com/C1yHAX/Shroudscaler) 1.0.0 vom 21.06.2026 (`winmm.dll`) | keine Angabe | Client | statt der `winmm.dll` von Shroudtopia | nur dokumentiert | lädt Shroudtopia und OptiScaler zusammen; ersetzt die Datei von Shroudtopia |

## Automatisches Sammeln

Nur eine Mod darf automatisch sammeln. Der Launcher lehnt zwei davon ab, und der Modloader lässt
Loot Magnet weg, wenn er AutolootCoop, Greeneye's Autoloot oder Auto Loot Plus findet.

| Quelle, genaue Version | Build | Seite | Kombination | Ergebnis | Abhilfe |
|---|---|---|---|---|---|
| AutolootCoop 1.6.0 (`powrprof.dll`, `plugins\AutolootCoop.dll`) | 26430625 | Client | neben Shroudtopia und Minimap Plus, ohne Loot Magnet | praktisch bestätigt | gilt nur für diesen alten Build; seit Spielversion 1.0.2.0 braucht es eine neuere Ausgabe (N) |
| [AutolootCoop](https://www.nexusmods.com/enshrouded/mods/266), letzte Änderung 01.12.2026 (N), genaue Version nicht nachprüfbar | ab Spielversion 1.0.2.0 (N) | Client, Host und Server (N) | mit Loot Magnet | Konflikt | nur eine der beiden Mods; auf einem Server sammelt AutolootCoop für alle Spieler, auch ohne Mod (N) |
| [Greeneye's Autoloot](https://github.com/Greeneye0/greeneyes-autoloot-enshrouded) 1.3.0 vom 24.12.2026 (`dbgcore.dll`, Ordner `greeneye\auto-loot`) | keine Angabe | wo die Welt läuft, auch Server | mit Loot Magnet | Konflikt | nur eine der beiden Mods; Tasten Umschalt+L und Alt+L stören nicht |
| [Auto Loot Plus](https://www.nexusmods.com/enshrouded/mods/170) 1.1.8 und [fix5](https://github.com/AKJama/auto-loot-plus-patch) vom 05.12.2026 (`dinput8.dll`, dazu EML) | 27093864, vom Autor nicht im Spiel getestet | Client und Host | mit Loot Magnet | Konflikt | nur eine der beiden Mods; F9 schaltet dort das Sammeln (N), bei uns öffnet F9 das Menü |
| [Auto Loot Plus, Client-Ausgabe](https://github.com/emmveepee/enshrouded-auto-loot-plus) 0.1.3 Build 169 vom 27.10.2026, Vorabversion (ASI-Loader) | anderer Build wird abgelehnt | Client | mit Loot Magnet | Konflikt | nur eine der beiden Mods; Menü auf F8. Ordner `mods\auto-loot-plus`; ob der Modloader sie erkennt, ist nicht geprüft |
| [Kiln Auto Loot](https://github.com/frostdev-ops/kiln-auto-loot) 0.2.36 vom 12.12.2026 (nur mit Kiln) | keine Angabe | wo die Welt läuft, auch Server | mit Loot Magnet | Konflikt | nur eine der beiden Mods; F8 und F9 sind doppelt belegt; der Modloader erkennt sie nicht von selbst |
| [XHL-Auto-Loot](https://www.nexusmods.com/enshrouded/mods/130) 2.0.0 (N) (mit XHL-Core oder Kiln) | keine Angabe | Client und Server (N) | mit Loot Magnet | Konflikt | nur eine der beiden Mods; Menü auf F10 (N); der Modloader erkennt sie nicht von selbst |
| [Loot Auto](https://www.nexusmods.com/enshrouded/mods/343) 1.0.2 (N) | Patch 2 (N) | laut Seite nur allein getestet (N) | mit Loot Magnet | Konflikt | nur eine der beiden Mods; F9 schaltet dort das Sammeln (N); der Modloader erkennt sie nicht von selbst |
| [Auto Loot](https://www.nexusmods.com/enshrouded/mods/116) 2.1.0 (N) | keine Angabe | keine Angabe | mit Loot Magnet | Konflikt | nur eine der beiden Mods; der Modloader erkennt sie nicht von selbst |
| [Native Tweaks](https://www.nexusmods.com/enshrouded/mods/455) (N) (`dinput8.dll`), Version nicht nachprüfbar | keine Angabe | keine Angabe | mit Loot Magnet | Konflikt | Sammeln dort ausgeschaltet lassen, es ist ab Werk aus (N). Gleicher Dateiname wie unser Modloader |

## Karten und Anzeige

| Quelle, genaue Version | Build | Seite | Kombination | Ergebnis | Abhilfe |
|---|---|---|---|---|---|
| [Enshrouded-minimap](https://github.com/elxokker/Enshrouded-minimap) von elxokker 0.4.46 vom 06.05.2026 | Client vom Mai 2026 | Client | mit Minimap Plus | Konflikt | gleicher Ordner und gleiche Kennung `minimap_mod`; nur eine installieren, nie übereinander entpacken |
| [Minimap and Weather Clock](https://github.com/Aerox912/Enshrouded-minimap) („Shroudweave Minimap“) von Aerox912 0.5.17, Quelltext vom 30.10.2026 (mit Shroudweave) | keine Angabe | Client | mit Minimap Plus | Konflikt | auch hier Ordner und Kennung `minimap_mod` und F10; nur eine installieren, nie übereinander entpacken |
| Weitere Abwandlungen davon: [Clear View](https://github.com/Aringarosaa/Enshrouded-minimap) 0.5.15-clearview.13 vom 06.11.2026, [Melhorias Enshrouded](https://github.com/Ericklucenaa/Enshrouded-minimap) 1.6.5 vom 05.11.2026 | keine Angabe | Client | mit Minimap Plus | Konflikt | zweite Minimap aus derselben Quelle; Melhorias belegt F8, F9, F10, + und - und bringt einen eigenen Shroudtopia-Loader mit |
| [The Worst Map Mod](https://github.com/Greeneye0/worst-map-mod-enshrouded) 1.4.6 vom 23.12.2026 (`dbgcore.dll`) | keine Angabe | Client | mit Minimap Plus | nicht geprüft | nur eine Minimap einblenden; + und - auf dem Ziffernblock zoomen in beiden Mods |
| [HD Map](https://github.com/Greeneye0/hd-map-addon-enshrouded) 1.3.1 vom 23.12.2026 (`dbgcore.dll`, Ordner `greeneye\hd-map`) | keine Angabe | Client | mit Minimap Plus | nicht geprüft | läuft auch ohne The Worst Map Mod und hat eine eigene Minimap; nur eine einblenden |
| [Embervale Minimap](https://github.com/sdfox945/Enshrouded-Mods/tree/main/mods/embervale-minimap) 1.3.3 vom 22.12.2026 (nur mit Kiln) | 27410447 laut Autor | Client, Server freiwillig | mit Minimap Plus | nicht geprüft | zweite Minimap; Tasten F6, Bild auf und Bild ab stören nicht |
| [FlameKit](https://github.com/9chars/FlameKit), ohne feste Ausgabe, letzte Änderung 14.12.2026 (nur mit EMF) | keine Angabe | Client, für manche Teile auch Server | mit Minimap Plus | Konflikt | F7, F10 und + und - auf dem Ziffernblock sind doppelt belegt; zweite Minimap |
| [ShroudHud](https://www.nexusmods.com/enshrouded/mods/154) (N) (`dinput8.dll`), Version nicht nachprüfbar (Auszüge nennen 1 und 1.8) | Hotfix 1.0.0.2 und 1.0.0.3 (N) | Client | mit Minimap Plus | Konflikt | F7 öffnet dort den Editor; für ältere Spielversionen gemacht; gleicher Dateiname wie unser Modloader |
| [EnshroudedVRM](https://github.com/lightnill/EnshroudedVRM) 0.7.0 vom 16.12.2026 (`dinput8.dll`) | 27410447 laut Autor | Client | mit Minimap Plus | nicht geprüft | beide zeichnen über eine Vulkan-Ebene; einzeln testen. Gleicher Dateiname wie unser Modloader; laut Autor lässt sich die Datei als `EnshroudedVRM.dll` in `dinput8-chain.ini` eintragen, bei uns nicht geprüft |
| [EnshroudedFG](https://github.com/lostsanctuary/EnshroudedFG) 0.8.6 vom 18.10.2026 (`winmm.dll`) | keine Angabe | Client | mit Shroudtopia | Konflikt | gleicher Dateiname wie Shroudtopia |
| EnshroudedFG 0.8.6 | keine Angabe | Client | mit Minimap Plus ohne Shroudtopia | nicht geprüft | der Autor verlangt, andere eingehängte Programme wie ReShade zu entfernen |
| [ens-fg](https://github.com/david-dorner/ens-fg) 1.2.3 vom 22.12.2026 (`vulkan-1.dll`) | keine Angabe | Client | mit Loot Magnet oder Minimap Plus | Konflikt | F9 zeigt dort die Bildrate und öffnet bei uns das Loot-Menü; eine Taste ändern. Zeichnen neben unseren Mods nicht geprüft |
| [DLSS Frame Generation](https://www.nexusmods.com/enshrouded/mods/141) (N) (`winmm.dll`) | keine Angabe | Client | mit Shroudtopia oder Minimap Plus | Konflikt | gleicher Dateiname wie Shroudtopia; F7 ist doppelt belegt laut [EnshroudedFPSCap](https://github.com/Mycellius/EnshroudedFPSCap) 1.1.0, das selbst F9 und F11 belegt |
| [OptiScaler](https://github.com/optiscaler/OptiScaler/wiki/Enshrouded) (`winmm.dll`, `dbghelp.dll` oder `version.dll`) | keine Angabe | Client | mit Shroudtopia | nur dokumentiert | als `winmm.dll` nicht neben Shroudtopia; laut Projekt gehen auch die beiden anderen Namen |
| [ENSHROUDED VR](https://github.com/momotori01/ENSHROUDED-VR-MOD) 0.9.37 vom 16.12.2026 (`dinput8.dll`) | keine Angabe | Client | mit unseren Mods | nicht geprüft | gleicher Dateiname wie unser Modloader |
| [EnshroudedVR](https://github.com/ivannikoffm/EnshroudedVR) 1.3.1 vom 29.11.2026 (`dinput8.dll`) | keine Angabe | Client | mit Minimap Plus | Konflikt | *, + und - auf dem Ziffernblock sind doppelt belegt; gleicher Dateiname wie unser Modloader |

## Übrige Mods

| Quelle, genaue Version | Build | Seite | Kombination | Ergebnis | Abhilfe |
|---|---|---|---|---|---|
| [Town Portals](https://github.com/Greeneye0/town-portals-enshrouded) 2.0.10 vom 12.12.2026 | 27410447 | Client | neben Shroudtopia, Minimap Plus und Loot Magnet | teilweise | Laden und Laufen ist belegt, die Portale selbst nicht |
| Town Portals 2.0.14 vom 18.12.2026 | 27410447 laut Autor für 2.0.12 | Client und Server | auf einem Server | nur dokumentiert | laut Autor brauchen es alle Mitspieler und der Server |
| [Quick Deposit](https://github.com/Greeneye0/enshrouded-quick-deposit) 1.3.36 vom 18.12.2026 (`dbgcore.dll`) | Client vom November 2026 laut README | Client | neben Shroudtopia | nur dokumentiert | keine bekannt |
| [Radiance](https://github.com/Greeneye0/radiance-enshrouded) 1.3.2 vom 18.12.2026 (`dbgcore.dll`) | keine Angabe | Client | mit Loot Magnet | nicht geprüft | F8 schaltet dort das Licht; bei uns ist F8 nur die Ersatztaste |
| [Creative Mode](https://www.nexusmods.com/enshrouded/mods/146) [3.2.0](https://winternode.com/help/games/enshrouded/mods) vom 05.11.2026 (Client `dinput8.dll` (N), Server `powrprof.dll`) | keine Angabe | Client und Server | mit dem Enshrouded Modloader | nicht geprüft | auf dem Client gleicher Dateiname, siehe unten |
| [Flameforger](https://github.com/TobasFR/flameforger) 1.0.11 vom 24.12.2026 (`winmm.dll`) | keine Angabe | Client | mit Shroudtopia | Konflikt | gleicher Dateiname wie Shroudtopia |
| [Cheatmenü für ShroudForge](https://github.com/adromir/enshrouded-cheatmenu) 0.0.3 vom 01.11.2026 (`powrprof.dll`) | keine Angabe | Client | mit Loot Magnet | Konflikt | F9 ist doppelt belegt |
| [Shared XP](https://github.com/oggii/enshrouded-shared-xp) 1.1.9 vom 10.12.2026 (`powrprof.dll`) | bis 27235125 | Server | mit Loot Magnet Server | nicht geprüft | bleibt auf Build 27410843 laut Autor inaktiv |
| [Quest Catch-Up](https://github.com/oggii/enshrouded-quest-catchup) 1.0.3 vom 10.12.2026 (`dinput8.dll`) | bis 27235125 | Server | mit dem Enshrouded Modloader | nicht geprüft | gleicher Dateiname, siehe unten; bleibt auf Build 27410843 laut Autor inaktiv |
| [Live Map](https://github.com/oggii/enshrouded-livemap) 1.10.2 vom 10.12.2026 (`iphlpapi.dll`) | keine Angabe | Server | mit Loot Magnet Server | nicht geprüft | Dateinamen überschneiden sich nicht |
| [Takaro-Anbindung](https://github.com/mad-001/Enshrouded-Server-Manager-Takaro) 0.8.0 vom 11.11.2026 (`dbghelp.dll`) | keine Angabe | Server | mit Loot Magnet Server | nicht geprüft | Dateinamen überschneiden sich nicht; nicht zusammen mit EML oder ShroudForge |
| [shroudlink](https://github.com/bjck/shroudlink) 0.9.0 vom 08.12.2026 (Server `steam_api64.dll`, Client `dinput8.dll`) | 27093864, Server 27094742 | Client und Server | mit unseren Mods | nicht geprüft | auf dem Client gleicher Dateiname wie unser Modloader. Absturz beim Betreten der Welt mit Mods des Greeneye Loaders ist [beschrieben](https://github.com/GronGM/enshrouded-expeditions), dort steht auch die Abhilfe |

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
| `dinput8.dll` | **Enshrouded Modloader**, Kiln, EMF, XHL-Core, Auto Loot Plus, ModLoader Proxy, Creative Mode (Client), EnshroudedVRM ab 0.7.0, ShroudHud, Native Tweaks, shroudlink (Client), Quest Catch-Up (Server), Dream-Loader, Enshrouded ModLoader von aebischer, beide VR-Mods, ShroudForge vor 1.8.5, EML (Ersatzname), Greeneye Loader unter Linux |
| `winmm.dll` | Shroudtopia, Shroudweave, Shroudscaler, EnshroudedFG, DLSS Frame Generation, Flameforger, OptiScaler, ShroudForge vor 1.8.5 |
| `dbghelp.dll` | EML, EML-Revamped, ShroudForge, Takaro-Anbindung (Server), OptiScaler (Ersatzname) |
| `dbgcore.dll` | Greeneye Loader |
| `powrprof.dll` | AutolootCoop, Enshwick, Shared XP, Shrouded Engine Tweaks, Cheatmenü für ShroudForge, Creative Mode (Server), ModLoader Proxy (Server) |
| `iphlpapi.dll` | Live Map (Server) |
| `vulkan-1.dll` | ens-fg, ältere Ausgaben von EnshroudedVRM (0.3.1) |
| `steam_api64.dll` | gehört zum Spiel; shroudlink ersetzt sie auf dem Server |

Liegt schon eine fremde `dinput8.dll` im Ordner, bricht `esl install` mit Code 6 ab. Du kannst sie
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

## Warum „Ohne Mods“ nicht immer „Vanilla“ heißt

EML und ShroudForge ändern `enshrouded.kfc` auf der Platte und legen `enshrouded.kfc.bak` daneben. Diese
Änderung bleibt, auch wenn alle DLLs weg sind. Nur die Dateiprüfung von Steam stellt das Original her.
