using Esl.Core;
using Esl.Tests;
using Esl.ViewModels;

namespace Esl.Views.Scenes;

/// <summary>The server at a glance, from the start to the end.</summary>
internal static class ServerOverviewScenes
{
    public static async Task Draw(Stage stage)
    {
        await DrawBeginning(stage, "");
        await DrawRun(stage);
        await DrawTrouble(stage);
    }

    /// <summary>The smallest window, and texts that Windows shows at 150 %.</summary>
    public static async Task Sizes(Stage stage, string kind)
    {
        await DrawBeginning(stage, kind + "-");
        TestWindow window = await TestWindow.Open(WindowTests.OwnServer(7));
        stage.Use(window.Shell);
        await window.Show(window.Shell.ServerOverview);
        stage.Shoot($"{kind}-server-03-aus");
        stage.ScrollToEnd();
        stage.Shoot($"{kind}-server-04-aus-unten");
    }

    private static async Task DrawBeginning(Stage stage, string kind)
    {
        TestWindow window = await TestWindow.Open();
        stage.Use(window.Shell);
        await window.Show(window.Shell.ServerOverview);
        stage.Shoot($"{kind}server-01-kein-server");

        window = await TestWindow.Open(WindowTests.Server());
        ServerOverviewViewModel page = window.Shell.ServerOverview;
        stage.Use(window.Shell);
        stage.Shoot($"{kind}server-02-einrichten");
        await window.Press(page, nameof(page.SetUpCommand));
        stage.Shoot($"{kind}server-02-einrichten-ohne-namen");
    }

    private static async Task DrawRun(Stage stage)
    {
        TestInstall server = WindowTests.OwnServer(7).WithRealProgram(1500, 0);
        TestWindow window = await TestWindow.Open(server);
        ShellViewModel shell = window.Shell;
        WorldBackupsViewModel worlds = shell.ServerOverview.Backups;
        shell.AskServer = _ => new ServerAnswer("Höhle der Beispiele", 2, 16, "0.0.15.0");
        stage.Use(shell);
        stage.Shoot("server-03-aus");
        stage.ScrollToEnd();
        stage.Shoot("server-04-aus-unten");
        await Top(window);
        await window.Press(worlds.Rows[1], nameof(WorldBackupRow.RestoreCommand));
        stage.Shoot("server-05-zurueckholen");
        await window.Answer(yes: false);
        await window.Press(worlds.Rows[1], nameof(WorldBackupRow.DeleteCommand));
        stage.Shoot("server-06-loeschen");
        await window.Answer(yes: false);
        try
        {
            await window.Press(shell, nameof(shell.StartWithModsCommand));
            if (shell.HasQuestion)
                await window.Answer(yes: true);
            Check.Equal("Server startet …", shell.StateTitle);
            stage.Shoot("server-07-startet-noch");
            await Samples.UntilTheServerRuns(window);
            stage.Shoot("server-08-laeuft");
            await window.Press(worlds, nameof(worlds.BackUpCommand));
            stage.ScrollToEnd();
            stage.Shoot("server-09-laeuft-unten");
            await Top(window);
            await window.Press(shell, nameof(shell.KillCommand));
            stage.Shoot("server-10-sofort-beenden");
            await window.Answer(yes: false);
            await window.Press(shell, nameof(shell.StopCommand));
            Check.Equal("1", server.Read("events.txt"));
        }
        finally
        {
            ServerTests.KillLeftOver(server);
        }
    }

    /// <summary>A page that is opened again starts at its upper end.</summary>
    private static async Task Top(TestWindow window)
    {
        await window.Show(window.Shell.Help);
        await window.Show(window.Shell.ServerOverview);
    }

    /// <summary>The server went off by itself, with and without a known reason, and settings that nobody can read.</summary>
    private static async Task DrawTrouble(Stage stage)
    {
        TestInstall server = WindowTests.OwnServer().WithRealProgram(0, 0);
        TestWindow window = await TestWindow.Open(server);
        ShellViewModel shell = window.Shell;
        stage.Use(shell);
        await Top(window);
        try
        {
            await Samples.StartServer(window);
        }
        finally
        {
            ServerTests.KillLeftOver(server);
        }
        await shell.PollAsync();
        stage.Shoot("server-11-von-selbst-aus");
        string settings = server.Read(ServerConfig.FileName);
        server.Write(ServerConfig.FileName, settings.Replace("\"slotCount\": 16", "\"slotCount\": 99").Replace("\"Gast\"", "\"Freund\""));
        await shell.PollAsync();
        stage.Shoot("server-12-von-selbst-aus-mit-grund");
        await Top(window);
        server.Write(ServerConfig.FileName, "{ kaputt");
        await shell.PollAsync();
        stage.Shoot("server-13-einstellungen-beschaedigt");

        server = WindowTests.OwnServer();
        server.Write(ServerConfig.FileName, server.Read(ServerConfig.FileName).Replace(ServerConfig.AnyAddress, "127.0.0.1"));
        ServerConfig.SaveRole(server.Install, "Besucher", ServerConfig.Read(server.Install).Roles[3] with { Password = "" });
        window = await TestWindow.Open(server);
        stage.Use(window.Shell);
        await Top(window);
        stage.Shoot("server-14-nur-dieser-pc");
    }
}
