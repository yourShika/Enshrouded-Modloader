using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Esl.Core;

namespace Esl.ViewModels;

/// <summary>
/// The window: navigation, messages, questions and dialogs. All real work is done by Esl.Core in the
/// background, one action after the other. Start and stop are in ShellViewModel.Start.cs, installing and
/// removing in ShellViewModel.Packages.cs.
/// </summary>
public sealed partial class ShellViewModel : ObservableObject
{
    internal const string ChangedBy = "launcher";
    /// <summary>The user may have switched the mods off before and not think of it any more.</summary>
    internal const string SwitchedOnAgain = " Die Mods sind damit wieder eingeschaltet.";

    private const string GameGroup = "Spiel";
    private const string ServerGroup = "Server";
    private static readonly TimeSpan GoodNewsTime = TimeSpan.FromSeconds(8);

    private readonly string dataRoot;
    private readonly LauncherSettings settings;
    private readonly Dictionary<Side, Target> targets = new() { [Side.Client] = new Target(Side.Client), [Side.Server] = new Target(Side.Server) };
    private readonly SemaphoreSlim turn = new(1, 1);
    private readonly NavEntry serverOthers;

    private Side side;
    private NavEntry selectedEntry;
    private TargetState? state;
    private IReadOnlyList<Choice> profiles = Array.Empty<Choice>();
    private Message? message;
    private long messageTime;
    private Question? question;
    private DialogViewModel? dialog;
    private string busyText = "";
    private string loadProblem = "";
    private string seenStamp = "";
    private string seenFailure = "";
    private Task newestRefresh = Task.CompletedTask;
    private int refreshNumber;
    private int pending;
    private bool isStarted;
    private bool isShowing;
    private bool isPolling;

    public ShellViewModel(IDesktop desktop) : this(desktop, Steam.InstalledPath, Installation.DefaultDataRoot) { }

    internal ShellViewModel(IDesktop desktop, string? steamPath, string dataRoot)
    {
        Desktop = desktop;
        SteamPath = steamPath;
        this.dataRoot = dataRoot;
        settings = new LauncherSettings(dataRoot);
        side = settings.Side;

        Mods = new ModsViewModel(this);
        ModDetail = new ModDetailViewModel(this);
        Others = new OthersViewModel(this);
        OtherDetail = new OtherDetailViewModel(this);
        ServerOverview = new ServerOverviewViewModel(this);
        ServerRoles = new ServerRolesViewModel(this);
        ServerSettings = new ServerSettingsViewModel(this);
        Help = new HelpViewModel(this);

        serverOthers = new NavEntry(Others.Title, Glyphs.OtherLoaders, ServerGroup, Side.Server, Others);
        Entries = new ObservableCollection<NavEntry>
        {
            new(Mods.Title, Glyphs.Mods, GameGroup, Side.Client, Mods),
            new(Others.Title, Glyphs.OtherLoaders, GameGroup, Side.Client, Others),
            new(ServerOverview.Title, Glyphs.Overview, ServerGroup, Side.Server, ServerOverview),
            new(Mods.Title, Glyphs.Mods, ServerGroup, Side.Server, Mods),
            new(ServerRoles.Title, Glyphs.Roles, ServerGroup, Side.Server, ServerRoles),
            new(ServerSettings.Title, Glyphs.Settings, ServerGroup, Side.Server, ServerSettings),
            new(Help.Title, Glyphs.Help, "", null, Help),
        };
        selectedEntry = FirstEntryOf(side);

        SelectClientCommand = new Command(() => SelectSide(Side.Client));
        SelectServerCommand = new Command(() => SelectSide(Side.Server));
        ChooseFolderCommand = new Command(ChooseFolder);
        UseSteamFolderCommand = new Command(() => UseFolder(""));
        ShowOverviewCommand = new Command(() => GoTo(ServerOverview));
        ShowFolderCommand = new Command(() => Desktop.ShowFolder(Folder));
        RefreshCommand = new Command(RefreshAsync);
        CloseMessageCommand = new Command(() => Message = null);

        StartCommand = new Command(Start, oneAtATime: true);
        StartWithModsCommand = new Command(StartWithProfile, oneAtATime: true);
        StartWithoutModsCommand = new Command(StartWithoutMods, oneAtATime: true);
        StopCommand = new Command(Stop);
        RestartCommand = new Command(Restart);
        KillCommand = new Command(AskKill);

        AddModCommand = new Command(AddMod, oneAtATime: true);
        SetUpCommand = new Command(SetUp, oneAtATime: true);
    }

    public ModsViewModel Mods { get; }
    /// <summary>Settings and more of one mod, opened from the list.</summary>
    public ModDetailViewModel ModDetail { get; }
    public OthersViewModel Others { get; }
    /// <summary>One mod of another loader, opened from the list.</summary>
    public OtherDetailViewModel OtherDetail { get; }
    public ServerOverviewViewModel ServerOverview { get; }
    public ServerRolesViewModel ServerRoles { get; }
    public ServerSettingsViewModel ServerSettings { get; }
    public HelpViewModel Help { get; }

    public Command SelectClientCommand { get; }
    public Command SelectServerCommand { get; }
    public Command ChooseFolderCommand { get; }
    public Command UseSteamFolderCommand { get; }
    public Command ShowOverviewCommand { get; }
    public Command ShowFolderCommand { get; }
    public Command RefreshCommand { get; }
    public Command CloseMessageCommand { get; }

    public string Version { get; } = $"Version {typeof(ShellViewModel).Assembly.GetName().Version?.ToString(3)}";

    // --- navigation ---

    /// <summary>Both sides, one below the other, and the help.</summary>
    public ObservableCollection<NavEntry> Entries { get; }

    /// <summary>Choosing an entry of the other side switches to that side. Choosing the present one again leaves an open detail.</summary>
    public NavEntry SelectedEntry
    {
        get => selectedEntry;
        set
        {
            // The list sets null while its entries change.
            if (value == null || isShowing)
                return;
            // What went well belongs to the page that is left. What went wrong stays until the user closes it.
            if (value != selectedEntry && Message?.Tone == Tone.Good)
                Message = null;
            _ = SelectAsync(value);
        }
    }

    /// <summary>The page of the entry. What is really shown is SelectedPage.Shown.</summary>
    public PageViewModel SelectedPage => selectedEntry.Page;

    // --- side and folder ---

    public bool IsClient => side == Side.Client;
    public bool IsServer => side == Side.Server;
    public bool HasInstall => Current.Install != null;
    public string Folder => Current.Install?.Root ?? "Kein Ordner gewählt";
    public string MissingTitle => IsServer ? "Kein Dedicated Server gefunden" : "Enshrouded wurde nicht gefunden";
    /// <summary>For the pages that need a folder. The overview explains the server and how to get one.</summary>
    public string MissingText => IsServer ? "Auf der Seite „Übersicht“ kannst du ihn über Steam installieren oder seinen Ordner wählen." : FolderProblem;
    /// <summary>Why there is no folder, and what to do.</summary>
    public string FolderProblem => HasInstall ? ""
        : IsOwnFolder ? $"Den gewählten Ordner gibt es nicht mehr: {settings.FolderOf(side)}"
        : $"In deiner Steam-Bibliothek ist {(IsServer ? "der Dedicated Server" : "das Spiel")} nicht zu finden. Wähle den Ordner, in dem „{(IsServer ? "enshrouded_server.exe" : "enshrouded.exe")}“ liegt.";
    /// <summary>True if the user chose another folder than the one that Steam names.</summary>
    public bool IsOwnFolder => settings.FolderOf(side).Length > 0;
    public string BuildText => Current.Install == null ? "" : Current.Install.BuildText;

    // --- what the content area shows: one of these ---

    /// <summary>The first reading is not done yet.</summary>
    public bool IsLoading => !isStarted || (HasInstall && state == null && LoadProblem.Length == 0);
    public bool ShowsPage => !IsLoading && !HasLoadProblem && (HasInstall || SelectedPage.WorksWithoutInstall);
    public bool ShowsMissing => !IsLoading && !HasInstall && !SelectedPage.WorksWithoutInstall;
    /// <summary>Why nothing could be read at all.</summary>
    public string LoadProblem { get => loadProblem; private set => Set(ref loadProblem, value); }
    public bool HasLoadProblem => LoadProblem.Length > 0;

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
            if (!isShowing && value != null && state != null && value.Id != state.Active?.Id)
                _ = UseProfile(value.Id, value.Name);
        }
    }

    // --- messages, questions, dialogs ---

    /// <summary>Result of the last action. Good news goes by itself, a problem stays until the user closes it.</summary>
    public Message? Message
    {
        get => message;
        private set
        {
            messageTime = Environment.TickCount64;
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
            Raise(nameof(HasQuestion), nameof(HasNoQuestion), nameof(IsFree));
        }
    }

    public bool HasQuestion => Question != null;
    /// <summary>The dialog can be used. A question can come up on top of it.</summary>
    public bool HasNoQuestion => Question == null;

    public DialogViewModel? Dialog
    {
        get => dialog;
        private set
        {
            Set(ref dialog, value);
            Raise(nameof(HasDialog), nameof(IsFree));
        }
    }

    public bool HasDialog => Dialog != null;

    /// <summary>Nothing lies above the page.</summary>
    public bool IsFree => Question == null && Dialog == null;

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

    internal Side Side => side;

    private Target Current => targets[side];

    /// <summary>Finds both installations and shows the side of the last time. Called once.</summary>
    public async Task StartAsync()
    {
        bool hasServerOthers = false;
        await RunAsync("Spiel und Server werden gesucht …", () =>
        {
            Dictionary<Side, Installation?> found = targets.Keys.ToDictionary(s => s, FindInstall);
            hasServerOthers = found[Side.Server] is Installation server && HasOthers(ForeignScanner.Scan(server));
            return () =>
            {
                foreach ((Side at, Installation? install) in found)
                    targets[at].Use(install);
                isStarted = true;
            };
        });
        ShowServerOthers(hasServerOthers);
        if (Current.Install == null && targets[side.Other()].Install != null && settings.FolderOf(side).Length == 0)
            await SelectAsync(FirstEntryOf(side.Other()));
    }

    /// <summary>Called every two seconds: reads again only if a file, the process or the server changed.</summary>
    public async Task PollAsync()
    {
        if (pending > 0 || isPolling)
            return;
        if (state == null)
        {
            await LookForInstallAsync();
            return;
        }
        TargetState shown = state;
        PageViewModel page = SelectedPage.Shown;
        Target target = Current;
        string stamp;
        isPolling = true;
        try
        {
            stamp = await Task.Run(() => StampOf(target, SelectedPage, shown));
        }
        catch (Exception e) when (e is EslException or IOException or UnauthorizedAccessException)
        {
            // Another program holds a file just now. The next look is in two seconds.
            return;
        }
        finally
        {
            isPolling = false;
        }
        if (pending > 0 || shown != state || page != SelectedPage.Shown)
            return;
        if (stamp != seenStamp)
            await (newestRefresh = ReadAgainAsync(isByClock: true));
        else if (state.Since != null)
            // The minutes go on.
            Raise(nameof(StateTitle));
        _ = AskPlayersAsync();
    }

    /// <summary>Nothing was found: Steam may have installed it in the meantime.</summary>
    private async Task LookForInstallAsync()
    {
        if (!isStarted || HasInstall)
            return;
        Side wanted = side;
        Installation? found;
        isPolling = true;
        try
        {
            // The files are there before Steam is done with them.
            found = await Task.Run(() => Steam.Find(SteamPath).Any(i => i.Side == wanted && !i.Ready) ? null : FindInstall(wanted));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return;
        }
        finally
        {
            isPolling = false;
        }
        if (found == null || pending > 0 || side != wanted || HasInstall)
            return;
        Current.Use(found);
        await RefreshAsync();
    }

    /// <summary>Called by the clock of the window, unless the mouse is over the message.</summary>
    public void CloseOldMessage() => CloseOldMessage(TimeSpan.FromMilliseconds(Environment.TickCount64 - messageTime));

    internal void CloseOldMessage(TimeSpan age)
    {
        if (Message is { Tone: Tone.Good or Tone.Neutral } && age >= GoodNewsTime)
            Message = null;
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
    internal void ShowForNextStart(string text)
    {
        if (state?.IsRunning == true)
            Show($"{text} Das gilt erst, wenn du {(IsServer ? "den Server" : "das Spiel")} neu startest.", Tone.Attention);
        else
            Show(text, Tone.Good);
    }

    /// <summary>Asks before something happens. Can also be asked from a dialog.</summary>
    internal void Ask(string title, string text, string yesLabel, Func<Task> yes, bool isDangerous = false)
    {
        // Never under the mouse of somebody who is just answering another one.
        if (HasQuestion)
            return;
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

    /// <summary>
    /// Opens a dialog. One that is open already stays with what was typed there, unless it is the one to replace:
    /// two clicks can both lead to a dialog before the first one is there.
    /// </summary>
    internal void Open(DialogViewModel next, DialogViewModel? replaced = null)
    {
        if (Dialog == replaced)
            Dialog = next;
    }

    /// <summary>Closes this dialog, but not another one that came after it.</summary>
    internal void CloseDialog(DialogViewModel closed)
    {
        if (Dialog == closed)
            Dialog = null;
    }

    internal Task UseProfile(string id, string name)
    {
        Installation install = state!.Install;
        List<string> missing = state.Profiles.FirstOrDefault(p => p.Id == id)?.MissingMods(state.Mods) ?? new List<string>();
        string notInstalled = missing.Count > 0 ? $" Nicht installiert: {string.Join(", ", missing.Select(state.NameOf))}." : "";
        string switchedOn = state.Mode.On ? "" : SwitchedOnAgain;
        return RunAsync("Profil wird gewählt …", () =>
        {
            ModeSwitch.UseProfile(install, id, ChangedBy);
            return () => ShowForNextStart($"Jetzt gilt das Profil „{name}“.{notInstalled}{switchedOn}");
        });
    }

    /// <summary>
    /// Item names are written by Loot Magnet on the client. The server has none of its own, so its pages use
    /// those of the client on the same PC.
    /// </summary>
    internal ItemCatalog ReadItemNames(Installation fallback) => ItemCatalog.Read(targets[Side.Client].Install ?? fallback);

    /// <summary>Shows a page of the navigation, on the present side if it has it, and closes a detail of it.</summary>
    internal Task GoTo(PageViewModel page, Side? wanted = null) => SelectAsync(EntryOf(page, wanted ?? side) ?? Entries.First(e => e.Page == page));

    internal Task SelectAsync(NavEntry entry)
    {
        bool isOther = entry.Side is Side next && next != side;
        entry.Page.LeaveDetail();
        selectedEntry = entry;
        if (isOther)
            UseSide(entry.Side!.Value);
        Raise(nameof(SelectedEntry), nameof(SelectedPage), nameof(StateDetail));
        RaiseContent();
        return RefreshAsync();
    }

    /// <summary>Reads everything again. Done as soon as the window shows it, also if another reading came in between.</summary>
    internal Task RefreshAsync() => newestRefresh = ReadAgainAsync();

    /// <summary>isByClock: a failure that was said already is not said again, else its message would come back every two seconds.</summary>
    private async Task ReadAgainAsync(bool isByClock = false)
    {
        int number = ++refreshNumber;
        Target target = Current;
        PageViewModel page = SelectedPage;
        ++pending;
        try
        {
            TargetState? next = null;
            List<Action> show = new();
            string stamp = "";
            if (target.Install == null)
            {
                show.AddRange(page.Chain().Select(p => p.ReadWithoutInstall()));
            }
            else
            {
                await Task.Run(() =>
                {
                    next = target.Read();
                    // Before reading the page: what changes in between is read again.
                    stamp = StampOf(target, page, next);
                    show.AddRange(page.Chain().Select(p => p.Read(next)));
                });
            }
            // Said once, so also if this reading is out of date already.
            string news = $"{next?.CutOff.Recovered} {next?.OldProfiles?.Text}".Trim();
            if (news.Length > 0)
            {
                // Never calmer than what stands there already.
                Tone tone = string.IsNullOrEmpty(next!.CutOff.Recovered) ? next.OldProfiles!.Tone : Tone.Attention;
                Show($"{Message?.Text} {news}".Trim(), Message is { } shown && shown.Tone > tone ? shown.Tone : tone);
            }
            if (number != refreshNumber)
            {
                await newestRefresh;
                return;
            }
            seenStamp = stamp;
            seenFailure = LoadProblem = "";
            ShowState(next, show);
            _ = AskPlayersAsync();
        }
        catch (Exception e)
        {
            if (number != refreshNumber)
            {
                await newestRefresh;
                return;
            }
            string failure = Failure(e);
            if (state == null)
                LoadProblem = failure;
            else if (!isByClock || failure != seenFailure)
                Show(failure, Tone.Problem);
            seenFailure = failure;
            RaiseContent();
        }
        finally
        {
            --pending;
        }
    }

    /// <summary>For the tests: waits until nothing runs any more.</summary>
    internal async Task Settled()
    {
        while (pending > 0 || isStopping || isAsking)
            await Task.Delay(5);
    }

    internal static string Failure(Exception e) => e switch
    {
        EslException known => known.Message,
        IOException or UnauthorizedAccessException => $"Dateizugriff fehlgeschlagen: {FileErrors.TextOf(e)}",
        Win32Exception => $"Windows konnte das nicht öffnen: {e.Message}",
        // Only the clipboard speaks through COM here.
        ExternalException => "Nicht kopiert, weil gerade ein anderes Programm die Zwischenablage benutzt. Bitte versuche es noch einmal.",
        _ => $"Interner Fehler: {e.GetType().Name}: {e.Message}",
    };

    private static string StampOf(Target target, PageViewModel page, TargetState shown)
    {
        Installation install = shown.Install;
        IEnumerable<string> files = new[] { "status.json", "mode.json", "ledger.json", "quarantine.json", "journal.json" }.Select(install.State)
            .Concat(shown.Profiles.Select(p => Path.Combine(install.ProfilesDirectory, p.Id + ".json")))
            .Append(install.ProfilesDirectory).Append(install.ProxyPath).Append(install.CorePath).Concat(page.Chain().SelectMany(p => p.WatchedFiles(shown)));
        return string.Join("|", files.Select(f => new FileInfo(f)).Select(f => f.Exists ? $"{f.LastWriteTimeUtc.Ticks},{f.Length}" : $"{Directory.GetLastWriteTimeUtc(f.FullName).Ticks}"))
            + target.Look();
    }

    private static bool HasOthers(ForeignReport found) => found.Hits.Count + found.UnknownProxies.Count > 0;

    private void ShowState(TargetState? next, List<Action> show)
    {
        isShowing = true;
        try
        {
            // The message about the start would now say the opposite.
            if (state != null && next?.Ended is EndedRun ended && ended.StartedAt != state.Ended?.StartedAt)
                Message = null;
            state = next;
            Profiles = next?.Profiles.Select(p => new Choice(p.Id, p.Name)).ToList() ?? new List<Choice>();
            foreach (Action part in show)
                part();
        }
        finally
        {
            isShowing = false;
        }
        if (IsServer)
            ShowServerOthers(next != null && HasOthers(next.Foreign));
        Raise(nameof(HasInstall), nameof(Folder), nameof(MissingTitle), nameof(MissingText), nameof(FolderProblem), nameof(IsOwnFolder), nameof(BuildText), nameof(HasProfiles), nameof(SelectedProfile));
        RaiseContent();
        RaiseStart();
    }

    private void RaiseContent() => Raise(nameof(IsLoading), nameof(ShowsPage), nameof(ShowsMissing), nameof(HasLoadProblem));

    /// <summary>The server has the entry only if there is something. It stays while it is open.</summary>
    private void ShowServerOthers(bool isWanted)
    {
        bool isThere = Entries.Contains(serverOthers);
        if (isWanted && !isThere)
            Entries.Insert(Entries.IndexOf(EntryOf(Mods, Side.Server)!) + 1, serverOthers);
        else if (!isWanted && isThere && selectedEntry != serverOthers)
            Entries.Remove(serverOthers);
    }

    private NavEntry FirstEntryOf(Side wanted) => Entries.First(e => e.Side == wanted);

    private NavEntry? EntryOf(PageViewModel page, Side wanted) => Entries.FirstOrDefault(e => e.Page == page && (e.Side == null || e.Side == wanted));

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

    /// <summary>The other side of the same page if there is one. The help stays open and changes its side.</summary>
    private Task SelectSide(Side next)
    {
        if (selectedEntry.Side != null)
            return SelectAsync(EntryOf(SelectedPage, next) ?? FirstEntryOf(next));
        // Also without a change: the switch in the window may have moved already.
        UseSide(next);
        return RefreshAsync();
    }

    private void UseSide(Side next)
    {
        if (side != next)
        {
            side = next;
            state = null;
            LoadProblem = "";
            Message = null;
            settings.RememberSide(next);
        }
        Raise(nameof(IsClient), nameof(IsServer));
        RaiseContent();
        RaiseStart();
    }

    private async Task ChooseFolder()
    {
        if (Desktop.AskFolder(IsServer ? "Ordner des Dedicated Servers wählen" : "Ordner von Enshrouded wählen") is string folder)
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
            return () => targets[found].Use(install);
        });
        if (found == side)
            return;
        await SelectSide(found);
        Show(found == Side.Server ? "In diesem Ordner liegt der Dedicated Server, nicht das Spiel." : "In diesem Ordner liegt das Spiel, nicht der Dedicated Server.", Tone.Neutral);
    }
}
