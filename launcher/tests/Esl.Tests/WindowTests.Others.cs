using System.Text;
using Esl.Core;
using Esl.ViewModels;

namespace Esl.Tests;

/// <summary>Other loaders and their mods.</summary>
public static partial class WindowTests
{
    [Test(9)]
    public static void OtherLoaderPage() => UiThread.Run(async () =>
    {
        TestInstall client = Client();
        TestWindow window = await TestWindow.Open(client);
        OthersViewModel page = window.Shell.Others;
        await window.Show(page);
        Check.That(page is { IsEmpty: true, LastChange: "", Loaders.Count: 0, Notices.Count: 0 });

        const string config = """{"active": true, "bootDelay": 0, "mods": {"minimap_mod": {"active": true, "max_icons": 64}}}""";
        client.Write("shroudtopia.dll", "x");
        client.Write("winmm.dll", Packages.Text("shroudtopia.dll"));
        client.Write("shroudtopia.json", config);
        foreach (string id in new[] { "loot_mod", "minimap_mod" })
        {
            client.Write($"mods/{id}/mod.json", $$"""{"id": "{{id}}", "version": "1.0"}""");
            client.Write($"mods/{id}/{id}.dll", "x");
        }
        client.Write("esl/data/minimap_mod/cave_trails/a.bin", "EMCAVE01\x02\0\0\0");
        await window.Press(window.Shell, nameof(ShellViewModel.RefreshCommand));
        OtherLoaderRow loader = page.Loaders.Single();
        Check.That(!page.IsEmpty && loader is { Name: "Shroudtopia", IsOn: true, CanSwitch: true, IsFree: true, HasSettings: true, StatusText: "Startet mit dem Spiel" });
        Check.That(loader.Mods.Select(m => m.Id).SequenceEqual(new[] { "loot_mod", "minimap_mod" }) && loader.Mods.All(m => m is { StatusText: "Startet mit dem Spiel", Version: "1.0" }));

        // The page of our own mods leads here.
        await window.Show(window.Shell.Mods);
        Check.That(window.Shell.Mods.Rows.All(r => r.StatusText == "Konflikt" && r.Explanation.StartsWith("Wird bereits von Shroudtopia geladen.", StringComparison.Ordinal)), window.Shell.Mods.Rows[0].Explanation);
        await window.Show(page);

        // A mod alone, then the whole loader: the switch of a mod keeps its position.
        await window.Press(loader.Mods[0], nameof(OtherRow.ToggleCommand));
        window.Says("„loot_mod“ ist ausgeschaltet.", Tone.Good);
        Check.That(loader.Mods[0] is { IsOn: false, StatusText: "Ausgeschaltet" } && page.LastChange == "loot_mod ausgeschaltet" && page.CanUndo);
        await window.Press(loader, nameof(OtherRow.ToggleCommand));
        window.Says("Shroudtopia ist ausgeschaltet. Damit pausieren auch: minimap_mod.", Tone.Good);
        Check.That(loader is { IsOn: false, StatusText: "Ausgeschaltet", Explanation: "" });
        Check.That(loader.Mods[1] is { IsOn: true, StatusText: "Pausiert", Explanation: "Shroudtopia ist ausgeschaltet. Im ESL Loader ist sie schon eingeschaltet. Hier brauchst du sie nicht.", Tone: Tone.Attention }, loader.Mods[1].Explanation);
        await window.Press(loader.Mods[0], nameof(OtherRow.ToggleCommand));
        window.Says("Sie startet erst, wenn auch Shroudtopia startet.", Tone.Good);
        for (int i = 0; i < 3; ++i)
            await window.Press(page, nameof(page.UndoCommand));
        window.Says("Zurückgenommen: loot_mod ausgeschaltet.", Tone.Good);
        Check.That(config == client.Read("shroudtopia.json") && loader.IsOn && loader.Mods.All(m => m.IsOn) && page.LastChange.Length == 0);

        // Another program changed the value since. Nothing is taken back, and the page says why before anybody asks.
        await window.Press(loader.Mods[0], nameof(OtherRow.ToggleCommand));
        client.Write("mods/loot_mod/mod.json", """{"id": "loot_mod", "version": "2.0"}""");
        await window.Shell.PollAsync();
        await window.Shell.Settled();
        Check.That(!page.CanUndo && page.UndoProblem.Contains("mods/loot_mod/mod.json"), page.UndoProblem);
        await window.Press(page, nameof(page.KeepCommand));
        Check.That(page.LastChange.Length == 0 && loader.Mods[0] is { IsOn: true, Version: "2.0" });

        Notice caves = page.Notices.Single();
        await window.Press(caves, nameof(Notice.ActionCommand));
        Check.That(window.Shell.Question!.Text.Contains("neue Format"), window.Shell.Question.Text);
        await window.Answer(yes: true);
        Check.That(File.Exists(client.PathOf("mods/minimap_mod/cave_trails/a.bin")) && page.Notices.Count == 0);
    });

    [Test(9)]
    public static void OtherLoaderSettings() => UiThread.Run(async () =>
    {
        TestInstall client = Client();
        client.Write("dbgcore.dll", Encoding.Unicode.GetBytes("MZ Greeneye Loader"));
        client.Write("greeneye/auto-loot/mod.json", """{"id": "auto-loot", "name": "Autoloot", "enabled": true}""");
        client.Write("greeneye/auto-loot/autoloot.ini", "[Loot]\nenabled = on\nradius = 5\n[Other]\nx=1\n");
        client.Write("greeneye/town-portal/mod.json", """{"id": "town-portal", "name": "Portale", "enabled": false}""");
        client.Write("greeneye/town-portal/town-portal.ini", "LiveView=auto\n");
        TestWindow window = await TestWindow.Open(client);
        OthersViewModel page = window.Shell.Others;
        OtherDetailViewModel detail = window.Shell.OtherDetail;
        await window.Show(window.Shell.Mods);
        Check.That(window.Shell.Mods.Rows.Single(r => r.Id == "loot_mod") is { StatusText: "Konflikt" } loot && loot.Explanation.Contains("Andere Loader"), "Greeneye starts");
        await window.Show(page);
        OtherLoaderRow greeneye = page.Loaders.Single();
        Check.That(greeneye is { HasSettings: false } && greeneye.Mods[0] is { HasSettings: true, Tone: Tone.Attention });
        await window.Press(greeneye.Mods[0], nameof(OtherRow.SettingsCommand));
        Check.That(window.Shell.SelectedPage.Shown == detail && detail is { HasParent: true, Title: "Autoloot", IsReady: true, Notices.Count: 0 } && detail.Intro.Contains("greeneye/auto-loot/autoloot.ini"), detail.Intro);
        Check.Equal("Loot,Other", string.Join(",", detail.Groups.Select(g => g.Title)));
        OtherSettingRow on = detail.Groups[0].Rows[0], radius = detail.Groups[0].Rows[1];
        Check.That(on is { IsSwitch: true, IsOn: true } && radius is { IsText: true, Text: "5", Hint: "1 bis 50.", Label: "Reichweite (Meter)" }, radius.Hint);
        await window.Press(on, nameof(on.ToggleCommand));
        Check.That(!on.IsOn && client.Read("greeneye/auto-loot/autoloot.ini").Contains("enabled = off"));
        await window.Enter(() => radius.Text = "80");
        Check.That(radius.Error.Contains("ein Wert von 1 bis 50") && radius.Text == "80", radius.Error);
        await window.Enter(() => radius.Text = "7,5");
        Check.That(radius.Error.Length == 0 && radius.Text == "7,5" && client.Read("greeneye/auto-loot/autoloot.ini").Contains("radius = 7.5"));
        window.Says("Gespeichert: Reichweite (Meter).", Tone.Good);

        // A choice has a German name; the file gets its own word.
        await window.Press(detail, nameof(detail.BackCommand));
        await window.Press(greeneye.Mods[1], nameof(OtherRow.SettingsCommand));
        OtherSettingRow view = detail.Groups.Single().Rows.Single();
        Check.That(view is { IsChoice: true, Text: "Automatisch" } && view.Choices.Contains("Schnell") && detail.Groups[0].Title.Length == 0);
        await window.Enter(() => view.Text = "Schnell");
        Check.That(view.Text == "Schnell" && client.Read("greeneye/town-portal/town-portal.ini") == "LiveView=Fast\n");
        window.Shell.Others.LeaveDetail();
        await window.Show(page);
        await window.Press(page, nameof(page.UndoCommand));

        // Switched off, it no longer keeps Loot Magnet out.
        Check.That(page.LastChange == "Autoloot: „Reichweite (Meter)“ geändert", page.LastChange);
        await window.Press(greeneye, nameof(OtherRow.ToggleCommand));
        await window.Show(window.Shell.Mods);
        Check.Equal("Startet mit dem Spiel", window.Shell.Mods.Rows.Single(r => r.Id == "loot_mod").StatusText);
        await window.Show(page);
        await window.Enter(() => _ = detail.Show("greeneye", "gone", "Weg"));
        Check.That(!detail.IsReady);
    });

    [Test(9)]
    public static void LoaderThatChangesGameFilesAsksFirst() => UiThread.Run(async () =>
    {
        TestInstall client = Client();
        client.Write("dbghelp.dll", "MZ EML_CONSOLE");
        client.Write("enshrouded.kfc.bak", "x");
        TestWindow window = await TestWindow.Open(client);
        OthersViewModel page = window.Shell.Others;
        await window.Show(page);
        OtherLoaderRow eml = page.Loaders.Single();
        Check.That(eml.Explanation.Contains("auch ohne Mods") && eml.Tone == Tone.Attention && page.Traces.Single().Name == "Geänderte Spieldaten");
        await window.Press(eml, nameof(OtherRow.ToggleCommand));
        Check.That(!eml.IsOn && !window.Shell.HasQuestion, "off is harmless");
        await window.Press(eml, nameof(OtherRow.ToggleCommand));
        Check.That(window.Shell.Question!.Text.Contains("enshrouded.kfc_resources"), window.Shell.Question.Text);
        await window.Answer(yes: false);
        Check.That(!eml.IsOn && File.Exists(client.PathOf("dbghelp.dll.esl-aus")));
        await window.Press(eml, nameof(OtherRow.ToggleCommand));
        await window.Answer(yes: true);
        Check.That(eml.IsOn && File.Exists(client.PathOf("dbghelp.dll")));
    });
}
