using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using Esl.Core;

namespace Esl.ViewModels;

/// <summary>Who may do what on the server: one password per role.</summary>
public sealed class ServerRolesViewModel : ServerFileViewModel
{
    private RoleRow? newRole;

    internal ServerRolesViewModel(ShellViewModel shell) : base(shell, "Rollen")
    {
        AddAdminCommand = Add(RoleTemplate.Admin);
        AddFriendCommand = Add(RoleTemplate.Friend);
        AddGuestCommand = Add(RoleTemplate.Guest);
        AddVisitorCommand = Add(RoleTemplate.Visitor);
        AddOwnCommand = Add(RoleTemplate.Own);

        Command Add(RoleTemplate template) => new(() => AddAsync(template), oneAtATime: true);
    }

    public ObservableCollection<RoleRow> Roles { get; } = new();

    /// <summary>The role that was just added. The page scrolls to it, so that it can be named.</summary>
    public RoleRow? NewRole { get => newRole; private set => Set(ref newRole, value); }

    public ObservableCollection<BannedRow> Banned { get; } = new();
    public bool HasNoBanned => Banned.Count == 0;

    public Command AddAdminCommand { get; }
    public Command AddFriendCommand { get; }
    public Command AddGuestCommand { get; }
    public Command AddVisitorCommand { get; }
    public Command AddOwnCommand { get; }

    private protected override void Show(ServerSettings settings)
    {
        Roles.Sync(settings.Roles, (row, role) => row.Key == role.Name, role => new RoleRow(this, role, settings.SlotCount), (row, role) => row.Update(role, settings.SlotCount));
        CountNames();
        Banned.Sync(settings.Banned, (row, player) => row.Player == player, player => new BannedRow(this, player), (_, _) => { });
        Raise(nameof(HasNoBanned));
    }

    private protected override void DropInputs()
    {
        foreach (RoleRow role in Roles)
            role.DropInputs();
    }

    /// <summary>A file that was written by hand can have two roles of one name. The rows stand in the order of the file.</summary>
    internal void CountNames()
    {
        Dictionary<string, int> seen = new();
        foreach (RoleRow row in Roles)
            row.Count(seen[row.Key] = seen.GetValueOrDefault(row.Key) + 1, Roles.Any(other => other != row && other.Key == row.Key));
    }

    private async Task AddAsync(RoleTemplate template)
    {
        string name = "";
        string refusal = await SaveAsync(install =>
        {
            name = ServerConfig.AddRole(install, template).Name;
            return ($"Neue Rolle „{name}“ mit eigenem Passwort. Du kannst sie jetzt umbenennen.", null);
        });
        if (refusal.Length > 0)
            Shell.Show(refusal, Tone.Problem);
        NewRole = null;
        NewRole = Roles.FirstOrDefault(r => r.Key == name);
    }
}

/// <summary>One role. Every change is saved at once.</summary>
public sealed class RoleRow : ObservableObject
{
    private readonly ServerRolesViewModel page;
    private Meant meant;
    private IReadOnlyList<Choice> slotChoices = Array.Empty<Choice>();
    private string rightsError = "";

    internal RoleRow(ServerRolesViewModel page, Role role, int slots)
    {
        this.page = page;
        meant = new Meant(new RoleEntry(role));
        Name = new SavedInput<string>(role.Name, text => SaveAsync(r => r with { Name = text }, (_, r) => $"Gespeichert: Die Rolle heißt „{r.Name.Trim()}“."));
        Password = new SavedInput<string>(role.Password, text => SaveAsync(r => r with { Password = text },
            (_, r) => r.Password.Length > 0 ? $"Gespeichert: neues Passwort für „{r.Name}“." : $"Gespeichert: „{r.Name}“ ist jetzt ohne Passwort."));
        ReservedSlots = new SavedInput<Choice>(ToSlots(role.ReservedSlots), choice => SaveAsync(r => r with { ReservedSlots = int.Parse(choice.Id) },
            (_, r) => $"Gespeichert: reservierte Plätze für „{r.Name}“, {ToSlots(r.ReservedSlots).Name.ToLowerInvariant()}."));
        Rights = new RightRow[]
        {
            new(this, "Spieler kicken und bannen", "Kicken wirft jemanden nur hinaus. Ein Bann gilt, bis ihn jemand aufhebt.",
                r => r.CanKickBan, (r, on) => r with { CanKickBan = on }),
            new(this, "Truhen und Werkstätten benutzen", "Gemeint sind die in euren Basen. Schatztruhen in der Welt kann jeder öffnen.",
                r => r.CanAccessInventories, (r, on) => r with { CanAccessInventories = on }),
            // The server refuses a role that may change bases but not the world.
            new(this, "Welt außerhalb der Basen verändern", "Zum Beispiel graben, abbauen und abreißen.",
                r => r.CanEditWorld, (r, on) => r with { CanEditWorld = on, CanEditBase = on && r.CanEditBase }),
            new(this, "Basen bauen und umbauen", "Dazu gehört auch, in einer Basis zu graben und etwas abzureißen.",
                r => r.CanEditBase, (r, on) => r with { CanEditBase = on, CanEditWorld = on || r.CanEditWorld }),
            new(this, "Flammenaltäre setzen und aufwerten", "Dazu gehört auch, sie wieder zu entfernen.",
                r => r.CanExtendBase, (r, on) => r with { CanExtendBase = on }),
        };
        CopyCommand = new Command(CopyAsync);
        NewPasswordCommand = new Command(AskNewPassword);
        RemoveCommand = new Command(AskRemove);
        Update(role, slots);
    }

    /// <summary>The name in the file. Without it the row could not find its role again.</summary>
    internal string Key { get; private set; } = "";

    private Role Role => meant.Entry.Role;

    /// <summary>
    /// The role that a change is for. Changes wait for each other: this one goes along with a new name or password
    /// that was saved before, but not with the row if that shows another role meanwhile.
    /// </summary>
    private sealed class Meant
    {
        public Meant(RoleEntry entry) => Entry = entry;

        public RoleEntry Entry { get; set; }
    }

    /// <summary>number: which of the roles with this name, from 1 on.</summary>
    internal void Count(int number, bool hasTwin) => meant.Entry = meant.Entry with { Number = number, HasTwin = hasTwin };

    public SavedInput<string> Name { get; }
    public SavedInput<string> Password { get; }

    /// <summary>What to know about a role without a password.</summary>
    public string Warning => Role.Warning;

    public IReadOnlyList<RightRow> Rights { get; }

    /// <summary>Why the server would not accept a changed right.</summary>
    public string RightsError { get => rightsError; private set => Set(ref rightsError, value); }

    public IReadOnlyList<Choice> SlotChoices { get => slotChoices; private set => Set(ref slotChoices, value); }
    public SavedInput<Choice> ReservedSlots { get; }

    public Command CopyCommand { get; }
    public Command NewPasswordCommand { get; }
    public Command RemoveCommand { get; }

    // What a screen reader calls the inputs: every role has the same ones.
    public string NameLabel => $"Name der Rolle {Key}";
    public string PasswordLabel => $"Passwort der Rolle {Key}";
    public string NewPasswordLabel => $"Neues Passwort für {Key}";
    public string ReservedLabel => $"Reservierte Plätze für {Key}";
    public string RemoveLabel => $"Rolle {Key} entfernen";

    /// <summary>What a screen reader reads out for the row.</summary>
    public override string ToString() => Key;

    internal void Update(Role next, int slots)
    {
        if (Role != next)
        {
            RightsError = "";
            meant = new Meant(new RoleEntry(next));
        }
        Follow(next.Name);
        Name.Update(next.Name);
        Password.Update(next.Password);
        IReadOnlyList<Choice> choices = ServerFileViewModel.Numbers(0, slots, next.ReservedSlots, NoSlots);
        if (!SlotChoices.SequenceEqual(choices))
            SlotChoices = choices;
        ReservedSlots.Update(ToSlots(next.ReservedSlots));
        foreach (RightRow right in Rights)
            right.Update(next);
        Raise(nameof(Warning));
    }

    internal void DropInputs()
    {
        Name.Drop();
        Password.Drop();
        ReservedSlots.Drop();
        RightsError = "";
    }

    /// <summary>Switches a right, and the one that belongs to it. That one is named.</summary>
    internal async Task SwitchAsync(RightRow right)
    {
        bool on = !right.IsOn;
        RightsError = await SaveAsync(r => right.With(r, on), (before, after) =>
            $"Gespeichert: „{right.Label}“ ist für „{after.Name}“ jetzt {(on ? "an" : "aus")}." + (Rights.FirstOrDefault(o => o != right && o.IsOnFor(before) != o.IsOnFor(after)) is not RightRow other ? ""
                : on ? $" „{other.Label}“ gehört dazu und ist jetzt auch an." : $" „{other.Label}“ geht nicht ohne und ist jetzt auch aus."));
    }

    private const string NoSlots = "Keine";

    private static Choice ToSlots(int count) => ServerFileViewModel.ToChoice(count, NoSlots);

    private Task<string> SaveAsync(Func<Role, Role> change, Func<Role, Role, string> done) => SaveAsync(meant, change, done);

    private Task<string> SaveAsync(Meant wanted, Func<Role, Role> change, Func<Role, Role, string> done) => page.SaveAsync(install =>
    {
        (Role before, Role after) = ServerConfig.ChangeRole(install, wanted.Entry, change);
        // Before the page is read again: it finds the row by its name, and the next change its role.
        return (done(before, after), () =>
        {
            wanted.Entry = wanted.Entry with { Role = after };
            if (wanted != meant)
                return;
            RightsError = "";
            Follow(after.Name);
            page.CountNames();
        });
    });

    private void Follow(string name)
    {
        if (Key == name)
            return;
        Key = name;
        Raise(nameof(NameLabel), nameof(PasswordLabel), nameof(NewPasswordLabel), nameof(ReservedLabel), nameof(RemoveLabel));
    }

    /// <summary>Copies what counts. A password that was typed just now is saved first.</summary>
    private async Task CopyAsync()
    {
        await Password.Saving;
        if (Password.Error.Length > 0)
        {
            page.Shell.Show("Nicht kopiert, denn das eingegebene Passwort gilt noch nicht.", Tone.Attention);
        }
        else if (Role.Password.Length == 0)
        {
            page.Shell.Show($"„{Key}“ hat kein Passwort. Beim Beitreten bleibt das Feld leer.", Tone.Neutral);
        }
        else
        {
            try
            {
                page.Shell.Desktop.CopyText(Role.Password, isSecret: true);
                page.Shell.Show($"Das Passwort von „{Key}“ ist kopiert.", Tone.Good);
            }
            catch (ExternalException e)
            {
                page.Shell.Report(e);
            }
        }
    }

    // The old one is lost, and friends may still use it.
    private void AskNewPassword() => AskNewPassword(meant);

    // The file can change while the question is open. The answer is about the role that was asked for.
    private void AskNewPassword(Meant asked) => page.Shell.Ask($"Neues Passwort für „{Key}“?", "Das alte Passwort gilt dann nicht mehr. Alle mit dieser Rolle brauchen das neue.", "Neues Passwort", async () =>
    {
        string refusal = await SaveAsync(asked, r => r with { Password = ServerConfig.NewPassword() }, (_, r) => $"„{r.Name}“ hat ein neues Passwort. Du kannst es jetzt kopieren und weitergeben.");
        if (refusal.Length > 0)
            page.Shell.Show(refusal, Tone.Problem);
        else
            Password.Drop();
    });

    private void AskRemove()
    {
        if (page.Roles.Count == 1)
        {
            page.Shell.Show("Der Server braucht mindestens eine Rolle. Füge zuerst eine andere hinzu.", Tone.Attention);
            return;
        }
        Meant asked = meant;
        page.Shell.Ask($"Rolle „{Key}“ entfernen?", "Mit ihrem Passwort kann dann niemand mehr beitreten.", "Entfernen", async () =>
        {
            string refusal = await page.SaveAsync($"Die Rolle „{asked.Entry.Role.Name}“ ist entfernt.", install => ServerConfig.RemoveRole(install, asked.Entry));
            if (refusal.Length > 0)
                page.Shell.Show(refusal, Tone.Problem);
        }, isDangerous: true);
    }
}

/// <summary>One thing that a role allows or not.</summary>
public sealed class RightRow : ObservableObject
{
    private readonly Func<Role, bool> read;
    private readonly Func<Role, bool, Role> change;
    private bool isOn;
    private string switchName = "";

    internal RightRow(RoleRow row, string label, string help, Func<Role, bool> read, Func<Role, bool, Role> change)
    {
        Label = label;
        Help = help;
        this.read = read;
        this.change = change;
        ToggleCommand = new Command(() => row.SwitchAsync(this), oneAtATime: true);
    }

    public string Label { get; }
    public string Help { get; }
    public bool IsOn { get => isOn; private set => Set(ref isOn, value); }
    /// <summary>For screen readers: every role has the same switches.</summary>
    public string SwitchName { get => switchName; private set => Set(ref switchName, value); }
    public Command ToggleCommand { get; }

    /// <summary>What a screen reader reads out for the row.</summary>
    public override string ToString() => Label;

    internal bool IsOnFor(Role role) => read(role);

    /// <summary>The role with this right on or off, and with what has to follow.</summary>
    internal Role With(Role role, bool on) => change(role, on);

    internal void Update(Role role)
    {
        IsOn = read(role);
        SwitchName = $"{role.Name}: {Label}";
    }
}

/// <summary>A player who may not join any more.</summary>
public sealed class BannedRow
{
    internal BannedRow(ServerRolesViewModel page, BannedPlayer player)
    {
        Player = player;
        UnbanCommand = new Command(async () =>
        {
            string refusal = await page.SaveAsync($"{Name} darf wieder beitreten.", install => ServerConfig.Unban(install, player.Id));
            if (refusal.Length > 0)
                page.Shell.Show(refusal, Tone.Problem);
        }, oneAtATime: true);
    }

    internal BannedPlayer Player { get; }

    public string Name => Player.Name.Length > 0 ? Player.Name : Player.Character.Length > 0 ? Player.Character : "Spieler ohne Namen";

    public string Detail => string.Join(". ", new[]
    {
        Player.Name.Length > 0 && Player.Character.Length > 0 ? $"Name der Figur: {Player.Character}" : "",
        Player.BannedAt is DateTime at ? $"Gebannt am {Texts.Time(at.ToString("o"))}" : "",
    }.Where(t => t.Length > 0));

    public Command UnbanCommand { get; }

    /// <summary>What a screen reader reads out for the row.</summary>
    public override string ToString() => Name;
}
