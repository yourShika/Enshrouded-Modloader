using Esl.Core;
using Esl.ViewModels;

namespace Esl.Tests;

/// <summary>What pages, switches and the bar say together while a user does something.</summary>
public static partial class WindowTests
{
    /// <summary>An installation of 0.9 with both mods on, beside other loaders that are off: nothing says otherwise anywhere.</summary>
    [Test(9)]
    public static void OldInstallationBesideOtherLoaders() => UiThread.Run(async () =>
    {
        TestWindow window = await TestWindow.Open(OldProfiles.WithOtherLoaders());
        ShellViewModel shell = window.Shell;
        Check.That(shell.Mods.Rows.Count == 2 && shell.Mods.Rows.All(r => r is { IsOn: true, StatusText: "Startet mit dem Spiel", Tone: Tone.Good }) && shell.Mods.Notices.Count + shell.Mods.Elsewhere.Count == 0);
        Check.That(shell is { StateDetail: "Nächster Start: 2 Mods, Profil „Standard“", StartText: "_Spielen", ShowsStartWithoutMods: true, Profiles.Count: 1 });

        await window.Show(shell.Others);
        OtherLoaderRow shroudtopia = shell.Others.Loaders.Single(l => l.Name == "Shroudtopia"), greeneye = shell.Others.Loaders.Single(l => l != shroudtopia);
        Check.That(shroudtopia is { IsOn: false, StatusText: "Ausgeschaltet", StatusGlyph: Glyphs.Off } && shroudtopia.Mods.Single() is { IsOn: true, StatusText: "Pausiert", StatusGlyph: Glyphs.Paused });
        OtherModRow portals = greeneye.Mods.Single();
        Check.That(portals is { IsOn: false, StatusText: "Ausgeschaltet", StatusGlyph: Glyphs.Off });
        await window.Press(portals, nameof(OtherRow.ToggleCommand));
        Check.That(portals is { IsOn: true, StatusText: "Startet mit dem Spiel", StatusGlyph: Glyphs.Good, Tone: Tone.Good }, $"{portals.StatusText} {portals.Tone} {portals.Explanation}");
        await window.Press(portals, nameof(OtherRow.ToggleCommand));
        Check.That(!portals.IsOn);
        window.Says("„Town Portals“ ist ausgeschaltet.", Tone.Good);

        // Nothing to leave out: a second button would do the same as the first.
        await window.Show(shell.Mods);
        Check.That(!shell.HasMessage, "that belonged to the other page");
        foreach (ModRow row in shell.Mods.Rows)
            await window.Press(row, nameof(ModRow.ToggleCommand));
        Check.That(shell is { ShowsStart: true, ShowsStartWithoutMods: false, ShowsStartWithMods: false });
    });

    /// <summary>Only the mod that was switched waits for the next start. The other one runs, and that is what it says.</summary>
    [Test(9)]
    public static void OneSwitchWhileTheGameRuns() => UiThread.Run(async () =>
    {
        TestInstall client = Client();
        TestWindow window = await TestWindow.Open(client);
        ShellViewModel shell = window.Shell;
        ModRow loot = shell.Mods.Rows.First(r => r.Id == "loot_mod"), minimap = shell.Mods.Rows.First(r => r.Id == "minimap_mod");
        await window.Press(minimap, nameof(ModRow.ToggleCommand));
        WriteStatus(client, Processes.Find(Environment.ProcessId)!, ("loot_mod", "active"), ("minimap_mod", "disabled"));
        await window.Press(minimap, nameof(ModRow.ToggleCommand));
        Check.That(loot is { StatusText: "Läuft", Tone: Tone.Good } && minimap is { IsOn: true, StatusText: "Ab dem nächsten Start" } && shell.Mods.Notices.Count == 1, $"{loot.StatusText}, {minimap.StatusText}");

        // Other settings, the same mods: both still run, and the notice says that something changed.
        string other = Profiles.Create(client.Install, "Anders", new[] { "loot_mod" }, "standard").Id;
        ModeSwitch.UseProfile(client.Install, other, "cli");
        await window.Press(shell, nameof(shell.RefreshCommand));
        Check.That(loot.StatusText == "Läuft" && minimap.StatusText == "Ausgeschaltet" && shell.Mods.Notices.Single().Text.Contains("noch mit der alten Auswahl"), minimap.StatusText);
    });

    /// <summary>A mod that stays locked is not reported as if it would start.</summary>
    [Test(9)]
    public static void InstallingALockedModAgain() => UiThread.Run(async () =>
    {
        TestInstall client = Client();
        string hash = ModStore.Load(client.Install).First(m => m.Id == "loot_mod").EntrySha256;
        client.Write("esl/state/quarantine.json", $$"""{"schema": 1, "mods": [{"id": "loot_mod", "sha256": "{{hash}}", "reason": "crash_in_start", "since": "2026-12-24T12:00:00Z"}], "snapshots": []}""");
        TestWindow window = await TestWindow.Open(client);
        window.Desktop.Packages = new[] { Packages.Zip(Packages.FromExample("esl.mod.json")) };
        await window.Press(window.Shell, nameof(ShellViewModel.AddModCommand));
        await window.Accept();
        window.Says("ist installiert, startet so aber noch nicht.", Tone.Attention);
    });

    /// <summary>Two packages extracted by hand, nothing else done: the window says that it collects for all, and changes nothing by looking.</summary>
    [Test(9)]
    public static void ServerWithTwoExtractedPackages() => UiThread.Run(async () =>
    {
        TestInstall server = new(Side.Server);
        foreach (ZipItem file in Packages.NewLoader(Side.Server, 12).Concat(Packages.InPlace(Packages.ServerMod(), "loot_mod_server")))
            server.Write(file.Name, file.Data);
        string before = server.Snapshot();
        TestWindow window = await TestWindow.Open(server);
        ShellViewModel shell = window.Shell;
        await window.Show(shell.Mods);
        ModRow mod = shell.Mods.Rows.Single();
        Check.That(mod is { StatusText: "Startet mit dem Server", NextStep: "" }, mod.StatusText + mod.NextStep);
        Check.Equal("Standard", shell.SelectedProfile!.Name);
        await window.ShowMod("loot_mod_server");
        Check.That(shell.ModDetail.Players is { HasEveryone: true, Everyone.IsActive: true, Notices.Count: 0, NotReady: "" });
        Check.Equal(before, server.Snapshot());

        await window.Press(shell.ModDetail.Players.Everyone.Categories[2], nameof(CategoryRow.ToggleCommand));
        Check.That(File.Exists(server.PathOf("esl/config/standard/loot_mod_server/loot_server_settings.json")) && ModeSwitch.Read(server.Install).On);
        await window.Show(shell.Mods);
        await window.Press(mod, nameof(ModRow.ToggleCommand));
        Check.That(ModeSwitch.Read(server.Install).On && !Profiles.Active(server.Install)!.IsEnabled("loot_mod_server") && mod.StatusText == "Ausgeschaltet", mod.StatusText);
    });

    /// <summary>The server part starts, but does nothing if it is off for everybody. The list says so, and only then.</summary>
    [Test(9)]
    public static void ServerModSaysThatNobodyIsChosen() => UiThread.Run(async () =>
    {
        TestInstall server = Server();
        TestWindow window = await TestWindow.Open(server);
        ShellViewModel shell = window.Shell;
        await window.Show(shell.Mods);
        ModRow mod = shell.Mods.Rows.Single();
        Check.That(mod is { StatusText: "Startet mit dem Server", Explanation: "", NextStep: "" }, "for all players without any setting: " + mod.NextStep);
        await window.ShowMod("loot_mod_server");
        await window.Press(shell.ModDetail.Players.Everyone, nameof(PlayerRow.ToggleCommand));
        await window.Press(shell.ModDetail, nameof(PageViewModel.BackCommand));
        Check.That(mod.NextStep.StartsWith("So sammelt der Server für niemanden.", StringComparison.Ordinal), mod.NextStep);
        await window.Press(mod, nameof(ModRow.SettingsCommand));
        await window.Press(shell.ModDetail.Players.Players[0], nameof(PlayerRow.ToggleCommand));
        await window.Press(shell.ModDetail, nameof(PageViewModel.BackCommand));
        Check.Equal("", mod.NextStep, "one is enough");
        foreach ((bool? enabled, bool? observeOnly, string[]? categories) in new (bool?, bool?, string[]?)[] { (false, null, null), (true, true, null), (null, false, new[] { "world_chests" }) })
        {
            new ServerPermissions(server.Install, "standard").SetLimits(enabled, observeOnly, categories, null);
            await window.Press(shell, nameof(shell.RefreshCommand));
            Check.That(mod.NextStep.Length > 0, "what is in the way of all counts, too");
        }
        new ServerPermissions(server.Install, "standard").SetLimits(null, null, new[] { "enemy_corpses" }, null);
        await window.Press(shell, nameof(shell.RefreshCommand));
        await window.Press(mod, nameof(ModRow.ToggleCommand));
        Check.Equal("", mod.NextStep, "a mod that is off has no next step");
    });
}
