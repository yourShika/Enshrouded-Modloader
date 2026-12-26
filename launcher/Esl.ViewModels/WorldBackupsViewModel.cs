using System.Collections.ObjectModel;
using System.Globalization;
using Esl.Core;

namespace Esl.ViewModels;

/// <summary>The saved states of the world, a section of the overview of the server.</summary>
public sealed class WorldBackupsViewModel : ObservableObject
{
    /// <summary>The rest is one click away, so that the page stays short.</summary>
    internal const int ShownAtFirst = 5;

    private readonly ShellViewModel shell;
    private IReadOnlyList<WorldBackup> all = Array.Empty<WorldBackup>();
    private bool isShown;
    private bool hasWorld;
    private bool showsAll;
    private bool canRestore;
    private string summary = "";

    internal WorldBackupsViewModel(ShellViewModel shell)
    {
        this.shell = shell;
        BackUpCommand = new Command(BackUp, oneAtATime: true);
        ShowAllCommand = new Command(() =>
        {
            showsAll = !showsAll;
            ShowRows();
        });
    }

    /// <summary>False while the server has no settings: then nobody knows where it saves.</summary>
    public bool IsShown { get => isShown; private set => Set(ref isShown, value); }

    /// <summary>When the world was saved last, or why there is nothing to save.</summary>
    public string Summary { get => summary; private set => Set(ref summary, value); }

    /// <summary>What happens by itself.</summary>
    public string Explanation { get; } = $"Vor jedem Start sichert ESL Loader den Spielstand von selbst und hebt die letzten {WorldBackups.KeptAutomatic} auf. Was du selbst sicherst, bleibt, bis du es löschst.";

    /// <summary>The server has saved something that can be copied.</summary>
    public bool HasWorld { get => hasWorld; private set => Set(ref hasWorld, value); }

    public ObservableCollection<WorldBackupRow> Rows { get; } = new();

    /// <summary>False while the server runs. The page then says why.</summary>
    public bool CanRestore
    {
        get => canRestore;
        private set
        {
            Set(ref canRestore, value);
            Raise(nameof(RestoreHint));
        }
    }

    public string RestoreHint => CanRestore || Rows.Count == 0 ? "" : "Zurückholen geht nur, wenn der Server aus ist.";

    public bool HasMore => all.Count > ShownAtFirst;
    public string ShowAllText => showsAll ? "Weniger anzeigen" : $"Alle {all.Count} anzeigen";

    public Command BackUpCommand { get; }
    public Command ShowAllCommand { get; }

    internal void Hide() => IsShown = false;

    /// <summary>Like the one of a page: reads in the background, shows with the returned action.</summary>
    internal Action Read(TargetState state, ServerSettings settings)
    {
        List<WorldBackup> backups = WorldBackups.List(state.Install);
        bool isKnown = settings.Exists && settings.Problem.Length == 0;
        bool isThere = isKnown && Directory.Exists(settings.SaveDirectory) && Directory.EnumerateFiles(settings.SaveDirectory).Any();
        return () =>
        {
            IsShown = isKnown;
            HasWorld = isThere;
            all = backups;
            ShowRows();
            CanRestore = !state.IsRunning;
            Summary = backups.Count > 0 ? $"Letzte Sicherung: {TimeOf(backups[0].At, DateTime.Now)}"
                : isThere ? "Noch keine Sicherung." : "Noch kein Spielstand. Der Server legt ihn beim ersten Start an.";
        };
    }

    /// <summary>"heute, 14:05 Uhr", "gestern, 14:05 Uhr" or "24.12.2026, 14:05 Uhr".</summary>
    internal static string TimeOf(DateTime utc, DateTime now)
    {
        DateTime time = utc.ToLocalTime();
        string day = (now.Date - time.Date).Days switch { 0 => "heute", 1 => "gestern", _ => time.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) };
        return $"{day}, {time.ToString("HH:mm", CultureInfo.InvariantCulture)} Uhr";
    }

    /// <summary>"von heute, 14:05 Uhr" or "vom 24.12.2026, 14:05 Uhr".</summary>
    internal static string FromTime(DateTime utc, DateTime now)
    {
        string time = TimeOf(utc, now);
        return char.IsDigit(time[0]) ? $"vom {time}" : $"von {time}";
    }

    internal void AskRestore(WorldBackupRow row)
    {
        Installation install = shell.State!.Install;
        shell.Ask("Spielstand zurückholen?",
            $"Auf dem Server ist danach wieder alles so wie im {row.Title}. Was danach gespielt wurde, ist dann weg.\n\nDer jetzige Spielstand wird vorher gesichert, du kannst also wieder zurück.",
            "Zurückholen", () => shell.RunAsync("Spielstand wird zurückgeholt …", () =>
            {
                WorldBackup? before = WorldBackups.Restore(install, row.Id);
                return () => shell.Show($"Auf dem Server liegt wieder der {row.Title}.{(before == null ? "" : " Der bisherige ist gesichert und steht oben in der Liste.")}", Tone.Good);
            }));
    }

    internal void AskDelete(WorldBackupRow row)
    {
        Installation install = shell.State!.Install;
        shell.Ask("Sicherung löschen?", $"Der gesicherte {row.Title} ist danach endgültig weg. Der jetzige Spielstand auf dem Server bleibt.",
            "Löschen", () => shell.RunAsync("Sicherung wird gelöscht …", () =>
            {
                WorldBackups.Delete(install, row.Id);
                return () => shell.Show("Die Sicherung ist gelöscht.", Tone.Good);
            }), isDangerous: true);
    }

    private Task BackUp()
    {
        if (shell.State is not TargetState state)
            return Task.CompletedTask;
        return shell.RunAsync("Spielstand wird gesichert …", () =>
        {
            WorldBackup made = WorldBackups.Create(state.Install, WorldBackupKind.Manual);
            string text = state.IsRunning ? $"Gesichert ist, was der Server zuletzt gespeichert hat: der Spielstand {FromTime(made.WorldAt, DateTime.Now)}." : "Der Spielstand ist gesichert.";
            return () => shell.Show(text, Tone.Good);
        });
    }

    private void ShowRows()
    {
        DateTime now = DateTime.Now;
        Rows.Sync(showsAll ? all : all.Take(ShownAtFirst).ToList(), (row, b) => row.Id == b.Id, b => new WorldBackupRow(this, b.Id), (row, b) => row.Update(b, now));
        Raise(nameof(HasMore), nameof(ShowAllText), nameof(RestoreHint));
    }
}

/// <summary>One saved state of the world.</summary>
public sealed class WorldBackupRow : ObservableObject
{
    private string title = "";
    private string details = "";

    internal WorldBackupRow(WorldBackupsViewModel section, string id)
    {
        Id = id;
        RestoreCommand = new Command(() => section.AskRestore(this));
        DeleteCommand = new Command(() => section.AskDelete(this));
    }

    internal string Id { get; }

    /// <summary>"Spielstand von heute, 14:05 Uhr": when the server wrote it. That is what comes back.</summary>
    public string Title { get => title; private set => Set(ref title, value); }

    /// <summary>Why and when the copy was made, and its size.</summary>
    public string Details { get => details; private set => Set(ref details, value); }

    public Command RestoreCommand { get; }
    public Command DeleteCommand { get; }

    /// <summary>What a screen reader reads out for the row.</summary>
    public override string ToString() => Title;

    internal void Update(WorldBackup backup, DateTime now)
    {
        Title = $"Spielstand {WorldBackupsViewModel.FromTime(backup.WorldAt, now)}";
        Details = $"{backup.KindText}: {WorldBackupsViewModel.TimeOf(backup.At, now)}, {backup.SizeText}";
    }
}
