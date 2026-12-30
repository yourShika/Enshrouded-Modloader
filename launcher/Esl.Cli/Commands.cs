using System.Text.Json.Nodes;
using Esl.Core;

namespace Esl.Cli;

/// <summary>The commands of "esl". Each one only reads its arguments, calls Esl.Core and words the result.</summary>
internal sealed partial class Commands
{
    private const string ChangedBy = "cli";
    private const string AskForeignEdit = "Es wurde nichts geändert. Zum Bestätigen den Befehl mit --allow-foreign-edit wiederholen.";

    private const string Help = """
        esl - ESL Loader

        Ziel:  --install <Ordner>  oder  --side client|server (sucht über Steam, Vorgabe: client)
               --json gibt das Ergebnis maschinenlesbar aus.

        detect                                Gefundene Installationen
        status                                Loader, Profil und Mods
        mods on|off                           Alle Mods ein- oder ausschalten
        profile list | use <id> | create <Name> [--mods a,b] [--settings-from <id>] | copy <id> <Name>
                | rename <id> <Name> | reset <id> [--mod <id>] | delete <id>
        mod list | enable <id> | disable <id> [--profile <id>]
        mod settings <id> | set <id> <Schlüssel> <Wert> [--profile <id>]
        install <zip> [--dry-run] [--older]   Paket prüfen und installieren; --older auch eine ältere Version
        uninstall <id>|loader [--dry-run]     Eigene Dateien entfernen
        rollback [<id>|loader]                Letzte Änderung zurücknehmen
        verify                                Installierte Dateien prüfen
        import <id>                           Einstellungen der alten Installation übernehmen
        export-legacy minimap_mod --allow-foreign-edit
        foreign list                          Andere Loader, ihre Mods und Einstellungen
        foreign on|off <Loader> | mod-on|mod-off <Loader> <Mod>
                | set <Loader> <Mod> <Schlüssel> <Wert> [--section <Abschnitt>] [--file <Datei>]
                | undo      (alle mit --allow-foreign-edit, sonst nur Vorschau)
                | undo --forget               Letzte Änderung vergessen, ohne sie zurückzunehmen
        start [--profile <id> | --no-mods]
        stop [--timeout <Sekunden>] | restart | kill --confirm      (nur Server)
        exclusions list | add <Nummer|Name> [--all-with-name] | remove <Nummer> | reset [--profile <id>]
                (nur Spiel)
        players list | validate
                | everyone on|off [--categories a,b] [--radius <Kategorie>=<Meter>,..]     Für alle Spieler
                | enable <Schlüssel> [--categories a,b] | disable <Schlüssel>      Für einen Spieler
                | set <Schlüssel> [--categories a,b] [--radius <Kategorie>=<Meter>,..] [--label <Text>]
                | reset <Schlüssel>             Für ihn gilt wieder die Einstellung für alle
                | exclude <Schlüssel>|everyone add|remove <Nummer>
                | limits [--enabled on|off] [--observe-only on|off] [--categories a,b] [--max-radius <Meter>]
        server info | config list | config set <Schlüssel> <Wert> | config create <Name>       (nur Server)
                | role list [--show-passwords] | role add admin|friend|guest|visitor|own
                | role set <Name> [--name <Neu>] [--password-stdin | --new-password] [--reserved <Zahl>]
                  [--kick-ban on|off] [--inventories on|off] [--world on|off] [--base on|off] [--altars on|off]
                | role move <Name> up|down | role remove <Name> | ban list | ban remove <Nummer>
                | backup list | backup create | backup restore <id> --confirm
        quarantine list | release <id>
        diag <zip>                            Bericht für die Fehlersuche, ohne persönliche Daten
        """;

    private readonly Arguments arguments;
    private readonly Output output;
    private readonly string? steamPath;
    private readonly Lazy<Installation> target;
    private readonly bool isByFolder;

    public Commands(Arguments arguments, Output output)
    {
        this.arguments = arguments;
        this.output = output;
        steamPath = arguments.Option("--steam-path") ?? Steam.InstalledPath;
        string? folder = arguments.Option("--install");
        isByFolder = folder != null;
        string side = arguments.Option("--side") ?? (arguments.IsNext("server") ? "server" : "client");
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
        foreach ((string key, string text) in new[] { ("recovered", found.Recovered), ("pending", found.Pending), ("oldProfiles", WithoutTemplates(install)) })
        {
            if (text.Length == 0)
                continue;
            output.Data[key] = text;
            output.Line(text);
        }
        return install;
    }

    // The ready-made profiles of old versions. If that is not possible right now, the next command tries it again.
    private static string WithoutTemplates(Installation install)
    {
        try
        {
            return Profiles.RemoveTemplates(install, ChangedBy);
        }
        catch (Exception e) when (e is EslException or IOException or UnauthorizedAccessException)
        {
            return "";
        }
    }

    private Installation Target => target.Value;

    /// <summary>The options that lead to the same server again, named the way the user did it.</summary>
    private string ServerOptions => isByFolder ? $"--install \"{Target.Root}\"" : "--side server";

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
            case "profile": ProfileCommand(arguments.Word("list, use, create, copy, rename, reset oder delete")); break;
            case "mods": SwitchAll(arguments.Word("on oder off")); break;
            case "mod": Mod(arguments.Word("list, enable, disable, settings oder set")); break;
            case "install": Install(); break;
            case "uninstall": Uninstall(); break;
            case "rollback": Rollback(); break;
            case "verify": Verify(); break;
            case "import": Import(); break;
            case "export-legacy": ExportLegacy(); break;
            case "foreign": Foreign(arguments.Word("list, on, off, mod-on, mod-off, set oder undo")); break;
            case "start": Start(); break;
            case "stop": Stop(); break;
            case "restart": Restart(); break;
            case "kill": Kill(); break;
            case "exclusions": ExclusionCommand(arguments.Word("list, add, remove oder reset")); break;
            case "players": Players(arguments.Word("list, validate, enable, disable, set, exclude oder limits")); break;
            case "server": Server(arguments.Word("info, config, role, ban oder backup")); break;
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
        output.Data["changed"] = status.IsChanged;
        if (phase != null)
            output.Data["server"] = phase.ToString()!.ToLowerInvariant();
        output.Data["mods"] = Array(status.Mods.Select(m => new JsonObject
        {
            ["id"] = m.Id, ["version"] = m.Version, ["kind"] = m.Kind.ToString(), ["status"] = m.Text, ["detail"] = m.Detail, ["remedy"] = m.Remedy, ["untested"] = m.IsUntested,
        }));

        output.Line($"{Target.Side.Title()}, Build {Target.BuildText}");
        output.Line(proxy switch
        {
            _ when isIncomplete => "ESL Loader: unvollständig, esl/loader/esl_core.dll fehlt. Bitte den ESL Loader neu einrichten.",
            ProxyState.Ours when mode.On => "ESL Loader: eingerichtet",
            ProxyState.Ours or ProxyState.Off => "ESL Loader: eingerichtet, Mods insgesamt ausgeschaltet („esl mods on“ schaltet sie ein)",
            ProxyState.Foreign => "ESL Loader: „dinput8.dll“ gehört einem anderen Programm",
            _ => "ESL Loader: noch nicht eingerichtet",
        });
        if (ledgerProblem.Length > 0)
            output.Line(ledgerProblem);
        if (status.Profile.Length > 0)
            output.Line($"Profil: {status.Profile}");
        if (status.FallbackReason.Length > 0)
            output.Line($"Hinweis vom Loader: {status.FallbackReason}");
        if (status.IsChanged)
            output.Line("Nach dem Start geändert. Die Änderung gilt ab dem nächsten Start.");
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
        output.Lines(ForeignScanner.Scan(Target).StillActive().Select(f => $"Außerdem im {Target.Side.FolderTitle()}: {f}"));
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
                // Without options like the button in the window: the same mods and settings as in the active profile.
                string[]? mods = arguments.List("--mods");
                string? from = arguments.Option("--settings-from");
                Profile? active = Profiles.Active(Target);
                mods ??= active?.EnabledMods.Except(active.MissingMods(ModStore.Load(Target))).ToArray() ?? System.Array.Empty<string>();
                Created(name => Profiles.Create(Target, name, mods, from ?? active?.Id));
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
                string? mod = arguments.Option("--mod");
                arguments.End();
                string backup = Profiles.Reset(Target, id, mod);
                output.Data["backup"] = backup;
                Done($"Die Einstellungen {(mod == null ? "aller Mods" : $"von „{mod}“")} stehen wieder auf der Vorgabe. Die alten liegen in der Sicherung {backup}.");
                break;
            }
            case "delete":
            {
                string id = arguments.Word("die ID des Profils");
                arguments.End();
                Profile gone = Profiles.Require(Target, id);
                string? before = Profiles.Active(Target)?.Id;
                string backup = Profiles.Delete(Target, id, ChangedBy);
                output.Data["backup"] = backup;
                Profile active = Profiles.Select(Target, null);
                output.Data["active"] = active.Id;
                output.Line($"Das Profil „{gone.Name}“ ist gelöscht und liegt in der Sicherung {backup}.{(before == id ? $" Jetzt gilt „{active.Name}“." : "")}");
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

    private void SwitchAll(string action)
    {
        arguments.End();
        switch (action)
        {
            case "on":
            {
                Profile profile = Profiles.Select(Target, null);
                ModeSwitch.UseProfile(Target, profile.Id, ChangedBy);
                Done($"Mods sind eingeschaltet, Profil „{profile.Name}“. Das gilt ab dem nächsten Start.");
                break;
            }
            case "off":
                if (!Directory.Exists(Target.EslDirectory))
                    throw new EslException(ExitCode.InstallNotFound, "Der ESL Loader ist hier noch nicht eingerichtet.");
                ModeSwitch.SwitchOff(Target, ChangedBy);
                Done("Alle Mods des ESL Loaders sind ab dem nächsten Start ausgeschaltet. Die Schalter der einzelnen Mods bleiben, wie sie sind.");
                break;
            default:
                throw Unknown("mods " + action);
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
                Done($"„{id}“ ist im Profil „{profile.Name}“ {(action == "enable" ? "eingeschaltet" : "ausgeschaltet")}."
                    + (action == "enable" && !ModeSwitch.Read(Target).On ? " Mods sind aber insgesamt ausgeschaltet. „esl mods on“ schaltet sie ein." : ""));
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
                if (id == ServerPermissions.ModId && fields.Any(f => f.Key == "observe_only" && f.ValueText == "true"))
                    output.Line(new ServerPermissions(Target, profile.Id).ObserveOnlyNote(ServerOptions));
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
        bool dryRun = arguments.Flag("--dry-run"), allowOlder = arguments.Flag("--older");
        arguments.End();
        if (!dryRun && !allowOlder && Installer.PreviewInstall(Target, zip) is { IsOlder: true } older)
            throw new EslException(ExitCode.Usage, $"Installiert ist die neuere Version {older.OldVersion}, das Paket ist {older.NewVersion}. Es wurde nichts geändert. Zum Bestätigen den Befehl mit --older wiederholen.");
        Report(dryRun ? Installer.PreviewInstall(Target, zip) : Installer.Install(Target, zip, changedBy: ChangedBy, allowOlder: allowOlder), dryRun);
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
        const string backup = ". Vorher wird eine Sicherung angelegt.";
        bool isAllowed = arguments.Flag("--allow-foreign-edit");
        switch (action)
        {
            case "list":
                arguments.End();
                ListForeign();
                break;
            // The guides of 0.9.0 name it "shroudtopia-off".
            case "on" or "off" or "shroudtopia-off":
            {
                OtherLoader loader = OtherLoaderOf(action == "shroudtopia-off" ? OtherLoaders.Shroudtopia : arguments.Word("die ID des Loaders"));
                arguments.End();
                if (action == "on" && !loader.IsOn && loader.Warning.Length > 0)
                    output.Line(loader.Warning);
                Edit(loader.IsOn == (action == "on"), $"„{loader.Name}“ {(action == "on" ? "einschalten" : "ausschalten")}{backup}", () => OtherLoaders.SwitchLoader(Target, loader.Id, action == "on"));
                break;
            }
            case "mod-on" or "mod-off":
            {
                (OtherLoader loader, OtherMod? found) = OtherModOf();
                OtherMod mod = found!;
                arguments.End();
                bool on = action == "mod-on";
                Edit(mod.IsOn == on, $"„{mod.Name}“ ({loader.Name}) {(on ? "einschalten" : "ausschalten")}{backup}", () => OtherLoaders.SwitchMod(Target, loader.Id, mod.Id, on));
                break;
            }
            case "set":
            {
                // The loader itself has settings, too: „esl foreign set shroudtopia - bootDelay 5“.
                (OtherLoader loader, OtherMod? mod) = OtherModOf(allowNone: true);
                string name = mod?.Name ?? loader.Name;
                string key = arguments.Word("der Schlüssel"), value = arguments.Word("der Wert");
                string? section = arguments.Option("--section"), file = arguments.Option("--file");
                arguments.End();
                List<OtherSetting> found = (mod?.Settings ?? loader.Settings).Where(s => s.Key == key && (section == null || s.Section == section) && (file == null || s.File == file)).ToList();
                if (found.Count == 0)
                    throw new EslException(ExitCode.Usage, $"Die Einstellung „{key}“ gibt es bei „{name}“ nicht.");
                if (found.Count > 1)
                    throw new EslException(ExitCode.Usage, $"„{key}“ gibt es mehrmals. Bitte mit --section oder --file angeben, welche gemeint ist: {string.Join(", ", found.Select(s => $"{s.File} [{s.Section}]"))}.");
                string written = OtherLoaders.ToWritten(found[0], value);
                Edit(found[0].Written == written, $"{found[0].File}: „{key}“ von „{found[0].Written}“ auf „{written}“ ändern{backup}", () => OtherLoaders.Set(Target, loader.Id, mod?.Id ?? "", found[0], value));
                break;
            }
            case "undo":
                Undo(arguments.Flag("--forget"));
                break;
            default:
                throw Unknown("foreign " + action);
        }

        void Edit(bool isDone, string what, Action change)
        {
            if (isDone)
            {
                output.Line("Das ist schon so. Es wurde nichts geändert.");
                return;
            }
            output.Line(what);
            if (!isAllowed)
                throw new EslException(ExitCode.Usage, AskForeignEdit);
            change();
            output.Line("Erledigt. „esl foreign undo --allow-foreign-edit“ nimmt es zurück.");
        }

        void Undo(bool forgets)
        {
            arguments.End();
            string change = OtherLoaders.LastChange(Target) ?? throw new EslException(ExitCode.Usage, "Es gibt keine Änderung an fremden Dateien, die zurückgenommen werden kann.");
            if (forgets)
            {
                // Only our own note goes.
                OtherLoaders.Forget(Target);
                output.Line($"Vergessen: {change}. Die Dateien bleiben, wie sie sind.");
                return;
            }
            List<string> restored;
            try
            {
                restored = isAllowed ? OtherLoaders.Undo(Target) : ForeignEdits.PlanUndo(Target);
            }
            catch (EslException e) when (e.Code == ExitCode.ForeignFileInTheWay)
            {
                throw new EslException(e.Code, $"{e.Message} Soll alles bleiben, wie es ist: „esl foreign undo --forget“.", e);
            }
            output.Data[isAllowed ? "restored" : "files"] = Array(restored);
            output.Line($"{(isAllowed ? "Zurückgenommen" : "Wird zurückgenommen")}: {change} ({(restored.Count > 0 ? string.Join(", ", restored) : "die Dateien sind schon wie vorher")})");
            if (!isAllowed)
                throw new EslException(ExitCode.Usage, AskForeignEdit);
        }
    }

    private OtherLoader OtherLoaderOf(string id) => OtherLoaders.Read(Target).FirstOrDefault(l => l.Id == id)
        ?? throw new EslException(ExitCode.Usage, $"Den Loader „{id}“ gibt es in diesem Ordner nicht. „esl foreign list“ zeigt alle.");

    /// <summary>allowNone: "-" in place of a mod means the loader itself.</summary>
    private (OtherLoader Loader, OtherMod? Mod) OtherModOf(bool allowNone = false)
    {
        OtherLoader loader = OtherLoaderOf(arguments.Word("die ID des Loaders"));
        string id = arguments.Word("die ID der Mod");
        if (allowNone && id == "-")
            return (loader, null);
        return (loader, loader.Mods.FirstOrDefault(m => m.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
            ?? throw new EslException(ExitCode.Usage, $"Die Mod „{id}“ gibt es bei „{loader.Name}“ nicht."));
    }

    private void ListForeign()
    {
        ForeignReport report = ForeignScanner.Scan(Target);
        IReadOnlyList<OtherLoader> loaders = OtherLoaders.Read(Target);
        output.Data["hits"] = Array(report.Hits.Select(h => new JsonObject { ["id"] = h.Id, ["name"] = h.Name, ["file"] = h.File, ["active"] = h.Active }));
        output.Data["shroudtopiaMods"] = Array(report.ShroudtopiaMods.Order());
        output.Data["unknown"] = Array(report.UnknownProxies);
        output.Data["canUndo"] = OtherLoaders.CanUndo(Target);
        output.Data["loaders"] = Array(loaders.Select(l => new JsonObject
        {
            ["id"] = l.Id, ["name"] = l.Name, ["on"] = l.IsOn, ["canSwitch"] = l.CanSwitch, ["about"] = l.About, ["note"] = l.Note, ["warning"] = l.Warning, ["settings"] = SettingsOf(l.Settings),
            ["mods"] = Array(l.Mods.Select(m => new JsonObject
            {
                ["id"] = m.Id, ["name"] = m.Name, ["version"] = m.Version, ["description"] = m.Description, ["on"] = m.IsOn, ["canSwitch"] = m.CanSwitch, ["note"] = m.Note,
                ["settings"] = SettingsOf(m.Settings),
            })),
        }));
        foreach (OtherLoader loader in loaders)
        {
            output.Line($"{loader.Name} ({loader.Id}): {(loader.IsOn ? "an" : "aus")}{(loader.CanSwitch ? "" : ", nicht umschaltbar")}. {string.Join(" ", new[] { loader.About, loader.Note, loader.Warning }.Where(t => t.Length > 0))}".TrimEnd());
            output.Lines(LinesOf(loader.Settings));
            foreach (OtherMod mod in loader.Mods)
            {
                output.Line($"  {mod.Name} {mod.Version} ({mod.Id}): {(mod.IsOn ? "an" : "aus")}{(mod.CanSwitch ? "" : ", nicht umschaltbar")}{(mod.Note.Length == 0 ? "" : ". " + mod.Note)}");
                output.Lines(LinesOf(mod.Settings));
            }
        }
        if (loaders.Count == 0)
            output.Line("Keine anderen Loader oder bekannten Mods gefunden.");

        static JsonArray SettingsOf(IReadOnlyList<OtherSetting> settings) => Array(settings.Select(s => new JsonObject
        {
            ["file"] = s.File, ["section"] = s.Section, ["key"] = s.Key, ["kind"] = s.Kind, ["value"] = s.Value, ["help"] = s.Help,
        }));

        static IEnumerable<string> LinesOf(IReadOnlyList<OtherSetting> settings) =>
            settings.Select(s => $"    {(s.Section.Length == 0 ? "" : $"[{s.Section}] ")}{s.Key} = {s.Written}");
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
        output.Lines(GameStart.BeforeServerStart(Target));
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
                output.Line("Die Datei ist gültig.");
                break;
            }
            case "everyone":
            {
                bool isOn = arguments.Word("on oder off") switch
                {
                    "on" or "an" => true,
                    "off" or "aus" => false,
                    string word => throw Unknown("players everyone " + word),
                };
                string[]? categories = arguments.List("--categories");
                Dictionary<string, double?> radii = Radii();
                arguments.End();
                if (isOn)
                    permissions.Enable(ServerPermissions.Everyone, categories);
                else
                    permissions.Disable(ServerPermissions.Everyone);
                if (radii.Count > 0 || (!isOn && categories != null))
                    permissions.Set(ServerPermissions.Everyone, categories, radii, null);
                string obstacle = isOn ? permissions.WhyNothingIsCollected(ServerOptions) : "";
                output.Line($"Das Einsammeln für alle Spieler ist {(isOn ? "eingeschaltet" : "ausgeschaltet")}. {(obstacle.Length > 0 ? obstacle : ServerPermissions.AppliesWhen)}");
                if (!isOn && permissions.CollectsForSomebody())
                    output.Line("Für Spieler mit eigenen Einstellungen sammelt der Server weiter.");
                NoteWithoutEffect(categories);
                NoteLimit(radii);
                break;
            }
            case "reset":
            {
                string key = arguments.Word("der Schlüssel des Spielers");
                arguments.End();
                permissions.Remove(key);
                output.Line($"Für den Spieler gilt wieder die Einstellung für alle: {(permissions.ForEveryone().IsActive ? "eingeschaltet" : "aus")}. {ServerPermissions.AppliesWhen}");
                break;
            }
            case "enable":
            {
                string key = ServerPermissions.RequireKey(arguments.Word("der Schlüssel des Spielers"));
                // Was needed before 0.12.0. Scripts may still have it.
                arguments.Flag("--confirmed-by-player");
                string[]? categories = arguments.List("--categories");
                arguments.End();
                permissions.Enable(key, categories);
                string obstacle = permissions.WhyNothingIsCollected(ServerOptions);
                output.Line($"Der Spieler ist eingeschaltet. {(obstacle.Length > 0 ? obstacle : ServerPermissions.AppliesWhen)}");
                // Without --categories the player has those of the server or his old ones.
                NoteWithoutEffect(permissions.Players().First(p => p.Key == key).Categories);
                break;
            }
            case "disable":
            {
                string key = ServerPermissions.RequireKey(arguments.Word("der Schlüssel des Spielers"));
                arguments.End();
                permissions.Disable(key);
                output.Line($"Der Spieler ist ausgeschaltet. {ServerPermissions.AppliesWhen}");
                break;
            }
            case "set":
            {
                string key = arguments.Word("der Schlüssel des Spielers");
                string[]? categories = arguments.List("--categories");
                Dictionary<string, double?> radii = Radii();
                string? label = arguments.Option("--label");
                arguments.End();
                permissions.Set(key, categories, radii, label);
                output.Line("Gespeichert.");
                NoteWithoutEffect(categories);
                NoteLimit(radii);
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
                ListLimits(permissions);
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

        void NoteLimit(Dictionary<string, double?> radii)
        {
            double limit = permissions.Limits().MaxRadius;
            if (radii.Values.Any(r => r > limit))
                output.Line($"Es gilt die Grenze des Servers: {limit:0.0} m.");
        }

        Dictionary<string, double?> Radii() =>
            (arguments.List("--radius") ?? System.Array.Empty<string>()).ToDictionary(r => r.Split('=')[0], RadiusOf);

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

    private void ListLimits(ServerPermissions permissions)
    {
        ServerLimits limits = permissions.Limits();
        output.Data["limits"] = new JsonObject
        {
            ["enabled"] = limits.Enabled, ["observeOnly"] = limits.ObserveOnly, ["categories"] = Array(limits.Categories), ["maxRadius"] = limits.MaxRadius,
        };
        output.Line($"Server-Teil: {(limits.Enabled ? "an" : "aus")}. Erlaubt: {CategoryList(limits.Categories)}, höchstens {limits.MaxRadius:0.0} m.");
        if (limits.ObserveOnly)
            output.Line(permissions.ObserveOnlyNote(ServerOptions));
    }

    private void ListPlayers(ServerPermissions permissions)
    {
        ListLimits(permissions);
        List<PlayerPermission> players = permissions.Players();
        List<SeenPlayer> seen = permissions.Seen();
        IReadOnlyDictionary<string, string> names = permissions.Names();
        output.Data["players"] = Array(players.Select(ToJson));
        output.Data["seen"] = Array(seen.Select(s => new JsonObject { ["key"] = s.Key, ["slot"] = s.Slot, ["last"] = s.Last, ["online"] = s.Online, ["mayOpenInventories"] = s.MayOpenInventories }));
        if (permissions.KnowsEveryone)
        {
            PlayerPermission everyone = permissions.ForEveryone();
            output.Data["everyone"] = ToJson(everyone);
            output.Line($"Alle Spieler: {Describe(everyone)}");
        }
        output.Lines(players.Select(p => $"{$"{p.Key} {p.Label}".TrimEnd()}: {Describe(p)}"));
        output.Lines(seen.Where(s => players.All(p => p.Key != s.Key)).Select(s => $"{$"{s.Key} {names.GetValueOrDefault(s.Key)}".TrimEnd()} gesehen am {s.Last}, Platz {s.Slot}{(s.Online ? ", online" : "")}: "
            + (permissions.KnowsEveryone ? "es gilt die Einstellung für alle" : "nicht eingeschaltet")));
        output.Lines(seen.Where(s => !s.MayOpenInventories).Select(s => $"{s.Key}: Die Rechte seiner Gruppe reichen nicht für Gegner, Truhen und Pflanzen."));
    }

    private static JsonObject ToJson(PlayerPermission player) => new()
    {
        ["key"] = player.Key, ["label"] = player.Label, ["active"] = player.IsActive, ["listedTwice"] = player.IsListedTwice, ["categories"] = Array(player.Categories), ["exclude"] = Array(player.Exclude),
        ["radius"] = new JsonObject(player.Radii.Select(r => KeyValuePair.Create(r.Key, (JsonNode?)JsonValue.Create(r.Value)))),
    };

    private static string Describe(PlayerPermission player) => player.IsListedTwice
        ? $"aus. Er {ServerPermissions.TwiceReason} „esl players reset {player.Key}“ entfernt alle seine Einträge, dann gilt die Einstellung für alle."
        : (!player.IsActive ? "aus" : player.Categories.Count == 0 ? "eingeschaltet, aber es ist nichts ausgewählt" : "eingeschaltet für " + CategoryList(player.Categories))
        + (player.Radii.Count > 0 ? $"; Radius {string.Join(", ", player.Radii.Select(r => $"{r.Key}={r.Value:0.##} m"))}" : "")
        + (player.Exclude.Count > 0 ? $"; ausgenommene Gegenstände: {player.Exclude.Count}" : "");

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
