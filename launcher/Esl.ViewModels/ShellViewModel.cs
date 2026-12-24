using Esl.Core;

namespace Esl.ViewModels;

/// <summary>
/// The window: target, start and stop, navigation, messages and questions. All real work is done by
/// Esl.Core in the background, one action after the other.
/// </summary>
public sealed class ShellViewModel : ObservableObject
{
    internal const string ChangedBy = "launcher";

    private readonly string dataRoot;
    private readonly LauncherSettings settings;
    private readonly Dictionary<Side, Target> targets = new() { [Side.Client] = new Target(Side.Client), [Side.Server] = new Target(Side.Server) };
    private readonly PageViewModel[] allPages;
    private readonly SemaphoreSlim turn = new(1, 1);

    private Side side;
    private PageViewModel selectedPage;
    private TargetState? state;
    private IReadOnlyList<Choice> profiles = Array.Empty<Choice>();
    private Message? message;
    private Question? question;
    private string busyText = "";
    private string seenStamp = "";
    private int refreshNumber;
    private int pending;
    private bool isShowing;
    private bool isPolling;
    private bool isStopping;
    private bool isRestarting;

    public ShellViewModel(IDesktop desktop) : this(desktop, Steam.InstalledPath, Installation.DefaultDataRoot) { }

    internal ShellViewModel(IDesktop desktop, string? steamPath, string dataRoot)
    {
        Desktop = desktop;
        SteamPath = steamPath;
        this.dataRoot = dataRoot;
        settings = new LauncherSettings(dataRoot);
        side = settings.Side;

        Mods = new ModsViewModel(this);
        Settings = new SettingsViewModel(this);
        Exclusions = new ExclusionsViewModel(this);
        Permissions = new PermissionsViewModel(this);
        ProfileList = new ProfilesViewModel(this);
        Packages = new PackagesViewModel(this);
        Others = new OthersViewModel(this);
        Log = new LogViewModel(this);
        Diagnosis = new DiagnosisViewModel(this);
        allPages = new PageViewModel[] { Mods, Settings, Exclusions, Permissions, ProfileList, Packages, Others, Log, Diagnosis };
        selectedPage = Mods;

        SelectClientCommand = new Command(() => SelectSide(Side.Client));
        SelectServerCommand = new Command(() => SelectSide(Side.Server));
        ChooseFolderCommand = new Command(ChooseFolder);
        UseSteamFolderCommand = new Command(() => UseFolder(""));
        ShowFolderCommand = new Command(() => Desktop.ShowFolder(Folder));
        StartCommand = new Command(Start, oneAtATime: true);
        StartWithoutModsCommand = new Command(StartWithoutMods, oneAtATime: true);
        StopCommand = new Command(Stop);
        RestartCommand = new Command(Restart);
        KillCommand = new Command(AskKill);
        RefreshCommand = new Command(RefreshAsync);
        CloseMessageCommand = new Command(() => Message = null);
    }

    public ModsViewModel Mods { get; }
    public SettingsViewModel Settings { get; }
    public ExclusionsViewModel Exclusions { get; }
    public PermissionsViewModel Permissions { get; }
    public ProfilesViewModel ProfileList { get; }
    public PackagesViewModel Packages { get; }
    public OthersViewModel Others { get; }
    public LogViewModel Log { get; }
    public DiagnosisViewModel Diagnosis { get; }

    public Command SelectClientCommand { get; }
    public Command SelectServerCommand { get; }
    public Command ChooseFolderCommand { get; }
    public Command UseSteamFolderCommand { get; }
    public Command ShowFolderCommand { get; }
    public Command StartCommand { get; }
    public Command StartWithoutModsCommand { get; }
    public Command StopCommand { get; }
    public Command RestartCommand { get; }
    public Command KillCommand { get; }
    public Command RefreshCommand { get; }
    public Command CloseMessageCommand { get; }

    public string Version { get; } = $"Version {typeof(ShellViewModel).Assembly.GetName().Version?.ToString(3)}";

    // --- target ---

    public bool IsClient => side == Side.Client;
    public bool IsServer => side == Side.Server;
    public string TargetTitle => side.Title();
    public bool HasInstall => Current.Install != null;
    public string Folder => Current.Install?.Root ?? "Kein Ordner gewählt";
    /// <summary>Why there is no folder, and what to do.</summary>
    public string FolderProblem => HasInstall ? ""
        : IsOwnFolder ? $"Der gewählte Ordner wurde nicht gefunden: {settings.FolderOf(side)}"
        : $"In deiner Steam-Bibliothek ist er nicht zu finden. Wähle den Ordner, in dem „{(IsServer ? "enshrouded_server.exe" : "enshrouded.exe")}“ liegt.";
    /// <summary>True if the user chose another folder than the one that Steam names.</summary>
    public bool IsOwnFolder => settings.FolderOf(side).Length > 0;
    public string BuildText => Current.Install == null ? "" : Current.Install.BuildText;

    public string LoaderText => state switch
    {
        null => "",
        { Proxy: ProxyState.Missing } => "nicht installiert",
        { Proxy: ProxyState.Foreign } => "fremde „dinput8.dll“ im Weg",
        { IsCoreMissing: true } => "unvollständig",
        { Mode.On: false } => "aus",
        _ => "an",
    };

    public string RunText => state switch
    {
        null => "",
        { Phase: ServerPhase.Starting } => "startet noch",
        { Phase: ServerPhase.Stopping } => "wird beendet",
        { Phase: ServerPhase.NotManaged } => "läuft, aber nicht von hier gestartet",
        { IsRunning: true } => "läuft",
        _ => "läuft nicht",
    };

    public Tone RunTone => state switch
    {
        { Phase: ServerPhase.Starting or ServerPhase.Stopping or ServerPhase.NotManaged } => Tone.Attention,
        { IsRunning: true } => Tone.Good,
        _ => Tone.Neutral,
    };

    // --- profile ---

    public IReadOnlyList<Choice> Profiles
    {
        get => profiles;
        private set
        {
            // The same list again would only make the selection flicker.
            if (!profiles.SequenceEqual(value))
                Set(ref profiles, value);
        }
    }

    public bool HasProfiles => Profiles.Count > 0;

    /// <summary>The active profile. Choosing another one applies from the next start.</summary>
    public Choice? SelectedProfile
    {
        get => state?.Active is Profile active ? new Choice(active.Id, active.Name) : null;
        set
        {
            if (!isShowing && value != null && value.Id != state?.Active?.Id)
                _ = UseProfile(value.Id, value.Name);
        }
    }

    // --- start and stop ---

    public string StartText => IsServer ? "_Server starten" : "_Mit Profil starten";
    /// <summary>The server has buttons to start or to stop, never both.</summary>
    public bool ShowsStop => IsServer && state is { IsRunning: true };
    public bool ShowsStart => !ShowsStop;
    public bool CanStart => state is { IsRunning: false } && !isRestarting;
    /// <summary>With a profile it needs the loader.</summary>
    public bool CanStartWithProfile => CanStart && state is { Proxy: ProxyState.Ours or ProxyState.Off, Active: not null };
    public bool CanStop => state?.Phase == ServerPhase.Running && !isStopping;
    public bool CanKill => state?.Phase is ServerPhase.Starting or ServerPhase.Running or ServerPhase.Stopping;

    public string StopText => isStopping || state?.Phase == ServerPhase.Stopping ? "Server wird beendet …"
        : state?.Phase == ServerPhase.Starting ? "Server startet noch" : "_Geordnet stoppen";

    // --- pages ---

    public IReadOnlyList<PageViewModel> Pages => allPages.Where(p => p.IsFor(side)).ToList();

    public PageViewModel SelectedPage
    {
        get => selectedPage;
        set
        {
            if (value != null && !isShowing && Set(ref selectedPage, value))
                _ = RefreshAsync();
        }
    }

    // --- messages ---

    public Message? Message
    {
        get => message;
        private set
        {
            Set(ref message, value);
            Raise(nameof(HasMessage));
        }
    }

    public bool HasMessage => Message != null;

    public Question? Question
    {
        get => question;
        private set
        {
            Set(ref question, value);
            Raise(nameof(HasQuestion), nameof(HasNoQuestion));
        }
    }

    public bool HasQuestion => Question != null;
    public bool HasNoQuestion => Question == null;

    public string BusyText
    {
        get => busyText;
        private set
        {
            Set(ref busyText, value);
            Raise(nameof(IsBusy));
        }
    }

    public bool IsBusy => BusyText.Length > 0;

    internal IDesktop Desktop { get; }

    internal string? SteamPath { get; }

    /// <summary>What was read last; null without an installation.</summary>
    internal TargetState? State => state;

    private Target Current => targets[side];

    /// <summary>Finds both installations and shows the target of the last time. Called once.</summary>
    public async Task StartAsync()
    {
        await RunAsync("Installationen werden gesucht …", () =>
        {
            Dictionary<Side, Installation?> found = targets.Keys.ToDictionary(s => s, FindInstall);
            return () =>
            {
                foreach ((Side at, Installation? install) in found)
                    targets[at].Use(install);
            };
        });
        if (Current.Install == null && targets[Other].Install != null && settings.FolderOf(side).Length == 0)
            await SelectSide(Other);
    }

    /// <summary>Called every two seconds: reads again only if a file, the process or the server changed.</summary>
    public async Task PollAsync()
    {
        if (pending > 0 || isPolling || state == null)
            return;
        TargetState shown = state;
        PageViewModel page = selectedPage;
        Target target = Current;
        string stamp;
        isPolling = true;
        try
        {
            stamp = await Task.Run(() => StampOf(target, page, shown));
        }
        finally
        {
            isPolling = false;
        }
        if (stamp != seenStamp && pending == 0 && shown == state && page == selectedPage)
            await RefreshAsync();
    }

    /// <summary>
    /// Waits for changes of files that are still being made. False if a restart of the server would be cut
    /// in half; a message says so. The game and the server go on running when the window closes.
    /// </summary>
    public async Task<bool> PrepareToCloseAsync()
    {
        if (isRestarting)
        {
            Show("Der Server wird gerade neu gestartet. Bitte warte, bis er wieder startet.", Tone.Attention);
            return false;
        }
        while (pending > 0)
            await Task.Delay(20);
        return true;
    }

    /// <summary>For errors that nobody expected: shown, and the window goes on.</summary>
    public void Report(Exception e) => Show(Failure(e), Tone.Problem);

    /// <summary>
    /// Runs work in the background after everything that was started before. The action it returns runs where
    /// the window lives. A refusal is shown as a message. The page is read again in any case.
    /// </summary>
    internal async Task RunAsync(string busy, Func<Action?> work)
    {
        ++pending;
        Message = null;
        await turn.WaitAsync();
        try
        {
            BusyText = busy;
            Action? show = await Task.Run(work);
            show?.Invoke();
        }
        catch (Exception e)
        {
            Show(Failure(e), Tone.Problem);
        }
        finally
        {
            BusyText = "";
            turn.Release();
            --pending;
        }
        await RefreshAsync();
    }

    internal void Show(string text, Tone tone) => Message = new Message(text, tone);

    /// <summary>Reports a change that the loader reads only at a start.</summary>
    internal void ShowForNextStart(string text) => Show(state?.IsRunning == true
        ? $"{text} Neustart erforderlich: Der {side.Title()} läuft gerade." : text, state?.IsRunning == true ? Tone.Attention : Tone.Good);

    internal void Ask(string title, string text, string yesLabel, Func<Task> yes, bool isDangerous = false)
    {
        Question? asked = null;
        asked = Question = new Question(title, text, yesLabel, isDangerous,
            new Command(() =>
            {
                // The second click of a double click: the question is answered already.
                if (Question != asked)
                    return Task.CompletedTask;
                Question = null;
                return yes();
            }),
            new Command(() => Question = null));
    }

    internal Task UseProfile(string id, string name)
    {
        Installation install = state!.Install;
        List<string> missing = state.Profiles.FirstOrDefault(p => p.Id == id)?.MissingMods(state.Mods) ?? new List<string>();
        string notInstalled = missing.Count > 0 ? $" Nicht installiert: {string.Join(", ", missing)}." : "";
        // The user may have started without mods before and not think of it any more.
        string switchedOn = state.Mode.On ? "" : " Eigene Mods sind damit wieder eingeschaltet.";
        return RunAsync("Profil wird gewählt …", () =>
        {
            ModeSwitch.UseProfile(install, id, ChangedBy);
            return () => ShowForNextStart($"Das Profil „{name}“ gilt ab dem nächsten Start.{notInstalled}{switchedOn}");
        });
    }

    /// <summary>
    /// Item names are written by Loot Magnet on the client. The server has none of its own, so its pages use
    /// those of the client on the same PC.
    /// </summary>
    internal ItemCatalog ReadItemNames(Installation fallback) => ItemCatalog.Read(targets[Side.Client].Install ?? fallback);

    internal async Task RefreshAsync()
    {
        int number = ++refreshNumber;
        Target target = Current;
        PageViewModel page = selectedPage;
        ++pending;
        try
        {
            TargetState? next = null;
            Action? show = null;
            string stamp = "";
            if (target.Install != null)
            {
                await Task.Run(() =>
                {
                    next = target.Read();
                    // Before reading the page: what changes in between is read again.
                    stamp = StampOf(target, page, next);
                    show = page.Read(next);
                });
            }
            // Said once, so also if this reading is out of date already.
            if (next is { CutOff.Recovered.Length: > 0 })
                Show(string.Join(" ", new[] { Message?.Text, next.CutOff.Recovered }.OfType<string>()), Message?.Tone == Tone.Problem ? Tone.Problem : Tone.Attention);
            if (number != refreshNumber)
                return;
            seenStamp = stamp;
            ShowState(next, show);
        }
        catch (Exception e)
        {
            if (number == refreshNumber)
                Show(Failure(e), Tone.Problem);
        }
        finally
        {
            --pending;
        }
    }

    /// <summary>For the tests: waits until nothing runs any more.</summary>
    internal async Task Settled()
    {
        while (pending > 0 || isStopping)
            await Task.Delay(5);
    }

    private Side Other => side == Side.Client ? Side.Server : Side.Client;

    private static string Failure(Exception e) => e switch
    {
        EslException known => known.Message,
        IOException or UnauthorizedAccessException => $"Dateizugriff fehlgeschlagen: {FileErrors.TextOf(e)}",
        _ => $"Interner Fehler: {e.GetType().Name}: {e.Message}",
    };

    private static string StampOf(Target target, PageViewModel page, TargetState shown)
    {
        Installation install = shown.Install;
        IEnumerable<string> files = new[] { "status.json", "mode.json", "ledger.json", "quarantine.json", "journal.json" }.Select(install.State)
            .Concat(shown.Profiles.Select(p => Path.Combine(install.ProfilesDirectory, p.Id + ".json")))
            .Append(install.ProfilesDirectory).Append(install.ProxyPath).Append(install.CorePath).Concat(page.WatchedFiles(shown));
        return string.Join("|", files.Select(f => new FileInfo(f)).Select(f => f.Exists ? $"{f.LastWriteTimeUtc.Ticks},{f.Length}" : $"{Directory.GetLastWriteTimeUtc(f.FullName).Ticks}"))
            + target.Look();
    }

    private void ShowState(TargetState? next, Action? show)
    {
        isShowing = true;
        try
        {
            state = next;
            Profiles = next?.Profiles.Select(p => new Choice(p.Id, p.Name)).ToList() ?? new List<Choice>();
            show?.Invoke();
        }
        finally
        {
            isShowing = false;
        }
        Raise(nameof(HasInstall), nameof(Folder), nameof(FolderProblem), nameof(IsOwnFolder), nameof(BuildText), nameof(LoaderText), nameof(RunText), nameof(RunTone),
            nameof(HasProfiles), nameof(SelectedProfile), nameof(CanStart), nameof(CanStartWithProfile));
        RaiseServer();
    }

    private void RaiseServer() => Raise(nameof(ShowsStop), nameof(ShowsStart), nameof(CanStop), nameof(CanKill), nameof(StopText), nameof(CanStart), nameof(CanStartWithProfile));

    // --- actions ---

    private Installation? FindInstall(Side wanted)
    {
        string folder = settings.FolderOf(wanted);
        if (folder.Length == 0)
            folder = Steam.Find(SteamPath).FirstOrDefault(i => i.Side == wanted)?.Folder ?? "";
        try
        {
            return folder.Length > 0 && Installation.Open(folder, dataRoot) is { } install && install.Side == wanted ? install : null;
        }
        catch (EslException)
        {
            // A chosen folder that is gone. The page without a folder says so.
            return null;
        }
    }

    private async Task SelectSide(Side next)
    {
        if (side == next)
        {
            // The switch in the window may have moved already.
            Raise(nameof(IsClient), nameof(IsServer));
            return;
        }
        side = next;
        state = null;
        Message = null;
        settings.RememberSide(next);
        isShowing = true;
        Raise(nameof(IsClient), nameof(IsServer), nameof(TargetTitle), nameof(StartText), nameof(Pages));
        isShowing = false;
        if (!selectedPage.IsFor(next))
            selectedPage = Mods;
        Raise(nameof(SelectedPage));
        await RefreshAsync();
    }

    private async Task ChooseFolder()
    {
        if (Desktop.AskFolder($"Ordner von Enshrouded wählen ({side.Title()})") is string folder)
            await UseFolder(folder);
    }

    /// <summary>Another folder, or the one of Steam if it is empty.</summary>
    private async Task UseFolder(string folder)
    {
        Side wanted = side;
        Side found = side;
        await RunAsync("Ordner wird geprüft …", () =>
        {
            Installation? install = folder.Length > 0 ? Installation.Open(folder, dataRoot) : null;
            found = install?.Side ?? wanted;
            settings.SetFolder(found, folder);
            install ??= FindInstall(wanted);
            return () =>
            {
                targets[found].Use(install);
                if (found != wanted)
                    Show($"In diesem Ordner liegt der {found.Title()}.", Tone.Neutral);
            };
        });
        if (found != side)
        {
            Message? kept = Message;
            await SelectSide(found);
            Message ??= kept;
        }
    }

    private async Task Start()
    {
        if (state?.Active is not Profile profile)
            return;
        Installation install = state.Install;
        List<string> remarks = new();
        await RunAsync("Der Start wird geprüft …", () =>
        {
            remarks = GameStart.Remarks(install, profile);
            return null;
        });
        if (remarks.Count > 0)
            Ask("Vor dem Start", string.Join("\n\n", remarks), "Trotzdem starten", StartNow);
        else
            await StartNow();

        Task StartNow() => RunAsync("Wird gestartet …", () =>
        {
            NewStart(install).WithProfile(profile.Id);
            return () => Show(IsServer ? $"Der Server startet mit dem Profil „{profile.Name}“."
                : $"Steam startet das Spiel mit dem Profil „{profile.Name}“.", Tone.Good);
        });
    }

    private async Task StartWithoutMods()
    {
        if (Current.Install is not Installation install)
            return;
        await RunAsync("Wird gestartet …", () =>
        {
            string text = NewStart(install).WithoutMods();
            return () => Show(text, Tone.Neutral);
        });
    }

    private GameStart NewStart(Installation install) => new(install, ChangedBy) { OpenUri = Desktop.OpenUri };

    private Task Stop() => StopThen(server => () => Show("Der Server ist beendet.", Tone.Good));

    private Task Restart()
    {
        isRestarting = !isStopping;
        return StopThen(server =>
        {
            server.Start();
            return () => Show("Der Server startet neu.", Tone.Good);
        });
    }

    /// <summary>
    /// Waiting for the end takes up to 90 seconds, so it does not take a turn: the window stays usable. A
    /// second click does nothing here, and Esl.Core sends one signal only, whoever asks.
    /// </summary>
    private async Task StopThen(Func<ServerControl, Action> next)
    {
        if (isStopping || Current.Server is not ServerControl server)
            return;
        isStopping = true;
        Message = null;
        RaiseServer();
        try
        {
            (await Task.Run(() =>
            {
                server.Stop(ServerControl.DefaultStopTimeout);
                return next(server);
            }))();
        }
        catch (Exception e)
        {
            Show(Failure(e), Tone.Problem);
        }
        finally
        {
            isStopping = false;
            isRestarting = false;
        }
        await RefreshAsync();
    }

    private void AskKill()
    {
        if (Current.Server is not ServerControl server)
            return;
        Ask("Server sofort beenden?", "Der Server speichert dabei nicht. Alles seit dem letzten Speichern kann verloren gehen. Versuche es zuerst mit „Geordnet stoppen“.",
            "Sofort beenden", () => RunAsync("Der Server wird beendet …", () =>
            {
                server.Kill();
                return () => Show("Der Server wurde sofort beendet. Der letzte Spielstand kann fehlen.", Tone.Attention);
            }), isDangerous: true);
    }
}
