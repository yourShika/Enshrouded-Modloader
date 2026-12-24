using System.Collections.ObjectModel;
using Esl.Core;

namespace Esl.ViewModels;

/// <summary>Create, copy, rename, reset and choose profiles of the shown target.</summary>
public sealed class ProfilesViewModel : PageViewModel
{
    private static readonly Choice Empty = new("", "Leer, alle Mods aus");

    private ProfileRow? selected;
    private string selectedId = "";
    private string newName = "";
    private IReadOnlyList<Choice> templates = Array.Empty<Choice>();
    private Choice template = Empty;

    internal ProfilesViewModel(ShellViewModel shell) : base(shell, "Profile") => CreateCommand = new Command(Create, oneAtATime: true);

    public ObservableCollection<ProfileRow> Rows { get; } = new();

    public ProfileRow? SelectedRow
    {
        get => selected;
        set
        {
            if (value == null)
                return;
            selectedId = value.Id;
            Set(ref selected, value);
        }
    }

    public string NewName
    {
        get => newName;
        set
        {
            if (Set(ref newName, value ?? ""))
                Raise(nameof(CanCreate));
        }
    }

    public bool CanCreate => NewName.Trim().Length > 0;

    public IReadOnlyList<Choice> Templates { get => templates; private set => Set(ref templates, value); }

    public Choice Template { get => template; set => Set(ref template, value ?? Empty); }

    public Command CreateCommand { get; }

    internal override Action Read(TargetState state) => () =>
    {
        NotReady = state.Profiles.Count == 0 ? "Noch keine Profile. Sie entstehen, wenn du den Modloader oder eine Mod installierst." : "";
        List<Choice> offered = Profiles.Templates.Where(t => t.Side == state.Install.Side).Select(t => new Choice(t.Id, t.Name)).Append(Empty).ToList();
        if (!Templates.SequenceEqual(offered))
        {
            Templates = offered;
            Template = offered[0];
        }
        Rows.Sync(state.Profiles, (row, p) => row.Id == p.Id, p => new ProfileRow(this, p.Id), (row, p) => row.Update(p, p.Id == state.Active?.Id, state));
        selected = Rows.FirstOrDefault(r => r.Id == selectedId) ?? Rows.FirstOrDefault(r => r.IsActive);
        Raise(nameof(SelectedRow));
    };

    internal Task Run(Func<Installation, string> work)
    {
        Installation install = Shell.State!.Install;
        return Shell.RunAsync("Profil wird geändert …", () =>
        {
            string done = work(install);
            return () => Shell.Show(done, Tone.Good);
        });
    }

    internal void AskReset(ProfileRow row) => Shell.Ask($"„{row.Name}“ zurücksetzen?",
        "Schalter und Einstellungen dieses Profils gehen auf den Stand nach der Installation zurück. Der jetzige Stand kommt vorher in eine Sicherung.", "Zurücksetzen",
        () => Run(install => $"„{row.Name}“ ist zurückgesetzt. Der alte Stand liegt in der Sicherung {Profiles.Reset(install, row.Id)}."), isDangerous: true);

    internal Task Use(ProfileRow row) => Shell.UseProfile(row.Id, row.Name);

    /// <summary>Selects a profile that was just made.</summary>
    internal string Select(Profile profile)
    {
        selectedId = profile.Id;
        return $"Das Profil „{profile.Name}“ ist angelegt.";
    }

    private async Task Create()
    {
        string name = NewName;
        string? from = Template.Id.Length > 0 ? Template.Id : null;
        await Run(install => Select(Profiles.Create(install, name, from)));
        if (Shell.Message?.Tone != Tone.Problem)
            NewName = "";
    }
}

public sealed class ProfileRow : ObservableObject
{
    private readonly ProfilesViewModel page;

    internal ProfileRow(ProfilesViewModel page, string id)
    {
        this.page = page;
        Id = id;
        UseCommand = new Command(() => page.Use(this));
        CopyCommand = new Command(() => page.Run(install => page.Select(Profiles.Copy(install, Id, $"{Name} (Kopie)"))), oneAtATime: true);
        ResetCommand = new Command(() => page.AskReset(this));
    }

    internal string Id { get; }

    /// <summary>What a screen reader reads out for the row.</summary>
    public override string ToString() => Name;

    /// <summary>Setting it renames the profile.</summary>
    public string EditedName
    {
        get => Name;
        set
        {
            if (value != null && value != Name)
                _ = Rename(value);
        }
    }

    public string Name { get; private set; } = "";
    public string ModsText { get; private set; } = "";
    public bool IsActive { get; private set; }
    public bool IsInactive => !IsActive;

    public Command UseCommand { get; }
    public Command CopyCommand { get; }
    public Command ResetCommand { get; }

    internal void Update(Profile profile, bool isActive, TargetState state)
    {
        Name = profile.Name;
        IsActive = isActive;
        List<string> missing = profile.MissingMods(state.Mods);
        ModsText = profile.EnabledMods.Count == 0 ? "Keine Mods"
            : string.Join(", ", profile.EnabledMods.Select(m => state.NameOf(m) + (missing.Contains(m) ? " (nicht installiert)" : "")).Order());
        Raise("");
    }

    private async Task Rename(string name)
    {
        await page.Run(install =>
        {
            Profiles.Rename(install, Id, name);
            return $"Das Profil heißt jetzt „{name.Trim()}“.";
        });
        // A refused name goes back to the old one.
        Raise(nameof(EditedName));
    }
}
