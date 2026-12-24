using System.Text.Json.Nodes;
using System.Windows.Input;
using Esl.Core;
using Esl.ViewModels;

namespace Esl.Tests;

/// <summary>The view models behind every button and page, without a window.</summary>
public static class WindowTests
{
    private const string LootFolder = "esl/config/beide/loot_mod/";
    private const string Player = "0x0123456789abcdef";
    private const string OtherPlayer = "0x00000000000000ff";

    /// <summary>A client with loader and both 2.0.0 mods.</summary>
    internal static TestInstall Client()
    {
        TestInstall test = new TestInstall().WithLoader();
        test.Add(Packages.FromExample("esl.mod.minimap.json"));
        test.Add(Packages.FromExample("esl.mod.json"));
        return test;
    }

    internal static TestInstall Server()
    {
        TestInstall test = new TestInstall(Side.Server, "27410843").WithLoader();
        test.Add(Packages.ServerMod());
        test.Write("esl/data/loot_mod_server/seen_players.json", $$"""
            {"schema": 1, "players": [
              {"key": "{{Player}}", "slot": 1, "rights": 15, "first": "2026-12-24T10:00:00Z", "last": "2026-12-24T12:00:00Z", "online": true},
              {"key": "{{OtherPlayer}}", "slot": 2, "rights": 1, "first": "2026-12-24T10:00:00Z", "last": "2026-12-24T11:00:00Z", "online": false}]}
            """);
        return test;
    }

    [Test(9)]
    public static void FindsTheTargetsAndSwitchesBetweenThem() => UiThread.Run(async () =>
    {
        TestInstall client = Client(), server = Server();
        TestWindow window = await TestWindow.Open(client, server);
        ShellViewModel shell = window.Shell;
        Check.That(shell is { IsClient: true, IsServer: false, TargetTitle: "Spielclient", BuildText: "27410447", LoaderText: "aus", RunText: "läuft nicht" });
        Check.Equal(client.Folder, shell.Folder);
        Check.Equal("Beide", shell.SelectedProfile!.Name);
        Check.Equal("Vanilla,Nur Loot,Nur Minimap,Beide", string.Join(",", shell.Profiles.Select(p => p.Name).OrderByDescending(n => n == "Vanilla").ThenByDescending(n => n.StartsWith("Nur", StringComparison.Ordinal)).ThenBy(n => n)));
        Check.Equal("Mods,Einstellungen,Ausschlüsse,Freigaben,Profile,Pakete,Andere Loader,Protokoll,Diagnose", string.Join(",", shell.Pages.Select(p => p.Title)));

        await window.Show(shell.Exclusions);
        await window.Press(shell, nameof(shell.SelectServerCommand));
        Check.That(shell is { IsServer: true, TargetTitle: "Dedicated Server", BuildText: "27410843", StartText: "_Server starten" });
        Check.Equal(server.Folder, shell.Folder);
        Check.Equal("Dedicated Server", shell.SelectedProfile!.Name);
        Check.That(!shell.Pages.Contains(shell.Exclusions));
        Check.That(shell.SelectedPage == shell.Mods, "a page that the target does not have is left");
        Check.Equal("loot_mod_server", shell.Mods.Rows.Single().Id);
        await window.Press(shell, nameof(shell.SelectClientCommand));
        Check.Equal(2, shell.Mods.Rows.Count);
        await window.Press(shell, nameof(shell.ShowFolderCommand));
        Check.Equal(client.Folder, window.Desktop.Opened.Single());
    });

    [Test(9)]
    public static void SteamFolderAndOwnFolder() => UiThread.Run(async () =>
    {
        TestInstall steam = Client(), other = new TestInstall(build: "1"), server = Server();
        string data = TestFolder.New("window");
        TestWindow window = await TestWindow.Open(data, Path.GetFullPath(Path.Combine(steam.Folder, "..", "..", "..")));
        ShellViewModel shell = window.Shell;
        Check.Equal(steam.Folder, shell.Folder);
        Check.That(!shell.IsOwnFolder);

        window.Desktop.Folder = null;
        await window.Press(shell, nameof(shell.ChooseFolderCommand));
        Check.Equal(steam.Folder, shell.Folder, "cancelled");
        window.Desktop.Folder = TestFolder.New("empty");
        await window.Press(shell, nameof(shell.ChooseFolderCommand));
        window.Says("weder „enshrouded.exe“ noch „enshrouded_server.exe“", Tone.Problem);
        Check.Equal(steam.Folder, shell.Folder);
        window.Desktop.Folder = other.Folder;
        await window.Press(shell, nameof(shell.ChooseFolderCommand));
        Check.That(shell.Folder == other.Folder && shell.IsOwnFolder && shell.BuildText == "1");
        Check.That(shell.Mods is { IsReady: false }, shell.Mods.NotReady);

        // The folder of the other target switches to it.
        window.Desktop.Folder = server.Folder;
        await window.Press(shell, nameof(shell.ChooseFolderCommand));
        Check.That(shell.IsServer && shell.Folder == server.Folder);
        window.Says("Dedicated Server", Tone.Neutral);

        // Both choices are remembered.
        shell = (window = await TestWindow.Open(data, null)).Shell;
        Check.That(shell.IsServer && shell.Folder == server.Folder);
        await window.Press(shell, nameof(shell.SelectClientCommand));
        Check.Equal(other.Folder, shell.Folder);
        await window.Press(shell, nameof(shell.UseSteamFolderCommand));
        Check.That(!shell.HasInstall && !shell.CanStart && !shell.IsOwnFolder, "no Steam in this window");
    });

    [Test(9)]
    public static void NothingFound() => UiThread.Run(async () =>
    {
        TestWindow window = await TestWindow.Open();
        Check.That(window.Shell is { HasInstall: false, CanStart: false, CanStop: false, CanKill: false, HasProfiles: false, HasMessage: false });
        Check.That(window.Shell.FolderProblem.Contains("„enshrouded.exe“"));
        // Every page and the timer have to live with it.
        foreach (PageViewModel page in window.Shell.Pages)
            await window.Show(page);
        await window.Shell.PollAsync();
        await window.Press(window.Shell, nameof(ShellViewModel.StartCommand));
        await window.Press(window.Shell, nameof(ShellViewModel.StartWithoutModsCommand));
        await window.Press(window.Shell.Packages, nameof(PackagesViewModel.OpenCommand));
        Check.That(!window.Shell.HasMessage, window.Shell.Message?.Text);
    });

    [Test(9)]
    public static void StartWithProfileAndWithoutMods() => UiThread.Run(async () =>
    {
        TestInstall client = Client();
        TestWindow window = await TestWindow.Open(client);
        ShellViewModel shell = window.Shell;
        Check.Equal("Eigene Mods sind aus. „Mit Profil starten“ oder ein anderes Profil schaltet sie wieder ein.", shell.Mods.Notices.Single().Text);
        await window.Press(shell, nameof(shell.StartCommand));
        Check.Equal(Steam.ClientStartUri, window.Desktop.Opened.Single());
        window.Says("mit dem Profil „Beide“", Tone.Good);
        Check.That(ModeSwitch.Read(client.Install) is { On: true, Profile: "beide" });
        Check.Equal("an", shell.LoaderText);
        Check.Equal(0, shell.Mods.Notices.Count);

        await window.Press(shell, nameof(shell.StartWithoutModsCommand));
        Check.Equal(2, window.Desktop.Opened.Count);
        window.Says("Vanilla", Tone.Neutral);
        Check.Equal(ProxyState.Off, Proxy.StateOf(client.Install));
        Check.Equal("aus", shell.LoaderText);
        Check.Equal("Beide", shell.SelectedProfile!.Name, "the profile is remembered");
        await window.Enter(() => shell.SelectedProfile = shell.Profiles.First(p => p.Id == "nur-loot"));
        Check.That(ModeSwitch.Read(client.Install) is { On: true, Profile: "nur-loot" } && Proxy.StateOf(client.Install) == ProxyState.Ours);
        window.Says("Eigene Mods sind damit wieder eingeschaltet.", Tone.Good);
        await window.Enter(() => shell.SelectedProfile = shell.Profiles.First(p => p.Id == "beide"));
        Check.That(!shell.Message!.Text.Contains("wieder eingeschaltet"), shell.Message.Text);

        client.Write("greeneye/loader.log", "x");
        client.Write("dbgcore.dll", "Greeneye Loader");
        await window.Press(shell, nameof(shell.StartWithoutModsCommand));
        window.Says("Eigene Mods aus. Fremde Loader sind noch aktiv", Tone.Neutral);
        await window.Press(shell, nameof(shell.CloseMessageCommand));
        Check.That(!shell.HasMessage);
    });

    [Test(9)]
    public static void RemarksComeBeforeTheStart() => UiThread.Run(async () =>
    {
        TestInstall client = new TestInstall().WithLoader();
        client.Add(Packages.Mod("both_sides", "1.0.0", m =>
        {
            m["counterpart"]!["required"] = true;
            m["counterpart"]!["note"]!["de"] = "Der Server braucht sie auch.";
        }));
        TestWindow window = await TestWindow.Open(client);
        ShellViewModel shell = window.Shell;
        await window.Press(shell.Mods.Rows.Single(), nameof(ModRow.ToggleCommand));
        await window.Press(shell, nameof(shell.StartCommand));
        Check.That(shell.Question!.Text.Contains("Der Server braucht sie auch."), shell.Question.Text);
        Check.Equal(0, window.Desktop.Opened.Count, "nothing starts before the answer");
        await window.Answer(yes: false);
        Check.Equal(0, window.Desktop.Opened.Count);
        await window.Press(shell, nameof(shell.StartCommand));
        await window.Answer(yes: true);
        Check.Equal(1, window.Desktop.Opened.Count);
    });

    /// <summary>A screen reader reads ToString of a list row: that must not be the name of the class.</summary>
    [Test(9)]
    public static void EveryListRowHasAReadableName()
    {
        // The ToString that the compiler writes for a record lists the class and all fields.
        string[] silent = typeof(ModRow).Assembly.GetTypes().Append(typeof(PlannedChange))
            .Where(t => t.IsPublic && (t == typeof(PlannedChange) || t.Name.EndsWith("Row") || t.Name.EndsWith("Hit") || t.Name.EndsWith("Notice")))
            .Where(t => t.GetMethod("ToString", Type.EmptyTypes) is not { } text || text.DeclaringType != t
                || text.IsDefined(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute), false))
            .Select(t => t.Name).ToArray();
        Check.Equal("", string.Join(", ", silent), "rows without a name");
    }

    [Test(9)]
    public static void ModSwitchesAndLinks() => UiThread.Run(async () =>
    {
        TestInstall client = Client();
        TestWindow window = await TestWindow.Open(client);
        ShellViewModel shell = window.Shell;
        ModRow loot = shell.Mods.Rows.First(r => r.Id == "loot_mod"), minimap = shell.Mods.Rows.First(r => r.Id == "minimap_mod");
        Check.That(loot is { IsOn: true, StatusText: "aus", Version: "2.0.0", Sides: "Spielclient", HasSettings: true, HasExclusions: true, IsUntested: false });
        Check.That(minimap is { HasPanel: false, IsQuarantined: false });

        List<string?> raised = new();
        loot.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        await window.Press(loot, nameof(ModRow.ToggleCommand));
        Check.That(!loot.IsOn && !Profiles.Require(client.Install, "beide").IsEnabled("loot_mod"));
        window.Says("im Profil „Beide“ ausgeschaltet", Tone.Good);
        Check.That(ReferenceEquals(loot, shell.Mods.Rows.First(r => r.Id == "loot_mod")), "the row stays, so the focus does, too");
        await window.Press(loot, nameof(ModRow.ToggleCommand));
        Check.That(loot.IsOn);

        // A refused switch goes back: the row reports although nothing changed.
        await window.Press(loot, nameof(ModRow.ToggleCommand));
        client.Write("plugins/AutolootCoop.dll", "x");
        raised.Clear();
        await window.Press(loot, nameof(ModRow.ToggleCommand));
        Check.That(!loot.IsOn && raised.Count > 0);
        window.Says("wurde nicht eingeschaltet", Tone.Problem);

        await window.Press(minimap, nameof(ModRow.SettingsCommand));
        Check.That(shell.SelectedPage == shell.Settings && shell.Settings.SelectedMod!.Id == "minimap_mod");
        await window.Show(shell.Mods);
        await window.Press(loot, nameof(ModRow.PanelCommand));
        Check.That(shell.SelectedPage == shell.Exclusions);

        string hash = ModStore.Load(client.Install).First(m => m.Id == "minimap_mod").EntrySha256;
        client.Write("esl/state/quarantine.json", $$"""{"schema": 1, "mods": [{"id": "minimap_mod", "sha256": "{{hash}}", "reason": "crash_in_start", "since": "2026-12-24T12:00:00Z"}], "snapshots": []}""");
        Check.That(Quarantine.Read(client.Install).Count == 1, "the prepared file fits the schema");
        await window.Show(shell.Mods);
        Check.That(minimap.IsQuarantined);
        await window.Press(minimap, nameof(ModRow.ReleaseCommand));
        Check.Equal("minimap_mod", Documents.Require(client.PathOf("esl/state/mode.json"), "mode").Texts("clearQuarantine").Single());
    });

    /// <summary>The loader says "im Launcher freigegeben" also if no single mod is to blame.</summary>
    [Test(9)]
    public static void LockedSetIsReleased() => UiThread.Run(async () =>
    {
        TestInstall client = Client();
        TestWindow window = await TestWindow.Open(client);
        ModsViewModel mods = window.Shell.Mods;
        Check.That(!mods.Notices.Any(n => n.ActionText == "Sperre aufheben"));
        // Another set than the chosen one starts normally: nothing to say.
        client.LockSet("loot_mod");
        await window.Press(window.Shell, nameof(ShellViewModel.RefreshCommand));
        Check.That(!mods.Notices.Any(n => n.ActionText == "Sperre aufheben"), "another set is locked");
        client.LockSet("minimap_mod", "loot_mod");
        await window.Press(window.Shell, nameof(ShellViewModel.RefreshCommand));
        await window.Press(mods.Notices.Single(n => n.ActionText == "Sperre aufheben"), nameof(Notice.ActionCommand));
        window.Says("Die Sperre ist aufgehoben", Tone.Good);
        Check.That(ModeSwitch.IsReleaseWaiting(client.Install) && !mods.Notices.Any(n => n.ActionText == "Sperre aufheben"));
    });

    [Test(9)]
    public static void EmptyInstallationLeadsToThePackages() => UiThread.Run(async () =>
    {
        TestInstall client = new();
        TestWindow window = await TestWindow.Open(client);
        ShellViewModel shell = window.Shell;
        Check.That(!shell.Mods.IsReady && !shell.CanStartWithProfile && shell.CanStart);
        await window.Press(shell.Mods, nameof(ModsViewModel.OpenPackagesCommand));
        Check.That(shell.SelectedPage == shell.Packages && shell.Packages.HasNothingInstalled && !shell.Packages.CanUndo);

        string before = client.Snapshot();
        window.Desktop.Package = Packages.Zip(Packages.Loader());
        await window.Press(shell.Packages, nameof(PackagesViewModel.OpenCommand));
        Check.That(shell.Packages.Plan is { IsPreview: true, ActionText: "Installieren" });
        Check.That(shell.Packages.Plan!.Changes.Any(c => c is { Path: "dinput8.dll", Action: "neu" }));
        Check.Equal(before, client.Snapshot(), "a preview changes nothing");
        await window.Press(shell.Packages.Plan, nameof(PlanViewModel.CloseCommand));
        Check.That(!shell.Packages.HasPlan);
        await window.Press(shell.Packages, nameof(PackagesViewModel.OpenCommand));
        await window.Press(shell.Packages.Plan!, nameof(PlanViewModel.ExecuteCommand));
        Check.That(shell.Packages.Plan is { IsPreview: false }, "now it is a report");
        Check.Equal(ProxyState.Ours, Proxy.StateOf(client.Install));
        Check.That(shell.CanStartWithProfile && shell.HasProfiles);
    });

    [Test(9)]
    public static void InstallConflictRemoveUndo() => UiThread.Run(async () =>
    {
        TestInstall client = new TestInstall().WithLoader();
        client.Write("mods/loot_mod/loot_settings.json", """{"enemy_corpses": false}""");
        TestWindow window = await TestWindow.Open(client);
        ShellViewModel shell = window.Shell;
        PackagesViewModel packages = shell.Packages;
        await window.Show(packages);

        window.Desktop.Package = Packages.Zip(Packages.FromExample("esl.mod.server.json"));
        await window.Press(packages, nameof(packages.OpenCommand));
        window.Says("gehört nicht auf den Spielclient", Tone.Problem);
        Check.That(!packages.HasPlan);

        // A conflict is said before the installation.
        client.Write("plugins/AutolootCoop.dll", "x");
        window.Desktop.Package = Packages.Zip(Packages.FromExample("esl.mod.json"));
        await window.Press(packages, nameof(packages.OpenCommand));
        Check.That(packages.Plan!.Warnings.Any(w => w.Contains("So würde die Mod nicht starten")), string.Join(" ", packages.Plan.Warnings));
        File.Delete(client.PathOf("plugins/AutolootCoop.dll"));
        await window.Press(packages, nameof(packages.OpenCommand));
        Check.That(packages.Plan!.Warnings.All(w => !w.Contains("nicht starten")));
        await window.Press(packages.Plan, nameof(PlanViewModel.ExecuteCommand));
        Check.That(packages.Plan!.Notes.Any(n => n.Contains("wurde übernommen")), "imports are reported");
        Check.Equal("loader,loot_mod", string.Join(",", packages.Installed.Select(i => i.Id)));

        InstalledRow loot = packages.Installed[1];
        Check.That(loot is { CanImport: true, Version: "2.0.0" });
        await window.Press(loot, nameof(InstalledRow.ImportCommand));
        window.Says("Es gibt schon eigene Daten", Tone.Good);
        await window.Press(loot, nameof(InstalledRow.RemoveCommand));
        Check.That(packages.Plan is { ActionText: "Entfernen" } && client.Install.ModsDirectory.Length > 0 && ModStore.Find(client.Install, "loot_mod") != null);
        await window.Press(packages.Plan!, nameof(PlanViewModel.ExecuteCommand));
        Check.That(ModStore.Find(client.Install, "loot_mod") == null && packages.Installed.Count == 1);

        Check.That(packages.UndoText.StartsWith("Entfernung: ", StringComparison.Ordinal), packages.UndoText);
        await window.Press(packages, nameof(packages.UndoCommand));
        await window.Answer(yes: false);
        Check.That(ModStore.Find(client.Install, "loot_mod") == null);
        await window.Press(packages, nameof(packages.UndoCommand));
        await window.Answer(yes: true);
        Check.That(ModStore.Find(client.Install, "loot_mod") != null && packages.Installed.Count == 2);
        Check.Equal(4, packages.History.Count);
    });

    [Test(9)]
    public static void SettingsPageIsGenerated() => UiThread.Run(async () =>
    {
        TestInstall client = Client();
        TestWindow window = await TestWindow.Open(client);
        SettingsViewModel page = window.Shell.Settings;
        page.Choose("loot_mod");
        await window.Show(page);
        Check.That(page.Fields.Count == 3 && page.ProfileText.Contains("„Beide“"));
        SettingRow corpses = page.Fields[0], radius = page.Fields[1], key = page.Fields[2];
        Check.That(corpses is { IsSwitch: true, IsOn: true, Label: "Gegner automatisch plündern" });
        Check.That(radius is { IsText: true, Text: "6,0", IsChanged: false, Hint: "2 bis 12." });
        Check.That(key is { IsChoice: true, Text: "F9" } && key.Choices.Contains("F8") && !key.Choices.Contains("F12"));

        await window.Press(corpses, nameof(SettingRow.ToggleCommand));
        Check.That(!corpses.IsOn && Stored("loot_settings.json").Flag("enemy_corpses", true) == false);
        window.Says("Gegner automatisch plündern – aus", Tone.Good);
        await window.Enter(() => radius.Text = "7,5");
        Check.Equal(7.5, Stored("loot_settings.json")["corpse_radius_m"]!.GetValue<double>());
        Check.That(radius is { IsChanged: true, Hint: "2 bis 12. Vorgabe: 6,0." }, radius.Hint);

        // A refused text stays in the field with the reason, the file stays as it is.
        await window.Enter(() => radius.Text = "50");
        Check.That(radius.Text == "50" && radius.Error.Contains("ein Wert von 2 bis 12"), radius.Error);
        Check.Equal(7.5, Stored("loot_settings.json")["corpse_radius_m"]!.GetValue<double>());
        await window.Enter(() => radius.Text = "8");
        Check.That(radius is { Text: "8,0", Error: "" });
        await window.Press(radius, nameof(SettingRow.ResetCommand));
        Check.That(radius is { Text: "6,0", IsChanged: false });
        await window.Enter(() => key.Text = "F8");
        Check.Equal("F8", Stored("loot_menu.json").Text("menu_key"));
        // The other mod of the example has the same field.
        await window.Enter(() => key.Text = "F9");
        window.Says("F9. F9 ist auch die Taste für „Taste für das Menü“", Tone.Attention);

        // The game writes the same file: the next look shows it.
        client.Write(LootFolder + "loot_settings.json", """{"enemy_corpses": true, "corpse_radius_m": 3.0}""");
        await window.Shell.PollAsync();
        await window.Shell.Settled();
        Check.That(corpses.IsOn && radius.Text == "3,0", radius.Text);

        await window.Enter(() => window.Shell.SelectedProfile = window.Shell.Profiles.First(p => p.Id == "nur-loot"));
        Check.That(page.Fields[1].Text == "6,0", "settings are per profile");

        JsonObject Stored(string file) => Documents.Read(client.PathOf(LootFolder + file), null).Root!;
    });

    [Test(9)]
    public static void ServerSettingsBeforeTheFileExists() => UiThread.Run(async () =>
    {
        TestInstall server = Server();
        TestWindow window = await TestWindow.Open(server);
        SettingsViewModel page = window.Shell.Settings;
        await window.Show(page);
        Check.That(page.Fields.Count == 2 && page.Fields.All(f => f is { IsSwitch: true, IsOn: false }));
        await window.Press(page.Fields[1], nameof(SettingRow.ToggleCommand));
        window.Says("Nur beobachten – an", Tone.Good);
        Check.That(page.Fields[1].IsOn && page.Fields[1].Error == "", page.Fields[1].Error);
        ServerPermissions permissions = new(server.Install, "dedicated-server");
        Check.That(permissions.Limits() is { ObserveOnly: true, Enabled: false } && permissions.Players().Count == 0 && permissions.Validate().Count == 0);
    });

    [Test(6)]
    public static void ExclusionsInTheWindow() => UiThread.Run(async () =>
    {
        TestInstall client = Client();
        TestWindow window = await TestWindow.Open(client);
        ExclusionsViewModel page = window.Shell.Exclusions;
        await window.Show(page);
        Check.That(page is { CanChange: true, Rows.Count: 0 } && page.Picker.Hint.Contains("Namen erscheinen nach dem ersten Spielstart mit Loot Magnet."));
        await window.Enter(() => page.Picker.SearchText = "0xacb994b8");
        await window.Press(page.Picker.Hits.Single(), nameof(ItemHit.AddCommand));
        Check.Equal("Unbekannter Gegenstand 0xACB994B8", page.Rows.Single().Name);
        Check.That(!page.Picker.Hits.Single().CanAdd);

        client.Write("esl/data/loot_mod/item_catalog.json", ExclusionTests.Catalog);
        await window.Shell.PollAsync();
        await window.Shell.Settled();
        await window.Enter(() => page.Picker.SearchText = "fackel");
        Check.Equal(2, page.Picker.Hits.Count);
        Check.That(page.Picker.Hits[0] is { HasDoubles: true, AllText: "Alle 2 mit diesem Namen" });
        await window.Press(page.Picker.Hits[0], nameof(ItemHit.AddAllCommand));
        Check.Equal(3, page.Rows.Count);
        Check.Equal(3, new Exclusions(client.Install, "beide").Read().Items.Count);
        await window.Press(page.Rows.First(r => r.Id == "0x00000002"), nameof(ItemRow.RemoveCommand));
        Check.That(page.Rows.Count == 2 && page.Summary.StartsWith("2 Gegenstände ausgeschlossen im Profil „Beide“", StringComparison.Ordinal), page.Summary);
        await window.Enter(() => page.Picker.SearchText = "xyz");
        Check.Equal("Kein Gegenstand passt zu „xyz“.", page.Picker.Hint);

        foreach (string file in new[] { "loot_exclusions.json", "loot_exclusions.json.bak" })
            client.Write(LootFolder + file, "{ damaged");
        await window.Shell.PollAsync();
        await window.Shell.Settled();
        Check.That(page is { CanChange: false, CanReset: true, Summary: "" } && page.Problem.StartsWith("Ausschlussliste beschädigt - Sammeln pausiert", StringComparison.Ordinal));
        await window.Press(page, nameof(page.ResetCommand));
        await window.Answer(yes: false);
        Check.That(!page.CanChange);
        await window.Press(page, nameof(page.ResetCommand));
        await window.Answer(yes: true);
        Check.That(page is { CanChange: true, CanReset: false, Rows.Count: 0, Problem: "" });
    });

    [Test(6)]
    public static void PermissionsInTheWindow() => UiThread.Run(async () =>
    {
        TestInstall server = Server(), client = Client();
        client.Write("esl/data/loot_mod/item_catalog.json", ExclusionTests.Catalog);
        TestWindow window = await TestWindow.Open(server, client);
        PermissionsViewModel page = window.Shell.Permissions;
        await window.Show(page);
        Check.That(page is { IsOnClient: false, IsEnabled: false, Players.Count: 2 } && page.Heading == "Verwaltung nur auf dem Server möglich.");
        PlayerRow player = page.SelectedPlayer!;
        Check.That(player is { Name: "Spieler auf Platz 1", StatusText: "nicht freigegeben", HasDetails: false, IsInactive: true });
        Check.That(page.Players[1].RightsProblem.Length > 0 && player.RightsProblem.Length == 0);

        await window.Press(player, nameof(PlayerRow.EnableCommand));
        window.Says("wenn er zugestimmt hat", Tone.Problem);
        Check.That(!player.IsActive, "never without the tick");
        await window.Enter(() => player.HasAgreed = true);
        await window.Press(player, nameof(PlayerRow.EnableCommand));
        Check.That(player is { IsActive: true, HasAgreed: false, StatusText: "freigegeben" } && page.IsEnabled);
        window.Says(ServerPermissions.AppliesWhen, Tone.Good);
        Check.That(!page.Players.First(p => p.Key == OtherPlayer).IsActive, "nobody else");

        await window.Enter(() => player.Label = "Beispiel");
        Check.Equal("Beispiel", player.Name);
        await window.Press(player.Categories.First(c => c.Id == "world_chests"), nameof(CategoryRow.ToggleCommand));
        await window.Enter(() => player.Categories.First(c => c.Id == "enemy_corpses").Radius = "5,5");
        Check.That(Stored() is { Label: "Beispiel" } stored && stored.Radii["enemy_corpses"] == 5.5 && string.Join(",", stored.Categories) == "ground_pickables,enemy_corpses");
        await window.Enter(() => player.Categories.First(c => c.Id == "enemy_corpses").Radius = "viel");
        window.Says("eine Zahl", Tone.Problem);
        await window.Enter(() => player.Categories.First(c => c.Id == "enemy_corpses").Radius = "10");
        Check.Equal("Es gilt die Grenze des Servers: 8 m.", player.Categories.First(c => c.Id == "enemy_corpses").Note);
        await window.Enter(() => player.Categories.First(c => c.Id == "enemy_corpses").Radius = "5,5");
        Check.Equal("", player.Categories.First(c => c.Id == "enemy_corpses").Note);
        await window.Enter(() => player.Categories.First(c => c.Id == "enemy_corpses").Radius = "99");
        Check.Equal(Tone.Problem, window.Shell.Message!.Tone);
        Check.Equal(5.5, Stored().Radii["enemy_corpses"]);
        await window.Enter(() => player.Categories.First(c => c.Id == "enemy_corpses").Radius = "");
        Check.Equal(0, Stored().Radii.Count);

        await window.Enter(() => player.Picker.SearchText = "Stein");
        await window.Press(player.Picker.Hits.Single(), nameof(ItemHit.AddCommand));
        Check.That(player.Exclusions.Single() is { Name: "Stein", Id: "0x00000003" }, "names come from the client");
        await window.Press(player.Exclusions.Single(), nameof(ItemRow.RemoveCommand));
        Check.Equal(0, Stored().Exclude.Count);

        await window.Press(page, nameof(page.ObserveCommand));
        await window.Enter(() => page.MaxRadius = "7");
        await window.Press(page.Categories.First(c => c.Id == "world_chests"), nameof(CategoryRow.ToggleCommand));
        Check.That(new ServerPermissions(server.Install, "dedicated-server").Limits() is { ObserveOnly: true, MaxRadius: 7.0, Categories.Count: 2 });
        Check.Equal("Auf dem Server ausgeschaltet.", player.Categories.First(c => c.Id == "world_chests").Note);
        await window.Enter(() => page.MaxRadius = "x");
        Check.That(page.RadiusError.Length > 0);
        await window.Press(page, nameof(page.EnabledCommand));
        Check.That(!page.IsEnabled && player.StatusText.Contains("Server-Teil ist aus"));
        await window.Press(player, nameof(PlayerRow.DisableCommand));
        Check.That(!Stored().IsActive && player.StatusText == "ausgeschaltet");

        // Only the first release touches the main switch. The next one says what is in the way.
        await window.Enter(() => player.HasAgreed = true);
        await window.Press(player, nameof(PlayerRow.EnableCommand));
        window.Says("Der Server-Teil ist aus", Tone.Attention);
        await window.Press(page, nameof(page.EnabledCommand));
        Check.That(page is { IsEnabled: true, IsObserveOnly: true } && player is { StatusText: "freigegeben, aber der Server beobachtet nur", Tone: Tone.Attention }, player.StatusText);

        // By hand on the server: seen at the next look, a damaged file is said and never overwritten.
        string path = "esl/config/dedicated-server/loot_mod_server/loot_server_settings.json";
        JsonObject saved = Documents.Require(server.PathOf(path), "loot_server_settings");
        server.Write(path, "{ damaged");
        await window.Shell.PollAsync();
        await window.Shell.Settled();
        Check.That(page.NotReady.StartsWith("Die Freigaben können hier nicht gezeigt werden.", StringComparison.Ordinal) && page.NotReady.EndsWith(ServerPermissions.DamagedHelp, StringComparison.Ordinal), page.NotReady);
        Check.Equal("{ damaged", server.Read(path));

        // The server uses a file with one wrong player and one of a newer version, so nothing advises to delete it.
        ((JsonObject)saved.Object("players")!.Single().Value!).Object("consent")!["at"] = "24.12.2026";
        server.Write(path, Documents.ToBytes(saved));
        await window.Shell.PollAsync();
        await window.Shell.Settled();
        Check.That(page.NotReady.Contains("consent.at") && page.NotReady.EndsWith(ServerPermissions.PlayerHelp, StringComparison.Ordinal), page.NotReady);
        server.Write(path, """{"schema": 2}""");
        await window.Shell.PollAsync();
        await window.Shell.Settled();
        Check.Equal("Die Freigaben können hier nicht gezeigt werden. Die Datei stammt von einer neueren Version.", page.NotReady);

        await window.Press(window.Shell, nameof(ShellViewModel.SelectClientCommand));
        await window.Show(page);
        Check.That(page.IsOnClient);
        await window.Press(page, nameof(page.ServerCommand));
        Check.That(window.Shell.IsServer);

        PlayerPermission Stored() => new ServerPermissions(server.Install, "dedicated-server").Players().Single();
    });

    [Test(9)]
    public static void ProfilesInTheWindow() => UiThread.Run(async () =>
    {
        TestInstall client = Client(), server = Server();
        string serverBefore = server.Snapshot();
        TestWindow window = await TestWindow.Open(client, server);
        ShellViewModel shell = window.Shell;
        ProfilesViewModel page = shell.ProfileList;
        await window.Show(page);
        Check.That(page.Rows.Count == 4 && page.SelectedRow is { Name: "Beide", IsActive: true } && !page.CanCreate);
        Check.Equal("Vanilla,Nur Minimap,Nur Loot,Beide,Leer, alle Mods aus", string.Join(",", page.Templates.Select(t => t.Name)));

        page.NewName = "Mein Test";
        page.Template = page.Templates.First(t => t.Id == "nur-loot");
        await window.Press(page, nameof(page.CreateCommand));
        Check.That(page.SelectedRow is { Name: "Mein Test", IsActive: false } && page.NewName == "" && page.SelectedRow.ModsText.Length > 0);
        await window.Press(page.SelectedRow!, nameof(ProfileRow.UseCommand));
        Check.That(shell.SelectedProfile!.Name == "Mein Test" && page.SelectedRow!.IsActive);
        await window.Enter(() => page.SelectedRow!.EditedName = "Neuer Name");
        Check.Equal("Neuer Name", shell.SelectedProfile!.Name);
        await window.Enter(() => page.SelectedRow!.EditedName = " ");
        window.Says("1 bis 60 Zeichen", Tone.Problem);
        Check.Equal("Neuer Name", page.SelectedRow!.EditedName);
        await window.Press(page.SelectedRow!, nameof(ProfileRow.CopyCommand));
        Check.That(page.SelectedRow is { Name: "Neuer Name (Kopie)" } && page.Rows.Count == 6);

        ProfileRow both = page.Rows.First(r => r.Id == "beide");
        page.SelectedRow = both;
        await window.Enter(() => shell.SelectedProfile = shell.Profiles.First(p => p.Id == "beide"));
        Profiles.SetEnabled(client.Install, "beide", "loot_mod", false);
        await window.Press(both, nameof(ProfileRow.ResetCommand));
        await window.Answer(yes: true);
        Check.That(Profiles.Require(client.Install, "beide").EnabledMods.Count == 2);
        Check.Equal(serverBefore, server.Snapshot(), "the server is not touched");
    });

    [Test(9)]
    public static void MissingModsAndMissingCoreAreNamed() => UiThread.Run(async () =>
    {
        TestInstall client = new TestInstall().WithLoader();
        client.Add(Packages.FromExample("esl.mod.json"));
        TestWindow window = await TestWindow.Open(client);
        ShellViewModel shell = window.Shell;
        await window.Show(shell.ProfileList);
        ProfileRow minimap = shell.ProfileList.Rows.First(r => r.Id == "nur-minimap");
        Check.Equal("minimap_mod (nicht installiert)", minimap.ModsText);
        Check.That(!shell.ProfileList.Rows.First(r => r.Id == "nur-loot").ModsText.Contains("nicht installiert"));
        await window.Press(minimap, nameof(ProfileRow.UseCommand));
        window.Says("Nicht installiert: minimap_mod.", Tone.Good);

        await window.Show(shell.Mods);
        Check.That(shell.LoaderText == "an" && !shell.Mods.Notices.Any(n => n.Text.Contains("esl_core.dll")));
        File.Delete(client.PathOf("esl/loader/esl_core.dll"));
        await shell.PollAsync();
        await shell.Settled();
        Check.Equal("unvollständig", shell.LoaderText);
        Check.That(shell.Mods.Notices.Single(n => n.Text.Contains("esl_core.dll")) is { Tone: Tone.Problem, HasAction: true });
        ModeSwitch.SwitchOff(client.Install, "cli");
        await window.Press(shell, nameof(ShellViewModel.RefreshCommand));
        Check.That(shell.LoaderText == "unvollständig" && !shell.Mods.Notices.Any(n => n.Text.Contains("schaltet sie wieder ein")), "a start alone would not help");
    });

    [Test(9)]
    public static void OtherLoaders() => UiThread.Run(async () =>
    {
        TestInstall client = Client();
        TestWindow window = await TestWindow.Open(client);
        OthersViewModel page = window.Shell.Others;
        await window.Show(page);
        Check.That(page.Rows.Count == 0 && page is { CanSwitchOff: false, CanUndo: false, CanExport: false });

        const string config = """{"active": true, "mods": {}}""";
        client.Write("shroudtopia.dll", "x");
        client.Write("winmm.dll", Packages.Text("shroudtopia.dll"));
        client.Write("shroudtopia.json", config);
        client.Write("mods/loot_mod/mod.json", """{"id": "loot_mod"}""");
        client.Write("mods/minimap_mod/mod.json", """{"id": "minimap_mod"}""");
        client.Write("esl/data/minimap_mod/cave_trails/a.bin", "EMCAVE01\x02\0\0\0");
        await window.Press(window.Shell, nameof(ShellViewModel.RefreshCommand));
        Check.That(page is { CanSwitchOff: true, CanExport: true } && page.Rows.Count > 0 && page.Summary.Contains("loot_mod, minimap_mod"), page.Summary);
        await window.Show(window.Shell.Mods);
        Check.That(window.Shell.Mods.Rows.All(r => r.Explanation.StartsWith("Startet so nicht.", StringComparison.Ordinal)), window.Shell.Mods.Rows[0].Explanation);
        await window.Press(window.Shell.Mods.Notices.First(n => n.HasAction), nameof(Notice.ActionCommand));
        Check.That(window.Shell.SelectedPage == page);

        await window.Press(page, nameof(page.SwitchOffCommand));
        Check.That(window.Shell.Question!.Text.Contains("„active“ auf false"), "the change is shown first");
        await window.Answer(yes: false);
        Check.Equal(config, client.Read("shroudtopia.json"));
        await window.Press(page, nameof(page.SwitchOffCommand));
        await window.Answer(yes: true);
        Check.That(!ForeignScanner.IsShroudtopiaActive(client.Folder) && page is { CanSwitchOff: false, CanUndo: true } && page.Rows[0].State == "lädt keine Mods");
        await window.Press(page, nameof(page.UndoCommand));
        await window.Answer(yes: true);
        Check.Equal(config, client.Read("shroudtopia.json"));

        await window.Press(page, nameof(page.ExportCommand));
        Check.That(window.Shell.Question!.Text.Contains("neue Format"), window.Shell.Question.Text);
        await window.Answer(yes: true);
        Check.That(File.Exists(client.PathOf("mods/minimap_mod/cave_trails/a.bin")) && !page.CanExport);
    });

    [Test(9)]
    public static void LogView() => UiThread.Run(async () =>
    {
        TestInstall client = Client();
        TestWindow window = await TestWindow.Open(client);
        LogViewModel page = window.Shell.Log;
        await window.Show(page);
        Check.That(!page.IsReady);
        client.Write("esl/logs/esl-client.log.1", "2026-12-23T10:00:00.000Z INFO  [loader] alt\n");
        File.SetLastWriteTimeUtc(client.PathOf("esl/logs/esl-client.log.1"), DateTime.UtcNow.AddDays(-1));
        client.Write("esl/logs/esl-client.log", "2026-12-24T10:00:00.000Z INFO  [loader] start\n2026-12-24T10:00:01.000Z WARN  [loot_mod] ERROR im Text\n2026-12-24T10:00:02.000Z ERROR [loader] kaputt\n");
        await window.Shell.PollAsync();
        await window.Shell.Settled();
        Check.That(page is { IsReady: true, Summary: "3 Zeilen." } && page.SelectedFile!.Name.StartsWith("Letzter Start", StringComparison.Ordinal));
        await window.Press(page, nameof(page.ProblemsCommand));
        Check.That(page.OnlyProblems && page.Text.Split('\n').Length == 2);
        page.Filter = "KAPUTT";
        Check.Equal("1 Zeile.", page.Summary);
        await window.Press(page, nameof(page.ProblemsCommand));
        page.Filter = "";
        await window.Enter(() => page.SelectedFile = page.Files[1]);
        Check.That(page.Text.EndsWith("alt", StringComparison.Ordinal));
        await window.Press(page, nameof(page.FolderCommand));
        Check.Equal(client.Install.LogsDirectory, window.Desktop.Opened.Single());
    });

    [Test(9)]
    public static void DiagnosisAndVerify() => UiThread.Run(async () =>
    {
        TestInstall client = Client();
        TestWindow window = await TestWindow.Open(client);
        DiagnosisViewModel page = window.Shell.Diagnosis;
        await window.Show(page);
        await window.Press(page, nameof(page.ExportCommand));
        Check.That(!page.HasReport, "cancelled");
        window.Desktop.ReportFile = Path.Combine(TestFolder.New("report"), "bericht.zip");
        await window.Press(page, nameof(page.ExportCommand));
        Check.That(page.HasReport && File.Exists(page.ReportPath) && page.ReportFiles.Contains("uebersicht.txt"));
        await window.Press(page, nameof(page.ShowReportCommand));
        Check.Equal(Path.GetDirectoryName(window.Desktop.ReportFile), window.Desktop.Opened.Single());

        await window.Press(page, nameof(page.VerifyCommand));
        Check.Equal("Alle installierten Dateien sind unverändert.", page.VerifyText);
        client.Write("esl/mods/loot_mod/loot_layer.dll", "changed");
        await window.Press(page, nameof(page.VerifyCommand));
        Check.That(page.Findings.Any(f => f.StartsWith("esl/mods/loot_mod/loot_layer.dll", StringComparison.Ordinal)));
    });

    [Test(9)]
    public static void ServerStartStopRestartKill() => UiThread.Run(async () =>
    {
        TestInstall server = Server().WithRealProgram(400, 300);
        TestWindow window = await TestWindow.Open(server);
        ShellViewModel shell = window.Shell;
        try
        {
            Check.That(shell is { CanStartWithProfile: true, CanStop: false, CanKill: false, ShowsStart: true, ShowsStop: false });
            await window.Press(shell, nameof(shell.StartCommand));
            if (shell.HasQuestion)
                await window.Answer(yes: true);
            window.Says("Der Server startet mit dem Profil „Dedicated Server“", Tone.Good);
            Check.That(shell is { StopText: "Server startet noch", CanStop: false, CanStart: false, CanKill: true, RunText: "startet noch" }, shell.StopText + shell.RunText);
            await WaitFor(() => shell.CanStop);
            Check.Equal("läuft", shell.RunText);

            // Double click: the window sends one signal and stays usable meanwhile.
            shell.StopCommand.Execute(null);
            shell.StopCommand.Execute(null);
            Check.That(shell is { CanStop: false, StopText: "Server wird beendet …", ShowsStop: true } && await shell.PrepareToCloseAsync());
            await window.Press(shell, nameof(shell.StopCommand));
            window.Says("Der Server ist beendet.", Tone.Good);
            Check.Equal("1", server.Read("events.txt"));
            Check.Equal("saved", server.Read("saved.txt"));
            Check.That(shell is { CanStop: false, CanStart: true });

            await window.Press(shell, nameof(shell.StartCommand));
            if (shell.HasQuestion)
                await window.Answer(yes: true);
            await WaitFor(() => shell.CanStop);
            int first = Processes.FindByPath(server.Install.ExePath).Single().Pid;
            shell.RestartCommand.Execute(null);
            Check.That(!await shell.PrepareToCloseAsync() && shell.Message!.Text.Contains("neu gestartet"), "a restart must not be cut in half");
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
            Check.That(shell is { RunText: "läuft, aber nicht von hier gestartet", CanStop: false, CanKill: false, CanStart: false }, shell.RunText);
        }
        finally
        {
            ServerTests.KillLeftOver(server);
        }

        async Task WaitFor(Func<bool> condition)
        {
            for (int i = 0; i < 200 && !condition(); ++i)
            {
                await Task.Delay(50);
                await shell.PollAsync();
            }
            Check.That(condition(), "timeout: " + shell.RunText);
        }
    });

    /// <summary>The game goes on running, and the window says that changes need a restart.</summary>
    [Test(9)]
    public static void RunningClient() => UiThread.Run(async () =>
    {
        TestInstall client = Client().WithRealProgram(-1, 0);
        TestWindow window = await TestWindow.Open(client);
        ShellViewModel shell = window.Shell;
        ModeSwitch.UseProfile(client.Install, "beide", "cli");
        try
        {
            // The program looks for its settings in its own folder.
            ConsoleSignal.StartHidden(client.Install.ExePath, client.Folder);
            await shell.PollAsync();
            await shell.Settled();
            Check.That(shell is { RunText: "läuft", CanStart: false, CanStartWithProfile: false });
            await window.Press(shell.Mods.Rows[0], nameof(ModRow.ToggleCommand));
            window.Says("Neustart erforderlich: Der Spielclient läuft gerade.", Tone.Attention);
            await window.Show(shell.Packages);
            await window.Press(shell.Packages.Installed[1], nameof(InstalledRow.RemoveCommand));
            await window.Press(shell.Packages.Plan!, nameof(PlanViewModel.ExecuteCommand));
            window.Says("Der Spielclient läuft noch. Bitte zuerst beenden.", Tone.Problem);
            Check.That(shell.Packages.Plan is { IsPreview: true }, "the preview stays, so that it can be tried again");
        }
        finally
        {
            ServerTests.KillLeftOver(client);
        }
    });

    [Test(9)]
    public static void PollReadsOnlyAfterAChange() => UiThread.Run(async () =>
    {
        TestInstall client = Client();
        TestWindow window = await TestWindow.Open(client);
        int reads = 0;
        window.Shell.PropertyChanged += (_, e) => reads += e.PropertyName == nameof(ShellViewModel.LoaderText) ? 1 : 0;
        for (int i = 0; i < 3; ++i)
            await window.Shell.PollAsync();
        Check.Equal(0, reads);
        Check.Equal(0, Output.Esl(client, "profile", "use", "nur-loot").Code);
        await window.Shell.PollAsync();
        await window.Shell.Settled();
        Check.Equal(1, reads);
        Check.Equal("Nur Loot", window.Shell.SelectedProfile!.Name);
        Check.That(window.Shell.Mods.Rows.First(r => r.Id == "minimap_mod") is { IsOn: false });
    });

    /// <summary>Runs after all others: a new button without a test is noticed here.</summary>
    [Test(10)]
    public static void EveryCommandWasPressedByATest()
    {
        if (TestWindow.Pressed.Count < 5)
            throw new SkipException("only together with the tests of criteria 6 and 9");
        List<string> missing = CommandNames().Except(TestWindow.Pressed).ToList();
        Check.That(missing.Count == 0, "never pressed: " + string.Join(", ", missing));
        Console.WriteLine($"      {CommandNames().Count} commands, all pressed");
    }

    /// <summary>All commands of all view models.</summary>
    internal static List<string> CommandNames() => typeof(ShellViewModel).Assembly.GetTypes().Where(t => t.IsPublic)
        .SelectMany(t => t.GetProperties().Where(p => typeof(ICommand).IsAssignableFrom(p.PropertyType)).Select(p => $"{t.Name}.{p.Name}")).Order(StringComparer.Ordinal).ToList();
}
