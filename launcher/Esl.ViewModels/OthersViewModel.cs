using Esl.Core;

namespace Esl.ViewModels;

/// <summary>Other loaders and mods in the game folder. They are shown, never managed.</summary>
public sealed class OthersViewModel : PageViewModel
{
    private IReadOnlyList<OtherRow> rows = Array.Empty<OtherRow>();
    private string summary = "";
    private bool canSwitchOff;
    private bool canUndo;
    private bool canExport;

    internal OthersViewModel(ShellViewModel shell) : base(shell, "Andere Loader")
    {
        SwitchOffCommand = new Command(AskSwitchOff);
        UndoCommand = new Command(AskUndo);
        ExportCommand = new Command(AskExport);
    }

    public IReadOnlyList<OtherRow> Rows { get => rows; private set => Set(ref rows, value); }

    /// <summary>What a start without our mods would mean here.</summary>
    public string Summary { get => summary; private set => Set(ref summary, value); }

    public bool CanSwitchOff { get => canSwitchOff; private set => Set(ref canSwitchOff, value); }
    /// <summary>A change of a foreign file can be taken back.</summary>
    public bool CanUndo { get => canUndo; private set => Set(ref canUndo, value); }
    /// <summary>The old minimap is still there and has older cave trails than ours.</summary>
    public bool CanExport { get => canExport; private set => Set(ref canExport, value); }

    public Command SwitchOffCommand { get; }
    public Command UndoCommand { get; }
    public Command ExportCommand { get; }

    internal override Action Read(TargetState state)
    {
        ForeignReport report = state.Foreign;
        bool switchable = ForeignScanner.IsShroudtopiaActive(state.Install.Root);
        List<OtherRow> found = report.Hits.Select(ToRow)
            .Concat(report.UnknownProxies.Select(p => new OtherRow(p, p, "unbekannt", Tone.Attention, "Unbekannte Datei, nicht verwaltet."))).ToList();
        string text = found.Count == 0 ? "Hier wurden keine anderen Loader und keine bekannten fremden Mods gefunden."
            : "Der Launcher zeigt diese Programme nur an. Er ändert und entfernt nichts davon, solange du es nicht ausdrücklich bestätigst."
                + (report.ShroudtopiaMods.Count > 0 ? $" Shroudtopia lädt zurzeit: {string.Join(", ", report.ShroudtopiaMods.Order())}." : "");
        bool undoable = Ledger.Read(state.Install).Root.Objects("foreignEdits").Any();
        bool exportable = Directory.Exists(Path.Combine(state.Install.Root, "mods", LegacyExport.ModId)) && LegacyExport.Plan(state.Install).Count > 0;
        return () =>
        {
            if (!Rows.SequenceEqual(found))
                Rows = found;
            Summary = text;
            CanSwitchOff = switchable;
            CanUndo = undoable;
            CanExport = exportable;
        };

        OtherRow ToRow(ForeignHit hit) => hit switch
        {
            { Active: false } => new OtherRow(hit.Name, hit.File, "ausgeschaltet", Tone.Neutral, hit.Remedy),
            { Id: "shroudtopia" } when !switchable => new OtherRow(hit.Name, hit.File, "lädt keine Mods", Tone.Neutral, "Shroudtopia startet mit dem Spiel, lädt aber keine Mods."),
            _ => new OtherRow(hit.Name, hit.File, "aktiv", Tone.Attention, hit.Remedy),
        };
    }

    private async Task AskSwitchOff()
    {
        Installation install = Shell.State!.Install;
        string? change = null;
        await Shell.RunAsync("Wird geprüft …", () =>
        {
            change = ForeignEdits.DescribeSwitchOff(install);
            return null;
        });
        if (change != null)
            Shell.Ask("Shroudtopia ausschalten?", change + " Du kannst das hier zurücknehmen.", "Ausschalten", () => Run(() =>
            {
                ForeignEdits.SwitchShroudtopiaOff(install);
                return "Shroudtopia lädt ab dem nächsten Start keine Mods mehr.";
            }));
    }

    private void AskUndo()
    {
        Installation install = Shell.State!.Install;
        Shell.Ask("Änderung zurücknehmen?", "Die letzte Änderung an Dateien anderer Programme wird aus der Sicherung zurückgeholt.", "Zurücknehmen", () => Run(() =>
        {
            List<string> restored = ForeignEdits.Undo(install);
            return restored.Count > 0 ? $"Zurückgenommen: {string.Join(", ", restored)}."
                : "Die Dateien wurden inzwischen von einem anderen Programm geändert und bleiben, wie sie sind.";
        }));
    }

    private async Task AskExport()
    {
        Installation install = Shell.State!.Install;
        List<TrailCopy> copies = new();
        await Shell.RunAsync("Wird geprüft …", () =>
        {
            copies = LegacyExport.Plan(install);
            return null;
        });
        if (copies.Count == 0)
            return;
        int unreadable = copies.Count(c => !c.OldModCanRead);
        Shell.Ask("Höhlenkarten an die alte Minimap geben?",
            $"{copies.Count} Dateien in „mods\\minimap_mod\\cave_trails“ werden durch neuere ersetzt. Vorher kommen die alten in eine Sicherung."
            + (unreadable == 0 ? "" : $" {unreadable} davon haben das neue Format: Die alte Minimap lässt sie liegen und beginnt dort mit einer leeren Höhlenkarte."),
            "Kopieren", () => Run(() => $"{LegacyExport.Run(install).Count} Dateien wurden kopiert."));
    }

    private Task Run(Func<string> work) => Shell.RunAsync("Wird geändert …", () =>
    {
        string done = work();
        return () => Shell.Show(done, Tone.Good);
    });
}

public sealed record OtherRow(string Name, string File, string State, Tone Tone, string Remedy)
{
    /// <summary>What a screen reader reads out for the row.</summary>
    public override string ToString() => Name;
}
