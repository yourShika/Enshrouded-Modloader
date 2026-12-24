using System.Collections.ObjectModel;
using Esl.Core;

namespace Esl.ViewModels;

/// <summary>Install, remove and take back, always with a preview first.</summary>
public sealed class PackagesViewModel : PageViewModel
{
    private const int MaxHistory = 20;

    private PlanViewModel? plan;
    private string undoText = "";
    private IReadOnlyList<HistoryRow> history = Array.Empty<HistoryRow>();

    internal PackagesViewModel(ShellViewModel shell) : base(shell, "Pakete")
    {
        OpenCommand = new Command(Open, oneAtATime: true);
        UndoCommand = new Command(AskUndo);
    }

    /// <summary>The preview, or what was done; null if neither.</summary>
    public PlanViewModel? Plan
    {
        get => plan;
        private set
        {
            Set(ref plan, value);
            Raise(nameof(HasPlan));
        }
    }

    public bool HasPlan => Plan != null;

    public ObservableCollection<InstalledRow> Installed { get; } = new();
    public bool HasNothingInstalled => Installed.Count == 0;

    /// <summary>The operations of the last time, newest first.</summary>
    public IReadOnlyList<HistoryRow> History { get => history; private set => Set(ref history, value); }

    /// <summary>What "Rückgängig" would take back; empty if there is nothing.</summary>
    public string UndoText
    {
        get => undoText;
        private set
        {
            Set(ref undoText, value);
            Raise(nameof(CanUndo));
        }
    }

    public bool CanUndo => UndoText.Length > 0;

    public Command OpenCommand { get; }
    public Command UndoCommand { get; }

    internal override Action Read(TargetState state)
    {
        Ledger ledger = Ledger.Read(state.Install);
        List<(string Id, string Name, string Version, bool CanImport)> installed = ledger.Entries().Select(e => e.Text("owner")).Distinct()
            .Select(o => (o, state.NameOf(o), ledger.VersionOf(o) ?? "", state.Mods.FirstOrDefault(m => m.Id == o)?.Manifest?.Imports.Count > 0))
            .OrderBy(o => o.o == Installation.LoaderOwner ? 0 : 1).ThenBy(o => o.Item2).ToList();
        List<HistoryRow> done = Backups.List(state.Install).Take(MaxHistory)
            .Select(b => new HistoryRow(Texts.Time(b.At), $"{WordFor(b.Operation)}: {state.NameOf(b.Mod)}")).ToList();
        return () =>
        {
            Installed.Sync(installed, (row, i) => row.Id == i.Id, i => new InstalledRow(this, i.Id), (row, i) => row.Update(i.Name, i.Version, i.CanImport));
            History = done;
            UndoText = done.Count > 0 ? $"{done[0].Text} vom {done[0].Time}" : "";
            Raise(nameof(HasNothingInstalled));
            // A preview belongs to one installation.
            if (Plan != null && Plan.Install != state.Install.Root)
                Plan = null;
        };
    }

    internal static string WordFor(string operation) => operation switch
    {
        "install" => "Installation",
        "uninstall" => "Entfernung",
        _ => "Rücknahme",
    };

    internal Task AskRemove(InstalledRow row) => Preview("Der Ordner wird geprüft …", install => new PlanViewModel(this, Installer.PreviewUninstall(install, row.Id), install.Root,
        "Entfernen", i => Installer.Uninstall(i, row.Id)));

    internal Task Import(InstalledRow row)
    {
        Installation install = Shell.State!.Install;
        return Shell.RunAsync("Alte Daten werden übernommen …", () =>
        {
            string text = string.Join(" ", Installer.Import(install, row.Id).Select(r => r.Text));
            return () => Shell.Show(text, Tone.Good);
        });
    }

    internal void ClosePlan() => Plan = null;

    /// <summary>Does what the preview showed. The result takes the place of the preview.</summary>
    internal Task Execute(Func<Installation, OperationReport> work)
    {
        Installation install = Shell.State!.Install;
        return Shell.RunAsync("Dateien werden geändert …", () =>
        {
            OperationReport report;
            try
            {
                report = work(install);
            }
            catch (PackageChangedException e)
            {
                // Nothing that the user has not seen: the new content gets a preview of its own.
                PlanViewModel next = PreviewOf(install, e.Path);
                return () =>
                {
                    Plan = next;
                    Shell.Show($"{e.Message} Unten steht jetzt der neue Inhalt.", Tone.Problem);
                };
            }
            return () =>
            {
                Plan = new PlanViewModel(this, report, install.Root);
                Shell.Show($"{WordFor(report.Operation)} fertig: {Plan.Title}. „Rückgängig“ stellt den vorigen Stand wieder her.", Tone.Good);
            };
        });
    }

    private async Task Open()
    {
        if (Shell.State != null && Shell.Desktop.AskPackage() is string zip)
            await Preview("Das Paket wird geprüft …", install => PreviewOf(install, zip));
    }

    private Task Preview(string busy, Func<Installation, PlanViewModel> preview)
    {
        Installation install = Shell.State!.Install;
        Plan = null;
        return Shell.RunAsync(busy, () =>
        {
            PlanViewModel next = preview(install);
            return () => Plan = next;
        });
    }

    private PlanViewModel PreviewOf(Installation install, string zip)
    {
        OperationReport report = Installer.PreviewInstall(install, zip);
        return new PlanViewModel(this, report, install.Root, "Installieren", i => Installer.Install(i, zip, report.PackageSha256));
    }

    private void AskUndo() => Shell.Ask("Letzte Änderung rückgängig machen?", $"{UndoText}. Vorher wird der jetzige Stand gesichert.", "Rückgängig machen",
        () => Execute(install => Installer.Rollback(install, null)));
}

/// <summary>A preview with a button, or without one the report of what was done.</summary>
public sealed class PlanViewModel
{
    internal PlanViewModel(PackagesViewModel page, OperationReport report, string install, string action = "", Func<Installation, OperationReport>? work = null)
    {
        Install = install;
        ActionText = action;
        Title = $"{report.Name} {VersionsOf(report)}".TrimEnd();
        Changes = report.Changes.Where(c => c.Action != "unverändert").ToList();
        Warnings = report.Warnings;
        Notes = report.Notes.Concat(report.Imports.Select(i => i.Text)).ToList();
        string counts = string.Join(", ", report.Changes.GroupBy(c => c.Action).Select(g => $"{g.Count()} {g.Key}"));
        Summary = counts.Length > 0 ? $"Dateien: {counts}." : "Keine Datei ändert sich.";
        ExecuteCommand = new Command(() => work == null ? Task.CompletedTask : page.Execute(work), oneAtATime: true);
        CloseCommand = new Command(page.ClosePlan);
    }

    internal string Install { get; }

    public string Title { get; }
    public string Heading => IsPreview ? "Vorschau, noch ist nichts geändert" : "Erledigt";
    public bool IsPreview => ActionText.Length > 0;
    public string ActionText { get; }
    public string CloseText => IsPreview ? "Abbrechen" : "Schließen";
    public string Summary { get; }
    public IReadOnlyList<PlannedChange> Changes { get; }
    /// <summary>Conflicts and everything else that the user should know before saying yes.</summary>
    public IReadOnlyList<string> Warnings { get; }
    public IReadOnlyList<string> Notes { get; }

    public Command ExecuteCommand { get; }
    public Command CloseCommand { get; }

    private static string VersionsOf(OperationReport report) => report.OldVersion.Length > 0 && report.NewVersion.Length > 0 && report.OldVersion != report.NewVersion
        ? $"{report.OldVersion} → {report.NewVersion}" : report.NewVersion.Length > 0 ? report.NewVersion : report.OldVersion;
}

public sealed record HistoryRow(string Time, string Text)
{
    /// <summary>What a screen reader reads out for the row.</summary>
    public override string ToString() => $"{Time}: {Text}";
}

/// <summary>The loader or a mod that this program installed.</summary>
public sealed class InstalledRow : ObservableObject
{
    internal InstalledRow(PackagesViewModel page, string id)
    {
        Id = id;
        RemoveCommand = new Command(() => page.AskRemove(this));
        ImportCommand = new Command(() => page.Import(this), oneAtATime: true);
    }

    internal string Id { get; }
    public string Name { get; private set; } = "";
    public string Version { get; private set; } = "";
    /// <summary>True if the package can take over data of the old installation.</summary>
    public bool CanImport { get; private set; }

    public Command RemoveCommand { get; }
    public Command ImportCommand { get; }

    /// <summary>What a screen reader reads out for the row.</summary>
    public override string ToString() => Name;

    internal void Update(string name, string version, bool canImport)
    {
        Name = name;
        Version = version;
        CanImport = canImport;
        Raise("");
    }
}
