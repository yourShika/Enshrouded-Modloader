using System.IO;
using System.Text.Json.Nodes;
using Esl.Core;
using Esl.Tests;
using Esl.ViewModels;

namespace Esl.Views.Scenes;

/// <summary>Installations that several areas draw.</summary>
internal static class Samples
{
    /// <summary>A real esl.settings.json of the minimap; null takes the one of the example.</summary>
    public static string? SettingsFile { get; set; }

    public static List<ZipItem> Minimap()
    {
        List<ZipItem> package = Packages.FromExample("esl.mod.minimap.json");
        return SettingsFile == null ? package : Packages.WithSettings(package, File.ReadAllBytes(SettingsFile));
    }

    /// <summary>A client with everything a page can show, among it Shroudtopia and a locked mod.</summary>
    public static TestInstall PreparedClient()
    {
        TestInstall client = new TestInstall().WithLoader();
        client.Add(Minimap());
        client.Add(Packages.FromExample("esl.mod.json"));
        client.Add(Packages.Mod("versuch", "0.3.0", m =>
        {
            m["name"] = "Versuchsmod";
            m["game"]!["tested"] = new JsonArray("1");
        }));
        client.Write("esl/data/loot_mod/item_catalog.json", ExclusionTests.Catalog);
        client.Write("shroudtopia.dll", "x");
        client.Write("winmm.dll", Packages.Text("shroudtopia.dll"));
        client.Write("shroudtopia.json", """{"active": true, "mods": {"minimap_mod": {"active": true, "size": 25, "show_caves": false}}}""");
        client.Write("mods/minimap_mod/minimap_mod.dll", "x");
        client.Write("mods/minimap_mod/mod.json", """{"id": "minimap_mod"}""");
        client.Write("esl/data/minimap_mod/cave_trails/a.bin", "EMCAVE01\x02\0\0\0");
        client.Write("esl/logs/esl-client.log", string.Concat(Enumerable.Range(0, 60).Select(i =>
            $"2026-12-24T10:00:{i:00}.000Z {(i % 20 == 7 ? "WARN " : "INFO ")} [{(i % 3 == 0 ? "minimap_mod" : "loader")}] Beispielzeile {i} mit etwas mehr Text, damit auch lange Zeilen im Bild zu sehen sind und gescrollt werden muss.\n")));
        string hash = ModStore.Load(client.Install).First(m => m.Id == "loot_mod").EntrySha256;
        client.Write("esl/state/quarantine.json", $$"""{"schema": 1, "mods": [{"id": "loot_mod", "sha256": "{{hash}}", "reason": "crash_in_start", "since": "2026-12-24T12:00:00Z"}], "snapshots": []}""");
        return client;
    }

    public static async Task StartServer(TestWindow window)
    {
        await window.Press(window.Shell, nameof(ShellViewModel.StartWithModsCommand));
        if (window.Shell.HasQuestion)
            await window.Answer(yes: true);
        await UntilTheServerRuns(window);
    }

    public static async Task UntilTheServerRuns(TestWindow window)
    {
        for (int i = 0; i < 200 && !window.Shell.CanStop; ++i)
        {
            await Task.Delay(50);
            await window.Shell.PollAsync();
        }
        await window.Shell.Settled();
        Check.That(window.Shell.CanStop, "the server did not start");
    }
}
