using System.Text;
using Esl.Core;
using Esl.Tests;
using Esl.ViewModels;

namespace Esl.Views.Scenes;

/// <summary>Other loaders and their mods.</summary>
internal static class OthersScenes
{
    public static async Task Draw(Stage stage)
    {
        TestInstall client = Several();
        TestWindow window = await TestWindow.Open(client);
        ShellViewModel shell = window.Shell;
        stage.Use(shell);
        await window.Show(shell.Others);
        stage.Shoot("andere-01-liste");
        OtherLoaderRow shroudtopia = shell.Others.Loaders[0], greeneye = shell.Others.Loaders[1];
        await window.Press(greeneye.Mods[0], nameof(OtherRow.SettingsCommand));
        stage.Shoot("andere-02-ini");
        await window.Enter(() => shell.OtherDetail.Groups[0].Rows[1].Text = "80");
        stage.Shoot("andere-03-abgelehnt");
        await window.Press(shell.OtherDetail, nameof(PageViewModel.BackCommand));
        await window.Press(shroudtopia.Mods[1], nameof(OtherRow.SettingsCommand));
        stage.Shoot("andere-04-json");
        await window.Press(shell.OtherDetail, nameof(PageViewModel.BackCommand));
        await window.Press(shroudtopia, nameof(OtherRow.ToggleCommand));
        stage.Shoot("andere-05-ausgeschaltet");

        // ShroudForge is off, then our loader took one of its names.
        client = new TestInstall();
        foreach (string file in new[] { "winmm.dll", "dbghelp.dll", "dinput8.dll" })
            client.Write(file, "MZ ShroudForge shroudforge/config");
        OtherLoaders.SwitchLoader(client.Install, "shroudforge", false);
        client.WithLoader();
        client.Write("umpdc.dll", "MZ");
        client.Write("enshrouded.kfc.bak", "x");
        window = await TestWindow.Open(client);
        stage.Use(window.Shell);
        await window.Show(window.Shell.Others);
        stage.Shoot("andere-06-belegt");

        client = new TestInstall().WithLoader();
        client.Write("dbghelp.dll", "MZ EML_CONSOLE");
        OtherLoaders.SwitchLoader(client.Install, "eml", false);
        window = await TestWindow.Open(client);
        stage.Use(window.Shell);
        await window.Show(window.Shell.Others);
        await window.Press(window.Shell.Others.Loaders[0], nameof(OtherRow.ToggleCommand));
        stage.Shoot("andere-07-frage");
        await window.Answer(yes: true);
        await window.Press(window.Shell, nameof(ShellViewModel.CloseMessageCommand));
        stage.Shoot("andere-08-eml");

        // While the server runs, everything can be read, but nothing changed.
        TestInstall server = new TestInstall(Side.Server, "27410843").WithRealProgram(0, 0).WithLoader();
        server.Write("dbgcore.dll", Encoding.Unicode.GetBytes("MZ Greeneye Loader"));
        server.Write("greeneye/town-portal/mod.json", """{"id": "town-portal", "name": "Town Portals", "version": "2.0.14", "description": "Portals between two places.", "enabled": true}""");
        server.Write("greeneye/town-portal/town-portal.ini", "[Portals]\nAllowInShroud=false\nServerKeepAreas=true\nLiveView=Auto\n");
        window = await TestWindow.Open(server);
        stage.Use(window.Shell);
        await window.Show(window.Shell.Others);
        try
        {
            await Samples.StartServer(window);
            stage.Shoot("andere-10-server-laeuft");
            await window.Press(window.Shell.Others.Loaders[0].Mods[0], nameof(OtherRow.SettingsCommand));
            stage.Shoot("andere-11-gesperrt");
            await window.Press(window.Shell, nameof(ShellViewModel.StopCommand));
        }
        finally
        {
            ServerTests.KillLeftOver(server);
        }

        window = await TestWindow.Open(new TestInstall().WithLoader());
        stage.Use(window.Shell);
        await window.Show(window.Shell.Others);
        stage.Shoot("andere-09-leer");
    }

    /// <summary>The smallest window, and texts that Windows shows at 150 %.</summary>
    public static async Task Sizes(Stage stage, string kind)
    {
        TestWindow window = await TestWindow.Open(Several());
        stage.Use(window.Shell);
        await window.Show(window.Shell.Others);
        stage.Shoot($"{kind}-andere-loader");
        await window.Press(window.Shell.Others.Loaders[1].Mods[0], nameof(OtherRow.SettingsCommand));
        stage.Shoot($"{kind}-andere-einstellungen");
    }

    /// <summary>Shroudtopia and Greeneye Loader. The files look like the real ones, the wording is ours.</summary>
    private static TestInstall Several()
    {
        TestInstall client = Samples.PreparedClient();
        client.Write("shroudtopia.json", """
            {
                "active": true, "bootDelay": 0, "enableLogging": true, "logLevel": "INFO", "updateDelay": 16,
                "mods": {
                    "basics": { "active": true, "no_stamina_loss": true, "no_fall_damage": false },
                    "minimap_mod": { "active": true, "position": "bottom-right", "toggle_key": "F10", "debug_logging": false, "map_sample_step": 2, "max_icons": 64, "own_value": "x" }
                }
            }
            """);
        client.Write("mods/minimap_mod/mod.json", """{"id": "minimap_mod", "name": "Embervale Minimap", "version": "0.4.46", "description": "Shows a map in the corner."}""");
        client.Write("mods/basics_mod/mod.json", """{"id": "basics", "name": "Shroudtopia Basics", "version": "1.0.0"}""");
        client.Write("mods/basics_mod/basics_mod.dll", "x");
        client.Write("dbgcore.dll", Encoding.Unicode.GetBytes("MZ Greeneye Loader"));
        client.Write("greeneye/auto-loot/mod.json", """{"id": "auto-loot", "name": "Greeneye's Autoloot", "version": "1.4.0", "description": "Picks up what lies near you.", "enabled": true}""");
        client.Write("greeneye/auto-loot/autoloot.ini", "[Loot]\nenabled = on\nradius = 5\nitems = on\ncorpses = on\nchests = off\ninstant = on\n; A setting of a newer version, 1-9.\nextra = 3\n");
        client.Write("greeneye/town-portal/mod.json", """{"id": "town-portal", "name": "Town Portals", "version": "2.0.14", "description": "Portals between two places.", "enabled": false}""");
        client.Write("greeneye/town-portal/town-portal.ini", "[Portals]\nAllowInShroud=false\n[Controls]\nOpenPortalKey=T\n");
        return client;
    }
}
