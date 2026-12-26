using System.Collections.ObjectModel;
using Esl.Core;

namespace Esl.ViewModels;

/// <summary>Other loaders in the game folder with their mods: what starts, with a switch for each.</summary>
public sealed class OthersViewModel : PageViewModel
{
    private IReadOnlyList<Notice> notices = Array.Empty<Notice>();
    private IReadOnlyList<OtherTrace> traces = Array.Empty<OtherTrace>();
    private bool isEmpty;
    private string lastChange = "";
    private string undoProblem = "";
    private bool isFree;

    internal OthersViewModel(ShellViewModel shell) : base(shell, "Andere Loader")
    {
        UndoCommand = new Command(Undo, oneAtATime: true);
        KeepCommand = new Command(Keep, oneAtATime: true);
    }

    public ObservableCollection<OtherLoaderRow> Loaders { get; } = new();

    public IReadOnlyList<Notice> Notices { get => notices; private set => Set(ref notices, value); }

    /// <summary>Unknown files and changed game files: nothing that could be switched.</summary>
    public IReadOnlyList<OtherTrace> Traces { get => traces; private set => Set(ref traces, value); }

    public bool IsEmpty { get => isEmpty; private set => Set(ref isEmpty, value); }

    /// <summary>What the button "Zurücknehmen" takes back; empty if there is nothing.</summary>
    public string LastChange { get => lastChange; private set => Set(ref lastChange, value); }

    /// <summary>Why it cannot be taken back; empty if it can.</summary>
    public string UndoProblem
    {
        get => undoProblem;
        private set
        {
            Set(ref undoProblem, value);
            Raise(nameof(CanUndo));
        }
    }

    /// <summary>The game or the server does not run, so files may change.</summary>
    public bool IsFree { get => isFree; private set => Set(ref isFree, value); }

    public bool CanUndo => UndoProblem.Length == 0;

    public Command UndoCommand { get; }
    /// <summary>Leaves everything as it is now and forgets the last change.</summary>
    public Command KeepCommand { get; }

    internal override Action Read(TargetState state)
    {
        IReadOnlyList<OtherLoader> found = OtherLoaders.Read(state.Install, state.Foreign);
        List<OtherLoader> programs = found.Where(l => l.IsProgram).ToList();
        List<OtherTrace> others = found.Where(l => !l.IsProgram).Select(l => new OtherTrace(l.Name, l.Note)).ToList();
        string? change = OtherLoaders.LastChange(state.Install);
        string problem = change == null || state.IsRunning ? "" : OtherLoaders.UndoProblem(state.Install);
        List<Notice> remarks = new();
        if (state.IsRunning && (programs.Count > 0 || change != null))
            remarks.Add(new Notice(Texts.StopFirst(state), Tone.Attention));
        if (HasOldMinimap(state) && LegacyExport.Plan(state.Install) is { Count: > 0 } copies)
            remarks.Add(new Notice("Shroudtopia startet die alte Minimap. Sie kennt die neuesten Höhlenkarten aus Minimap Plus noch nicht.", Tone.Neutral, "Höhlenkarten kopieren …", new Command(() => AskExport(copies))));
        return () =>
        {
            if (!Notices.Select(n => n.Text).SequenceEqual(remarks.Select(n => n.Text)))
                Notices = remarks;
            Loaders.Sync(programs, (row, loader) => row.Id == loader.Id, loader => new OtherLoaderRow(this, loader.Id), (row, loader) => row.Update(loader, !state.IsRunning));
            if (!Traces.SequenceEqual(others))
                Traces = others;
            IsEmpty = found.Count == 0;
            LastChange = change ?? "";
            UndoProblem = problem.Length == 0 ? "" : $"Lässt sich gerade nicht zurücknehmen. {problem}";
            IsFree = !state.IsRunning;
        };
    }

    internal override IEnumerable<string> WatchedFiles(TargetState state) => OtherLoaders.FilesOf(state.Install);

    // Only the minimap that Shroudtopia really loads would read them.
    private static bool HasOldMinimap(TargetState state) =>
        state.Foreign.ShroudtopiaMods.Contains(LegacyExport.ModId) && Directory.Exists(Path.Combine(state.Install.Root, "mods", LegacyExport.ModId));

    internal Task Switch(OtherLoaderRow row, OtherLoader loader)
    {
        bool next = !loader.IsOn;
        if (!next || loader.Warning.Length == 0)
            return Change();
        Shell.Ask($"{row.Name} einschalten?", loader.Warning, "Einschalten", Change);
        return Task.CompletedTask;

        Task Change() => Run(install =>
        {
            OtherLoaders.SwitchLoader(install, loader.Id, next);
            string mods = string.Join(", ", loader.Mods.Where(m => m.IsOn).Select(m => m.Name));
            return $"{loader.Name} ist {(next ? "eingeschaltet" : "ausgeschaltet")}." + (mods.Length == 0 ? "" : next ? $" Damit starten auch: {mods}." : $" Damit pausieren auch: {mods}.");
        });
    }

    internal Task Switch(OtherLoader loader, OtherMod mod) => Run(install =>
    {
        bool next = !mod.IsOn;
        OtherLoaders.SwitchMod(install, loader.Id, mod.Id, next);
        return $"„{mod.Name}“ ist {(next ? "eingeschaltet" : "ausgeschaltet")}." + (next && !loader.IsOn ? $" Sie startet erst, wenn auch {loader.Name} startet." : "");
    });

    private Task Undo()
    {
        string change = LastChange;
        return Run(install =>
        {
            OtherLoaders.Undo(install);
            return $"Zurückgenommen: {change}.";
        });
    }

    private Task Keep() => Run(install =>
    {
        OtherLoaders.Forget(install);
        return "Alles bleibt, wie es jetzt ist.";
    });

    private Task Run(Func<Installation, string> work)
    {
        Installation install = Shell.State!.Install;
        return Shell.RunAsync("Wird geändert …", () =>
        {
            string done = work(install);
            return () => Shell.Show(done, Tone.Good);
        });
    }

    private void AskExport(List<TrailCopy> copies)
    {
        int unreadable = copies.Count(c => !c.OldModCanRead);
        Shell.Ask("Höhlenkarten in die alte Minimap kopieren?",
            $"{(copies.Count == 1 ? "1 Datei wird" : $"{copies.Count} Dateien werden")} nach „mods\\minimap_mod\\cave_trails“ kopiert. Was dort schon liegt, wird vorher gesichert."
            + (unreadable == 0 ? "" : $" {(unreadable == copies.Count ? "Die alte Minimap kann das neue Format aber nicht lesen" : $"{unreadable} davon kann die alte Minimap nicht lesen, weil das Format neu ist")}. Dort beginnt sie mit einer leeren Höhlenkarte."),
            "Kopieren", () => Run(install => $"Kopiert: {LegacyExport.Run(install).Count switch { 1 => "1 Datei", int count => $"{count} Dateien" }}."));
    }
}

/// <summary>Something that was found and is only shown.</summary>
public sealed record OtherTrace(string Name, string Text)
{
    /// <summary>What a screen reader reads out for the row.</summary>
    public override string ToString() => Name;
}

/// <summary>What a loader and a mod have in common on the page. Words, signs and colours of the state are those of the page "Mods".</summary>
public abstract class OtherRow : ObservableObject
{
    private readonly OthersViewModel page;

    private protected OtherRow(OthersViewModel page, string id)
    {
        this.page = page;
        Id = id;
        ToggleCommand = new Command(Toggle);
        SettingsCommand = new Command(OpenSettings);
    }

    public string Id { get; }
    public string Name { get; private set; } = "";

    /// <summary>What a screen reader reads out for the row.</summary>
    public override string ToString() => Name;

    public string SwitchName => $"{Name} einschalten";
    public bool IsOn { get; private set; }
    /// <summary>There is a switch. Why not is said in the explanation.</summary>
    public bool CanSwitch { get; private set; }
    /// <summary>The game or the server does not run, so files may change.</summary>
    public bool IsFree { get; private set; }
    public bool HasSettings { get; private set; }

    public string StatusText { get; private set; } = "";
    public string Explanation { get; private set; } = "";
    public Tone Tone { get; private set; }

    public string StatusGlyph => Tone switch
    {
        Tone.Good => Glyphs.Good,
        _ when IsPaused => Glyphs.Paused,
        Tone.Attention => Glyphs.Attention,
        _ => Glyphs.Off,
    };

    private protected bool IsPaused { get; set; }

    public Command ToggleCommand { get; }
    public Command SettingsCommand { get; }

    private protected string Starts => page.Shell.IsServer ? "Startet mit dem Server" : "Startet mit dem Spiel";

    private protected OthersViewModel Page => page;

    private protected abstract Task Toggle();

    private protected abstract Task OpenSettings();

    private protected void Update(string name, bool isOn, bool canSwitch, bool isFree, bool hasSettings, string status, string explanation, Tone tone)
    {
        (Name, IsOn, CanSwitch, IsFree, HasSettings, StatusText, Explanation, Tone) = (name, isOn, canSwitch, isFree, hasSettings, status, explanation, tone);
        // Also without a change: after a refusal the switch in the window has to go back.
        Raise("");
    }
}

public sealed class OtherLoaderRow : OtherRow
{
    private OtherLoader? loader;

    internal OtherLoaderRow(OthersViewModel page, string id) : base(page, id) { }

    public string About => loader!.About;

    public ObservableCollection<OtherModRow> Mods { get; } = new();

    internal void Update(OtherLoader next, bool isFree)
    {
        loader = next;
        Mods.Sync(next.Mods, (row, mod) => row.Id == mod.Id, mod => new OtherModRow(Page, mod.Id), (row, mod) => row.Update(next, mod, isFree));
        string explanation = string.Join(" ", new[] { next.Note, next.IsOn ? next.Warning : "" }.Where(t => t.Length > 0));
        Update(next.Name, next.IsOn, next.CanSwitch, isFree, next.Settings.Count > 0, next.IsOn ? Starts : next.CanSwitch ? "Ausgeschaltet" : "Startet nicht",
            explanation, !next.IsOn && next.CanSwitch ? Tone.Neutral : explanation.Length > 0 || !next.IsOn ? Tone.Attention : Tone.Good);
    }

    private protected override Task Toggle() => Page.Switch(this, loader!);

    private protected override Task OpenSettings() => Page.Shell.OtherDetail.Show(Id, "", Name);
}

public sealed class OtherModRow : OtherRow
{
    private OtherLoader? loader;
    private OtherMod? mod;

    internal OtherModRow(OthersViewModel page, string id) : base(page, id) { }

    public string Version => mod!.Version;
    public string Description => mod!.Description;

    internal void Update(OtherLoader owner, OtherMod next, bool isFree)
    {
        loader = owner;
        mod = next;
        IsPaused = next.IsOn && !owner.IsOn;
        string explanation = string.Join(" ", new[] { IsPaused ? $"{owner.Name} {(owner.CanSwitch ? "ist ausgeschaltet" : "startet nicht")}." : "", next.Note }.Where(t => t.Length > 0));
        Update(next.Name, next.IsOn, next.CanSwitch, isFree, next.Settings.Count > 0, IsPaused ? "Pausiert" : next.IsOn ? Starts : "Ausgeschaltet",
            explanation, !next.IsOn ? Tone.Neutral : explanation.Length > 0 ? Tone.Attention : Tone.Good);
    }

    private protected override Task Toggle() => Page.Switch(loader!, mod!);

    private protected override Task OpenSettings() => Page.Shell.OtherDetail.Show(loader!.Id, Id, Name);
}
