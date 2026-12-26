using System.Collections.ObjectModel;
using Esl.Core;

namespace Esl.ViewModels;

/// <summary>The settings of another loader or of one of its mods, as they stand in its files.</summary>
public sealed class OtherDetailViewModel : PageViewModel
{
    private string loader = "";
    private string mod = "";
    private string shownFor = "";
    private string intro = "";
    private IReadOnlyList<Notice> notices = Array.Empty<Notice>();
    private string[] watched = Array.Empty<string>();

    internal OtherDetailViewModel(ShellViewModel shell) : base(shell, "Mod") { }

    /// <summary>In which file the values stand and when a change counts.</summary>
    public string Intro { get => intro; private set => Set(ref intro, value); }

    /// <summary>The game or the server runs. The values can be read, but not changed.</summary>
    public IReadOnlyList<Notice> Notices { get => notices; private set => Set(ref notices, value); }

    /// <summary>One for every section of the file.</summary>
    public ObservableCollection<OtherSettingGroup> Groups { get; } = new();

    /// <summary>id: the mod, or empty for the settings of the loader itself.</summary>
    internal Task Show(string ofLoader, string id, string name)
    {
        loader = ofLoader;
        mod = id;
        Title = name;
        return Shell.Others.Open(this);
    }

    internal override Action Read(TargetState state)
    {
        string target = $"{state.Install.Side}/{loader}/{mod}";
        OtherLoader? owner = OtherLoaders.Read(state.Install, state.Foreign).FirstOrDefault(l => l.Id == loader);
        IReadOnlyList<OtherSetting>? found = mod.Length == 0 ? owner?.Settings : owner?.Mods.FirstOrDefault(m => m.Id == mod)?.Settings;
        List<string> files = found?.Select(s => s.File).Distinct().ToList() ?? new();
        List<IGrouping<(string File, string Section), OtherSetting>> groups = found?.GroupBy(s => (s.File, s.Section)).ToList() ?? new();
        bool isForeignText = found?.Any(s => s.Help.Length > 0 && s.Label == s.Key) == true;
        return () =>
        {
            NotReady = found == null ? "Das ist nicht mehr da. Es wurde außerhalb von ESL Loader entfernt oder umbenannt." : found.Count == 0 ? "Hier gibt es keine Einstellungen, die ESL Loader ändern kann." : "";
            Intro = (files.Count == 1 ? $"Diese Werte stehen in „{files[0]}“. " : "") + "Änderungen gelten ab dem nächsten Start."
                + (isForeignText ? " Erklärungen auf Englisch stammen vom Autor der Mod." : "");
            if (state.IsRunning != Notices.Count > 0)
                Notices = state.IsRunning ? new[] { new Notice(Texts.StopFirst(state), Tone.Attention) } : Array.Empty<Notice>();
            if (target != shownFor)
                Groups.Clear();
            shownFor = target;
            Groups.Sync(groups, (group, item) => group.File == item.Key.File && group.Section == item.Key.Section,
                item => new OtherSettingGroup(item.Key.File, item.Key.Section, files.Count > 1),
                (group, item) => group.Rows.Sync(item.ToList(), (row, setting) => row.Key == setting.Key, setting => new OtherSettingRow(this, setting), (row, setting) => row.Update(setting, !state.IsRunning)));
            watched = files.Select(f => Path.Combine(state.Install.Root, f)).ToArray();
        };
    }

    internal override IEnumerable<string> WatchedFiles(TargetState state) => watched;

    internal async Task SaveAsync(OtherSettingRow row, OtherSetting setting, string text)
    {
        Installation install = Shell.State!.Install;
        (string ofLoader, string ofMod) = (loader, mod);
        string error = "";
        await Shell.RunAsync("Wird gespeichert …", () =>
        {
            try
            {
                OtherLoaders.Set(install, ofLoader, ofMod, setting, text);
                return () => Shell.Show($"Gespeichert: {setting.Label}.", Tone.Good);
            }
            catch (EslException e) when (e.Code == ExitCode.Usage)
            {
                // Shown at the field, together with what the user typed.
                error = e.Message;
                return null;
            }
        });
        row.Refuse(error, text);
    }
}

/// <summary>The settings below one heading of a file.</summary>
public sealed class OtherSettingGroup
{
    internal OtherSettingGroup(string file, string section, bool showsFile)
    {
        File = file;
        Section = section;
        Title = !showsFile ? section : section.Length == 0 ? file : $"{section} ({file})";
    }

    internal string File { get; }
    internal string Section { get; }

    /// <summary>Empty if the file has no headings.</summary>
    public string Title { get; }

    public ObservableCollection<OtherSettingRow> Rows { get; } = new();

    /// <summary>What a screen reader reads out for the group.</summary>
    public override string ToString() => Title;
}

/// <summary>One setting. Every change is saved at once.</summary>
public sealed class OtherSettingRow : ObservableObject
{
    private readonly OtherDetailViewModel page;
    private OtherSetting setting;
    private string? refusedText;
    private string error = "";

    internal OtherSettingRow(OtherDetailViewModel page, OtherSetting setting)
    {
        this.page = page;
        this.setting = setting;
        ToggleCommand = new Command(() => page.SaveAsync(this, this.setting, IsOn ? "aus" : "an"));
    }

    internal string Key => setting.Key;

    public string Label => setting.Label;

    /// <summary>For readers of the guide of the mod: it uses the name in the file.</summary>
    public string KeyText => $"Name in der Datei: {setting.Key}";

    /// <summary>What a screen reader reads out for the row.</summary>
    public override string ToString() => Label;

    public bool IsSwitch => setting.Kind == OtherSetting.KindBool;
    public bool IsChoice => setting.Kind == OtherSetting.KindChoice;
    public bool IsText => !IsSwitch && !IsChoice;
    public bool IsOn => setting.Value == "true";
    public bool IsFree { get; private set; }

    public IReadOnlyList<string> Choices => setting.ChoiceNames;

    /// <summary>The value as text. Setting it saves; a refused text stays to be corrected.</summary>
    public string Text
    {
        get => refusedText ?? setting.Kind switch
        {
            OtherSetting.KindNumber => setting.Value.Replace('.', ','),
            // The file may have it in other capitals.
            OtherSetting.KindChoice => setting.ChoiceNames[setting.Choices.TakeWhile(c => !c.Equals(setting.Value, StringComparison.OrdinalIgnoreCase)).Count()],
            _ => setting.Value,
        };
        set
        {
            if (value != null && value != Text)
                _ = page.SaveAsync(this, setting, IsChoice ? setting.Choices[setting.ChoiceNames.ToList().IndexOf(value)] : value);
        }
    }

    public string Error { get => error; private set => Set(ref error, value); }

    /// <summary>Explanation and allowed values.</summary>
    public string Hint
    {
        get
        {
            string limits = setting switch
            {
                { Min: double min, Max: double max } => $"{Texts.Number(min)} bis {Texts.Number(max)}.",
                // "At least 0" explains nothing.
                { Min: double min and > 0 } => $"Mindestens {Texts.Number(min)}.",
                _ => "",
            };
            return string.Join(" ", new[] { setting.Help, setting.Label == setting.Key ? "" : limits }.Where(t => t.Length > 0));
        }
    }

    public Command ToggleCommand { get; }

    internal void Update(OtherSetting next, bool isFree)
    {
        // Without a change nothing is raised: that would undo what is being typed.
        if (isFree == IsFree && next.Choices.SequenceEqual(setting.Choices) && next.ChoiceNames.SequenceEqual(setting.ChoiceNames)
            && next with { Choices = setting.Choices, ChoiceNames = setting.ChoiceNames } == setting)
            return;
        setting = next;
        IsFree = isFree;
        Raise("");
    }

    internal void Refuse(string problem, string text)
    {
        Error = problem;
        refusedText = problem.Length > 0 ? text : null;
        Raise(nameof(Text), nameof(IsOn));
    }
}
