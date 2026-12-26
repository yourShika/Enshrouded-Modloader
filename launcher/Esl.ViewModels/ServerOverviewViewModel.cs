using System.Collections.ObjectModel;
using System.ComponentModel;
using Esl.Core;

namespace Esl.ViewModels;

/// <summary>
/// The dedicated server at a glance: how to get one, its first settings, facts, how friends join and the saved
/// states of the world. State, start and stop are in the bar of the window.
/// </summary>
public sealed class ServerOverviewViewModel : PageViewModel
{
    private bool needsSetUp;
    private bool hasFacts;
    private string newName = "";
    private string nameError = "";
    private ServerTrouble? trouble;
    private string serverName = "";
    private int slots;
    private string portText = "";
    private string gameVersion = "";
    private string difficulty = "";
    private string searchText = "";
    private string offlineText = "";
    private string lanText = "";
    private string outside = "";
    private Notice? joinProblem;

    internal ServerOverviewViewModel(ShellViewModel shell) : base(shell, "Übersicht")
    {
        Backups = new WorldBackupsViewModel(shell);
        InstallCommand = new Command(Install, oneAtATime: true);
        SetUpCommand = new Command(SetUp, oneAtATime: true);
        LogCommand = new Command(() => Shell.Help.Show(Shell.Help.Log));
        ServerLogCommand = new Command(ShowServerLog);
        SettingsCommand = new Command(() => Shell.GoTo(Shell.ServerSettings));
        RolesCommand = new Command(() => Shell.GoTo(Shell.ServerRoles));
        CopyNameCommand = new Command(() =>
        {
            Shell.Desktop.CopyText(ServerName, isSecret: false);
            Shell.Show("Der Name des Servers ist kopiert.", Tone.Good);
        });
        // The bar counts the minutes and asks for the players.
        shell.PropertyChanged += FollowTheBar;
    }

    public WorldBackupsViewModel Backups { get; }

    // --- one of these is shown ---

    public override bool WorksWithoutInstall => true;

    /// <summary>There is no server on this PC, or the chosen folder is gone.</summary>
    public bool IsMissing => !Shell.HasInstall;

    /// <summary>The program is there, but it has no settings yet.</summary>
    public bool NeedsSetUp { get => needsSetUp; private set => Set(ref needsSetUp, value); }

    /// <summary>The settings can be read, so there is something to say about the server.</summary>
    public bool HasFacts { get => hasFacts; private set => Set(ref hasFacts, value); }

    // --- no server ---

    public string MissingText => Shell.IsOwnFolder ? Shell.FolderProblem
        : "Auf einem eigenen Server läuft eure Welt weiter, auch wenn du selbst nicht spielst. Das Programm dafür heißt „Enshrouded Dedicated Server“ und ist bei Steam kostenlos. Hast du es schon auf diesem PC, wähle einfach seinen Ordner.";

    public Command InstallCommand { get; }

    // --- first settings ---

    public string NewName
    {
        get => newName;
        set
        {
            if (Set(ref newName, value ?? ""))
                NameError = "";
        }
    }

    public string NameError { get => nameError; private set => Set(ref nameError, value); }

    public Command SetUpCommand { get; }

    // --- something is wrong ---

    /// <summary>Why the server went off or will not start; null if nothing is known against it.</summary>
    public ServerTrouble? Trouble
    {
        get => trouble;
        private set
        {
            trouble = value;
            Raise(nameof(Trouble), nameof(HasTrouble));
        }
    }

    public bool HasTrouble => Trouble != null;

    public Command SettingsCommand { get; }
    public Command RolesCommand { get; }
    /// <summary>The log of the server itself. The one in the help is about the mods.</summary>
    public Command ServerLogCommand { get; }

    // --- facts ---

    public string ServerName { get => serverName; private set => Set(ref serverName, value); }

    public string PlayersText => Shell.PlayersText.Length > 0 ? Shell.PlayersText.Replace("Spielern", "").Trim()
        : Shell.State?.Phase is ServerPhase.Running or ServerPhase.NotManaged ? $"Nicht bekannt, Platz für {slots}" : $"Platz für {slots}";

    public string RunText => Shell.State switch
    {
        { Phase: ServerPhase.Starting } => "Startet …",
        { Phase: ServerPhase.Stopping } => "Wird gestoppt …",
        { IsRunning: true, Since: null } => "Läuft",
        { IsRunning: true } running => $"Läuft {Texts.Since(running.Since, DateTime.UtcNow)}",
        _ => "Aus",
    };

    public string PortText { get => portText; private set => Set(ref portText, value); }
    public string GameVersion { get => gameVersion; private set => Set(ref gameVersion, value); }
    public string Difficulty { get => difficulty; private set => Set(ref difficulty, value); }

    /// <summary>The bar has the button for it only while it is the usual way.</summary>
    public bool CanStartWithoutMods => Shell is { ShowsStart: true, IsSetUp: true, IsSwitchedOff: false };

    public Command LogCommand { get; }

    // --- how friends join ---

    /// <summary>Second step: what to look for in the list of servers.</summary>
    public string SearchText { get => searchText; private set => Set(ref searchText, value); }

    /// <summary>Third step: one row per role with its password.</summary>
    public ObservableCollection<JoinRoleRow> Roles { get; } = new();
    public bool HasNoRoles => Roles.Count == 0;

    /// <summary>Why nobody can see the server although it runs; empty if nothing is known against it.</summary>
    public string OfflineText { get => offlineText; private set => Set(ref offlineText, value); }

    /// <summary>What router and Windows have to allow.</summary>
    public string Outside { get => outside; private set => Set(ref outside, value); }

    /// <summary>The address of this PC at home, which the router asks for.</summary>
    public string LanText { get => lanText; private set => Set(ref lanText, value); }

    /// <summary>Nobody else can join at all with these settings.</summary>
    public Notice? JoinProblem
    {
        get => joinProblem;
        private set
        {
            Set(ref joinProblem, value);
            Raise(nameof(HasJoinProblem));
        }
    }

    public bool HasJoinProblem => JoinProblem != null;

    public Command CopyNameCommand { get; }

    /// <summary>The tests put invented addresses in.</summary>
    internal Func<Installation, JoinInfo> ReadJoin { get; set; } = JoinInfo.Of;

    internal override Action ReadWithoutInstall() => () =>
    {
        NotReady = "";
        NeedsSetUp = HasFacts = false;
        Trouble = null;
        Backups.Hide();
        RaiseBar();
        Raise(nameof(IsMissing), nameof(MissingText));
    };

    internal override Action Read(TargetState state)
    {
        Installation install = state.Install;
        ServerSettings settings = ServerConfig.Read(install);
        string version = ServerConfig.GameVersion(install);
        JoinInfo join = ReadJoin(install);
        ServerTrouble? found = TroubleOf(state, settings);
        bool isOffline = state.Phase == ServerPhase.Running && !new ServerControl(install).IsOnline();
        bool isReadable = settings.Exists && settings.Problem.Length == 0;
        Action showBackups = Backups.Read(state, settings);
        return () =>
        {
            NotReady = !settings.Exists && state.IsRunning ? "Der Server läuft und legt gerade seine Einstellungen an. Gleich steht hier mehr." : "";
            NeedsSetUp = !settings.Exists && !state.IsRunning;
            HasFacts = isReadable;
            Trouble = found;
            ServerName = settings.Name;
            slots = settings.SlotCount;
            PortText = settings.QueryPort.ToString(System.Globalization.CultureInfo.InvariantCulture);
            GameVersion = version.Length > 0 ? version : "Unbekannt";
            Difficulty = ServerConfig.FindChoice(ServerConfig.Presets, settings.Preset)?.Label ?? settings.Preset;
            SearchText = $"Dort suchen sie nach „{settings.Name}“ und wählen den Server aus.";
            Roles.Sync(settings.Roles, (row, role) => row.Name == role.Name, role => new JoinRoleRow(Shell, role.Name), (row, role) => row.Update(role));
            OfflineText = isOffline ? "Der Server ist noch nicht mit Steam verbunden. Solange steht er nicht in der Liste." : "";
            Outside = join.Problem.Length > 0 ? "" : join.Outside;
            LanText = join.Problem.Length > 0 || join.LanAddresses.Count == 0 ? ""
                : $"Der Router fragt dabei nach der Adresse dieses PCs in deinem Heimnetz: {string.Join(" oder ", join.LanAddresses)}";
            JoinProblem = join.Problem.Length > 0 ? new Notice(join.Problem, Tone.Attention, "Einstellungen öffnen", SettingsCommand) : null;
            showBackups();
            RaiseBar();
            Raise(nameof(IsMissing), nameof(MissingText), nameof(HasNoRoles));
        };
    }

    internal override IEnumerable<string> WatchedFiles(TargetState state)
    {
        ServerSettings settings = ServerConfig.Read(state.Install);
        List<string> files = new() { ServerConfig.PathOf(state.Install), WorldBackups.DirectoryOf(state.Install), settings.SaveDirectory };
        // Its own log says when it is connected.
        if (OfflineText.Length > 0)
            files.Add(Path.Combine(settings.LogDirectory, "enshrouded_server.log"));
        return files;
    }

    /// <summary>The reasons are only named if they are known. Without one the user gets a way to find out.</summary>
    private static ServerTrouble? TroubleOf(TargetState state, ServerSettings settings)
    {
        if (settings.Problem.Length > 0)
            return new ServerTrouble(state.Ended != null ? "Der Server ist von selbst ausgegangen" : "Die Einstellungen des Servers sind beschädigt",
                $"„{ServerConfig.FileName}“ ist nicht lesbar. Darin stehen seine Einstellungen. Hast du die Datei von Hand geändert, nimm die letzte Änderung zurück. Oder lösche sie: Dann kannst du den Server hier neu einrichten. Er bekommt dabei neue Passwörter, Spielstände werden nicht gelöscht.",
                Array.Empty<string>(), Tone.Problem) { ShowsFolder = true };
        if (!settings.Exists || state.IsRunning || (state.Ended == null && settings.Problems.Count == 0))
            return null;
        bool isAboutRoles(string problem) => problem.Contains("Rolle", StringComparison.Ordinal) || problem.Contains("reserviert", StringComparison.Ordinal);
        List<string> reasons = settings.Problems.Concat(state.Ended?.Reasons ?? Array.Empty<string>()).ToList();
        bool hasReasons = reasons.Count > 0;
        bool hasMods = state.Mode.On && state.Active is { EnabledMods.Count: > 0 };
        return new ServerTrouble(
            state.Ended != null ? "Der Server ist von selbst ausgegangen" : "Der Server geht nach dem Start wahrscheinlich gleich wieder aus",
            hasReasons ? "Wahrscheinlich liegt es daran:"
                : "Warum, weiß ESL Loader nicht. In den Einstellungen des Servers ist kein Fehler zu sehen."
                    + (hasMods ? " Starte ihn einmal ohne Mods: Bleibt er dann an, liegt es an einer Mod." : ""),
            reasons, state.Ended != null ? Tone.Problem : Tone.Attention)
        {
            ShowsSettings = settings.Problems.Any(p => !isAboutRoles(p)),
            ShowsRoles = settings.Problems.Any(isAboutRoles),
            ShowsStartWithoutMods = !hasReasons && hasMods,
            ShowsLog = !hasReasons,
        };
    }

    private Task Install() => Shell.RunAsync("Steam wird geöffnet …", () =>
    {
        try
        {
            Shell.Desktop.OpenUri(Steam.ServerInstallUri);
        }
        catch (Win32Exception e)
        {
            throw new EslException(ExitCode.StartFailed, $"Steam konnte nicht geöffnet werden: {e.Message}", e);
        }
        return () => Shell.Show("Bestätige die Installation in Steam. Ist der Server fertig geladen, erscheint er hier von selbst.", Tone.Neutral);
    });

    private Task SetUp()
    {
        if (Shell.State?.Install is not Installation install)
            return Task.CompletedTask;
        string wanted = NewName;
        NameError = "";
        return Shell.RunAsync("Server wird eingerichtet …", () =>
        {
            try
            {
                ServerConfig.CreateDefault(install, wanted);
            }
            catch (EslException e) when (e.Code == ExitCode.Usage)
            {
                return () => NameError = e.Message;
            }
            return () =>
            {
                NewName = "";
                Shell.Show("Dein Server ist eingerichtet. Jetzt kannst du ihn unten starten.", Tone.Good);
            };
        });
    }

    private void ShowServerLog()
    {
        if (Shell.State?.Install is not Installation install)
            return;
        string folder = ServerConfig.Read(install).LogDirectory;
        Shell.Desktop.ShowFolder(Directory.Exists(folder) ? folder : install.Root);
    }

    private void FollowTheBar(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ShellViewModel.StateTitle) or nameof(ShellViewModel.PlayersText))
            RaiseBar();
    }

    private void RaiseBar() => Raise(nameof(RunText), nameof(PlayersText), nameof(CanStartWithoutMods));
}

/// <summary>Something that keeps the server from running, and the buttons that help.</summary>
public sealed record ServerTrouble(string Title, string Text, IReadOnlyList<string> Reasons, Tone Tone)
{
    public bool ShowsSettings { get; init; }
    public bool ShowsRoles { get; init; }
    public bool ShowsStartWithoutMods { get; init; }
    public bool ShowsLog { get; init; }
    public bool ShowsFolder { get; init; }
}

/// <summary>A role as a friend needs it: its password and what it is good for.</summary>
public sealed class JoinRoleRow : ObservableObject
{
    private string password = "";
    private string rights = "";

    internal JoinRoleRow(ShellViewModel shell, string name)
    {
        Name = name;
        CopyCommand = new Command(() =>
        {
            shell.Desktop.CopyText(Password, isSecret: true);
            shell.Show($"Das Passwort der Rolle „{Name}“ ist kopiert.", Tone.Good);
        });
    }

    public string Name { get; }

    public string Password
    {
        get => password;
        private set
        {
            if (Set(ref password, value))
                Raise(nameof(HasPassword));
        }
    }

    public bool HasPassword => Password.Length > 0;

    /// <summary>What somebody with this role may do, in a few words.</summary>
    public string Rights { get => rights; private set => Set(ref rights, value); }

    public Command CopyCommand { get; }

    /// <summary>What a screen reader reads out for the row. Never the password.</summary>
    public override string ToString() => Name;

    internal void Update(Role role)
    {
        Password = role.Password;
        Rights = RightsOf(role);
    }

    internal static string RightsOf(Role role)
    {
        List<string> may = new();
        if (role.CanEditBase)
            may.Add("Basen bauen");
        if (role.CanExtendBase)
            may.Add("Flammenaltäre setzen");
        if (role.CanEditWorld)
            may.Add("die Welt verändern");
        if (role.CanAccessInventories)
            may.Add("Truhen benutzen");
        if (role.CanKickBan)
            may.Add("Spieler bannen");
        return may.Count switch
        {
            0 => "Darf nichts verändern",
            5 => "Darf alles",
            1 => $"Darf {may[0]}",
            _ => $"Darf {string.Join(", ", may.SkipLast(1))} und {may[^1]}",
        };
    }
}
