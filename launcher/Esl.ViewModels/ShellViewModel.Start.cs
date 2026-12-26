using Esl.Core;

namespace Esl.ViewModels;

/// <summary>The bar at the lower edge: what runs, what the next start will do, and the buttons for it.</summary>
public sealed partial class ShellViewModel
{
    private static readonly TimeSpan AskAgain = TimeSpan.FromSeconds(10);

    private string playersText = "";
    private long askedAt;
    private bool isAsking;
    private bool isStopping;
    private bool isRestarting;

    public Command StartCommand { get; }
    public Command StartWithModsCommand { get; }
    public Command StartWithoutModsCommand { get; }
    public Command StopCommand { get; }
    public Command RestartCommand { get; }
    public Command KillCommand { get; }

    public string StateGlyph => IsServer ? Glyphs.Server : Glyphs.Game;

    /// <summary>First line: what runs now.</summary>
    public string StateTitle => IsLoading ? "Einen Moment …" : !HasInstall ? (IsServer ? "Kein Server" : MissingTitle) : IsServer
        ? state switch
        {
            { Phase: ServerPhase.Starting } => "Server startet …",
            { Phase: ServerPhase.Stopping } => "Server wird gestoppt …",
            { Phase: ServerPhase.NotManaged } => "Server läuft, aber nicht von hier gestartet",
            { IsRunning: true } => $"Server läuft {Texts.Since(state.Since, DateTime.UtcNow)}",
            _ => "Server ist aus",
        }
        : state is { IsRunning: true } ? "Enshrouded läuft" : "Enshrouded läuft nicht";

    /// <summary>Second line: what the next start brings, or who is there.</summary>
    public string StateDetail => state switch
    {
        null => "",
        { IsRunning: false, HasServerSettings: false } when SelectedPage == ServerOverview => "Er ist noch nicht eingerichtet.",
        { IsRunning: false, HasServerSettings: false } => "Er ist noch nicht eingerichtet. Das geht unter „Übersicht“.",
        { Ended: not null } => "Er ist von selbst ausgegangen. Mehr dazu steht unter „Übersicht“.",
        { Phase: ServerPhase.Starting } => "Das kann eine Minute dauern.",
        { Phase: ServerPhase.Stopping } => "Er speichert noch und geht dann aus.",
        { IsElsewhere: true } => IsServer ? "Er läuft als Windows-Dienst oder unter einem anderen Konto. Beende ihn bitte dort." : "Es läuft unter einem anderen Windows-Konto. Beende es bitte dort.",
        { Phase: ServerPhase.NotManaged } => "Stoppen kann ESL Loader nur einen Server, den er selbst gestartet hat.",
        { Phase: ServerPhase.Running } when PlayersText.Length > 0 => PlayersText,
        { IsRunning: true, Status: { Running: true, IsChanged: true } } => "Deine Änderung gilt ab dem nächsten Start",
        { IsRunning: true, Status.Running: true } => state.Status.Mods.Count(m => m.Kind == ModStatusKind.Loaded) is var count and > 0 ? $"{Texts.Mods(count)} geladen" : "Keine Mods geladen",
        { IsRunning: true } => "",
        { Proxy: ProxyState.Missing } => "Ohne Mods: ESL Loader ist noch nicht eingerichtet",
        { Proxy: ProxyState.Foreign } => "Ohne Mods: Eine fremde „dinput8.dll“ ist im Weg",
        { IsCoreMissing: true } => "Ohne Mods: ESL Loader ist unvollständig",
        { Mode.On: false } => "Mods sind ausgeschaltet",
        { Active: Profile active } => $"Nächster Start: {Texts.Mods(state.Status.Mods.Count(m => m.Kind == ModStatusKind.Enabled))}, Profil „{active.Name}“",
        _ => "",
    };

    /// <summary>Asks a running server who is there. The tests put their own answer in.</summary>
    internal Func<Installation, ServerAnswer?> AskServer { get; set; } = ServerQuery.Ask;

    /// <summary>"2 von 16 Spielern"; empty if it is not known.</summary>
    public string PlayersText
    {
        get => playersText;
        private set
        {
            if (Set(ref playersText, value))
                Raise(nameof(StateDetail));
        }
    }

    public Tone RunTone => state switch
    {
        { Phase: ServerPhase.Starting or ServerPhase.Stopping or ServerPhase.NotManaged } or { Ended: not null } => Tone.Attention,
        { IsRunning: true } => Tone.Good,
        _ => Tone.Neutral,
    };

    /// <summary>The state of the loader itself, for the help.</summary>
    public string LoaderText => state switch
    {
        null => "",
        { Proxy: ProxyState.Missing } => "Nicht eingerichtet",
        { Proxy: ProxyState.Foreign } => "Eine „dinput8.dll“ von einem anderen Programm ist im Weg",
        { IsCoreMissing: true } => "Unvollständig",
        { Mode.On: false } => "Eingerichtet, Mods sind ausgeschaltet",
        _ => "Eingerichtet",
    };

    /// <summary>Mods can start: our files are there and there is a profile.</summary>
    public bool IsSetUp => state is { Proxy: ProxyState.Ours or ProxyState.Off, IsCoreMissing: false, Active: not null };

    /// <summary>The mods as a whole are switched off, although they could start.</summary>
    public bool IsSwitchedOff => IsSetUp && state is { Mode.On: false };

    public bool CanStart => state is { IsRunning: false } && !(IsServer && isRestarting);

    /// <summary>
    /// The big button does what the second line says; the other one, if there is one, does the opposite. If the mods
    /// are off as a whole, their switches are still on, so the button says it itself.
    /// </summary>
    public string StartText => IsServer ? (IsSwitchedOff ? "_Ohne Mods starten" : "_Server starten") : IsSwitchedOff ? "_Ohne Mods spielen" : "_Spielen";
    public string StartWithModsText => IsServer ? "_Mit Mods starten" : "_Mit Mods spielen";
    /// <summary>A server without settings has no button: the second line says where they are made.</summary>
    public bool ShowsStart => CanStart && state is { HasServerSettings: true };
    public bool ShowsStartWithMods => ShowsStart && IsSwitchedOff;
    /// <summary>Only if there is a mod to leave out: else both buttons would do the same.</summary>
    public bool ShowsStartWithoutMods => CanStart && IsClient && IsSetUp && !IsSwitchedOff && state!.Status.Mods.Any(m => m.Kind != ModStatusKind.Off);

    /// <summary>A server that somebody else started has no buttons at all.</summary>
    public bool ShowsStop => IsServer && (isRestarting || state is { IsRunning: true, Phase: not ServerPhase.NotManaged });
    public bool CanStop => state?.Phase == ServerPhase.Running && !isStopping;
    public bool CanKill => state?.Phase is ServerPhase.Starting or ServerPhase.Running or ServerPhase.Stopping;
    public string StopText => isStopping || state?.Phase == ServerPhase.Stopping ? "Wird gestoppt …" : "_Server stoppen";
    public string StopHelp => CanStop ? "Der Server speichert und beendet sich dann." : state?.Phase == ServerPhase.Starting ? "Das geht, sobald der Server fertig gestartet ist." : "Der Server speichert noch.";

    private void RaiseStart() => Raise(nameof(StateGlyph), nameof(StateTitle), nameof(StateDetail), nameof(RunTone), nameof(LoaderText), nameof(IsSetUp), nameof(IsSwitchedOff),
        nameof(CanStart), nameof(StartText), nameof(StartWithModsText), nameof(ShowsStart), nameof(ShowsStartWithMods), nameof(ShowsStartWithoutMods),
        nameof(ShowsStop), nameof(CanStop), nameof(CanKill), nameof(StopText), nameof(StopHelp));

    /// <summary>Starts as the bar says: with the mods of the profile, or without them if they are off or cannot start.</summary>
    private Task Start() => IsSetUp && !IsSwitchedOff ? StartWithProfile() : StartWithoutMods();

    private async Task StartWithProfile()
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
            // What was asked before is not said again.
            List<string> more = NewStart(install).WithProfile(profile.Id).Except(remarks).ToList();
            return () => ShowStart(install.Side == Side.Server ? $"Der Server startet mit dem Profil „{profile.Name}“."
                : $"Steam startet das Spiel mit dem Profil „{profile.Name}“.", more);
        });
    }

    /// <summary>A start with remarks, for example that the world could not be saved before.</summary>
    private void ShowStart(string text, List<string> remarks) =>
        Show(string.Join(" ", remarks.Prepend(text)), remarks.Count > 0 ? Tone.Attention : Tone.Good);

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

    private Task Stop() => StopThen(_ => () => Show("Der Server ist beendet.", Tone.Good));

    private Task Restart()
    {
        Installation? install = Current.Install;
        return StopThen(server =>
        {
            List<string> remarks = GameStart.BeforeServerStart(install!);
            server.Start();
            return () => ShowStart("Der Server startet neu.", remarks);
        }, isRestart: true);
    }

    /// <summary>
    /// Asks from time to time how many players are there. An answer can take a second, so it takes no turn and
    /// nothing waits for it.
    /// </summary>
    private async Task AskPlayersAsync()
    {
        if (state is not { Phase: ServerPhase.Running, Install: Installation install })
        {
            PlayersText = "";
            askedAt = 0;
            return;
        }
        if (isAsking || (askedAt != 0 && Environment.TickCount64 - askedAt < AskAgain.TotalMilliseconds))
            return;
        isAsking = true;
        ServerAnswer? answer = null;
        try
        {
            answer = await Task.Run(() => AskServer(install));
        }
        catch (Exception e) when (e is EslException or IOException or UnauthorizedAccessException)
        {
            // Not known, and the next question comes soon.
        }
        finally
        {
            isAsking = false;
            askedAt = Environment.TickCount64;
        }
        if (state is { Phase: ServerPhase.Running } now && now.Install == install)
            PlayersText = answer == null ? "" : $"{answer.Players} von {answer.MaxPlayers} Spielern";
    }

    /// <summary>
    /// Waiting for the end takes up to 90 seconds, so it does not take a turn: the window stays usable. A
    /// second click does nothing here, and Esl.Core sends one signal only, whoever asks.
    /// </summary>
    private async Task StopThen(Func<ServerControl, Action> next, bool isRestart = false)
    {
        if (isStopping || Current.Server is not ServerControl server)
            return;
        isStopping = true;
        isRestarting = isRestart;
        Message = null;
        RaiseStart();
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
        Ask("Server sofort beenden?", "Der Server speichert dabei nicht. Alles seit dem letzten Speichern kann verloren gehen. Versuche es zuerst mit „Server stoppen“.",
            "Sofort beenden", () => RunAsync("Der Server wird beendet …", () =>
            {
                server.Kill();
                return () => Show("Der Server wurde sofort beendet. Der letzte Spielstand kann fehlen.", Tone.Attention);
            }), isDangerous: true);
    }
}
