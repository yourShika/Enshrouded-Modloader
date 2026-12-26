using System.Collections.ObjectModel;
using Esl.Core;

namespace Esl.ViewModels;

/// <summary>Installation, log and report of the side that was used last, for the times when something is wrong.</summary>
public sealed class HelpViewModel : TabbedPageViewModel
{
    private const string Guide = "https://github.com/yourShika/Enshrouded-Modloader/blob/main/docs/launcher.md";

    internal HelpViewModel(ShellViewModel shell) : base(shell, "Hilfe")
    {
        Installation = new InstallationViewModel(shell);
        Log = new LogViewModel(shell);
        Report = new DiagnosisViewModel(shell);
        Tabs = new PageViewModel[] { Installation, Log, Report };
        GuideCommand = new Command(() => Shell.Desktop.OpenUri(Guide));
    }

    public InstallationViewModel Installation { get; }
    public LogViewModel Log { get; }
    public DiagnosisViewModel Report { get; }

    /// <summary>Opens the instructions in the browser.</summary>
    public Command GuideCommand { get; }

    /// <summary>The folder can also be chosen if there is none yet.</summary>
    public override bool WorksWithoutInstall => true;

    /// <summary>Opens the help with one of its tabs.</summary>
    internal Task Show(PageViewModel tab)
    {
        SelectedTab = tab;
        return Shell.GoTo(this);
    }
}

/// <summary>Where the game lies, what is installed there and how to go back.</summary>
public sealed class InstallationViewModel : PageViewModel
{
    private const int MaxHistory = 20;

    private string loaderVersion = "";
    private bool canRemoveLoader;
    private string undoText = "";
    private IReadOnlyList<HistoryRow> history = Array.Empty<HistoryRow>();

    internal InstallationViewModel(ShellViewModel shell) : base(shell, "Installation")
    {
        RemoveLoaderCommand = new Command(() => Shell.AskRemove(Core.Installation.LoaderOwner), oneAtATime: true);
        UndoCommand = new Command(AskUndo);
    }

    /// <summary>Version of the installed loader; empty without one.</summary>
    public string LoaderVersion { get => loaderVersion; private set => Set(ref loaderVersion, value); }

    /// <summary>"Reparieren" if there is a loader, else "ESL Loader einrichten".</summary>
    public string SetUpText => CanRemoveLoader ? "Reparieren" : "ESL Loader einrichten";

    public bool CanRemoveLoader
    {
        get => canRemoveLoader;
        private set
        {
            Set(ref canRemoveLoader, value);
            Raise(nameof(SetUpText));
        }
    }

    /// <summary>The mods that this program installed.</summary>
    public ObservableCollection<InstalledRow> Installed { get; } = new();
    public bool HasNothingInstalled => Installed.Count == 0;

    /// <summary>The changes before the last one, newest first.</summary>
    public IReadOnlyList<HistoryRow> History { get => history; private set => Set(ref history, value); }

    /// <summary>The last change, which "Zurücknehmen" takes back; empty if there is none.</summary>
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

    public Command RemoveLoaderCommand { get; }
    public Command UndoCommand { get; }

    internal override Action ReadWithoutInstall() => () => Show("", Array.Empty<(string, string, string, bool)>(), Array.Empty<HistoryRow>());

    internal override Action Read(TargetState state)
    {
        Ledger ledger = Ledger.Read(state.Install);
        List<(string Id, string Name, string Version, bool CanImport)> installed = ledger.Entries().Select(e => e.Text("owner")).Distinct()
            .Where(o => o != Core.Installation.LoaderOwner)
            .Select(o => (o, state.NameOf(o), ledger.VersionOf(o) ?? "", state.Mods.FirstOrDefault(m => m.Id == o)?.Manifest?.Imports.Count > 0))
            .OrderBy(o => o.Item2, StringComparer.OrdinalIgnoreCase).ToList();
        List<HistoryRow> done = Backups.List(state.Install).Take(MaxHistory + 1)
            .Select(b => new HistoryRow(Texts.Time(b.At), $"{state.NameOf(b.Mod)} {WordFor(b.Operation)}")).ToList();
        return () => Show(ledger.VersionOf(Core.Installation.LoaderOwner) ?? "", installed, done);
    }

    private void Show(string version, IReadOnlyList<(string Id, string Name, string Version, bool CanImport)> installed, IReadOnlyList<HistoryRow> done)
    {
        LoaderVersion = version;
        CanRemoveLoader = version.Length > 0;
        Installed.Sync(installed, (row, i) => row.Id == i.Id, i => new InstalledRow(this, i.Id), (row, i) => row.Update(i.Name, i.Version, i.CanImport));
        History = done.Skip(1).ToList();
        UndoText = done.Count > 0 ? $"{done[0].Text}, {done[0].Time}" : "";
        Raise(nameof(HasNothingInstalled));
    }

    /// <summary>Copies settings and maps of the old installation once more.</summary>
    internal Task Import(InstalledRow row)
    {
        Core.Installation install = Shell.State!.Install;
        return Shell.RunAsync("Alte Daten werden übernommen …", () =>
        {
            string text = string.Join(" ", Installer.Import(install, row.Id).Select(r => r.Text));
            return () => Shell.Show(text, Tone.Good);
        });
    }

    private static string WordFor(string operation) => operation switch
    {
        "install" => "installiert",
        "uninstall" => "entfernt",
        _ => "zurückgenommen",
    };

    private void AskUndo()
    {
        Core.Installation install = Shell.State!.Install;
        Shell.Ask("Letzte Änderung zurücknehmen?", $"{UndoText}. Der jetzige Stand wird vorher gesichert.", "Zurücknehmen",
            () => Shell.RunAsync("Dateien werden geändert …", () =>
            {
                Installer.Rollback(install, null);
                return () => Shell.Show("Der vorige Stand ist wieder da.", Tone.Good);
            }));
    }
}

public sealed record HistoryRow(string Time, string Text)
{
    /// <summary>What a screen reader reads out for the row.</summary>
    public override string ToString() => $"{Time}: {Text}";
}

/// <summary>A mod that this program installed.</summary>
public sealed class InstalledRow : ObservableObject
{
    internal InstalledRow(InstallationViewModel page, string id)
    {
        Id = id;
        RemoveCommand = new Command(() => page.Shell.AskRemove(Id), oneAtATime: true);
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
