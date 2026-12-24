using System.Diagnostics;
using System.Globalization;

namespace Esl.Core;

/// <summary>One line of the preview. Action: neu, ersetzt, entfernt, unverändert or bleibt.</summary>
public sealed record PlannedChange(string Path, string Action)
{
    /// <summary>What a screen reader reads out for the row.</summary>
    public override string ToString() => $"{Path}: {Action}";
}

/// <summary>What an operation will do (preview) or has done.</summary>
public sealed class OperationReport
{
    public required string Operation { get; init; }
    public required string Mod { get; init; }
    public string Name { get; init; } = "";
    public string OldVersion { get; init; } = "";
    public string NewVersion { get; set; } = "";
    public List<PlannedChange> Changes { get; } = new();
    public List<string> Warnings { get; } = new();
    public List<string> Notes { get; } = new();
    public List<ImportResult> Imports { get; } = new();
    /// <summary>Only in the preview of a package: hash of the zip that was looked at.</summary>
    public string PackageSha256 { get; set; } = "";
    /// <summary>Folder name of the backup; empty in a preview.</summary>
    public string Backup { get; set; } = "";
}

/// <summary>
/// Installs, updates and removes packages (contracts 4.5, 5 and 14). Only files with a recorded, unchanged
/// hash are replaced or removed. Everything else in a package folder stays where it is.
/// </summary>
public static class Installer
{
    private const string LoaderFolder = "esl/loader";

    /// <summary>Checks the package and shows what would happen. Changes nothing.</summary>
    public static OperationReport PreviewInstall(Installation install, string zip)
    {
        using Package package = Package.Open(zip);
        OperationReport report = package.IsLoader ? PlanLoader(install, package).Report : PlanMod(install, package.Manifest!, package).Report;
        report.PackageSha256 = package.Sha256;
        return report;
    }

    /// <summary>previewed: PackageSha256 of the preview that the user saw. Another content is refused.</summary>
    public static OperationReport Install(Installation install, string zip, string? previewed = null)
    {
        using Operation operation = Operation.Begin(install);
        using Package package = Package.Open(zip);
        if (previewed != null && previewed != package.Sha256)
            throw new PackageChangedException(zip);
        Plan plan = package.IsLoader ? PlanLoader(install, package) : PlanMod(install, package.Manifest!, package);
        OperationReport report = Execute(operation, plan, staging =>
        {
            package.Extract(Path.Combine(staging, "new"));
            if (package.IsLoader)
                plan.Report.NewVersion = plan.Version = LoaderVersionOf(Path.Combine(staging, "new", Installation.ProxyName));
        });
        Profiles.EnsureTemplates(install);
        return report;
    }

    public static OperationReport PreviewUninstall(Installation install, string mod) => PlanUninstall(install, mod).Report;

    /// <summary>Removes the own, unchanged files of a mod or of the loader. Settings and user data stay.</summary>
    public static OperationReport Uninstall(Installation install, string mod)
    {
        using Operation operation = Operation.Begin(install);
        return Execute(operation, PlanUninstall(install, mod), _ => { });
    }

    /// <summary>Goes back to the state before the last operation, of one mod or of the last one at all.</summary>
    public static OperationReport Rollback(Installation install, string? mod)
    {
        using Operation operation = Operation.Begin(install);
        BackupInfo backup = Backups.List(install).FirstOrDefault(b => mod == null || b.Mod == mod)
            ?? throw new EslException(ExitCode.Usage, mod == null ? "Es gibt keine Sicherung." : $"Für „{mod}“ gibt es keine Sicherung.");
        return Execute(operation, PlanRollback(install, backup), _ => { });
    }

    /// <summary>Repeats the imports of an installed mod. Existing data stays.</summary>
    public static List<ImportResult> Import(Installation install, string mod)
    {
        using Operation operation = Operation.Begin(install);
        Manifest manifest = ModStore.Require(install, mod);
        Ledger ledger = Ledger.Read(install);
        ledger.MakeWritable();
        string staging = NewStaging(install);
        Importer importer = Importer.Prepare(install, manifest, manifest, staging, again: true);
        importer.Apply();
        if (importer.Record(ledger))
            ledger.Save();
        if (Directory.Exists(install.StagingDirectory))
            Files.Delete(install.StagingDirectory);
        return importer.Results.ToList();
    }

    /// <summary>Paths that an exchange may touch. Also the check for a journal that was found.</summary>
    internal static bool IsOwnTarget(string path) =>
        path is LoaderFolder or Installation.ProxyName or Installation.ProxyOffName
        || (path.StartsWith("esl/mods/", StringComparison.Ordinal) && SafeNames.IsId(path["esl/mods/".Length..]));

    /// <summary>One target: which files come from the package and which present files are kept.</summary>
    private sealed record Part(string Target, string? PackagePath, List<string> Kept);

    private sealed class Plan
    {
        public required OperationReport Report { get; init; }
        public string Version { get; set; } = "";
        public List<Part> Parts { get; } = new();
        /// <summary>New ledger entries of the owner; empty if it is removed.</summary>
        public List<(string Path, string Sha256)> LedgerFiles { get; } = new();
        /// <summary>For a rollback: the saved state to put back, target to full path.</summary>
        public Dictionary<string, string> Restore { get; } = new();
        public Manifest? Manifest { get; init; }
        public Manifest? Previous { get; init; }
    }

    private static Plan PlanMod(Installation install, Manifest manifest, Package package)
    {
        if (!manifest.Sides.Contains(install.Side))
            throw new EslException(ExitCode.DependencyOrConflict, $"„{manifest.Name}“ gehört nicht auf den {install.Side.Title()}."
                + (install.Side == Side.Server && manifest.Id == "loot_mod" ? " Für den Server gibt es die Zip mit „Loot-Magnet-Server“ im Namen." : ""));
        if (manifest.BlocksUntestedBuilds && !manifest.TestedBuilds.Contains(install.Build))
            throw new EslException(ExitCode.DependencyOrConflict, $"„{manifest.Name}“ ist für diese Spielversion ({install.BuildText}) nicht freigegeben.");
        Manifest? previous = ModStore.Find(install, manifest.Id);
        Plan plan = new()
        {
            Report = NewReport(install, "install", manifest.Id, manifest.Name, manifest.Version.ToString()),
            Version = manifest.Version.ToString(),
            Manifest = manifest,
            Previous = previous,
        };
        Dictionary<string, string> content = new(package.Content, StringComparer.OrdinalIgnoreCase)
        {
            [Manifest.FileName] = Files.Sha256(Documents.ToBytes(manifest.Root)),
        };
        AddFolder(install, plan, $"esl/mods/{manifest.Id}", "new", content, f => IsUserFile(f, manifest) || (previous != null && IsUserFile(f, previous)));
        plan.LedgerFiles.AddRange(content.Where(f => !manifest.IsUserFile(f.Key)).Select(f => ($"esl/mods/{manifest.Id}/{f.Key}", f.Value)));
        plan.Report.Notes.AddRange(package.Notes);
        NoteIfInstalled(plan.Report);
        if (manifest.CounterpartRequired)
            plan.Report.Warnings.Add($"Diese Mod wird auch auf der Gegenseite gebraucht. {manifest.CounterpartNote}");
        AddWarnings(install, manifest, plan.Report.Warnings);
        return plan;

        // A file that the package itself brings with a hash is never a user file.
        bool IsUserFile(string file, Manifest owner) => owner.IsUserFile(file) && !manifest.ModFiles.ContainsKey(file);
    }

    private static void AddWarnings(Installation install, Manifest manifest, List<string> warnings)
    {
        if (!manifest.TestedBuilds.Contains(install.Build))
            warnings.Add($"Mit dieser Spielversion ({install.BuildText}) nicht geprüft.");
        string? loader = Ledger.Read(install).VersionOf(Installation.LoaderOwner);
        if (loader == null)
            warnings.Add("Der Modloader selbst ist hier noch nicht installiert.");
        List<ModCandidate> candidates = ModStore.Load(install).Where(c => c.Folder != manifest.Id).ToList();
        candidates.Add(new ModCandidate(manifest.Id, manifest, "", "", manifest.ModFiles[manifest.EntryFile]));
        HashSet<string> enabled = Profiles.Active(install)?.EnabledMods.ToHashSet() ?? new HashSet<string>();
        enabled.Add(manifest.Id);
        ModDecision decision = Profiles.Preview(install, enabled, candidates).Decisions[manifest.Id];
        if (decision.State != ModState.Load)
            warnings.Add($"So würde die Mod nicht starten: {decision.Reason}");
    }

    private static Plan PlanLoader(Installation install, Package package)
    {
        ProxyState state = Proxy.StateOf(install);
        if (state == ProxyState.Foreign)
            throw new EslException(ExitCode.ForeignFileInTheWay, "Im Spielordner liegt schon eine „dinput8.dll“ von einem anderen Programm. Sie wird nicht überschrieben. Wenn du sie weiter brauchst, benenne sie um und trage den neuen Namen in „dinput8-chain.ini“ unter „[Chain]“ ein.");
        Plan plan = new() { Report = NewReport(install, "install", Installation.LoaderOwner, Proxy.ProductName, "") };
        Dictionary<string, string> folder = package.Content.Where(f => f.Key.StartsWith(LoaderFolder + "/", StringComparison.OrdinalIgnoreCase))
            .ToDictionary(f => f.Key[(LoaderFolder.Length + 1)..], f => f.Value, StringComparer.OrdinalIgnoreCase);
        AddFolder(install, plan, LoaderFolder, "new/" + LoaderFolder, folder, _ => false);
        // Switched off stays switched off.
        string target = state == ProxyState.Off ? Installation.ProxyOffName : Installation.ProxyName;
        plan.Parts.Add(new Part(target, "new/" + Installation.ProxyName, new List<string>()));
        string proxyHash = package.Content[Installation.ProxyName];
        plan.Report.Changes.Add(new PlannedChange(target, state == ProxyState.Missing ? "neu"
            : Files.Sha256(Path.Combine(install.Root, target)) == proxyHash ? "unverändert" : "ersetzt"));
        plan.LedgerFiles.AddRange(folder.Select(f => ($"{LoaderFolder}/{f.Key}", f.Value)));
        plan.LedgerFiles.Add((Installation.ProxyName, proxyHash));
        plan.Report.Notes.AddRange(package.Notes);
        NoteIfInstalled(plan.Report);
        return plan;
    }

    private static void NoteIfInstalled(OperationReport report)
    {
        if (report.Changes.All(c => c.Action is "unverändert" or "bleibt"))
            report.Notes.Add("Diese Version ist schon installiert. Alle Dateien stimmen.");
    }

    private static Plan PlanUninstall(Installation install, string mod)
    {
        Ledger ledger = Ledger.Read(install);
        if (!ledger.Entries(mod).Any())
            throw new EslException(ExitCode.Usage, $"„{mod}“ wurde nicht mit diesem Programm installiert.");
        Manifest? manifest = mod == Installation.LoaderOwner ? null : ModStore.Find(install, mod);
        Plan plan = new() { Report = NewReport(install, "uninstall", mod, manifest?.Name ?? (mod == Installation.LoaderOwner ? Proxy.ProductName : mod), "") };
        if (mod == Installation.LoaderOwner)
        {
            AddFolder(install, plan, LoaderFolder, null, new Dictionary<string, string>(), _ => false);
            foreach (string proxy in new[] { Installation.ProxyName, Installation.ProxyOffName }.Where(p => File.Exists(Path.Combine(install.Root, p))))
            {
                bool isOwn = Files.Sha256(Path.Combine(install.Root, proxy)) == ledger.HashOf(Installation.ProxyName);
                plan.Report.Changes.Add(new PlannedChange(proxy, isOwn ? "entfernt" : "bleibt"));
                if (isOwn)
                    plan.Parts.Add(new Part(proxy, null, new List<string>()));
            }
            if (plan.Parts.Any(p => p.Target == Installation.ProxyName))
                WarnAboutChain(install, plan);
        }
        else
        {
            AddFolder(install, plan, $"esl/mods/{mod}", null, new Dictionary<string, string>(), f => manifest?.IsUserFile(f) == true);
            foreach (Manifest other in ModStore.Load(install).Select(c => c.Manifest).OfType<Manifest>().Where(m => m.Requires.Any(r => r.Id == mod)))
                plan.Report.Warnings.Add($"„{other.Name}“ braucht diese Mod und startet danach nicht mehr.");
        }
        plan.Report.Notes.Add("Einstellungen und Nutzerdaten bleiben erhalten.");
        return plan;
    }

    private static Plan PlanRollback(Installation install, BackupInfo backup)
    {
        if (backup.Targets.Count == 0 || backup.Targets.Any(t => !IsOwnTarget(t.Path)))
            throw new EslException(ExitCode.InternalError, $"Die Sicherung „{backup.Name}“ ist nicht lesbar.");
        List<(string Path, string Sha256)> files = backup.Files.OfType<System.Text.Json.Nodes.JsonObject>().Select(f => (f.Text("path"), f.Text("sha256"))).ToList();
        string version = backup.Files.OfType<System.Text.Json.Nodes.JsonObject>().FirstOrDefault()?.Text("version") ?? "";
        Plan plan = new() { Report = NewReport(install, "rollback", backup.Mod, backup.Mod, version), Version = version };
        plan.LedgerFiles.AddRange(files);
        foreach ((string target, bool had) in backup.Targets)
        {
            string saved = backup.PathOf(install, target);
            if (had && !Files.Exists(saved))
                throw new EslException(ExitCode.InternalError, $"Die Sicherung „{backup.Name}“ ist unvollständig.");
            if (had)
                plan.Restore[target] = saved;
            if (Directory.Exists(saved) || !had && Directory.Exists(Files.Join(install.Root, target)))
            {
                Manifest? manifest = Manifest.TryCreate(Documents.Read(Path.Combine(saved, Manifest.FileName), null).Root ?? new(), out _);
                Dictionary<string, string> content = Files.List(saved).ToDictionary(f => f, f => Files.Sha256(Files.Join(saved, f)), StringComparer.OrdinalIgnoreCase);
                AddFolder(install, plan, target, had ? Restored(target) : null, content, f => manifest?.IsUserFile(f) == true);
            }
            else
            {
                AddProxyRollback(install, plan, target, had);
            }
        }
        return plan;
    }

    // The user may have switched the loader off or another program may have taken the name since then.
    private static void AddProxyRollback(Installation install, Plan plan, string target, bool had)
    {
        ProxyState state = Proxy.StateOf(install);
        if (state == ProxyState.Foreign)
            throw new EslException(ExitCode.ForeignFileInTheWay, "Im Spielordner liegt inzwischen eine fremde „dinput8.dll“. Sie wird nicht verändert.");
        string present = state switch { ProxyState.Ours => Installation.ProxyName, ProxyState.Off => Installation.ProxyOffName, _ => target };
        if (!had && (state == ProxyState.Missing || Files.Sha256(Path.Combine(install.Root, present)) != Ledger.Read(install).HashOf(Installation.ProxyName)))
            return;
        plan.Parts.Add(new Part(present, had ? Restored(target) : null, new List<string>()));
        plan.Report.Changes.Add(new PlannedChange(present, !had ? "entfernt" : state == ProxyState.Missing ? "neu" : "ersetzt"));
        if (!had && state == ProxyState.Ours)
            WarnAboutChain(install, plan);
    }

    private static void WarnAboutChain(Installation install, Plan plan)
    {
        List<string> chained = Proxy.ChainedDlls(install);
        if (chained.Count > 0)
            plan.Report.Warnings.Add($"Über „dinput8-chain.ini“ startet der Modloader auch: {string.Join(", ", chained)}. Ohne ihn startet das nicht mehr.");
    }

    private static string Restored(string target) => "restore/" + target.Replace('/', '+');

    /// <summary>
    /// Compares the present folder with the new content. Files that we did not place, that were changed or
    /// that belong to the user are kept; only if the package brings a file of that name, the package wins
    /// (the old one is in the backup).
    /// </summary>
    private static void AddFolder(Installation install, Plan plan, string target, string? packagePath, IReadOnlyDictionary<string, string> content, Func<string, bool> isUserFile)
    {
        string live = SafeNames.Resolve(install.Root, target);
        Ledger ledger = Ledger.Read(install);
        List<string> present = Files.List(live);
        List<string> kept = new();
        foreach (string file in present)
        {
            string path = $"{target}/{file}";
            string hash = Files.Sha256(Files.Join(live, file));
            bool isUnchanged = ledger.HashOf(path) == hash;
            if (isUserFile(file) || (!content.ContainsKey(file) && !isUnchanged))
            {
                kept.Add(file);
                plan.Report.Changes.Add(new PlannedChange(path, "bleibt"));
                if (!isUserFile(file))
                    plan.Report.Warnings.Add($"„{path}“ {(ledger.HashOf(path) == null ? "ist eine unbekannte Datei" : "wurde verändert")} und bleibt liegen.");
            }
            else if (!content.TryGetValue(file, out string? next))
            {
                plan.Report.Changes.Add(new PlannedChange(path, "entfernt"));
            }
            else
            {
                plan.Report.Changes.Add(new PlannedChange(path, next == hash ? "unverändert" : "ersetzt"));
                if (next != hash && !isUnchanged)
                    plan.Report.Warnings.Add($"„{path}“ wurde verändert. Die geänderte Datei liegt danach nur noch in der Sicherung.");
            }
        }
        plan.Report.Changes.AddRange(content.Keys.Except(present, StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal).Select(f => new PlannedChange($"{target}/{f}", "neu")));
        if (Directory.Exists(live) || packagePath != null)
            plan.Parts.Add(new Part(target, packagePath, kept));
    }

    private static OperationReport Execute(Operation operation, Plan plan, Action<string> extract)
    {
        Installation install = operation.Install;
        SafeNames.Resolve(install.Root, "esl/staging");
        Ledger.Read(install).MakeWritable();
        string staging = NewStaging(install);
        string backup = "";
        Importer? importer = null;
        List<AddedTarget> added = new();
        List<SwapTarget> targets = new();
        try
        {
            extract(staging);
            foreach ((string target, string saved) in plan.Restore)
            {
                string prepared = Files.Join(staging, Restored(target));
                if (Directory.Exists(saved))
                    Files.CopyDirectory(saved, prepared);
                else
                    Files.Copy(saved, prepared);
            }
            foreach (Part part in plan.Parts)
                targets.Add(new SwapTarget(part.Target, Prepare(install, staging, part)));
            if (plan.Manifest != null)
            {
                importer = Importer.Prepare(install, plan.Manifest, plan.Previous, staging, again: false);
                added = importer.Created(staging);
            }
            backup = Backups.Create(install, plan.Report.Operation, plan.Report.Mod, targets.Select(t => t.Path).ToList());
        }
        catch
        {
            // Nothing in the installation was changed yet.
            Files.Delete(install.StagingDirectory);
            throw;
        }
        Journal.Run(install, plan.Report.Operation, plan.Report.Mod, Path.GetFileName(staging), backup, targets, added,
            () => importer?.Apply(),
            () =>
            {
                Ledger ledger = Ledger.Read(install);
                if (plan.LedgerFiles.Count > 0)
                    ledger.SetFiles(plan.Report.Mod, plan.Version, plan.LedgerFiles);
                else
                    ledger.RemoveFiles(plan.Report.Mod);
                importer?.Record(ledger);
                ledger.Save();
            });
        plan.Report.Backup = backup;
        if (operation.Recovered != null)
            plan.Report.Notes.Insert(0, operation.Recovered);
        if (importer != null)
            plan.Report.Imports.AddRange(importer.Results);
        return plan.Report;
    }

    /// <summary>Puts the kept files next to the new ones. Returns null if nothing is left of the target.</summary>
    private static string? Prepare(Installation install, string staging, Part part)
    {
        if (part.PackagePath == null && part.Kept.Count == 0)
            return null;
        string relative = part.PackagePath ?? "kept";
        string prepared = Files.Join(staging, relative);
        foreach (string file in part.Kept)
        {
            string copy = Files.Join(prepared, file);
            if (File.Exists(copy))
                File.Delete(copy);
            Files.Copy(Files.Join(install.Root, $"{part.Target}/{file}"), copy);
        }
        return relative;
    }

    private static string NewStaging(Installation install)
    {
        string staging = Path.Combine(install.StagingDirectory, Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(staging);
        return staging;
    }

    private static OperationReport NewReport(Installation install, string operation, string mod, string name, string newVersion) => new()
    {
        Operation = operation, Mod = mod, Name = name, OldVersion = Ledger.Read(install).VersionOf(mod) ?? "", NewVersion = newVersion,
    };

    private static string LoaderVersionOf(string proxy)
    {
        FileVersionInfo info = Files.VersionOf(proxy);
        if (info.ProductName != Proxy.ProductName)
            throw new EslException(ExitCode.InvalidPackage, "Paket abgelehnt: „dinput8.dll“ gehört nicht zu diesem Modloader.");
        return string.Create(CultureInfo.InvariantCulture, $"{info.FileMajorPart}.{info.FileMinorPart}.{info.FileBuildPart}");
    }
}
