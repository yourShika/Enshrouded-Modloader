using System.Collections.ObjectModel;
using Esl.Core;

namespace Esl.ViewModels;

/// <summary>The settings of one mod in the active profile, generated from its esl.settings.json.</summary>
public sealed class SettingsViewModel : PageViewModel
{
    private IReadOnlyList<Choice> mods = Array.Empty<Choice>();
    private Choice? selectedMod;
    private string shownFor = "";
    private string profileText = "";
    private string[] watched = Array.Empty<string>();

    internal SettingsViewModel(ShellViewModel shell) : base(shell, "Einstellungen") { }

    /// <summary>Installed mods that have settings.</summary>
    public IReadOnlyList<Choice> Mods { get => mods; private set => Set(ref mods, value); }

    public Choice? SelectedMod
    {
        get => selectedMod;
        set
        {
            if (value != null && Set(ref selectedMod, value))
                _ = Shell.RefreshAsync();
        }
    }

    public string ProfileText { get => profileText; private set => Set(ref profileText, value); }

    public ObservableCollection<SettingRow> Fields { get; } = new();
    /// <summary>Settings that most users never need.</summary>
    public ObservableCollection<SettingRow> AdvancedFields { get; } = new();
    public bool HasAdvanced => AdvancedFields.Count > 0;

    internal void Choose(string mod) => selectedMod = new Choice(mod, mod);

    internal override Action Read(TargetState state)
    {
        List<Choice> found = state.Mods.Where(m => m.Manifest?.SettingsFile != null).Select(m => new Choice(m.Id, m.Manifest!.Name)).ToList();
        Choice? chosen = found.FirstOrDefault(m => m.Id == selectedMod?.Id) ?? found.FirstOrDefault();
        if (chosen == null || state.Active is not Profile profile)
            return () => Show(found, null, "", new List<SettingField>(), found.Count == 0 ? "Keine installierte Mod hat Einstellungen." : "Es gibt noch kein Profil.");
        List<SettingField> fields = Settings.Read(state.Install, profile.Id, chosen.Id);
        string folder = state.Install.ConfigOf(profile.Id, chosen.Id);
        return () =>
        {
            Show(found, chosen, profile.Name, fields, "");
            watched = fields.Select(f => f.File).Distinct().Select(f => Path.Combine(folder, f)).ToArray();
        };
    }

    // The loot menu in the game changes the same files.
    internal override IEnumerable<string> WatchedFiles(TargetState state) => watched;

    private void Show(List<Choice> found, Choice? chosen, string profile, List<SettingField> fields, string notReady)
    {
        if (!Mods.SequenceEqual(found))
            Mods = found;
        selectedMod = chosen;
        Raise(nameof(SelectedMod));
        NotReady = notReady;
        ProfileText = profile.Length == 0 ? "" : $"Gilt für das Profil „{profile}“. Andere Profile behalten ihre Einstellungen.";
        // Another mod can have fields of the same name.
        string target = $"{Shell.TargetTitle}/{Shell.SelectedProfile?.Id}/{chosen?.Id}";
        if (target != shownFor)
        {
            Fields.Clear();
            AdvancedFields.Clear();
        }
        shownFor = target;
        Sync(Fields, false);
        Sync(AdvancedFields, true);
        Raise(nameof(HasAdvanced));

        void Sync(ObservableCollection<SettingRow> rows, bool advanced) => rows.Sync(fields.Where(f => f.Advanced == advanced).ToList(),
            (row, field) => row.Key == field.Key && row.File == field.File, field => new SettingRow(this, chosen!.Id, field), (row, field) => row.Update(field));
    }

    internal async Task SaveAsync(SettingRow row, string text)
    {
        TargetState state = Shell.State!;
        string error = "";
        await Shell.RunAsync("Wird gespeichert …", () =>
        {
            Profile profile = state.RequireProfile();
            try
            {
                SettingField saved = Settings.Set(state.Install, profile.Id, row.Mod, row.Key, text);
                string note = Settings.SameKeyNote(state.Install, profile.Id, row.Mod, saved);
                return () =>
                {
                    string done = $"Gespeichert: {saved.Label} – {SettingRow.Shown(saved)}. {note}".TrimEnd();
                    if (saved.Live)
                        Shell.Show(done, note.Length > 0 ? Tone.Attention : Tone.Good);
                    else
                        Shell.ShowForNextStart(done);
                };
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

/// <summary>One setting. Every change is saved at once.</summary>
public sealed class SettingRow : ObservableObject
{
    private readonly SettingsViewModel page;
    private SettingField field;
    private string? refusedText;
    private string error = "";

    internal SettingRow(SettingsViewModel page, string mod, SettingField field)
    {
        this.page = page;
        Mod = mod;
        this.field = field;
        ToggleCommand = new Command(() => page.SaveAsync(this, IsOn ? "aus" : "an"));
        ResetCommand = new Command(() => page.SaveAsync(this, Settings.ToText(this.field.Default)));
    }

    /// <summary>Not the selected mod: that one changes before the rows of the next one are there.</summary>
    internal string Mod { get; }
    internal string File => field.File;
    internal string Key => field.Key;

    public string Label => field.Label;

    /// <summary>What a screen reader reads out for the row.</summary>
    public override string ToString() => Label;

    public bool IsSwitch => field.Type == "bool";
    public bool IsChoice => field.Type is "enum" or "key";
    public bool IsText => !IsSwitch && !IsChoice;

    public IReadOnlyList<string> Choices
    {
        get
        {
            IReadOnlyList<string> known = field.Type == "key" ? Settings.KeyNames : field.Values;
            // An old file can hold a value that is not offered any more; it must not look empty.
            return known.Contains(field.ValueText) ? known : known.Prepend(field.ValueText).ToList();
        }
    }

    public bool IsOn => field.ValueText == "true";

    /// <summary>The value as text. Setting it saves; a refused text stays to be corrected.</summary>
    public string Text
    {
        get => refusedText ?? (field.Type == "float" ? field.ValueText.Replace('.', ',') : field.ValueText);
        set
        {
            if (value != null && value != Text)
                _ = page.SaveAsync(this, value);
        }
    }

    public string Error { get => error; private set => Set(ref error, value); }

    public bool IsChanged => field.ValueText != Settings.ToText(field.Default);

    /// <summary>Explanation, allowed range, default and when a change takes effect.</summary>
    public string Hint
    {
        get
        {
            List<string> parts = new();
            if (field.Help.Length > 0)
                parts.Add(field.Help);
            if (field.Min != null && field.Max != null)
                parts.Add($"{Texts.Number(field.Min.Value)} bis {Texts.Number(field.Max.Value)}.");
            if (IsChanged && Settings.ToText(field.Default).Length > 0)
                parts.Add($"Vorgabe: {Shown(field with { Value = field.Default })}.");
            if (!field.Live)
                parts.Add("Gilt nach einem Neustart.");
            return string.Join(" ", parts);
        }
    }

    public Command ToggleCommand { get; }
    public Command ResetCommand { get; }

    internal static string Shown(SettingField field) => field.Type switch
    {
        "bool" => field.ValueText == "true" ? "an" : "aus",
        "float" => field.ValueText.Replace('.', ','),
        _ => field.ValueText,
    };

    internal void Update(SettingField next)
    {
        field = next;
        Raise("");
    }

    internal void Refuse(string problem, string text)
    {
        Error = problem;
        refusedText = problem.Length > 0 ? text : null;
        Raise(nameof(Text), nameof(IsOn));
    }
}
