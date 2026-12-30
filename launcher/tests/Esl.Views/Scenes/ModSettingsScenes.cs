using System.IO;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Input;
using System.Windows.Threading;
using Esl.Core;
using Esl.Launcher.Controls;
using Esl.Tests;
using Esl.ViewModels;

namespace Esl.Views.Scenes;

/// <summary>What can be set about one mod.</summary>
internal static class ModSettingsScenes
{
    public static async Task Draw(Stage stage)
    {
        TestInstall client = WindowTests.ClientWithAllKinds();
        client.Write("esl/data/loot_mod/item_catalog.json", Catalog);
        TestWindow window = await TestWindow.Open(client);
        ShellViewModel shell = window.Shell;
        ModDetailViewModel detail = shell.ModDetail;
        SettingsViewModel settings = detail.Settings;
        stage.Use(shell);
        await window.ShowMod("loot_mod");
        await window.Press(settings.Fields[0], nameof(SettingRow.ToggleCommand));
        await window.Enter(() => settings.Fields[3].Number = 125);
        stage.Shoot("mod-01-einstellungen");
        KeyBox key = stage.Find<KeyBox>("Taste für das Menü: F9");
        await CheckKeyBox(key, settings.Fields[4]);
        await Click(key);
        settings.ShowsAdvanced = true;
        await window.Enter(() => settings.AdvancedFields[2].Text = "viel");
        stage.ScrollToEnd();
        stage.Shoot("mod-02-weitere-einstellungen");

        ItemPickerViewModel picker = detail.Exclusions.Picker;
        await window.ShowMod("loot_mod", detail.Exclusions);
        stage.Shoot("mod-03-nie-einsammeln-leer");
        foreach (string item in new[] { "fackel", "zweig" })
        {
            await window.Enter(() => picker.SearchText = item);
            await window.Press(picker.Hits[0], nameof(ItemHit.AddCommand));
        }
        await window.Enter(() => picker.SearchText = "stein");
        await window.Press(picker.Hits.First(h => h.IsGroup), nameof(ItemHit.AddCommand));
        stage.Shoot("mod-04-nie-einsammeln");
        await window.Enter(() => picker.SearchText = "stone");
        await window.Press(picker.Hits.First(h => h.IsGroup), nameof(ItemHit.SplitCommand));
        stage.Shoot("mod-05-einzeln-auswaehlen");
        foreach (string file in new[] { "loot_exclusions.json", "loot_exclusions.json.bak" })
            client.Write("esl/config/standard/loot_mod/" + file, "{ damaged");
        await window.Press(shell, nameof(shell.RefreshCommand));
        stage.Shoot("mod-06-liste-beschaedigt");

        if (Samples.SettingsFile != null)
        {
            window = await TestWindow.Open(Samples.PreparedClient());
            stage.Use(window.Shell);
            await window.ShowMod("minimap_mod");
            stage.Shoot("mod-07-minimap");
            window.Shell.ModDetail.Settings.ShowsAdvanced = true;
            stage.ScrollToEnd();
            stage.Shoot("mod-08-minimap-weitere");
            await window.ShowMod("loot_mod");
            stage.Shoot("mod-09-startet-nicht");
        }

        // The names of the items come from the folder of the game.
        TestInstall server = WindowTests.Server();
        window = await TestWindow.Open(server, client);
        shell = window.Shell;
        PlayersViewModel players = shell.ModDetail.Players;
        stage.Use(shell);
        await window.ShowMod("loot_mod_server");
        stage.Shoot("mod-10-fuer-wen");
        PlayerRow player = players.Players[0], other = players.Players[1];
        await window.Enter(() => player.Label = "Beispiel");
        await window.Press(player, nameof(PlayerRow.ToggleCommand));
        stage.Shoot("mod-11-spieler-ausgeschaltet");
        await window.Press(player, nameof(PlayerRow.ToggleCommand));
        stage.Shoot("mod-12-spieler-eigene-einstellungen");
        player.IsOpen = true;
        await window.Press(player.Categories[2], nameof(CategoryRow.ToggleCommand));
        await window.Enter(() => player.Categories[1].Radius = 4.5);
        await window.Enter(() => player.Picker.SearchText = "fackel");
        await window.Press(player.Picker.Hits[0], nameof(ItemHit.AddCommand));
        await window.Press(shell, nameof(shell.CloseMessageCommand));
        stage.Shoot("mod-13-einzelheiten");
        stage.ScrollToEnd();
        stage.Shoot("mod-14-einzelheiten-unten");
        // Coming back it is at the top again.
        await window.ShowMod("loot_mod_server", shell.ModDetail.Settings);
        stage.ScrollToEnd();
        await window.ShowMod("loot_mod_server");
        player.IsOpen = false;
        await window.Press(shell, nameof(shell.CloseMessageCommand));
        new ServerPermissions(server.Install, "standard").SetLimits(false, null, new[] { "ground_pickables", "enemy_corpses" }, null);
        other.IsOpen = true;
        await window.Press(shell, nameof(shell.RefreshCommand));
        stage.Shoot("mod-15-hindernisse");
        await window.ShowMod("loot_mod_server", shell.ModDetail.Settings);
        shell.ModDetail.Settings.ShowsAdvanced = true;
        stage.Shoot("mod-16-server-einstellungen");
        File.Delete(server.PathOf("esl/data/loot_mod_server/seen_players.json"));
        File.Delete(server.PathOf("esl/config/standard/loot_mod_server/loot_server_settings.json"));
        await window.ShowMod("loot_mod_server");
        stage.Shoot("mod-17-niemand");
        players.Everyone.IsOpen = true;
        await window.Press(players.Everyone.Categories[2], nameof(CategoryRow.ToggleCommand));
        await window.Press(shell, nameof(shell.CloseMessageCommand));
        stage.Shoot("mod-17-niemand-nie-einsammeln");
        await window.Press(players.Everyone, nameof(PlayerRow.ToggleCommand));
        stage.Shoot("mod-17-fuer-alle-aus");

        window = await TestWindow.Open(WindowTests.Server("2.0.0"));
        stage.Use(window.Shell);
        await window.ShowMod("loot_mod_server");
        stage.Shoot("mod-17-alte-mod");

        window = await TestWindow.Open(WindowTests.ServerWithOtherProfile());
        stage.Use(window.Shell);
        await window.ShowMod("loot_mod_server");
        stage.Shoot("mod-18-anderes-profil-laeuft");
        await window.Press(window.Shell.ModDetail.Players.Players.First(p => p.StillOnText.Length > 0), nameof(PlayerRow.SwitchOffThereCommand));

        server = WindowTests.ServerWithOtherProfile();
        server.Write("esl/config/welt-b/loot_mod_server/loot_server_settings.json", "{ damaged");
        window = await TestWindow.Open(server);
        stage.Use(window.Shell);
        await window.ShowMod("loot_mod_server");
        stage.Shoot("mod-19-anderes-profil-liste-beschaedigt");

        server = WindowTests.ServerWithOtherProfile().WithRealProgram(0, 0);
        ServerPermissions chosen = new(server.Install, "welt-b");
        chosen.Enable(chosen.Seen()[0].Key);
        chosen.SetLimits(null, true, null, null);
        File.Delete(server.PathOf("esl/state/status.json"));
        using ServerTests.ClosedProcess service = new(server);
        window = await TestWindow.Open(server);
        stage.Use(window.Shell);
        await window.ShowMod("loot_mod_server");
        stage.Shoot("mod-20-profil-nicht-bekannt");
        await window.ShowMod("loot_mod_server", window.Shell.ModDetail.Settings);
        stage.Shoot("mod-21-einstellungen-profil-nicht-bekannt");
    }

    /// <summary>The smallest window, and texts that Windows shows at 150 %.</summary>
    public static async Task Sizes(Stage stage, string kind)
    {
        TestInstall client = WindowTests.ClientWithAllKinds();
        client.Write("esl/data/loot_mod/item_catalog.json", Catalog);
        TestWindow window = await TestWindow.Open(client, WindowTests.Server());
        ShellViewModel shell = window.Shell;
        SettingsViewModel settings = shell.ModDetail.Settings;
        stage.Use(shell);
        await window.ShowMod("loot_mod");
        await window.Enter(() => settings.Fields[3].Number = 125);
        settings.ShowsAdvanced = true;
        stage.Shoot($"{kind}-einstellungen");
        stage.ScrollToEnd();
        stage.Shoot($"{kind}-einstellungen-unten");
        await window.ShowMod("loot_mod", shell.ModDetail.Exclusions);
        await window.Enter(() => shell.ModDetail.Exclusions.Picker.SearchText = "stein");
        await window.Press(shell.ModDetail.Exclusions.Picker.Hits.First(h => h.IsGroup), nameof(ItemHit.AddCommand));
        stage.Shoot($"{kind}-nie-einsammeln");
        await window.Press(shell, nameof(shell.SelectServerCommand));
        await window.ShowMod("loot_mod_server");
        PlayerRow player = shell.ModDetail.Players.Players[1];
        await window.Press(player, nameof(PlayerRow.OwnCommand));
        await window.Press(shell, nameof(shell.CloseMessageCommand));
        player.IsOpen = true;
        stage.Shoot($"{kind}-fuer-wen");
        stage.ScrollToEnd();
        stage.Shoot($"{kind}-fuer-wen-unten");
    }

    /// <summary>Without the way of the key through WPF: that needs a window with the focus.</summary>
    private static async Task CheckKeyBox(KeyBox box, SettingRow row)
    {
        Check.That(!box.Press(Key.F8) && row.KeyName == "F9", "does nothing before the click");
        await Click(box);
        Check.That(box.IsWaiting && box.Press(Key.Escape) && !box.IsWaiting && row.KeyName == "F9", "Esc changes nothing");
        await Click(box);
        Check.That(box.Press(Key.F12) && row.Error.StartsWith("F12", StringComparison.Ordinal) && box.KeyName == "F9", "refused, and the old key stays");
        await Click(box);
        Check.That(box.Press(Key.F9) && row.Error.Length == 0, "the same key is no error");
        await Click(box);
        Check.That(!box.Press(Key.Tab) && !box.IsWaiting, "Tab goes on");
    }

    private static async Task Click(KeyBox box)
    {
        ((IInvokeProvider)new ButtonAutomationPeer(box)).Invoke();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
    }

    // Invented numbers, the shape of the real list: no categories, and many items that share a name.
    private const string Catalog = """
        {"schema": 1, "source": {"build": "1", "files": []}, "items": [
          {"id": "0x1A2B3C01", "de": "Fackel", "en": "Torch", "key": "Light_Torch_T1", "stack": 1},
          {"id": "0x1A2B3C02", "de": "Fackel", "en": "Torch", "key": "Light_Torch_T2", "stack": 1},
          {"id": "0x1A2B3C03", "de": "Zweig", "en": "Twig", "key": "Material_Twig", "stack": 50},
          {"id": "0x1A2B3C04", "de": "Stein", "en": "Stone", "key": "Material_Stone", "stack": 50},
          {"id": "0x1A2B3C05", "de": "Steinblock", "en": "Stone Block", "key": "Block_Stone_T1", "stack": 50},
          {"id": "0x1A2B3C06", "de": "Steinblock", "en": "Stone Block", "key": "Block_Stone_T2", "stack": 50},
          {"id": "0x1A2B3C07", "de": "Runder Steinfensterrahmen", "en": "Round Stone Window Frame", "key": "Prop_Window_Round_Stone", "stack": 50},
          {"id": "0x1A2B3C08", "de": "Steinpfeil", "en": "Stone Arrow", "key": "Ammo_Arrow_Stone", "stack": 100},
          {"id": "0x1A2B3C09", "de": "Steinsäule", "en": "Stone Pillar", "key": "Prop_Pillar_Stone", "stack": 50},
          {"id": "0x1A2B3C0A", "de": "Steintreppe", "en": "Stone Stairs", "key": "Prop_Stairs_Stone", "stack": 50},
          {"id": "0x1A2B3C0B", "de": "Kalkstein", "en": "Limestone", "key": "Material_Limestone", "stack": 50},
          {"id": "0x1A2B3C0C", "de": "Steinofen", "en": "Stone Oven", "key": "Prop_Oven_Stone", "stack": 1},
          {"id": "0x1A2B3C0D", "de": "Steinbank", "en": "Stone Bench", "key": "Prop_Bench_Stone", "stack": 1},
          {"id": "0x1A2B3C0E", "de": "Steinzaun", "en": "Stone Fence", "key": "Prop_Fence_Stone", "stack": 50}]}
        """;
}
