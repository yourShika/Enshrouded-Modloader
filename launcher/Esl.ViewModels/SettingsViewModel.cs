using System.Collections.ObjectModel;
using Esl.Core;

namespace Esl.ViewModels;

/// <summary>The settings of one mod in the active profile, generated from its esl.settings.json.</summary>
public sealed class SettingsViewModel : PageViewModel
{
    private string mod = "";
    private string shownFor = "";
    private string appliesText = "";
    private string profileText = "";
    private bool showsAdvanced;
    private ServerLimitsViewModel? limits;
    private string[] watched = Array.Empty<string>();

    internal SettingsViewModel(ShellViewModel shell) : base(shell, "Einstellungen") { }

    /// <summary>When a change counts.</summary>
    public string AppliesText { get => appliesText; private set => Set(ref appliesText, value); }

    /// <summary>Empty as long as there is only one profile.</summary>
    public string ProfileText { get => profileText; private set => Set(ref profileText, value); }

    public ObservableCollection<SettingRow> Fields { get; } = new();
    /// <summary>Settings that most users never need.</summary>
    public ObservableCollection<SettingRow> AdvancedFields { get; } = new();
    public bool HasAdvanced => AdvancedFields.Count > 0;
    public bool ShowsAdvanced { get => showsAdvanced; set => Set(ref showsAdvanced, value); }

    /// <summary>What counts for all players; only for the server part of Loot Magnet.</summary>
    public ServerLimitsViewModel? Limits
    {
        get => limits;
        private set
        {
            if (Set(ref limits, value))
                Raise(nameof(HasLimits));
        }
    }

    public bool HasLimits => Limits != null;

    internal void Choose(string id) => mod = id;

    /// <summary>What: the things that every profile has of its own.</summary>
    internal static string ProfileHint(TargetState state, string what) =>
        state.Active is Profile profile && state.Profiles.Count > 1 ? $"Gilt für das Profil „{profile.Name}“. Andere Profile behalten ihre eigenen {what}." : "";

    internal override Action Read(TargetState state)
    {
        string chosen = mod;
        if (state.Active is not Profile profile)
            return () => NotReady = "Es gibt noch kein Profil.";
        if (state.Mods.All(m => m.Id != chosen || m.Manifest?.SettingsFile == null))
            return () => NotReady = "Diese Mod hat keine Einstellungen.";
        ServerLimits? forAll = null;
        if (chosen == ServerPermissions.ModId)
        {
            if (PlayersViewModel.WhyUnreadable(state, profile) is { Length: > 0 } reason)
                return () => NotReady = reason;
            forAll = new ServerPermissions(state.Install, profile.Id).Limits();
        }
        List<(SettingField Field, string Note)> fields = Settings.Read(state.Install, profile.Id, chosen)
            .Select(f => (f, Settings.SameKeyNote(state.Install, profile.Id, chosen, f))).ToList();
        string folder = state.Install.ConfigOf(profile.Id, chosen);
        return () =>
        {
            Show(chosen, state, profile, fields);
            Limits = forAll == null ? null : Limits ?? new ServerLimitsViewModel(Shell.ModDetail.Players);
            Limits?.Update(forAll!);
            watched = fields.Select(f => f.Field.File).Distinct().Select(f => Path.Combine(folder, f)).ToArray();
        };
    }

    // The loot menu in the game changes the same files.
    internal override IEnumerable<string> WatchedFiles(TargetState state) => watched;

    private void Show(string chosen, TargetState state, Profile profile, List<(SettingField Field, string Note)> fields)
    {
        NotReady = "";
        string where = Shell.IsServer ? "auch auf dem laufenden Server" : "auch im laufenden Spiel";
        string applies = state.IsProfileUnknown
            ? $"Änderungen werden von selbst gespeichert. {state.Install.Side.Subject()} läuft, aber ESL Loader kann nicht sehen, mit welchem Profil. Ist es „{profile.Name}“, gelten sie sofort, sonst ab dem nächsten Start damit."
            : $"Änderungen werden von selbst gespeichert und gelten sofort, {where}.";
        AppliesText = state.RunningOther is (_, string running)
            ? $"Änderungen werden von selbst gespeichert. {state.Install.Side.Subject()} läuft noch mit dem Profil „{running}“, deshalb gelten sie erst ab dem nächsten Start."
            : fields.All(f => f.Field.Live) ? applies : $"{applies} Wo erst ein Neustart nötig ist, steht es dabei.";
        ProfileText = ProfileHint(state, "Einstellungen");
        // Another mod can have fields of the same name.
        string target = $"{Shell.IsServer}/{profile.Id}/{chosen}";
        if (target != shownFor)
        {
            Fields.Clear();
            AdvancedFields.Clear();
            ShowsAdvanced = false;
        }
        shownFor = target;
        Sync(Fields, false);
        Sync(AdvancedFields, true);
        Raise(nameof(HasAdvanced));

        void Sync(ObservableCollection<SettingRow> rows, bool advanced) => rows.Sync(fields.Where(f => f.Field.Advanced == advanced).ToList(),
            (row, f) => row.Key == f.Field.Key && row.File == f.Field.File, f => new SettingRow(this, chosen, f.Field), (row, f) => row.Update(f.Field, f.Note));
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
                // The page shows the new value and says when it counts. A message is only for what the user has to do.
                return saved.Live || !state.IsRunning ? null : () => Shell.ShowForNextStart($"„{row.Label}“ ist gespeichert.");
            }
            catch (EslException e) when (e.Code == ExitCode.Usage)
            {
                // Shown at the field, together with what the user typed.
                error = row.WithoutLabel(e.Message);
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
    private SettingLook look;
    private string? refusedText;
    private string error = "";

    internal SettingRow(SettingsViewModel page, string mod, SettingField field)
    {
        this.page = page;
        Mod = mod;
        this.field = field;
        look = new SettingLook(field);
        ToggleCommand = new Command(() => page.SaveAsync(this, IsOn ? "aus" : "an"));
        ResetCommand = new Command(() => page.SaveAsync(this, Settings.ToText(this.field.Default)));
    }

    /// <summary>Not the chosen mod: that one changes before the rows of the next one are there.</summary>
    internal string Mod { get; }
    internal string File => field.File;
    internal string Key => field.Key;

    public string Label => look.Label;

    /// <summary>What a screen reader reads out for the row.</summary>
    public override string ToString() => Label;

    // Exactly one of them is true.
    public bool IsSwitch => field.Type == "bool";
    public bool IsChoice => field.Type == "enum";
    public bool IsKey => field.Type == "key";
    public bool IsNumber => look.Step > 0;
    public bool IsText => !IsSwitch && !IsChoice && !IsKey && !IsNumber;

    public bool IsOn => field.ValueText == "true";

    public IReadOnlyList<Choice> Choices => look.Choices;
    public Choice? SelectedChoice
    {
        get => Choices.FirstOrDefault(c => c.Id == field.ValueText);
        set
        {
            if (value != null && value.Id != field.ValueText)
                _ = page.SaveAsync(this, value.Id);
        }
    }

    /// <summary>The name of the key as the mods write it. The window gives the one that was pressed.</summary>
    public string KeyName
    {
        get => field.ValueText;
        set
        {
            if (!Settings.KeyNames.Contains(value))
                Refuse(KeyTexts.WhyNot(value), "");
            else if (value != field.ValueText)
                _ = page.SaveAsync(this, value);
            else
                Refuse("", "");
        }
    }

    public string KeyText => KeyTexts.NameOf(field.ValueText);

    public double Minimum => field.Min ?? 0;
    public double Maximum => field.Max ?? 0;
    public double Step => look.Step;
    public string Unit => look.Unit;
    public double Number
    {
        get => SettingLook.NumberOf(field.ValueText) ?? Minimum;
        set
        {
            if (value != Number)
                _ = page.SaveAsync(this, SettingLook.TextOf(value));
        }
    }

    /// <summary>The value as text. Setting it saves; a refused text stays to be corrected.</summary>
    public string Text
    {
        get => refusedText ?? Shown(field.ValueText);
        set
        {
            if (value != null && value != Text)
                _ = page.SaveAsync(this, value);
        }
    }

    public string Error { get => error; private set => Set(ref error, value); }

    /// <summary>Something that works and is perhaps not wanted: another mod uses the same key.</summary>
    public string Note { get; private set; } = "";

    public bool IsChanged => field.ValueText != Settings.ToText(field.Default);

    /// <summary>Explanation, default and when a change takes effect, if that is not at once.</summary>
    public string Hint
    {
        get
        {
            List<string> parts = new() { look.Help };
            if (IsChoice && look.MeaningOf(field.ValueText) is { Length: > 0 } meaning)
                parts.Add(meaning);
            if (IsText && field.Min != null && field.Max != null)
                parts.Add($"{Texts.Number(field.Min.Value)} bis {Texts.Number(field.Max.Value)}.");
            if (IsChanged && Shown(Settings.ToText(field.Default)) is { Length: > 0 } normal)
                parts.Add($"Vorgabe: {normal}.");
            if (!field.Live && !field.Help.Contains("Neustart", StringComparison.Ordinal))
                parts.Add($"Gilt erst nach einem Neustart {(page.Shell.IsServer ? "des Servers" : "des Spiels")}.");
            return string.Join(" ", parts.Where(p => p.Length > 0));
        }
    }

    public Command ToggleCommand { get; }
    public Command ResetCommand { get; }

    internal void Update(SettingField next, string note)
    {
        // Without a change nothing is raised: that would undo what is being typed.
        if (note == Note && next.ValueText == field.ValueText && next.Values.SequenceEqual(field.Values) && Settings.ToText(next.Default) == Settings.ToText(field.Default)
            && next with { Value = field.Value, Default = field.Default, Values = field.Values } == field)
            return;
        look = new SettingLook(next);
        field = next;
        Note = note;
        Raise("");
    }

    internal void Refuse(string problem, string text)
    {
        Error = problem;
        refusedText = problem.Length > 0 && IsText ? text : null;
        // Whatever the control shows, it goes back to what is saved.
        Raise("");
    }

    /// <summary>The refusals of the core name the field; here they stand next to it.</summary>
    internal string WithoutLabel(string message)
    {
        string label = $"„{field.Label}“: ";
        return message.StartsWith(label, StringComparison.Ordinal) ? message[label.Length..] : message;
    }

    private string Shown(string value) => field.Type switch
    {
        "bool" => value == "true" ? "an" : "aus",
        "enum" => look.NameOf(value),
        "key" => KeyTexts.NameOf(value),
        "int" or "float" when SettingLook.NumberOf(value) is double number => IsNumber ? $"{Texts.Number(number)} {Unit}".TrimEnd() : Texts.Number(number),
        _ => value,
    };
}
