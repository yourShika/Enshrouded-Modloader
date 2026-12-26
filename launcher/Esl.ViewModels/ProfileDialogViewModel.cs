using Esl.Core;

namespace Esl.ViewModels;

/// <summary>A new profile, or the name and the mods of an existing one.</summary>
public sealed class ProfileDialogViewModel : DialogViewModel
{
    private readonly TargetState state;
    private readonly Profile? edited;

    private ProfileDialogViewModel(ShellViewModel shell, TargetState state, Profile? edited, string name) : base(shell, edited == null ? "Neues Profil" : "Profil bearbeiten")
    {
        this.state = state;
        this.edited = edited;
        Name = name;
        // A new one starts like the present one.
        Profile? like = edited ?? state.Active;
        List<ProfileModRow> rows = state.Mods.Where(m => m.Manifest != null).Select(m => new ProfileModRow(m.Id, m.Manifest!.Name, like?.IsEnabled(m.Id) ?? false)).ToList();
        // Only an existing profile can name mods that are gone. They stay until the user takes them out.
        if (edited != null)
            rows.AddRange(edited.EnabledMods.Except(rows.Select(r => r.Id)).Select(m => new ProfileModRow(m, state.Mods.Any(c => c.Id == m) ? m : $"{m} (nicht installiert)", true)));
        Mods = rows.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public string Name { get; set; }

    public IReadOnlyList<ProfileModRow> Mods { get; }

    public string Hint => "Jedes Profil merkt sich eigene Einstellungen." + (edited == null && state.Active is Profile like ? $" Am Anfang sind es die von „{like.Name}“{(state.Install.Side == Side.Server ? ", auch die Auswahl der Spieler" : "")}." : "");

    public override string AcceptText => edited == null ? "Anlegen" : "Speichern";

    /// <summary>The only profile cannot be deleted.</summary>
    public override string ExtraText => edited != null && state.Profiles.Count > 1 ? "Profil löschen …" : "";

    internal static Task OpenNew(ShellViewModel shell)
    {
        TargetState state = shell.State!;
        return shell.RunAsync("Einen Moment …", () =>
        {
            string name = Profiles.SuggestName(state.Install);
            return () => shell.Open(new ProfileDialogViewModel(shell, state, null, name));
        });
    }

    internal static void OpenActive(ShellViewModel shell)
    {
        if (shell.State is { Active: Profile active } state)
            shell.Open(new ProfileDialogViewModel(shell, state, active, active.Name));
    }

    protected override Task AcceptAsync()
    {
        string name = Name;
        List<string> mods = Mods.Where(m => m.IsOn).Select(m => m.Id).ToList();
        return edited == null ? RunAsync("Profil wird angelegt …", () => Create(name, mods)) : RunAsync("Profil wird gespeichert …", () => Save(edited, name, mods));
    }

    protected override Task ExtraAsync()
    {
        Shell.Ask($"Profil „{edited!.Name}“ löschen?", "Seine Einstellungen kommen vorher in eine Sicherung. Die Mods bleiben installiert.", "Löschen", () => RunAsync("Profil wird gelöscht …", () =>
        {
            Profiles.Delete(state.Install, edited.Id, ShellViewModel.ChangedBy);
            string next = edited.Id == state.Active?.Id && Profiles.Active(state.Install) is Profile active ? $" Jetzt gilt „{active.Name}“." : "";
            return () =>
            {
                Close();
                Shell.Show($"Das Profil „{edited.Name}“ ist gelöscht.{next}", Tone.Good);
            };
        }), isDangerous: true);
        return Task.CompletedTask;
    }

    private Action Create(string name, List<string> mods)
    {
        RequireFreeName(name, null);
        Profile made = Profiles.Create(state.Install, name, mods, state.Active?.Id);
        string obstacle = "";
        try
        {
            ModeSwitch.UseProfile(state.Install, made.Id, ShellViewModel.ChangedBy);
        }
        catch (EslException e)
        {
            // The profile is there; only the loader is missing.
            obstacle = e.Message;
        }
        return () =>
        {
            Close();
            if (obstacle.Length > 0)
                Shell.Show($"Das Profil „{made.Name}“ ist angelegt. {obstacle}", Tone.Attention);
            else
                Shell.ShowForNextStart($"Das Profil „{made.Name}“ ist angelegt und ausgewählt.{(state.Mode.On ? "" : ShellViewModel.SwitchedOnAgain)}");
        };
    }

    // Two with one name could not be told apart in the list.
    private void RequireFreeName(string name, string? own)
    {
        if (Profiles.List(state.Install).FirstOrDefault(p => p.Id != own && p.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase)) is Profile other)
            throw new EslException(ExitCode.Usage, $"Ein Profil „{other.Name}“ gibt es schon. Bitte nimm einen anderen Namen.");
    }

    private Action Save(Profile profile, string name, List<string> mods)
    {
        if (name.Trim() != profile.Name)
            RequireFreeName(name, profile.Id);
        Profiles.Rename(state.Install, profile.Id, name);
        try
        {
            Profiles.SetMods(state.Install, profile.Id, mods);
        }
        catch
        {
            // All or nothing.
            Profiles.Rename(state.Install, profile.Id, profile.Name);
            throw;
        }
        return () =>
        {
            Close();
            Shell.ShowForNextStart($"Das Profil „{name.Trim()}“ ist gespeichert.");
        };
    }
}

/// <summary>One mod in the dialog. Nothing is written before the user accepts.</summary>
public sealed class ProfileModRow
{
    internal ProfileModRow(string id, string name, bool isOn)
    {
        Id = id;
        Name = name;
        IsOn = isOn;
    }

    internal string Id { get; }
    public string Name { get; }
    public bool IsOn { get; set; }

    /// <summary>What a screen reader reads out for the row.</summary>
    public override string ToString() => Name;
}
