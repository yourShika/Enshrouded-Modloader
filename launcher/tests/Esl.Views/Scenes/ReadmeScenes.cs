using System.Text.Json.Nodes;
using Esl.Core;
using Esl.Tests;
using Esl.ViewModels;

namespace Esl.Views.Scenes;

internal static class ReadmeScenes
{
    /// <summary>The pages that README.md shows, light and dark, as after an ordinary installation.</summary>
    public static async Task Draw(string folder, bool isDark)
    {
        const string steam = @"C:\Program Files (x86)\Steam\steamapps\common\";
        TestInstall client = new TestInstall().WithLoader();
        client.Add(Samples.Minimap());
        // The example manifest is frozen at 2.0.0; the pictures show the current Loot Magnet.
        List<ZipItem> loot = Packages.FromExample("esl.mod.json");
        JsonObject manifest = Documents.ParseObject(loot[^1].Data);
        manifest["version"] = "2.1.0";
        loot[^1] = new ZipItem(Manifest.FileName, Documents.ToBytes(manifest));
        client.Add(loot);
        client.Write("esl/data/loot_mod/item_catalog.json", """
            {"schema": 1, "source": {"build": "1", "files": []}, "items": [
              {"id": "0x1A2B3C01", "de": "Fackel", "en": "Torch", "key": "Torch", "category": "Beispiel"},
              {"id": "0x1A2B3C02", "de": "Stein", "en": "Stone", "key": "Stone", "category": "Beispiel"},
              {"id": "0x1A2B3C03", "de": "Steinblock", "en": "Stone Block", "key": "Stone_Block", "category": "Beispiel"},
              {"id": "0x1A2B3C04", "de": "Zweig", "en": "Twig", "key": "Twig", "category": "Beispiel"}]}
            """);
        ModeSwitch.UseProfile(client.Install, "standard", "launcher");
        new Exclusions(client.Install, "standard").Add(new[] { new Exclusion("0x1A2B3C02", ""), new Exclusion("0x1A2B3C04", "") });
        TestWindow window = await TestWindow.Open(client);
        ShellViewModel shell = window.Shell;
        Stage stage = new(folder, isDark, steam + "Enshrouded");
        stage.Use(shell);
        stage.Shoot("mods");
        await window.ShowMod("minimap_mod");
        stage.Shoot("einstellungen");
        await window.ShowMod("loot_mod", shell.ModDetail.Exclusions);
        await window.Enter(() => shell.ModDetail.Exclusions.Picker.SearchText = "stein");
        stage.Shoot("nie-einsammeln");

        TestInstall server = WindowTests.OwnServer().WithRealProgram(0, 0);
        ServerPermissions permissions = new(server.Install, "standard");
        string player = permissions.Seen()[0].Key;
        permissions.Enable(player);
        permissions.Set(player, null, new Dictionary<string, double?>(), "Beispiel");
        window = await TestWindow.Open(server);
        shell = window.Shell;
        stage = new Stage(folder, isDark, steam + "EnshroudedServer");
        stage.Use(shell);
        await window.ShowMod("loot_mod_server");
        stage.Shoot("fuer-wen");
        await window.Show(shell.ServerRoles);
        stage.Shoot("rollen");
        await window.Show(shell.ServerOverview);
        try
        {
            await Samples.StartServer(window);
            stage.Shoot("server");
            await window.Press(shell, nameof(shell.StopCommand));
        }
        finally
        {
            ServerTests.KillLeftOver(server);
        }
    }
}
