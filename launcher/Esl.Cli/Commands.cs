using System.Text.Json.Nodes;
using Esl.Core;

namespace Esl.Cli;

/// <summary>The commands of "esl". Each one only reads its arguments, calls Esl.Core and words the result.</summary>
internal sealed class Commands
{
    private const string ChangedBy = "cli";
    private const string AskForeignEdit = "Es wurde nichts geändert. Zum Bestätigen den Befehl mit --allow-foreign-edit wiederholen.";

    private const string Help = """
        esl - Enshrouded Modloader

        Ziel:  --install <Ordner>  oder  --side client|server (sucht über Steam, Vorgabe: client)
               --json gibt das Ergebnis maschinenlesbar aus.

        detect                                Gefundene Installationen
        status                                Loader, Profil und Mods
        profile list | use <id> | create <Name> [--template <id>] | copy <id> <Name>
                | rename <id> <Name> | reset <id>
        mod list | enable <id> | disable <id> [--profile <id>]
        mod settings <id> | set <id> <Schlüssel> <Wert> [--profile <id>]
        install <zip> [--dry-run]             Paket prüfen und installieren
        uninstall <id>|loader [--dry-run]     Eigene Dateien entfernen
        rollback [<id>|loader]                Letzte Änderung zurücknehmen
        verify                                Installierte Dateien prüfen
        import <id>                           Einstellungen der alten Installation übernehmen
        export-legacy minimap_mod --allow-foreign-edit
        foreign list | shroudtopia-off | undo [--allow-foreign-edit]
        start [--profile <id> | --no-mods]
        stop [--timeout <Sekunden>] | restart | kill --confirm      (nur Dedicated Server)
        exclusions list | add <Nummer|Name> [--all-with-name] | remove <Nummer> | reset [--profile <id>]
                (nur Spielclient)
        players list | validate | enable <Schlüssel> --confirmed-by-player [--categories a,b]
                | disable <Schlüssel> | set <Schlüssel> [--categories a,b] [--radius <Kategorie>=<Meter>,..]
                [--label <Text>] | exclude <Schlüssel> add|remove <Nummer>
                | limits [--enabled on|off] [--observe-only on|off] [--categories a,b] [--max-radius <Meter>]
        quarantine list | release <id>
        diag <zip>                            Diagnosebericht ohne persönliche Daten
        """;

    private readonly Arguments arguments;
    private readonly Output output;
    private readonly string? steamPath;
    private readonly Lazy<Installation> target;

    public Commands(Arguments arguments, Output output)
    {
        this.arguments = arguments;
        this.output = output;
        steamPath = arguments.Option("--steam-path") ?? Steam.InstalledPath;
        string? folder = arguments.Option("--install");
        string side = arguments.Option("--side") ?? "client";
        if (side is not ("client" or "server"))
            throw new EslException(ExitCode.Usage, "--side erwartet client oder server.");
        target = new Lazy<Installation>(() => CleanedUp(Installation.Open(folder
            ?? Steam.Find(steamPath).FirstOrDefault(i => i.Side.Id() == side)?.Folder
            ?? throw new EslException(ExitCode.InstallNotFound, "Es wurde keine Installation gefunden. Bitte den Ordner mit --install angeben."))));
    }

    /// <summary>Before anything else is said about an installation: a cut-off operation is cleaned up or named.</summary>
    private Installation CleanedUp(Installation install)
    {
        CutOffOperation found = Operation.CleanUp(install);
        foreach ((string key, string text) in new[] { ("recovered", found.Recovered), ("pending", found.Pending) })
        {
            if (text.Length == 0)
                continue;
            output.Data[key] = text;
            output.Line(text);
        }
        return install;
    }

    private Installation Target => target.Value;

    public void Run()
    {
        if (arguments.Flag("--help"))
        {
            output.Line(Help.ReplaceLineEndings());
            return;
        }
        string command = arguments.Word("ein Befehl");
        switch (command)
        {
            case "detect": Detect(); break;
            case "status": Status(); break;
            case "profile": ProfileCommand(arguments.Word("list, use, create, copy, rename oder reset")); break;
            case "mod": Mod(arguments.Word("list, enable, disable, settings oder set")); break;
            case "install": Install(); break;
            case "uninstall": Uninstall(); break;
            case "rollback": Rollback(); break;
            case "verify": Verify(); break;
            case "import": Import(); break;
            case "export-legacy": ExportLegacy(); break;
            case "foreign": Foreign(arguments.Word("list, shroudtopia-off oder undo")); break;
            case "start": Start(); break;
            case "stop": Stop(); break;
            case "restart": Restart(); break;
            case "kill": Kill(); break;
            case "exclusions": ExclusionCommand(arguments.Word("list, add, remove oder reset")); break;
            case "players": Players(arguments.Word("list, validate, enable, disable, set, exclude oder limits")); break;
            case "quarantine": QuarantineCommand(arguments.Word("list oder release")); break;
            case "diag": Diag(); break;
            default: throw Unknown(command);
        }
    }

    private static EslException Unknown(string command) => new(ExitCode.Usage, $"Den Befehl „{command}“ gibt es nicht. „esl --help“ zeigt alle Befehle.");

    private Profile SelectedProfile() => Profiles.Select(Target, arguments.Option("--profile"));

    private static JsonArray Array(IEnumerable<string> texts) => JsonAccess.ToArray(texts);

    private static JsonArray Array(IEnumerable<JsonObject> objects) => new(objects.ToArray<JsonNode?>());

    private void Detect()
    {
        arguments.End();
        List<SteamInstall> found = Steam.Find(steamPath);
        output.Data["installs"] = Array(found.Select(i => new JsonObject
        {
            ["side"] = i.Side.Id(), ["path"] = i.Folder, ["build"] = i.Build, ["ready"] = i.Ready,
        }));
        output.Lines(found.Select(i => $"{i.Side.Title()}: {i.Folder} (Build {Installation.BuildTextOf(i.Build)}{(i.Ready ? "" : ", Steam ist noch nicht fertig")})"));
        if (found.Count == 0)
            throw new EslException(ExitCode.InstallNotFound, "Steam kennt keine Installation von Enshrouded. Ein anderer Ordner geht mit --install.");
    }

    private void Status()
    {
        arguments.End();
        InstallStatus status = StatusReader.Read(Target);
        ProxyState proxy = Proxy.StateOf(Target);
        bool isIncomplete = proxy is ProxyState.Ours or ProxyState.Off && Target.IsCoreMissing;
        LoadMode mode = ModeSwitch.Read(Target);
        ServerPhase? phase = Target.Side == Side.Server ? new ServerControl(Target).Phase() : null;
        output.Data["side"] = Target.Side.Id();
        output.Data["build"] = Target.Build;
        output.Data["loader"] = proxy.ToString().ToLowerInvariant();
        output.Data["coreMissing"] = isIncomplete;
        output.Data["on"] = mode.On;
        output.Data["profile"] = status.Profile;
        string ledgerProblem = Ledger.Read(Target).Problem;
        output.Data["ledgerProblem"] = ledgerProblem;
        output.Data["running"] = Processes.IsRunning(Target.ExePath);
        output.Data["mode"] = status.Mode;
        output.Data["fallbackReason"] = status.FallbackReason;
        if (phase != null)
            output.Data["server"] = phase.ToString()!.ToLowerInvariant();
        output.Data["mods"] = Array(status.Mods.Select(m => new JsonObject
        {
            ["id"] = m.Id, ["version"] = m.Version, ["status"] = m.Text, ["detail"] = m.Detail, ["remedy"] = m.Remedy, ["untested"] = m.IsUntested,
        }));

        output.Line($"{Target.Side.Title()}, Build {Target.BuildText}");
        output.Line(proxy switch
        {
            _ when isIncomplete => "Modloader: unvollständig, esl/loader/esl_core.dll fehlt. Bitte den Modloader neu installieren.",
            ProxyState.Ours => $"Modloader: installiert, {(mode.On ? "an" : "aus")}",
            ProxyState.Off => "Modloader: installiert, abgeschaltet",
            ProxyState.Foreign => "Modloader: „dinput8.dll“ gehört einem anderen Programm",
            _ => "Modloader: nicht installiert",
        });
        if (ledgerProblem.Length > 0)
            output.Line(ledgerProblem);
        if (status.Profile.Length > 0)
            output.Line($"Profil: {status.Profile}");
        if (status.FallbackReason.Length > 0)
            output.Line($"Hinweis vom Loader: {status.FallbackReason}");
        if (phase != null)
        {
            output.Line("Server: " + phase switch
            {
                ServerPhase.Stopped => "läuft nicht",
                ServerPhase.Starting => "startet noch",
                ServerPhase.Running => "läuft",
                ServerPhase.Stopping => "wird beendet",
                _ => "läuft, wurde aber nicht mit diesem Programm gestartet",
            });
        }
        foreach (ModStatus mod in status.Mods)
            output.Line($"{mod.Name} {mod.Version} [{mod.Id}]: {string.Join(" ", new[] { mod.Text + (mod.IsUntested ? ", nicht geprüft" : "") + ".", mod.Detail, mod.Remedy }.Where(t => t.Length > 0))}");
        output.Lines(ForeignScanner.Scan(Target).StillActive().Select(f => $"Außerdem im Spielordner: {f}"));
    }

    private void ProfileCommand(string action)
    {
        switch (action)
        {
            case "list":
            {
                arguments.End();
                string active = Profiles.Active(Target)?.Id ?? "";
                List<Profile> profiles = Profiles.List(Target);
                output.Data["profiles"] = Array(profiles.Select(p => new JsonObject { ["id"] = p.Id, ["name"] = p.Name, ["active"] = p.Id == active, ["mods"] = Array(p.EnabledMods.Order()) }));
                List<ModCandidate> installed = ModStore.Load(Target);
                output.Lines(profiles.Select(p =>
                {
                    List<string> missing = p.MissingMods(installed);
                    string mods = string.Join(", ", p.EnabledMods.Order().Select(m => missing.Contains(m) ? $"{m} (nicht installiert)" : m));
                    return $"{(p.Id == active ? "*" : " ")} {p.Id}: {p.Name} ({(mods.Length == 0 ? "keine Mods" : mods)})";
                }));
                if (profiles.Count == 0)
                    output.Line("Noch keine Profile. Sie entstehen bei der ersten Installation.");
                break;
            }
            case "use":
            {
                Profile profile = Profiles.Require(Target, arguments.Word("die ID des Profils"));
                arguments.End();
                ModeSwitch.UseProfile(Target, profile.Id, ChangedBy);
                List<string> missing = profile.MissingMods(ModStore.Load(Target));
                if (missing.Count > 0)
                    output.Line($"Nicht installiert: {string.Join(", ", missing)}.");
                Done($"Profil „{profile.Name}“ gilt ab dem nächsten Start.");
                break;
            }
            case "create":
            {
                string? template = arguments.Option("--template");
                Created(name => Profiles.Create(Target, name, template));
                break;
            }
            case "copy":
            {
                string source = arguments.Word("die ID des Profils");
                Created(name => Profiles.Copy(Target, source, name));
                break;
            }
            case "rename":
            {
                string id = arguments.Word("die ID des Profils");
                string name = arguments.Word("der neue Name");
                arguments.End();
                Profiles.Rename(Target, id, name);
                output.Line($"Das Profil heißt jetzt „{name}“.");
                break;
            }
            case "reset":
            {
                string id = arguments.Word("die ID des Profils");
                arguments.End();
                output.Data["backup"] = Profiles.Reset(Target, id);
                Done("Das Profil ist zurückgesetzt. Die alten Einstellungen liegen in der Sicherung.");
                break;
            }
            default:
                throw Unknown("profile " + action);
        }

        void Created(Func<string, Profile> create)
        {
            string name = arguments.Word("der Name des Profils");
            arguments.End();
            Profile profile = create(name);
            output.Data["id"] = profile.Id;
            output.Line($"Profil „{profile.Name}“ wurde angelegt (ID {profile.Id}).");
        }
    }

    private void Mod(string action)
    {
        switch (action)
        {
            case "list":
            {
                Profile? profile = Profiles.Active(Target);
                arguments.End();
                List<ModCandidate> mods = ModStore.Load(Target);
                Resolution preview = Profiles.Preview(Target, profile?.EnabledMods ?? new HashSet<string>());
                output.Data["order"] = Array(preview.Order);
                output.Data["mods"] = Array(mods.Select(m => new JsonObject
                {
                    ["id"] = m.Id, ["name"] = m.Manifest?.Name, ["version"] = m.Manifest?.Version.ToString(),
                    ["state"] = preview.Decisions[m.Folder].State.ToString(), ["reason"] = preview.Decisions[m.Folder].Reason,
                }));
                output.Lines(mods.Select(m => $"{m.Id} {m.Manifest?.Version}: {(preview.Decisions[m.Folder].State == ModState.Load ? "startet mit dem Profil" : preview.Decisions[m.Folder].Reason)}"));
                if (mods.Count == 0)
                    output.Line("Keine Mods installiert.");
                break;
            }
            case "enable" or "disable":
            {
                string id = arguments.Word("die ID der Mod");
                Profile profile = SelectedProfile();
                arguments.End();
                Profiles.SetEnabled(Target, profile.Id, id, action == "enable");
                Done($"„{id}“ ist im Profil „{profile.Name}“ {(action == "enable" ? "eingeschaltet" : "ausgeschaltet")}.");
                break;
            }
            case "settings":
            {
                string id = arguments.Word("die ID der Mod");
                Profile profile = SelectedProfile();
                arguments.End();
                List<SettingField> fields = Settings.Read(Target, profile.Id, id);
                output.Data["settings"] = Array(fields.Select(f => new JsonObject
                {
                    ["key"] = f.Key, ["type"] = f.Type, ["label"] = f.Label, ["value"] = (f.Value ?? f.Default)?.DeepClone(), ["default"] = f.Default?.DeepClone(), ["live"] = f.Live,
                }));
                output.Lines(fields.Select(f => $"{f.Key} = {f.ValueText}  ({f.Label}{(f.Live ? "" : ", gilt nach Neustart")})"));
                break;
            }
            case "set":
            {
                string id = arguments.Word("die ID der Mod");
                string key = arguments.Word("der Schlüssel");
                string value = arguments.Word("der Wert");
                Profile profile = SelectedProfile();
                arguments.End();
                SettingField field = Settings.Set(Target, profile.Id, id, key, value);
                output.Line($"{field.Label}: {field.ValueText}");
                if (Settings.SameKeyNote(Target, profile.Id, id, field) is { Length: > 0 } note)
                    output.Line(note);
                if (!field.Live)
                    MarkRestart();
                break;
            }
            default:
                throw Unknown("mod " + action);
        }
    }

    private void Install()
    {
        string zip = arguments.Word("die Paketdatei");
        bool dryRun = arguments.Flag("--dry-run");
        arguments.End();
        Report(dryRun ? Installer.PreviewInstall(Target, zip) : Installer.Install(Target, zip), dryRun);
    }

    private void Uninstall()
    {
        string id = arguments.Word("die ID der Mod oder loader");
        bool dryRun = arguments.Flag("--dry-run");
        arguments.End();
        Report(dryRun ? Installer.PreviewUninstall(Target, id) : Installer.Uninstall(Target, id), dryRun);
    }

    private void Rollback()
    {
        string? id = arguments.OptionalWord();
        arguments.End();
        Report(Installer.Rollback(Target, id), false);
    }

    private void Report(OperationReport report, bool isPreview)
    {
        output.Data["operation"] = report.Operation;
        output.Data["mod"] = report.Mod;
        output.Data["oldVersion"] = report.OldVersion;
        output.Data["newVersion"] = report.NewVersion;
        output.Data["preview"] = isPreview;
        output.Data["backup"] = report.Backup;
        output.Data["changes"] = Array(report.Changes.Select(c => new JsonObject { ["path"] = c.Path, ["action"] = c.Action }));
        output.Data["warnings"] = Array(report.Warnings);
        output.Data["imports"] = Array(report.Imports.Select(i => new JsonObject { ["from"] = i.From, ["to"] = i.To, ["result"] = i.Result }));

        string versions = report.OldVersion.Length > 0 && report.NewVersion.Length > 0 && report.OldVersion != report.NewVersion
            ? $"{report.OldVersion} -> {report.NewVersion}" : report.NewVersion.Length > 0 ? report.NewVersion : report.OldVersion;
        output.Line($"{(isPreview ? "Vorschau: " : "")}{report.Name} {versions}".TrimEnd());
        output.Lines(report.Changes.Where(c => c.Action != "unverändert").Select(c => $"  {c.Action,-10} {c.Path}"));
        output.Lines(report.Imports.Select(i => "  " + i.Text));
        output.Lines(report.Warnings.Select(w => "Achtung: " + w));
        output.Lines(report.Notes);
        output.Line(isPreview ? "Es wurde noch nichts geändert." : "Fertig. Mit „esl rollback“ kommt der vorige Stand zurück.");
    }

    private void Verify()
    {
        arguments.End();
        List<VerifyFinding> findings = Verifier.Run(Target);
        output.Data["findings"] = Array(findings.Select(f => new JsonObject { ["path"] = f.Path, ["problem"] = f.Problem }));
        output.Lines(findings.Select(f => $"{f.Path}: {f.Problem}"));
        if (findings.Count == 0)
            output.Line("Alle installierten Dateien sind unverändert.");
        else
            output.Code = findings.Any(f => f.Foreign) ? ExitCode.ForeignFileInTheWay : ExitCode.InvalidPackage;
    }

    private void Import()
    {
        string id = arguments.Word("die ID der Mod");
        arguments.End();
        List<ImportResult> results = Installer.Import(Target, id);
        output.Data["imports"] = Array(results.Select(i => new JsonObject { ["from"] = i.From, ["to"] = i.To, ["result"] = i.Result }));
        output.Lines(results.Select(r => r.Text));
        if (results.Count == 0)
            output.Line("Für diese Mod gibt es nichts zu übernehmen.");
    }

    private void ExportLegacy()
    {
        string id = arguments.Word("die ID der Mod");
        bool isAllowed = arguments.Flag("--allow-foreign-edit");
        arguments.End();
        if (id != LegacyExport.ModId)
            throw new EslException(ExitCode.Usage, $"Das geht nur für {LegacyExport.ModId}.");
        List<TrailCopy> copies = isAllowed ? LegacyExport.Run(Target) : LegacyExport.Plan(Target);
        output.Data["files"] = Array(copies.Select(c => new JsonObject { ["file"] = c.File, ["oldModCanRead"] = c.OldModCanRead }));
        output.Lines(copies.Select(c => $"{(isAllowed ? "Kopiert" : "Wird kopiert")}: mods\\minimap_mod\\cave_trails\\{c.File}"
            + (c.OldModCanRead ? "" : " (neues Format: Die alte Minimap lässt diese Datei liegen und beginnt mit einer leeren Höhlenkarte)")));
        if (copies.Count == 0)
            output.Line("Die alte Minimap hat schon den neuesten Stand.");
        else if (!isAllowed)
            throw new EslException(ExitCode.Usage, AskForeignEdit);
    }

    private void Foreign(string action)
    {
        bool isAllowed = arguments.Flag("--allow-foreign-edit");
        arguments.End();
        switch (action)
        {
            case "list":
            {
                ForeignReport report = ForeignScanner.Scan(Target);
                output.Data["hits"] = Array(report.Hits.Select(h => new JsonObject { ["id"] = h.Id, ["name"] = h.Name, ["file"] = h.File, ["active"] = h.Active }));
                output.Data["shroudtopiaMods"] = Array(report.ShroudtopiaMods.Order());
                output.Data["unknown"] = Array(report.UnknownProxies);
                output.Lines(report.Hits.Select(h => ForeignScanner.IsIdleShroudtopia(Target.Root, h) ? $"{h.Name} ({h.File}), lädt keine Mods: {ForeignScanner.IdleShroudtopia}"
                    : $"{h.Name} ({h.File}){(h.Active ? "" : ", ausgeschaltet")}: {h.Remedy}"));
                output.Lines(report.UnknownProxies.Select(p => $"{p}: unbekannte Datei, nicht verwaltet"));
                if (report.ShroudtopiaMods.Count > 0)
                    output.Line($"Shroudtopia lädt: {string.Join(", ", report.ShroudtopiaMods.Order())}");
                if (report.Hits.Count + report.UnknownProxies.Count == 0)
                    output.Line("Keine anderen Loader oder bekannten Mods gefunden.");
                break;
            }
            case "shroudtopia-off":
                output.Line(ForeignEdits.DescribeSwitchOff(Target) ?? throw new EslException(ExitCode.Usage, "Shroudtopia ist hier nicht aktiv."));
                if (!isAllowed)
                    throw new EslException(ExitCode.Usage, AskForeignEdit);
                ForeignEdits.SwitchShroudtopiaOff(Target);
                output.Line("Erledigt. „esl foreign undo --allow-foreign-edit“ nimmt es zurück.");
                break;
            case "undo":
                List<string> restored = isAllowed ? ForeignEdits.Undo(Target) : ForeignEdits.PlanUndo(Target);
                output.Data[isAllowed ? "restored" : "files"] = Array(restored);
                output.Line(restored.Count > 0 ? $"{(isAllowed ? "Zurückgenommen" : "Wird zurückgenommen")}: {string.Join(", ", restored)}" : "Die Dateien wurden inzwischen von einem anderen Programm geändert und bleiben, wie sie sind.");
                if (!isAllowed)
                    throw new EslException(ExitCode.Usage, AskForeignEdit);
                break;
            default:
                throw Unknown("foreign " + action);
        }
    }

    private void Start()
    {
        bool noMods = arguments.Flag("--no-mods");
        string? id = arguments.Option("--profile");
        arguments.End();
        if (noMods && id != null)
            throw new EslException(ExitCode.Usage, "--profile und --no-mods schließen sich aus.");
        GameStart start = new(Target, ChangedBy);
        if (noMods)
        {
            output.Line(start.WithoutMods());
        }
        else
        {
            Profile profile = Profiles.Select(Target, id);
            output.Lines(start.WithProfile(profile.Id));
            output.Line($"Gestartet mit Profil „{profile.Name}“.");
        }
    }

    private TimeSpan Timeout() => arguments.Number("--timeout") is double seconds ? TimeSpan.FromSeconds(seconds) : ServerControl.DefaultStopTimeout;

    private void Stop()
    {
        TimeSpan timeout = Timeout();
        arguments.End();
        new ServerControl(Target).Stop(timeout);
        output.Line("Der Server ist beendet.");
    }

    private void Restart()
    {
        TimeSpan timeout = Timeout();
        arguments.End();
        ServerControl server = new(Target);
        server.Stop(timeout);
        server.Start();
        output.Line("Der Server startet neu.");
    }

    private void Kill()
    {
        bool isConfirmed = arguments.Flag("--confirm");
        arguments.End();
        if (!isConfirmed)
            throw new EslException(ExitCode.Usage, "Das beendet den Server sofort, ohne zu speichern. Zum Bestätigen --confirm anhängen.");
        new ServerControl(Target).Kill();
        output.Line("Der Server wurde sofort beendet. Der letzte Spielstand kann fehlen.");
    }

    private void ExclusionCommand(string action)
    {
        Profile profile = SelectedProfile();
        Exclusions exclusions = new(Target, profile.Id);
        ItemCatalog catalog = ItemCatalog.Read(Target);
        switch (action)
        {
            case "list":
                arguments.End();
                break;
            case "add":
            {
                string text = arguments.Word("die Nummer oder der Name");
                bool all = arguments.Flag("--all-with-name");
                arguments.End();
                exclusions.Add(FindItems(catalog, text, all).Select(i => new Exclusion(i, catalog.Find(i)?.Title ?? "")).ToList());
                break;
            }
            case "remove":
            {
                string id = arguments.Word("die Nummer");
                arguments.End();
                exclusions.Remove(id);
                break;
            }
            case "reset":
                arguments.End();
                exclusions.Reset();
                break;
            default:
                throw Unknown("exclusions " + action);
        }
        ExclusionList list = exclusions.Read();
        output.Data["state"] = list.State.ToString().ToLowerInvariant();
        output.Data["items"] = Array(list.Items.Select(i => new JsonObject { ["id"] = i.Id, ["name"] = NameOf(i) }));
        if (list.State == ExclusionState.Paused)
            output.Line("Ausschlussliste beschädigt - Sammeln pausiert. „esl exclusions reset“ legt eine leere Liste an.");
        if (list.State == ExclusionState.FromBackup)
            output.Line("Die Liste war beschädigt oder fehlte. Es gilt die letzte gute Fassung.");
        output.Lines(list.Items.Select(i => $"{i.Id} {NameOf(i)}"));
        output.Line($"{list.Items.Count} Gegenstände ausgeschlossen (Profil „{profile.Name}“).");
        if (!catalog.IsAvailable)
            output.Line(ItemCatalog.MissingHint);

        string NameOf(Exclusion item) => catalog.Find(item.Id)?.Title ?? (item.Memo.Length > 0 ? item.Memo : ItemCatalog.UnknownName(item.Id));
    }

    private static List<string> FindItems(ItemCatalog catalog, string text, bool all)
    {
        if (ItemCatalog.NormaliseId(text) is string id)
            return new List<string> { id };
        List<CatalogItem> items = catalog.WithName(text);
        if (items.Count == 0)
            throw new EslException(ExitCode.Usage, catalog.IsAvailable ? $"Kein Gegenstand heißt „{text}“." : $"{ItemCatalog.MissingHint} Bis dahin geht es mit der Nummer, zum Beispiel 0xACB994B8.");
        if (items.Count > 1 && !all)
            throw new EslException(ExitCode.Usage, $"Mehrere Gegenstände heißen „{text}“: {string.Join(", ", items.Select(i => $"{i.Id} ({i.Category} {i.Key})"))}. Bitte die Nummer angeben oder --all-with-name anhängen.");
        return items.Select(i => i.Id).ToList();
    }

    private void Players(string action)
    {
        ServerPermissions permissions = new(Target, SelectedProfile().Id);
        switch (action)
        {
            case "list":
                arguments.End();
                ListPlayers(permissions);
                break;
            case "validate":
            {
                arguments.End();
                List<string> problems = permissions.Validate();
                output.Data["problems"] = Array(problems);
                output.Lines(problems);
                if (problems.Count > 0)
                    throw new EslException(ExitCode.Usage, "Die Datei ist ungültig.");
                output.Line("Die Freigaben sind gültig.");
                break;
            }
            case "enable":
            {
                string key = arguments.Word("der Schlüssel des Spielers");
                bool isConfirmed = arguments.Flag("--confirmed-by-player");
                string[]? categories = arguments.List("--categories");
                arguments.End();
                if (!isConfirmed)
                    throw new EslException(ExitCode.Usage, "Ein Spieler wird nur freigegeben, wenn er zugestimmt hat. Zum Bestätigen --confirmed-by-player anhängen.");
                permissions.Enable(key, isConfirmed, categories);
                string obstacle = permissions.WhyNothingIsCollected();
                output.Line($"Der Spieler ist freigegeben. {(obstacle.Length > 0 ? obstacle : ServerPermissions.AppliesWhen)}");
                // Without --categories the player has those of the server or his old ones.
                NoteWithoutEffect(permissions.Players().First(p => p.Key == ServerPermissions.RequireKey(key)).Categories);
                break;
            }
            case "disable":
            {
                string key = arguments.Word("der Schlüssel des Spielers");
                arguments.End();
                permissions.Disable(key);
                output.Line("Der Spieler ist ausgeschaltet.");
                break;
            }
            case "set":
            {
                string key = arguments.Word("der Schlüssel des Spielers");
                string[]? categories = arguments.List("--categories");
                Dictionary<string, double?> radii = (arguments.List("--radius") ?? System.Array.Empty<string>()).ToDictionary(r => r.Split('=')[0], RadiusOf);
                string? label = arguments.Option("--label");
                arguments.End();
                permissions.Set(key, categories, radii, label);
                output.Line("Gespeichert.");
                NoteWithoutEffect(categories);
                double limit = permissions.Limits().MaxRadius;
                if (radii.Values.Any(r => r > limit))
                    output.Line($"Es gilt die Grenze des Servers: {limit:0.0} m.");
                break;
            }
            case "exclude":
            {
                string key = arguments.Word("der Schlüssel des Spielers");
                string what = arguments.Word("add oder remove");
                string item = arguments.Word("die Nummer des Gegenstands");
                arguments.End();
                if (what is not ("add" or "remove"))
                    throw Unknown("players exclude " + what);
                permissions.Exclude(key, item, what == "add");
                output.Line("Gespeichert.");
                break;
            }
            case "limits":
            {
                bool? enabled = arguments.OnOff("--enabled");
                bool? observeOnly = arguments.OnOff("--observe-only");
                string[]? categories = arguments.List("--categories");
                double? radius = arguments.Number("--max-radius");
                arguments.End();
                if (enabled != null || observeOnly != null || categories != null || radius != null)
                    permissions.SetLimits(enabled, observeOnly, categories, radius);
                ListLimits(permissions.Limits());
                break;
            }
            default:
                throw Unknown("players " + action);
        }

        void NoteWithoutEffect(IEnumerable<string>? categories)
        {
            if (categories?.Contains(ServerPermissions.WithoutEffect) == true)
                output.Line($"{ServerPermissions.WithoutEffect} wertet der Server in dieser Version nicht aus.");
        }

        // "enemy_corpses=6" sets a value, "enemy_corpses=" removes it.
        static double? RadiusOf(string text)
        {
            string[] parts = text.Split('=');
            if (parts.Length != 2)
                throw new EslException(ExitCode.Usage, "--radius erwartet zum Beispiel enemy_corpses=6");
            return parts[1].Length == 0 ? null : Arguments.ParseNumber(parts[1]);
        }
    }

    private static string CategoryList(IEnumerable<string> categories) =>
        string.Join(", ", categories.Select(c => c == ServerPermissions.WithoutEffect ? c + " (ohne Wirkung)" : c));

    private void ListLimits(ServerLimits limits)
    {
        output.Data["limits"] = new JsonObject
        {
            ["enabled"] = limits.Enabled, ["observeOnly"] = limits.ObserveOnly, ["categories"] = Array(limits.Categories), ["maxRadius"] = limits.MaxRadius,
        };
        output.Line($"Server-Teil: {(limits.Enabled ? "an" : "aus")}{(limits.ObserveOnly ? ", nur beobachten" : "")}. Erlaubt: {CategoryList(limits.Categories)}, höchstens {limits.MaxRadius:0.0} m.");
    }

    private void ListPlayers(ServerPermissions permissions)
    {
        ListLimits(permissions.Limits());
        List<PlayerPermission> players = permissions.Players();
        List<SeenPlayer> seen = permissions.Seen();
        output.Data["players"] = Array(players.Select(p => new JsonObject
        {
            ["key"] = p.Key, ["label"] = p.Label, ["active"] = p.IsActive, ["categories"] = Array(p.Categories), ["exclude"] = Array(p.Exclude),
            ["radius"] = new JsonObject(p.Radii.Select(r => KeyValuePair.Create(r.Key, (JsonNode?)JsonValue.Create(r.Value)))),
        }));
        output.Data["seen"] = Array(seen.Select(s => new JsonObject { ["key"] = s.Key, ["slot"] = s.Slot, ["last"] = s.Last, ["online"] = s.Online, ["mayOpenInventories"] = s.MayOpenInventories }));
        output.Lines(players.Select(p => $"{p.Key} {p.Label}: {(p.IsActive ? "freigegeben für " + CategoryList(p.Categories) : "aus")}"
            + (p.Radii.Count > 0 ? $"; Radius {string.Join(", ", p.Radii.Select(r => $"{r.Key}={r.Value:0.##} m"))}" : "")
            + (p.Exclude.Count > 0 ? $"; ausgenommene Gegenstände: {p.Exclude.Count}" : "")));
        output.Lines(seen.Where(s => players.All(p => p.Key != s.Key)).Select(s => $"{s.Key} gesehen am {s.Last}, Platz {s.Slot}{(s.Online ? ", online" : "")}: nicht freigegeben"));
        output.Lines(seen.Where(s => !s.MayOpenInventories).Select(s => $"{s.Key}: Die Rechte seiner Gruppe reichen nicht für Gegner, Truhen und Pflanzen."));
    }

    private void QuarantineCommand(string action)
    {
        IReadOnlySet<(string Id, string Sha256)> locked = Quarantine.Read(Target);
        bool isSetLocked = Quarantine.HasLockedSet(Target);
        if (action == "release")
        {
            string id = arguments.Word("die ID der Mod");
            arguments.End();
            // A locked set has no name; any installed mod releases it.
            if (locked.All(q => q.Id != id) && !(isSetLocked && ModStore.Load(Target).Any(m => m.Id == id)))
                throw new EslException(ExitCode.Usage, $"„{id}“ ist nicht gesperrt.");
            ModeSwitch.ReleaseQuarantine(Target, id, ChangedBy);
            Done($"„{id}“ wird beim nächsten Start wieder geladen.");
            return;
        }
        if (action != "list")
            throw Unknown("quarantine " + action);
        arguments.End();
        output.Data["mods"] = Array(locked.Select(q => q.Id));
        output.Data["setLocked"] = isSetLocked;
        bool isInUse = isSetLocked && Profiles.Active(Target) is Profile active && Quarantine.IsSetLocked(Target, active.EnabledMods);
        output.Data["activeSetLocked"] = isInUse;
        output.Lines(locked.Select(q => $"{q.Id} ist nach einem Absturz gesperrt."));
        if (isSetLocked)
            output.Line($"{(isInUse ? "Die jetzige Auswahl von Mods ist gesperrt." : "Eine andere Auswahl von Mods ist gesperrt. Die jetzige ist nicht betroffen.")} „esl quarantine release <Mod>“ mit einer installierten Mod hebt das auf.");
        else if (locked.Count == 0)
            output.Line("Keine Mod ist gesperrt.");
    }

    private void Diag()
    {
        string zip = arguments.Word("der Name der Zieldatei");
        arguments.End();
        List<string> files = Diagnosis.Export(Target, zip, steamPath);
        output.Data["files"] = Array(files);
        output.Line($"Der Bericht enthält {files.Count} Dateien. Namen, Adressen, Kennungen und Passwörter wurden ersetzt.");
    }

    private void Done(string text)
    {
        output.Line(text);
        MarkRestart();
    }

    private void MarkRestart()
    {
        if (!Processes.IsRunning(Target.ExePath))
            return;
        output.Code = ExitCode.RestartNeeded;
        output.Line("Neustart erforderlich: Das Spiel oder der Server läuft gerade.");
    }
}
