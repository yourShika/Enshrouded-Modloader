using System.Text.Json.Nodes;
using Esl.Core;
using Esl.ViewModels;

namespace Esl.Tests;

/// <summary>What can be set about one mod: settings, what is never collected, for whom the server collects.</summary>
public static partial class WindowTests
{
    private const string PlayersFile = "esl/config/standard/loot_mod_server/loot_server_settings.json";

    /// <summary>Loot Magnet with a field of every kind, written like in the real packages.</summary>
    internal const string AllKinds = """
        {"schema": 1, "fields": [
          {"file": "loot_settings.json", "key": "enemy_corpses", "type": "bool", "label": {"de": "Gegner automatisch plündern"}, "default": true, "live": true},
          {"file": "loot_settings.json", "key": "world_chests", "type": "bool", "label": {"de": "Truhen und Behälter leeren"}, "help": {"de": "Nur unverschlossene Truhen der Welt, nie deine eigenen Lager."}, "default": false, "live": true},
          {"file": "loot_settings.json", "key": "corpse_radius_m", "type": "float", "label": {"de": "Reichweite bei Gegnern (Meter)"}, "default": 6.0, "min": 2.0, "max": 12.0, "live": true},
          {"file": "loot_settings.json", "key": "size", "type": "int", "label": {"de": "Größe (Prozent)"}, "default": 100, "min": 70, "max": 160, "live": true},
          {"file": "loot_menu.json", "key": "menu_key", "type": "key", "label": {"de": "Taste für das Menü"}, "default": "F9", "live": true},
          {"file": "loot_menu.json", "key": "position", "type": "enum", "label": {"de": "Platz des Menüs"}, "help": {"de": "left-center = links Mitte, left-top = links oben, center = Mitte."}, "default": "left-center", "values": ["left-center", "left-top", "center"], "live": true},
          {"file": "loot_settings.json", "key": "levels", "type": "enum", "label": {"de": "Etagen der Höhle"}, "help": {"de": "all = alle Etagen, deine ist hell, die anderen sind dunkler. current = nur deine Etage."}, "default": "all", "values": ["all", "current"], "live": true},
          {"file": "loot_settings.json", "key": "area", "type": "int", "label": {"de": "Baubereich bei unbekannter Altarstufe (Meter)"}, "help": {"de": "0 = nicht zeichnen. Erlaubt sind 40, 80, 120 und 160."}, "default": 0, "min": 0, "max": 160, "live": true, "advanced": true},
          {"file": "loot_settings.json", "key": "world", "type": "text", "label": {"de": "Name der Höhlenkarte"}, "help": {"de": "Leer lassen für die Automatik."}, "default": "", "live": true, "advanced": true},
          {"file": "loot_settings.json", "key": "budget", "type": "int", "label": {"de": "Obergrenze"}, "default": 5000, "min": 1, "max": 99999, "live": true, "advanced": true},
          {"file": "loot_settings.json", "key": "hooks", "type": "bool", "label": {"de": "Nebel live aus dem Spiel lesen"}, "default": true, "live": false, "advanced": true}]}
        """;

    /// <summary>Minimap Plus and this Loot Magnet.</summary>
    internal static TestInstall ClientWithAllKinds()
    {
        TestInstall test = new TestInstall().WithLoader();
        test.Add(Packages.FromExample("esl.mod.minimap.json"));
        test.Add(Packages.WithSettings(Packages.FromExample("esl.mod.json"), Packages.Text(AllKinds)));
        return test;
    }

    [Test(9)]
    public static void SettingsPageIsGenerated() => UiThread.Run(async () =>
    {
        TestInstall client = ClientWithAllKinds();
        TestWindow window = await TestWindow.Open(client);
        SettingsViewModel page = window.Shell.ModDetail.Settings;
        await window.ShowMod("loot_mod");
        Check.That(page is { Fields.Count: 7, HasAdvanced: true, ShowsAdvanced: false, ProfileText: "", HasLimits: false }, "one profile needs no explanation");
        SettingRow corpses = page.Fields[0], radius = page.Fields[2], key = page.Fields[4], place = page.Fields[5];
        Check.That(corpses is { IsSwitch: true, IsOn: true, Label: "Gegner automatisch plündern", Hint: "" });
        Check.That(radius is { IsNumber: true, Label: "Reichweite bei Gegnern", Number: 6.0, Minimum: 2.0, Maximum: 12.0, Step: 0.5, Unit: "m", IsChanged: false, Hint: "" });
        Check.That(key is { IsKey: true, KeyName: "F9", KeyText: "F9" });
        Check.That(place is { IsChoice: true, SelectedChoice.Name: "Links Mitte", Hint: "" });
        Check.Equal("Links Mitte, Links oben, Mitte", string.Join(", ", place.Choices));
        Check.Equal("Alle Etagen, deine ist hell, die anderen sind dunkler.", page.Fields[6].Hint);

        // Quiet as long as everything works: the page itself shows the new value.
        await window.Press(corpses, nameof(SettingRow.ToggleCommand));
        Check.That(!corpses.IsOn && corpses.Hint == "Vorgabe: an." && !Stored("loot_settings.json").Flag("enemy_corpses", true) && !window.Shell.HasMessage);
        await window.Enter(() => radius.Number = 7.5);
        Check.Equal(7.5, Stored("loot_settings.json")["corpse_radius_m"]!.GetValue<double>());
        Check.That(radius is { IsChanged: true, Hint: "Vorgabe: 6 m." }, radius.Hint);
        await window.Press(radius, nameof(SettingRow.ResetCommand));
        Check.That(radius is { Number: 6.0, IsChanged: false });
        await window.Enter(() => place.SelectedChoice = place.Choices[2]);
        Check.That(Stored("loot_menu.json").Text("position") == "center" && place.Hint == "Vorgabe: Links Mitte.", place.Hint);

        // The game writes the same file: the next look shows it.
        client.Write(LootFolder + "loot_settings.json", """{"enemy_corpses": true, "corpse_radius_m": 3.0}""");
        await window.Shell.PollAsync();
        await window.Shell.Settled();
        Check.That(corpses.IsOn && radius.Number == 3);

        Profiles.Create(client.Install, "Nur Loot", new[] { "loot_mod" }, null);
        await window.Press(window.Shell, nameof(ShellViewModel.RefreshCommand));
        Check.Equal("Gilt für das Profil „Standard“. Andere Profile behalten ihre eigenen Einstellungen.", page.ProfileText);
        await window.Enter(() => window.Shell.SelectedProfile = window.Shell.Profiles.First(p => p.Id == "nur-loot"));
        Check.That(page.Fields[2].Number == 6, "settings are per profile");

        JsonObject Stored(string file) => Documents.Read(client.PathOf(LootFolder + file), null).Root!;
    });

    [Test(9)]
    public static void AdvancedSettingsAndRestart() => UiThread.Run(async () =>
    {
        TestInstall client = ClientWithAllKinds();
        TestWindow window = await TestWindow.Open(client);
        SettingsViewModel page = window.Shell.ModDetail.Settings;
        await window.ShowMod("loot_mod");
        page.ShowsAdvanced = true;
        SettingRow area = page.AdvancedFields[0], world = page.AdvancedFields[1], budget = page.AdvancedFields[2], hooks = page.AdvancedFields[3];
        Check.That(area is { IsNumber: true, Step: 40, Unit: "m", Hint: "0 = nicht zeichnen." }, area.Hint);
        Check.That(world is { IsText: true, Text: "" });
        Check.That(page.AppliesText.EndsWith("Wo erst ein Neustart nötig ist, steht es dabei.", StringComparison.Ordinal) && hooks.Hint == "Gilt erst nach einem Neustart des Spiels.", hooks.Hint);

        // Too many positions for a slider. A refused text stays in the field with the reason, the file stays as it is.
        Check.That(budget is { IsText: true, Text: "5000", Hint: "1 bis 99999." }, budget.Hint);
        await window.Enter(() => budget.Text = "viel");
        Check.That(budget is { Text: "viel", Error: "„viel“ geht nicht. Erwartet wird eine ganze Zahl." }, budget.Error);
        Check.That(!File.Exists(client.PathOf(LootFolder + "loot_settings.json")) || Documents.Read(client.PathOf(LootFolder + "loot_settings.json"), null).Root!["budget"] == null);
        await window.Enter(() => budget.Text = "4000");
        Check.That(budget is { Text: "4000", Error: "", Hint: "1 bis 99999. Vorgabe: 5000." }, budget.Hint);
        await window.Enter(() => world.Text = "Meine Welt");
        Check.Equal("Meine Welt", world.Text);
        Check.That(page.ShowsAdvanced, "stays open");
        await window.ShowMod("loot_mod", window.Shell.ModDetail.Exclusions);
        await window.ShowMod("loot_mod");
        Check.That(page.ShowsAdvanced);
    });

    [Test(9)]
    public static void KeysArePressed() => UiThread.Run(async () =>
    {
        TestInstall client = new TestInstall().WithLoader();
        client.Add(Packages.FromExample("esl.mod.json"));
        client.Add(Packages.WithSettings(Packages.FromExample("esl.mod.minimap.json"), Packages.Text("""
            {"schema": 1, "fields": [
              {"file": "settings.json", "key": "toggle_key", "type": "key", "label": {"de": "Minimap ein und aus"}, "default": "F10", "live": true},
              {"file": "settings.json", "key": "cave_view_key", "type": "key", "label": {"de": "Höhlenansicht"}, "default": "F7", "live": true}]}
            """)));
        TestWindow window = await TestWindow.Open(client);
        await window.ShowMod("minimap_mod");
        SettingRow toggle = window.Shell.ModDetail.Settings.Fields[0];
        await window.Enter(() => toggle.KeyName = "PageUp");
        Check.That(toggle is { KeyName: "PageUp", KeyText: "Bild auf", Hint: "Vorgabe: F10.", Error: "", Note: "" }, toggle.Hint);

        await window.Enter(() => toggle.KeyName = "F12");
        Check.That(toggle.KeyName == "PageUp" && toggle.Error.StartsWith("F12 geht hier nicht. Nimm F2 bis F11, Einfg", StringComparison.Ordinal), toggle.Error);
        await window.Enter(() => toggle.KeyName = "A");
        Check.That(toggle.KeyName == "PageUp" && toggle.Error.StartsWith("Diese Taste geht hier nicht.", StringComparison.Ordinal), toggle.Error);
        await window.Enter(() => toggle.KeyName = "F7");
        Check.That(toggle.KeyName == "PageUp" && toggle.Error == "F7 ist schon die Taste für „Höhlenansicht“. Bitte eine andere wählen.", toggle.Error);

        // Two mods with one key: possible, but it is said as long as it is so.
        await window.Enter(() => toggle.KeyName = "F9");
        Check.That(toggle is { KeyName: "F9", Error: "" } && toggle.Note.StartsWith("F9 ist auch die Taste für „Taste für das Menü“", StringComparison.Ordinal), toggle.Note);
        await window.Press(toggle, nameof(SettingRow.ResetCommand));
        Check.That(toggle is { KeyName: "F10", Note: "" });
    });

    [Test(9)]
    public static void TheModCanBeSwitchedNextToItsSettings() => UiThread.Run(async () =>
    {
        TestInstall client = Client();
        TestWindow window = await TestWindow.Open(client);
        ModDetailViewModel detail = window.Shell.ModDetail;
        await window.ShowMod("loot_mod");
        Check.That(detail.Row is { Id: "loot_mod", IsOn: true });
        await window.Press(detail.Row!, nameof(ModRow.ToggleCommand));
        Check.That(detail.Row is { IsOn: false, StatusText: "Ausgeschaltet" });
        await window.ShowMod("minimap_mod");
        Check.Equal("minimap_mod", detail.Row!.Id);
    });

    [Test(9)]
    public static void ServerSettingsBeforeTheFileExists() => UiThread.Run(async () =>
    {
        TestInstall server = Server();
        TestWindow window = await TestWindow.Open(server);
        SettingsViewModel page = window.Shell.ModDetail.Settings;
        await window.ShowMod("loot_mod_server", page);
        Check.That(window.Shell.ModDetail.Tabs[0] == window.Shell.ModDetail.Players, "for whom comes first");
        Check.That(page.Fields.Single() is { IsSwitch: true, IsOn: true, Label: "Auf diesem Server sammeln" } && page.HasLimits);
        SettingRow test = page.AdvancedFields.Single();
        await window.Press(test, nameof(SettingRow.ToggleCommand));
        Check.That(test is { IsOn: true, Error: "" }, test.Error);
        ServerPermissions permissions = new(server.Install, "standard");
        Check.That(permissions.Limits() is { ObserveOnly: true, Enabled: true } && permissions.Players().Count == 0 && permissions.Validate().Count == 0);

        await window.Enter(() => page.Limits!.MaxRadius = 7);
        await window.Press(page.Limits!.Categories.First(c => c.Id == "world_chests"), nameof(CategoryRow.ToggleCommand));
        Check.That(permissions.Limits() is { MaxRadius: 7.0, Categories.Count: 2 } && page.Limits.MaxRadius == 7);
        Check.Equal("ground_pickables,enemy_corpses,world_chests", string.Join(",", page.Limits.Categories.Select(c => c.Id)), "nothing without effect");
        server.Write(PlayersFile, "{ damaged");
        await window.Press(window.Shell, nameof(ShellViewModel.RefreshCommand));
        Check.That(page.NotReady.EndsWith(ServerPermissions.DamagedHelp, StringComparison.Ordinal), page.NotReady);
    });

    [Test(6)]
    public static void ExclusionsInTheWindow() => UiThread.Run(async () =>
    {
        TestInstall client = Client();
        TestWindow window = await TestWindow.Open(client);
        ExclusionsViewModel page = window.Shell.ModDetail.Exclusions;
        await window.ShowMod("loot_mod", page);
        Check.That(page is { CanChange: true, IsEmpty: true } && page.Picker.Hint.StartsWith("Die Namen kommen aus deinem Spiel.", StringComparison.Ordinal));
        // Works without names, too.
        await window.Enter(() => page.Picker.SearchText = "0xacb994b8");
        await window.Press(page.Picker.Hits.Single(), nameof(ItemHit.AddCommand));
        Check.Equal("Unbekannter Gegenstand 0xACB994B8", page.Rows.Single().Name);
        Check.That(page.Picker.Hits.Single() is { CanAdd: false, IsPresent: true } && !page.IsEmpty);

        client.Write("esl/data/loot_mod/item_catalog.json", ExclusionTests.Catalog);
        await window.Shell.PollAsync();
        await window.Shell.Settled();
        // Two items with one name are one hit, and one row.
        await window.Enter(() => page.Picker.SearchText = "fackel");
        Check.That(page.Picker.Hits.Single() is { Title: "Fackel", IsGroup: true, Detail: "2 Gegenstände heißen so." });
        await window.Press(page.Picker.Hits.Single(), nameof(ItemHit.AddCommand));
        Check.Equal(3, new Exclusions(client.Install, "standard").Read().Items.Count);
        ItemRow torches = page.Rows.Single(r => r.Name == "Fackel");
        Check.Equal("2 Gegenstände heißen so", torches.Detail);
        await window.Press(torches, nameof(ItemRow.RemoveCommand));
        Check.Equal("0xACB994B8", new Exclusions(client.Install, "standard").Read().Items.Single().Id);
        // Or only one of them.
        await window.Press(page.Picker.Hits.Single(), nameof(ItemHit.SplitCommand));
        Check.Equal("A,B", string.Join(",", page.Picker.Hits.Select(h => h.Detail)));
        await window.Press(page.Picker.Hits[1], nameof(ItemHit.AddCommand));
        Check.That(!page.Picker.Hits[0].IsPresent && page.Picker.Hits[1].IsPresent && page.Rows.Single(r => r.Name == "Fackel").Ids == "0x00000002");
        await window.Enter(() => page.Picker.SearchText = "Fack");
        Check.Equal("2 Gegenstände heißen so, 1 davon steht schon auf der Liste.", page.Picker.Hits.Single().Detail);
        await window.Enter(() => page.Picker.SearchText = "stone");
        Check.That(page.Picker.Hits.Single() is { Title: "Stein", Detail: "Englisch: Stone" });
        await window.Enter(() => page.Picker.SearchText = "xyz");
        Check.Equal("Kein Gegenstand passt zu „xyz“.", page.Picker.Hint);

        foreach (string file in new[] { "loot_exclusions.json", "loot_exclusions.json.bak" })
            client.Write(LootFolder + file, "{ damaged");
        await window.Shell.PollAsync();
        await window.Shell.Settled();
        Check.That(page is { CanChange: false, IsEmpty: false, Rows.Count: 0 } && page.Notices.Single().Text.StartsWith("Die Liste ist beschädigt.", StringComparison.Ordinal));
        await window.Press(page.Notices.Single(), nameof(Notice.ActionCommand));
        await window.Answer(yes: false);
        Check.That(!page.CanChange);
        await window.Press(page.Notices.Single(), nameof(Notice.ActionCommand));
        await window.Answer(yes: true);
        Check.That(page is { CanChange: true, IsEmpty: true, Notices.Count: 0 });
    });

    [Test(6)]
    public static void ManyHitsComeInSteps() => UiThread.Run(async () =>
    {
        TestInstall client = Client();
        client.Write("esl/data/loot_mod/item_catalog.json", $$"""{"schema": 1, "source": {"build": "1", "files": []}, "items": [{{string.Join(",", Enumerable.Range(1, 50).Select(i =>
            $$"""{"id": "0x{{i:X8}}", "de": "{{(i == 50 ? "Steinblock" : $"Alter Stein {i:00}")}}", "en": "x", "key": "k", "stack": 1}"""))}}]}""");
        TestWindow window = await TestWindow.Open(client);
        ItemPickerViewModel picker = window.Shell.ModDetail.Exclusions.Picker;
        await window.ShowMod("loot_mod", window.Shell.ModDetail.Exclusions);
        Check.Equal("Gib mindestens zwei Buchstaben ein.", picker.Hint);
        await window.Enter(() => picker.SearchText = "stein");
        Check.That(picker is { Hits.Count: 6, HasMore: true, MoreText: "Weitere anzeigen (44)", Hint: "" } && picker.Hits[0].Title == "Steinblock", "what begins like it comes first");
        await window.Press(picker, nameof(picker.MoreCommand));
        await window.Press(picker, nameof(picker.MoreCommand));
        Check.That(picker is { Hits.Count: 50, HasMore: false });
        await window.Enter(() => picker.SearchText = "alter");
        Check.Equal(6, picker.Hits.Count);
    });

    [Test(6)]
    public static void PlayersInTheWindow() => UiThread.Run(async () =>
    {
        TestInstall server = Server(), client = Client();
        client.Write("esl/data/loot_mod/item_catalog.json", ExclusionTests.Catalog);
        TestWindow window = await TestWindow.Open(server, client);
        PlayersViewModel page = window.Shell.ModDetail.Players;
        PlayerRow all = page.Everyone;
        await window.ShowMod("loot_mod_server");
        Check.That(page is { HasEveryone: true, IsEmpty: false, Players.Count: 2, Notices.Count: 0 });
        PlayerRow player = page.Players.First(p => p.Key == Player), other = page.Players.First(p => p.Key == OtherPlayer);
        Check.That(all is { IsActive: true, HasDetails: true, CanGetOwn: false, CanForget: false, SwitchName: "Für alle Spieler einsammeln" } && all.Categories.Select(c => c.IsOn).SequenceEqual(new[] { true, true, false }), all.SwitchName);
        Check.That(player is { Name: "Spieler auf Platz 1", IsActive: true, HasDetails: false, CanGetOwn: true, CanForget: false, SourceText: "Es gilt, was für alle eingestellt ist." } && player.SeenText.StartsWith("Zuletzt da: 24.12.2026", StringComparison.Ordinal), "nobody is on a server that is off: " + player.SeenText);
        Check.That(!File.Exists(server.PathOf(PlayersFile)), "looking creates nothing");

        // A name does not take him out of what counts for all.
        await window.Enter(() => player.Label = " Beispiel ");
        Check.That(player is { Name: "Beispiel", IsActive: true, HasDetails: false, CanGetOwn: true } && Permissions().Players().Count == 0);

        // Off for all: the rows below follow, unless they have something of their own.
        await window.Press(other, nameof(PlayerRow.OwnCommand));
        Check.That(other is { IsActive: true, HasDetails: true, CanGetOwn: false, CanForget: true, SourceText: "Hat eigene Einstellungen." });
        await window.Press(all, nameof(PlayerRow.ToggleCommand));
        Check.That(!all.IsActive && !player.IsActive && other.IsActive && !all.HasDetails && page.Notices.Count == 0);
        await window.Press(all, nameof(PlayerRow.ToggleCommand));
        window.Says("Sobald der Server mit dieser Mod startet, sammelt er für alle Spieler.", Tone.Good);
        Check.That(all.IsActive && player.IsActive);
        await window.Press(other, nameof(PlayerRow.ForgetCommand));
        Check.That(other is { IsActive: true, HasDetails: false, CanGetOwn: true } && Permissions().Players().Count == 0);

        // Off for one, whatever counts for all. Nothing is asked.
        await window.Press(player, nameof(PlayerRow.ToggleCommand));
        Check.That(window.Shell.Question == null && player is { IsActive: false, CanForget: true, SourceText: "Für ihn ausgeschaltet, egal was für alle eingestellt ist." } && all.IsActive && other.IsActive);
        await window.Press(player, nameof(PlayerRow.ToggleCommand));
        window.Says("Sobald der Server mit dieser Mod startet, sammelt er für Beispiel.", Tone.Good);
        Check.That(player is { IsActive: true, HasDetails: true } && Stored() is { Label: "Beispiel", IsActive: true });

        CategoryRow corpses = player.Categories.First(c => c.Id == "enemy_corpses"), chests = player.Categories.First(c => c.Id == "world_chests");
        Check.That(corpses is { IsOn: true, Radius: 6.0, IsChanged: false, Maximum: 8.0 } && !chests.IsOn);
        await window.Press(chests, nameof(CategoryRow.ToggleCommand));
        await window.Enter(() => corpses.Radius = 5.5);
        Check.That(corpses.IsChanged && Stored() is { Label: "Beispiel" } stored && stored.Radii["enemy_corpses"] == 5.5 && string.Join(",", stored.Categories) == "ground_pickables,enemy_corpses,world_chests");
        Check.That(!all.Categories[2].IsOn && all.Categories[1].Radius == 6.0, "only for him");
        await window.Enter(() => all.Categories[1].Radius = 3);
        Check.That(Permissions().ForEveryone().Radii["enemy_corpses"] == 3 && corpses.Radius == 5.5, "and the other way round");
        Permissions().SetLimits(null, null, new[] { "enemy_corpses" }, 4);
        await window.Press(window.Shell, nameof(ShellViewModel.RefreshCommand));
        Check.That(corpses is { Radius: 4.0, Maximum: 4.0 }, "the limit of the server counts");
        Check.That(player.Categories[0] is { IsAllowed: false, HasRadius: false } ground && ground.Note.StartsWith("Auf diesem Server nicht erlaubt", StringComparison.Ordinal));
        await window.Press(corpses, nameof(CategoryRow.ResetCommand));
        Check.That(!corpses.IsChanged && Stored().Radii.Count == 0);

        // On, but nothing chosen: then nobody may think that something is collected.
        await window.Press(all.Categories[1], nameof(CategoryRow.ToggleCommand));
        Check.That(all is { IsActive: true, HasDetails: true } && all.SourceText.EndsWith("also sammelt der Server so nichts.", StringComparison.Ordinal) && other.SourceText.EndsWith("also sammelt der Server so nichts.", StringComparison.Ordinal), all.SourceText);
        await window.Press(all.Categories[1], nameof(CategoryRow.ToggleCommand));
        Check.That(!all.SourceText.Contains("nichts ausgewählt"));

        foreach (PlayerRow row in new[] { player, all })
        {
            await window.Enter(() => row.Picker.SearchText = "Stein");
            await window.Press(row.Picker.Hits.Single(), nameof(ItemHit.AddCommand));
            Check.That(row.Exclusions.Single() is { Name: "Stein", Ids: "0x00000003" }, "names come from the client");
        }
        Check.Equal("Nie einsammeln (1)", all.ExclusionsTitle);
        await window.Press(player.Exclusions.Single(), nameof(ItemRow.RemoveCommand));
        Check.That(Stored().Exclude.Count == 0 && Permissions().ForEveryone().Exclude.Count == 1);

        // Only the first one touches the main switch. The page says what is in the way and can change it.
        await window.Press(other, nameof(PlayerRow.ToggleCommand));
        Permissions().SetLimits(false, true, null, null);
        await window.Press(other, nameof(PlayerRow.ToggleCommand));
        window.Says("Der Server sammelt aber noch nichts", Tone.Attention);
        Check.That(other.IsActive && other.RightsProblem.Length > 0 && page.Notices.Count == 2);
        await window.Press(page.Notices[0], nameof(Notice.ActionCommand));
        await window.Press(page.Notices.Single(), nameof(Notice.ActionCommand));
        Check.That(page.Notices.Count == 0 && Permissions().Limits() is { Enabled: true, ObserveOnly: false });

        ServerPermissions Permissions() => new(server.Install, "standard");
        PlayerPermission Stored() => Permissions().Players().Single(p => p.Key == Player);
    });

    /// <summary>The mod before 2.1.0 collects for nobody but the players of the list, and the page says no more than that.</summary>
    [Test(6)]
    public static void PlayersOfTheOldMod() => UiThread.Run(async () =>
    {
        TestInstall server = Server("2.0.0");
        TestWindow window = await TestWindow.Open(server);
        PlayersViewModel page = window.Shell.ModDetail.Players;
        await window.Show(window.Shell.Mods);
        Check.That(window.Shell.Mods.Rows.Single().NextStep.StartsWith("So sammelt der Server für niemanden.", StringComparison.Ordinal));
        await window.ShowMod("loot_mod_server");
        PlayerRow player = page.Players.First(p => p.Key == Player), other = page.Players.First(p => p.Key == OtherPlayer);
        Check.That(page is { HasEveryone: false } && page.IntroText.EndsWith("ab Loot Magnet Server 2.1.0.", StringComparison.Ordinal) && player is { IsActive: false, CanGetOwn: false, SourceText: "" }, page.IntroText);
        await window.Enter(() => player.Label = "Beispiel");
        Check.That(player is { Name: "Beispiel", IsActive: false });
        await window.Press(player, nameof(PlayerRow.ToggleCommand));
        window.Says("Sobald der Server mit dieser Mod startet, sammelt er für Beispiel.", Tone.Good);
        ServerPermissions permissions = new(server.Install, "standard");
        Check.That(player is { IsActive: true, HasDetails: true, CanForget: false } && !other.IsActive && permissions.Limits().Enabled && permissions.Players().Single() is { Confirmed: true, Label: "Beispiel" }, "the first one switches the server part on");
    });

    /// <summary>
    /// The server still runs with "Standard" while the window shows "Welt B": nothing here counts now, only switching
    /// off has to.
    /// </summary>
    [Test(6)]
    public static void PlayersWhileAnotherProfileRuns() => UiThread.Run(async () =>
    {
        TestInstall server = ServerWithOtherProfile();
        TestWindow window = await TestWindow.Open(server);
        PlayersViewModel page = window.Shell.ModDetail.Players;
        await window.Show(window.Shell.Mods);
        Check.Equal("", window.Shell.Mods.Rows.Single(r => r.Id == "loot_mod_server").NextStep, "the row is about the profile that runs");
        await window.ShowMod("loot_mod_server", window.Shell.ModDetail.Settings);
        Check.That(window.Shell.ModDetail.Settings.AppliesText.EndsWith("Der Server läuft noch mit dem Profil „Standard“, deshalb gelten sie erst ab dem nächsten Start.", StringComparison.Ordinal), window.Shell.ModDetail.Settings.AppliesText);

        await window.ShowMod("loot_mod_server");
        Check.That(page.Notices.Single() is { Tone: Tone.Attention } notice && notice.Text.StartsWith("Der Server läuft noch mit dem Profil „Standard“. Diese Seite gehört zu „Welt B“: Was du hier änderst, gilt ab dem nächsten Start.", StringComparison.Ordinal), page.Notices[0].Text);
        PlayerRow player = page.Players.First(p => p.Key == Player), other = page.Players.First(p => p.Key == OtherPlayer);
        Check.That(!player.IsActive && player.StillOnText.Contains("„Standard“") && other.StillOnText == "", player.StillOnText);
        await window.Press(player, nameof(PlayerRow.SwitchOffThereCommand));
        window.Says("ist das Einsammeln ausgeschaltet, auch im Profil „Standard“, mit dem der Server gerade läuft.", Tone.Good);
        Check.That(!IsOn("standard", Player) && player.StillOnText == "");

        await window.Press(other, nameof(PlayerRow.ToggleCommand));
        window.Says("Ab dem nächsten Start sammelt der Server für Spieler auf Platz 2.", Tone.Good);
        Check.That(!window.Shell.Message!.Text.Contains("jetzt") && IsOn("welt-b", OtherPlayer) && !IsOn("standard", OtherPlayer), "for one profile only");

        // Only what the chosen profile says, not that the server does it: it runs with the other one.
        new ServerPermissions(server.Install, "welt-b").SetLimits(false, true, null, null);
        await window.Press(window.Shell, nameof(ShellViewModel.RefreshCommand));
        Check.That(page.Notices.Count == 3 && page.Notices.Skip(1).All(n => n.Text.StartsWith("Im Profil „Welt B“ ist ", StringComparison.Ordinal)), string.Join("|", page.Notices));
        new ServerPermissions(server.Install, "welt-b").SetLimits(true, false, null, null);
        string saved = server.Read("esl/config/welt-b/loot_mod_server/loot_server_settings.json");
        server.Write("esl/config/welt-b/loot_mod_server/loot_server_settings.json", "{ damaged");
        await window.Press(window.Shell, nameof(ShellViewModel.RefreshCommand));
        Check.That(page.NotReady.StartsWith("Der Server läuft noch mit dem Profil „Standard“, also gilt, was dort steht.", StringComparison.Ordinal), page.NotReady);
        server.Write("esl/config/welt-b/loot_mod_server/loot_server_settings.json", saved);
        await window.Press(window.Shell, nameof(ShellViewModel.RefreshCommand));
        other = page.Players.First(p => p.Key == OtherPlayer);

        // The next start brings no mod at all, or not this one.
        foreach (bool isAll in new[] { true, false })
        {
            await window.Press(other, nameof(PlayerRow.ToggleCommand));
            if (isAll)
                ModeSwitch.SwitchOff(server.Install, "cli");
            else
                Profiles.SetEnabled(server.Install, "welt-b", "loot_mod_server", false);
            await window.Press(window.Shell, nameof(ShellViewModel.RefreshCommand));
            await window.Press(other, nameof(PlayerRow.ToggleCommand));
                window.Says("ist das Einsammeln eingeschaltet. Die Mod selbst ist ab dem nächsten Start ausgeschaltet.", Tone.Attention);
            ModeSwitch.UseProfile(server.Install, "welt-b", "cli");
        }
        Profiles.SetEnabled(server.Install, "welt-b", "loot_mod_server", true);
        await window.Press(window.Shell, nameof(ShellViewModel.RefreshCommand));

        // On in both: off in both with one click.
        new ServerPermissions(server.Install, "standard").Enable(OtherPlayer);
        await window.Press(other, nameof(PlayerRow.ToggleCommand));
        window.Says("auch im Profil „Standard“", Tone.Good);
        Check.That(!IsOn("welt-b", OtherPlayer) && !IsOn("standard", OtherPlayer));

        // What cannot be done there is said, and here it counts all the same.
        new ServerPermissions(server.Install, "welt-b").Enable(OtherPlayer);
        server.Write(PlayersFile, "{ damaged");
        await window.Press(window.Shell, nameof(ShellViewModel.RefreshCommand));
        Check.That(page.Notices[0].Text.EndsWith("lässt sich gerade nicht lesen.", StringComparison.Ordinal), page.Notices[0].Text);
        await window.Press(other, nameof(PlayerRow.ToggleCommand));
        window.Says("ist das Einsammeln nur hier ausgeschaltet", Tone.Attention);
        Check.That(!IsOn("welt-b", OtherPlayer) && server.Read(PlayersFile) == "{ damaged");

        // The profile that runs again: "now" is right, and no notice is left.
        server.Write(PlayersFile, """{"schema": 1, "revision": 1, "enabled": true, "observe_only": false, "limits": {"categories": ["enemy_corpses"], "max_radius_m": 8.0, "events_per_player_pass": 2, "events_per_tick": 4}, "players": {}}""");
        ModeSwitch.UseProfile(server.Install, "standard", "cli");
        await window.Press(window.Shell, nameof(ShellViewModel.RefreshCommand));
        Check.Equal(0, page.Notices.Count);
        await window.Press(page.Players.First(p => p.Key == Player), nameof(PlayerRow.ToggleCommand));
        window.Says("Der Server sammelt jetzt für", Tone.Good);

        bool IsOn(string profile, string key) => new ServerPermissions(server.Install, profile).Players().Any(p => p.Key == key && p.IsActive);
    });

    /// <summary>
    /// A Windows service runs with "Standard" while the window shows "Welt B". Its report is read all the same. Without
    /// one, nobody knows the profile, and then nothing may sound as if a change counted now.
    /// </summary>
    [Test(6)]
    public static void PlayersOfAServerThatMayNotBeOpened() => UiThread.Run(async () =>
    {
        TestInstall server = ServerWithOtherProfile().WithRealProgram(0, 0);
        new ServerPermissions(server.Install, "welt-b").Enable(Player);
        new ServerPermissions(server.Install, "welt-b").Enable(OtherPlayer);
        File.Delete(server.PathOf("esl/state/status.json"));
        using ServerTests.ClosedProcess process = new(server);
        TestWindow window = await TestWindow.Open(server);
        ModDetailViewModel detail = window.Shell.ModDetail;
        await window.ShowMod("loot_mod_server");
        Check.That(detail.Players.Notices.Single().Text.StartsWith("Der Server läuft, aber ESL Loader kann nicht sehen, mit welchem Profil. Diese Seite gehört zu „Welt B“.", StringComparison.Ordinal), detail.Players.Notices[0].Text);
        await window.Press(detail.Players.Players.First(p => p.Key == OtherPlayer), nameof(PlayerRow.ToggleCommand));
        window.Says("ist das Einsammeln im Profil „Welt B“ ausgeschaltet. " + ServerPermissions.AppliesWhen, Tone.Attention);
        await window.ShowMod("loot_mod_server", detail.Settings);
        Check.That(!detail.Settings.AppliesText.Contains("gelten sofort,") && detail.Settings.AppliesText.Contains("Ist es „Welt B“, gelten sie sofort, sonst ab dem nächsten Start damit."), detail.Settings.AppliesText);

        ModeSwitch.UseProfile(server.Install, "standard", "cli");
        WriteStatus(server, process.Identity, ("loot_mod_server", "active"));
        ModeSwitch.UseProfile(server.Install, "welt-b", "cli");
        await window.ShowMod("loot_mod_server");
        await window.Press(window.Shell, nameof(ShellViewModel.RefreshCommand));
        Check.That(detail.Players.Notices.Single().Text.StartsWith("Der Server läuft noch mit dem Profil „Standard“.", StringComparison.Ordinal), detail.Players.Notices[0].Text);
        await window.Press(detail.Players.Players.First(p => p.Key == Player), nameof(PlayerRow.ToggleCommand));
        window.Says("auch im Profil „Standard“", Tone.Good);
        Check.That(!new[] { "standard", "welt-b" }.Any(p => new ServerPermissions(server.Install, p).Players().Any(a => a.Key == Player && a.IsActive)));
    });

    /// <summary>What counts for all is off in the page, but the server still runs with a profile in which it is on.</summary>
    [Test(6)]
    public static void EveryoneWhileAnotherProfileRuns() => UiThread.Run(async () =>
    {
        TestInstall server = ServerWithOtherProfile();
        ServerPermissions standard = new(server.Install, "standard"), other = new(server.Install, "welt-b");
        standard.Remove(Player);
        standard.Enable(ServerPermissions.Everyone);
        TestWindow window = await TestWindow.Open(server);
        PlayersViewModel page = window.Shell.ModDetail.Players;
        await window.ShowMod("loot_mod_server");
        Check.That(page.Everyone.StillOnText == "Im Profil „Standard“, mit dem der Server gerade läuft, sammelt er noch für alle Spieler." && page.Players.All(p => p.StillOnText.Length > 0), page.Everyone.StillOnText);

        // For one of them alone it ends there with an entry of his own.
        await window.Press(page.Players.First(p => p.Key == Player), nameof(PlayerRow.SwitchOffThereCommand));
        Check.That(standard.ForEveryone().IsActive && standard.Players().Single() is { Key: Player, IsActive: false } && page.Players.First(p => p.Key == Player).StillOnText == "");
        await window.Press(page.Everyone, nameof(PlayerRow.SwitchOffThereCommand));
        window.Says("Für alle Spieler ist das Einsammeln ausgeschaltet, auch im Profil „Standard“, mit dem der Server gerade läuft.", Tone.Good);
        Check.That(!standard.CollectsForSomebody() && !other.CollectsForSomebody() && page.Players.Append(page.Everyone).All(p => p.StillOnText == ""));
        await window.Press(page.Everyone, nameof(PlayerRow.ToggleCommand));
        window.Says("Ab dem nächsten Start sammelt der Server für alle Spieler.", Tone.Good);
        Check.That(other.CollectsForSomebody() && !standard.CollectsForSomebody());
    });

    /// <summary>The server runs with "Standard", in which only the first player is on. "Welt B" is chosen, with nobody on.</summary>
    internal static TestInstall ServerWithOtherProfile()
    {
        TestInstall server = Server();
        new ServerPermissions(server.Install, "standard").Disable(ServerPermissions.Everyone);
        new ServerPermissions(server.Install, "standard").Enable(Player);
        WriteStatus(server, Processes.Find(Environment.ProcessId)!, ("loot_mod_server", "active"));
        ModeSwitch.UseProfile(server.Install, Profiles.Create(server.Install, "Welt B", new[] { "loot_mod_server" }, null).Id, "cli");
        new ServerPermissions(server.Install, "welt-b").Disable(ServerPermissions.Everyone);
        return server;
    }

    /// <summary>Changed by hand on the server: seen at the next look, a damaged file is said and never overwritten.</summary>
    [Test(6)]
    public static void DamagedListOfPlayers() => UiThread.Run(async () =>
    {
        TestInstall server = Server();
        new ServerPermissions(server.Install, "standard").Enable(Player);
        JsonObject saved = Documents.Require(server.PathOf(PlayersFile), "loot_server_settings_2");
        TestWindow window = await TestWindow.Open(server);
        PlayersViewModel page = window.Shell.ModDetail.Players;
        await window.ShowMod("loot_mod_server");
        await WriteAndLook("{ damaged"u8.ToArray());
        Check.That(page.NotReady.StartsWith("Für wen der Server sammelt, kann hier nicht gezeigt werden.", StringComparison.Ordinal) && page.NotReady.EndsWith(ServerPermissions.DamagedHelp, StringComparison.Ordinal), page.NotReady);
        Check.Equal("{ damaged", server.Read(PlayersFile));

        // The server uses a file with one wrong player and one of a newer version, so nothing advises to delete it.
        ((JsonObject)saved.Object("players")!.Single().Value!)["consent"] = new JsonObject { ["confirmed_by_player"] = true, ["at"] = "24.12.2026" };
        await WriteAndLook(Documents.ToBytes(saved));
        Check.That(page.NotReady.Contains("consent.at") && page.NotReady.EndsWith(ServerPermissions.EntryHelp, StringComparison.Ordinal), page.NotReady);
        await WriteAndLook("""{"schema": 2}"""u8.ToArray());
        Check.Equal("Für wen der Server sammelt, kann hier nicht gezeigt werden. Die Datei stammt von einer neueren Version.", page.NotReady);

        async Task WriteAndLook(byte[] content)
        {
            server.Write(PlayersFile, content);
            await window.Shell.PollAsync();
            await window.Shell.Settled();
        }
    });

    /// <summary>The player is written in capital letters, then a second time in small ones: off, with the reason and a way out.</summary>
    [Test(6)]
    public static void PlayerInCapitalLettersAndListedTwice() => UiThread.Run(async () =>
    {
        TestInstall server = Server();
        string capital = "0x" + Player[2..].ToUpperInvariant();
        Check.That(capital != Player);
        ServerPermissions permissions = new(server.Install, "standard");
        permissions.Enable(Player);
        server.Write(PlayersFile, server.Read(PlayersFile).Replace(Player, capital));
        TestWindow window = await TestWindow.Open(server);
        PlayersViewModel page = window.Shell.ModDetail.Players;
        await window.ShowMod("loot_mod_server");
        PlayerRow row = page.Players.Single(p => p.Key == Player);
        Check.That(page.NotReady == "" && row is { IsActive: true, HasDetails: true } && row.SeenText != "War noch nicht auf diesem Server", page.NotReady);
        await window.Press(row, nameof(PlayerRow.ToggleCommand));
        Check.That(!row.IsActive && server.Read(PlayersFile).Contains(capital) && !server.Read(PlayersFile).Contains(Player), server.Read(PlayersFile));
        await window.Press(row, nameof(PlayerRow.ToggleCommand));

        JsonObject root = Documents.Require(server.PathOf(PlayersFile), "loot_server_settings_2");
        root.Object("players")![Player] = root.Object("players")!.Object(capital)!.DeepClone();
        server.Write(PlayersFile, Documents.ToBytes(root));
        await window.Press(window.Shell, nameof(ShellViewModel.RefreshCommand));
        row = page.Players.Single(p => p.Key == Player);
        Check.That(row is { IsActive: false, HasDetails: false, CanGetOwn: false, CanForget: true }, "off, only the way back");
        Check.Equal("Er steht mehrfach in der Datei, nur verschieden geschrieben. Deshalb sammelt der Server nichts für ihn. „Wieder einstellen wie alle“ unter „Name und Einzelheiten“ behebt das.", row.SourceText);
        await window.Press(row, nameof(PlayerRow.ToggleCommand));
        Check.That(window.Shell.Message?.Text.Contains("Setze ihn zuerst zurück") == true, window.Shell.Message?.Text ?? "");
        await window.Press(row, nameof(PlayerRow.ForgetCommand));
        Check.That(permissions.Players().Count == 0 && row is { IsActive: true, CanForget: false, SourceText: "Es gilt, was für alle eingestellt ist." }, row.SourceText);
    });

    [Test(6)]
    public static void NobodyWasOnTheServer() => UiThread.Run(async () =>
    {
        TestInstall server = Server();
        File.Delete(server.PathOf("esl/data/loot_mod_server/seen_players.json"));
        TestWindow window = await TestWindow.Open(server);
        await window.ShowMod("loot_mod_server");
        Check.That(window.Shell.ModDetail.Players is { IsEmpty: true, NotReady: "" });
    });
}
