using Esl.Core;
using Esl.Tests;
using Esl.ViewModels;

namespace Esl.Views.Scenes;

/// <summary>What a user does one after the other, over several pages. Contradictions between pages show only here.</summary>
internal static class JourneyScenes
{
    public static async Task Draw(Stage stage)
    {
        await DrawUpdateFromOldVersion(stage);
        await DrawFirstMod(stage);
        await DrawOwnServer(stage);
    }

    /// <summary>The start with an installation of 0.9, and the mods of the other loaders switched on and off.</summary>
    public static async Task Sizes(Stage stage, string kind)
    {
        TestWindow window = await TestWindow.Open(OldProfiles.WithOtherLoaders());
        stage.Use(window.Shell);
        stage.Shoot($"{kind}-weg-01-altes-update");
        await window.Show(window.Shell.Others);
        stage.Shoot($"{kind}-weg-02-andere-loader");
    }

    private static async Task DrawUpdateFromOldVersion(Stage stage)
    {
        TestWindow window = await TestWindow.Open(OldProfiles.WithOtherLoaders());
        ShellViewModel shell = window.Shell;
        stage.Use(shell);
        stage.Shoot("weg-01-altes-update");
        await window.Press(shell, nameof(shell.CloseMessageCommand));
        await window.Show(shell.Others);
        stage.Shoot("weg-02-andere-loader");
        OtherLoaderRow greeneye = shell.Others.Loaders.Single(l => l.Name.StartsWith("Greeneye", StringComparison.Ordinal));
        await window.Press(greeneye.Mods.Single(), nameof(OtherRow.ToggleCommand));
        stage.Shoot("weg-03-fremde-mod-an");
        await window.Show(shell.Mods);
        stage.Shoot("weg-04-mods-danach");
        await window.Press(shell, nameof(shell.StartWithoutModsCommand));
        stage.Shoot("weg-05-ohne-mods");
        await window.Press(shell.Mods.Rows[0], nameof(ModRow.ToggleCommand));
        await window.Press(shell.Mods.Rows[1], nameof(ModRow.ToggleCommand));
        await window.Press(shell.Mods.Notices.Single(), nameof(Notice.ActionCommand));
        await window.Press(shell, nameof(shell.CloseMessageCommand));
        stage.Shoot("weg-06-beide-aus");
    }

    private static async Task DrawFirstMod(Stage stage)
    {
        TestWindow window = await TestWindow.Open(new TestInstall());
        ShellViewModel shell = window.Shell;
        string loader = Packages.Zip(Packages.Loader());
        shell.FindLoader = side => side == Side.Client ? loader : null;
        stage.Use(shell);
        await window.Enter(() => _ = shell.DropAsync(new[] { Packages.Zip(new ZipItem[] { new("greeneye/town-portal/mod.json", Packages.Text("""{"id": "town-portal", "name": "Town Portals", "version": "2.0.14"}""")) }) }));
        stage.Shoot("weg-11-mod-fuer-anderen-loader");
        await window.Press(shell.Dialog!, nameof(DialogViewModel.CloseCommand));
        await window.Enter(() => _ = shell.DropAsync(new[] { Packages.Zip(Packages.FromExample("esl.mod.json")) }));
        await window.Accept();
        stage.Shoot("weg-12-erste-mod");
    }

    /// <summary>From nothing to a friend for whom the server collects.</summary>
    private static async Task DrawOwnServer(Stage stage)
    {
        TestInstall server = WindowTests.Server().WithRealProgram(0, 0);
        TestWindow window = await TestWindow.Open(server);
        ShellViewModel shell = window.Shell;
        shell.AskServer = _ => new ServerAnswer("Höhle der Beispiele", 1, 16, "1.0.2.0");
        stage.Use(shell);
        await window.Show(shell.Mods);
        stage.Shoot("weg-21-server-mods-vorher");
        await window.Show(shell.ServerOverview);
        await window.Enter(() => shell.ServerOverview.NewName = "Höhle der Beispiele");
        await window.Press(shell.ServerOverview, nameof(ServerOverviewViewModel.SetUpCommand));
        stage.Shoot("weg-22-server-eingerichtet");
        await window.Show(shell.ServerRoles);
        await window.Press(shell.ServerRoles.Roles[1], nameof(RoleRow.NewPasswordCommand));
        stage.Shoot("weg-23-neues-passwort");
        await window.Answer(yes: true);
        stage.Shoot("weg-24-passwort-ist-neu");
        try
        {
            await Samples.StartServer(window);
            await window.Show(shell.ServerOverview);
            await window.Press(shell.ServerOverview.Roles[1], nameof(JoinRoleRow.CopyCommand));
            stage.Shoot("weg-25-freund-einladen");
            await window.ShowMod(ServerPermissions.ModId, shell.ModDetail.Players);
            await window.Press(shell.ModDetail.Players.Players[0], nameof(PlayerRow.ToggleCommand));
            stage.Shoot("weg-26-fuer-ihn-aus");
            await window.Press(shell.ModDetail.Players.Players[0], nameof(PlayerRow.ToggleCommand));
            stage.Shoot("weg-27-sammelt");
            await window.Show(shell.Mods);
            stage.Shoot("weg-28-mods-danach");
            await window.Press(shell, nameof(shell.StopCommand));
            stage.Shoot("weg-29-gestoppt");
        }
        finally
        {
            ServerTests.KillLeftOver(server);
        }
    }
}
