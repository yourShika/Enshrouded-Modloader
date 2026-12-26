using System.Globalization;
using System.Text.Json.Nodes;
using Esl.Core;
using Esl.ViewModels;

namespace Esl.Tests;

/// <summary>The server at a glance: start, stop, players, saved worlds.</summary>
public static partial class WindowTests
{
    /// <summary>A server as its owner has it: set up, with a world and copies of it from several days.</summary>
    internal static TestInstall OwnServer(int backups = 0)
    {
        TestInstall server = Server();
        ServerConfig.CreateDefault(server.Install, "Höhle der Beispiele");
        server.Write("enshrouded_server_readme.txt", "Enshrouded\n\nVersion: 1.0.2.0\n");
        server.Write("savegame/3ad85aea", new string('w', 300_000));
        for (int i = 0; i < backups; ++i)
            AddBackup(server, i == 1 ? WorldBackupKind.Manual : WorldBackupKind.BeforeStart, DateTime.UtcNow.AddDays(i - backups + 1).AddMinutes(-5));
        return server;
    }

    /// <summary>A backup of another day: made at that time, of a world that is an hour older.</summary>
    private static void AddBackup(TestInstall server, WorldBackupKind kind, DateTime at)
    {
        WorldBackup made = WorldBackups.Create(server.Install, kind);
        string folder = $"esl/backups/welten/{made.Id}/";
        JsonObject info = Documents.ParseObject(System.Text.Encoding.UTF8.GetBytes(server.Read(folder + "backup.json")));
        info["at"] = at.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
        info["worldAt"] = at.AddHours(-1).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
        server.Write(folder + "backup.json", info.ToJsonString());
        string directory = WorldBackups.DirectoryOf(server.Install);
        Directory.Move(Path.Combine(directory, made.Id), Path.Combine(directory, at.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture)));
    }

    /// <summary>Without a server the page says how to get one, and finds it when Steam is done.</summary>
    [Test(9)]
    public static void InstallsTheServerThroughSteam() => UiThread.Run(async () =>
    {
        TestInstall client = Client();
        string steam = Path.GetFullPath(Path.Combine(client.Folder, "..", "..", ".."));
        TestWindow window = await TestWindow.Open(TestFolder.New("window"), steam);
        ShellViewModel shell = window.Shell;
        ServerOverviewViewModel page = shell.ServerOverview;
        await window.Show(page);
        Check.That(shell is { ShowsPage: true, StateTitle: "Kein Server", StateDetail: "", ShowsStart: false } && page is { IsMissing: true, NeedsSetUp: false, HasFacts: false, HasTrouble: false, Backups.IsShown: false });
        await window.Press(page, nameof(page.InstallCommand));
        Check.Equal("steam://install/2278520", window.Desktop.Opened.Single());
        window.Says("erscheint er hier von selbst", Tone.Neutral);

        // The program is there, but Steam still loads the rest.
        string apps = Path.Combine(steam, "steamapps");
        Core.Files.WriteAtomic(Path.Combine(apps, "common", "EnshroudedServer", "enshrouded_server.exe"), new byte[] { 1 });
        Manifest("1026");
        await shell.PollAsync();
        Check.That(page.IsMissing);
        Manifest("4");
        await shell.PollAsync();
        Check.That(page is { IsMissing: false, NeedsSetUp: true, HasFacts: false } && shell is { HasInstall: true, StateTitle: "Server ist aus", ShowsStart: false }, shell.StateTitle);
        Check.Equal("Er ist noch nicht eingerichtet.", shell.StateDetail);

        void Manifest(string flags) => File.WriteAllText(Path.Combine(apps, "appmanifest_2278520.acf"),
            $$""" "AppState" { "appid" "2278520" "installdir" "EnshroudedServer" "buildid" "1" "StateFlags" "{{flags}}" } """);
    });

    /// <summary>A name is all that the user has to give.</summary>
    [Test(9)]
    public static void SetsTheServerUpWithAName() => UiThread.Run(async () =>
    {
        TestInstall server = Server();
        TestWindow window = await TestWindow.Open(server);
        ServerOverviewViewModel page = window.Shell.ServerOverview;
        await window.Press(page, nameof(page.SetUpCommand));
        Check.That(page is { NeedsSetUp: true, NameError: "Bitte gib dem Server einen Namen." } && !window.Shell.HasMessage, page.NameError);
        page.NewName = new string('ä', 40);
        Check.Equal("", page.NameError);
        await window.Press(page, nameof(page.SetUpCommand));
        Check.That(page.NameError.StartsWith("Der Name ist zu lang.", StringComparison.Ordinal));
        page.NewName = "Höhle";
        await window.Press(page, nameof(page.SetUpCommand));
        window.Says("Dein Server ist eingerichtet.", Tone.Good);
        Check.That(page is { NeedsSetUp: false, HasFacts: true, HasTrouble: false, ServerName: "Höhle", PortText: "15637", GameVersion: "Unbekannt", Difficulty: "Standard", RunText: "Aus", PlayersText: "Platz für 16" });
        Check.That(window.Shell.ShowsStart && page.Backups is { IsShown: true, HasWorld: false, Summary: "Noch kein Spielstand. Der Server legt ihn beim ersten Start an." }, page.Backups.Summary);
        Check.Equal("Admin,Freund,Gast,Besucher", string.Join(",", page.Roles));
        Check.Equal("Darf alles|Darf Basen bauen, die Welt verändern und Truhen benutzen|Darf die Welt verändern|Darf nichts verändern", string.Join("|", page.Roles.Select(r => r.Rights)));
    });

    /// <summary>Name and passwords go into the clipboard, and the text on the screen promises nothing.</summary>
    [Test(9)]
    public static void TellsHowFriendsJoin() => UiThread.Run(async () =>
    {
        TestInstall server = OwnServer();
        TestWindow window = await TestWindow.Open(server);
        ShellViewModel shell = window.Shell;
        ServerOverviewViewModel page = shell.ServerOverview;
        Check.Equal("Dort suchen sie nach „Höhle der Beispiele“ und wählen den Server aus.", page.SearchText);
        await window.Press(page, nameof(page.CopyNameCommand));
        Check.Equal(("Höhle der Beispiele", false), window.Desktop.Copied!.Value);
        JoinRoleRow friend = page.Roles[1];
        string password = ServerConfig.Read(server.Install).Roles[1].Password;
        await window.Press(friend, nameof(friend.CopyCommand));
        Check.That(window.Desktop.Copied!.Value == (password, true) && !shell.Message!.Text.Contains(password), "secret, and not in the message");
        Check.That(page.Outside.Contains("UDP-Port 15637") && page.LanText.EndsWith(": 192.168.0.20", StringComparison.Ordinal) && !page.HasJoinProblem);

        // From outside: the row stays, so that the eye does not close.
        server.Write(ServerConfig.FileName, """{"name": "Neu", "ip": "127.0.0.1", "userGroups": [{"name": "Freund", "password": ""}]}""");
        await shell.PollAsync();
        Check.That(page.Roles.Single() == friend && friend is { HasPassword: false, Rights: "Darf nichts verändern" });
        Check.That(page is { HasJoinProblem: true, Outside: "", LanText: "" } && page.JoinProblem!.Text.Contains("nur auf diesem PC"));
        await window.Press(page, nameof(page.SettingsCommand));
        Check.That(shell.SelectedPage == shell.ServerSettings);
        await window.Show(page);
        await window.Press(page, nameof(page.RolesCommand));
        Check.That(shell.SelectedPage == shell.ServerRoles);
    });

    /// <summary>The server went off without a stop: said everywhere, with the reason if there is one.</summary>
    [Test(9)]
    public static void SaysWhyTheServerWentOff() => UiThread.Run(async () =>
    {
        TestInstall server = OwnServer().WithRealProgram(0, 0);
        TestWindow window = await TestWindow.Open(server);
        ShellViewModel shell = window.Shell;
        ServerOverviewViewModel page = shell.ServerOverview;
        try
        {
            await End();
            Check.That(shell is { StateTitle: "Server ist aus", RunTone: Tone.Attention, ShowsStart: true, HasMessage: false } && shell.StateDetail.StartsWith("Er ist von selbst ausgegangen.", StringComparison.Ordinal), shell.StateDetail);
            Check.That(page.Trouble is { Tone: Tone.Problem, Reasons.Count: 0, ShowsLog: true, ShowsStartWithoutMods: true, ShowsSettings: false, ShowsRoles: false }, page.Trouble?.Text ?? "none");
            await window.Press(page, nameof(page.ServerLogCommand));
            Check.Equal(Path.Combine(server.Folder, "logs"), window.Desktop.Opened.Single());

            // The server says it itself.
            File.AppendAllText(Path.Combine(server.Folder, "logs", "enshrouded_server.log"), "[E 00:00:02,000] [online] Couldn't bind dedicated server socket\n");
            await shell.RefreshAsync();
            Check.That(page.Trouble!.Reasons.Single().StartsWith("Der Port des Servers ist schon belegt.", StringComparison.Ordinal) && !page.Trouble.ShowsLog);

            // Its settings say it.
            server.Write(ServerConfig.FileName, server.Read(ServerConfig.FileName).Replace("\"slotCount\": 16", "\"slotCount\": 99"));
            await shell.PollAsync();
            Check.That(page.Trouble is { ShowsSettings: true, ShowsRoles: false } && page.Trouble.Reasons[0] == "Ein Server hat 1 bis 16 Plätze.", page.Trouble!.Reasons[0]);

            // The next start takes the old end back, and a wanted end is none.
            await window.Press(shell, nameof(shell.StartWithModsCommand));
            if (shell.HasQuestion)
                await window.Answer(yes: true);
            await Until(shell, () => shell.CanStop);
            Check.That(!page.HasTrouble, "it runs, whatever the settings say");
            await window.Press(shell, nameof(shell.KillCommand));
            await window.Answer(yes: true);
            Check.That(page.Trouble is { Tone: Tone.Attention, Title: "Der Server geht nach dem Start wahrscheinlich gleich wieder aus" }, page.Trouble?.Title ?? "none");
            Check.That(shell.StateDetail.StartsWith("Nächster Start", StringComparison.Ordinal), shell.StateDetail);
        }
        finally
        {
            ServerTests.KillLeftOver(server);
        }

        server.Write(ServerConfig.FileName, "{ kaputt");
        await shell.PollAsync();
        Check.That(page is { HasFacts: false, NeedsSetUp: false, Backups.IsShown: false } && page.Trouble is { ShowsFolder: true, Reasons.Count: 0 });

        async Task End()
        {
            await window.Press(shell, nameof(shell.StartWithModsCommand));
            if (shell.HasQuestion)
                await window.Answer(yes: true);
            await Until(shell, () => shell.CanStop);
            ServerTests.KillLeftOver(server);
            await shell.PollAsync();
        }
    });

    [Test(9)]
    public static void SavesRestoresAndDeletesTheWorld() => UiThread.Run(async () =>
    {
        TestInstall server = OwnServer(7).WithRealProgram(0, 0);
        TestWindow window = await TestWindow.Open(server);
        ShellViewModel shell = window.Shell;
        WorldBackupsViewModel worlds = shell.ServerOverview.Backups;
        Check.That(worlds is { HasWorld: true, CanRestore: true, HasMore: true, ShowAllText: "Alle 7 anzeigen", Rows.Count: 5 });
        await window.Press(worlds, nameof(worlds.ShowAllCommand));
        Check.That(worlds is { ShowAllText: "Weniger anzeigen", Rows.Count: 7 });

        await window.Press(worlds, nameof(worlds.BackUpCommand));
        window.Says("Der Spielstand ist gesichert.", Tone.Good);
        Check.That(worlds.Rows.Count == 8 && worlds.Rows[0].Details.StartsWith("Von dir gesichert: heute, ", StringComparison.Ordinal), worlds.Rows[0].Details);

        WorldBackupRow good = worlds.Rows[0];
        server.Write("savegame/3ad85aea", "played on");
        await window.Press(good, nameof(good.RestoreCommand));
        await window.Answer(yes: false);
        Check.Equal("played on", server.Read("savegame/3ad85aea"));
        await window.Press(good, nameof(good.RestoreCommand));
        await window.Answer(yes: true);
        window.Says("Der bisherige ist gesichert", Tone.Good);
        Check.That(server.Read("savegame/3ad85aea").StartsWith("www", StringComparison.Ordinal) && worlds.Rows[1] == good && worlds.Rows[0].Details.StartsWith("Vor dem Zurückholen gesichert: ", StringComparison.Ordinal));

        await window.Press(good, nameof(good.DeleteCommand));
        Check.That(shell.Question!.IsDangerous);
        await window.Answer(yes: true);
        Check.That(worlds.Rows.Count == 8 && !worlds.Rows.Contains(good));

        // While it runs, a copy is what the server saved last, and nothing is put back.
        try
        {
            await window.Press(shell, nameof(shell.StartWithModsCommand));
            if (shell.HasQuestion)
                await window.Answer(yes: true);
            await Until(shell, () => shell.CanStop);
            Check.That(worlds is { CanRestore: false, RestoreHint: "Zurückholen geht nur, wenn der Server aus ist." });
            await window.Press(worlds, nameof(worlds.BackUpCommand));
            window.Says("was der Server zuletzt gespeichert hat: der Spielstand v", Tone.Good);
        }
        finally
        {
            ServerTests.KillLeftOver(server);
        }
    });

    [Test(9)]
    public static void TimesOfBackupsInWords()
    {
        DateTime now = new(2026, 12, 25, 0, 30, 0, DateTimeKind.Local);
        Check.Equal("von heute, 00:05 Uhr", WorldBackupsViewModel.FromTime(now.AddMinutes(-25).ToUniversalTime(), now));
        Check.Equal("von gestern, 23:30 Uhr", WorldBackupsViewModel.FromTime(now.AddHours(-1).ToUniversalTime(), now));
        Check.Equal("vom 23.12.2026, 23:30 Uhr", WorldBackupsViewModel.FromTime(now.AddHours(-25).ToUniversalTime(), now));
    }

    private static async Task Until(ShellViewModel shell, Func<bool> condition)
    {
        for (int i = 0; i < 200 && !condition(); ++i)
        {
            await Task.Delay(50);
            await shell.PollAsync();
        }
        await shell.Settled();
        Check.That(condition(), "timeout: " + shell.StateTitle);
    }

    /// <summary>A restart is a start: the world is saved before, and what is wrong in the settings is said.</summary>
    [Test(9)]
    public static void RestartSavesTheWorldAndAsksTheServer() => UiThread.Run(async () =>
    {
        int port = ServerTests.FreePort();
        TestInstall server = Server().WithRealProgram(100, 0, port);
        server.Write(ServerConfig.FileName, $$"""{"name": "Höhle", "ip": "0.0.0.0", "queryPort": {{port}}, "slotCount": 16, "userGroups": []}""");
        TestWindow window = await TestWindow.Open(server);
        ShellViewModel shell = window.Shell;
        shell.AskServer = ServerQuery.Ask;
        try
        {
            await window.Press(shell, nameof(shell.StartCommand));
            if (shell.HasQuestion)
                await window.Answer(yes: true);
            await Until(shell, () => shell.CanStop);
            Check.That(shell.StateDetail.EndsWith(" Spielern", StringComparison.Ordinal), shell.StateDetail);
            server.Write("savegame/3ad85aea", "world");
            server.Write("savegame/3ad85aea-index", "{}");
            await window.Press(shell, nameof(shell.RestartCommand));
            Check.That(shell.Message!.Text.StartsWith("Der Server startet neu.", StringComparison.Ordinal), shell.Message.Text);
            Check.That(shell.PlayersText == "" || shell.State!.Phase == ServerPhase.Running, "the old answer is gone");
            await window.Show(shell.ServerOverview);
            Check.That(WorldBackups.List(server.Install).Count == 1 && shell.ServerOverview.Backups.Summary.StartsWith("Letzte Sicherung: ", StringComparison.Ordinal), shell.ServerOverview.Backups.Summary);
        }
        finally
        {
            ServerTests.KillLeftOver(server);
        }
    });

    [Test(9)]
    public static void ServerStartStopRestartKill() => UiThread.Run(async () =>
    {
        TestInstall server = OwnServer().WithRealProgram(400, 300);
        TestWindow window = await TestWindow.Open(server, Client());
        ShellViewModel shell = window.Shell;
        shell.AskServer = _ => new ServerAnswer("Höhle", 2, 16, "0.0.15.0");
        try
        {
            Check.That(shell is { IsSetUp: true, CanStop: false, CanKill: false, ShowsStart: true, ShowsStop: false });
            await window.Press(shell, nameof(shell.StartWithModsCommand));
            if (shell.HasQuestion)
                await window.Answer(yes: true);
            window.Says("Der Server startet mit dem Profil „Standard“", Tone.Good);
            Check.That(shell is { CanStop: false, CanStart: false, ShowsStop: true, CanKill: true, StateTitle: "Server startet …" } && shell.StopHelp.Contains("fertig gestartet"), shell.StateTitle);
            await Until(shell, () => shell.CanStop);
            Check.Equal("Server läuft seit eben", shell.StateTitle);
            Check.Equal("2 von 16 Spielern", shell.StateDetail);

            // Double click: the window sends one signal and stays usable meanwhile.
            shell.StopCommand.Execute(null);
            shell.StopCommand.Execute(null);
            Check.That(shell is { CanStop: false, StopText: "Wird gestoppt …", ShowsStop: true } && await shell.PrepareToCloseAsync());
            await window.Press(shell, nameof(shell.StopCommand));
            window.Says("Der Server ist beendet.", Tone.Good);
            Check.Equal("1", server.Read("events.txt"));
            Check.Equal("saved", server.Read("saved.txt"));
            Check.That(shell is { CanStop: false, CanStart: true });

            await window.Press(shell, nameof(shell.StartCommand));
            if (shell.HasQuestion)
                await window.Answer(yes: true);
            await Until(shell, () => shell.CanStop);
            int first = Processes.FindByPath(server.Install.ExePath).Single().Pid;
            shell.RestartCommand.Execute(null);
            Check.That(!await shell.PrepareToCloseAsync() && shell.Message!.Text.Contains("neu gestartet"), "a restart must not be cut in half");
            shell.SelectClientCommand.Execute(null);
            for (int i = 0; i < 200 && shell.State == null; ++i)
                await Task.Delay(5);
            Check.That(shell is { IsClient: true, CanStart: true, ShowsStart: true, ShowsStop: false }, "the game can start meanwhile");
            shell.SelectServerCommand.Execute(null);
            await window.Press(shell, nameof(shell.RestartCommand));
            window.Says("Der Server startet neu.", Tone.Good);
            Check.That(Processes.FindByPath(server.Install.ExePath).Single().Pid != first && await shell.PrepareToCloseAsync());
            Check.Equal("1", server.Read("events.txt"), "one per process");

            await window.Press(shell, nameof(shell.KillCommand));
            Check.That(shell.Question!.IsDangerous);
            await window.Answer(yes: false);
            Check.That(Processes.IsRunning(server.Install.ExePath));
            await window.Press(shell, nameof(shell.KillCommand));
            await window.Answer(yes: true);
            Check.That(!Processes.IsRunning(server.Install.ExePath));

            // A server that somebody else started: shown, not touched.
            ConsoleSignal.StartHidden(server.Install.ExePath, server.Folder);
            await shell.PollAsync();
            await shell.Settled();
            Check.That(shell is { StateTitle: "Server läuft, aber nicht von hier gestartet", ShowsStop: false, ShowsStart: false, CanStop: false, CanKill: false }, shell.StateTitle);
        }
        finally
        {
            ServerTests.KillLeftOver(server);
        }
    });
}
