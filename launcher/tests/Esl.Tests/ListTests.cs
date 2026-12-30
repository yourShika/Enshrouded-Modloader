using System.Text.Json.Nodes;
using Esl.Core;

namespace Esl.Tests;

public static class ExclusionTests
{
    private const string Config = "esl/config/standard/loot_mod/";
    internal const string Catalog = """
        {"schema": 1, "source": {"build": "1", "files": []}, "items": [
          {"id": "0x00000001", "de": "Fackel", "en": "Torch", "key": "A", "category": "Tools"},
          {"id": "0x00000002", "de": "Fackel", "en": "Old Torch", "key": "B", "category": "Tools"},
          {"id": "0x00000003", "de": "Stein", "en": "Stone", "key": "C", "category": "Materials"}]}
        """;

    [Test(6)]
    public static void EditableWithTheCli()
    {
        TestInstall test = new TestInstall().WithLoader();
        (int code, JsonObject json) = Output.Esl(test, "exclusions", "add", "0xacb994b8");
        Check.Equal(0, code);
        Check.Equal("0xACB994B8", json.Object("data")!.Objects("items").Single().Text("id"));
        Check.Equal("Unbekannter Gegenstand 0xACB994B8", json.Object("data")!.Objects("items").Single().Text("name"));
        Check.That(json.Texts("messages").Contains("Namen erscheinen nach dem ersten Spielstart mit Loot Magnet."));
        Check.Equal(2, Output.Esl(test, "exclusions", "add", "Fackel").Code, "no names yet");

        test.Write("esl/data/loot_mod/item_catalog.json", Catalog);
        (code, json) = Output.Esl(test, "exclusions", "add", "fackel");
        Check.Equal(2, code, "two items have this name");
        Check.That(json.Text("error").Contains("0x00000001 (Tools A)") && json.Text("error").Contains("0x00000002 (Tools B)"), json.Text("error"));
        Check.Equal(0, Output.Esl(test, "exclusions", "add", "Fackel", "--all-with-name").Code);
        Check.Equal(0, Output.Esl(test, "exclusions", "add", "Stone").Code);
        Check.Equal(4, Output.Esl(test, "exclusions", "list").Json.Object("data")!.Objects("items").Count());
        Check.Equal(3, Output.Esl(test, "exclusions", "remove", "0x00000002").Json.Object("data")!.Objects("items").Count());
        Profiles.Create(test.Install, "Zwei", Array.Empty<string>(), null);
        Check.Equal(0, Output.Esl(test, "exclusions", "list", "--profile", "zwei").Json.Object("data")!.Objects("items").Count(), "per profile");
        Check.Equal(0, Output.Esl(test, "exclusions", "reset").Json.Object("data")!.Objects("items").Count());
        foreach (string bad in new[] { "0x00000000", "0x123", "0x100000000", "12345678", "0xGGGGGGGG" })
            Check.Equal(2, Output.Esl(test, "exclusions", "add", bad).Code, bad);
    }

    /// <summary>Imported entries are there at once, also before the profile has settings of its own.</summary>
    [Test(6)]
    public static void ImportedListIsShownBeforeTheFirstChange()
    {
        const string template = "esl/config/_vorlage/loot_mod/loot_exclusions.json";
        TestInstall test = new TestInstall().WithLoader();
        test.Write("mods/loot_mod/loot_exclusions.json", """{"schema": 1, "revision": 3, "items": [{"id": "0x00000001"}, {"id": "0x00000002"}]}""");
        test.Add(Packages.Mod("loot_mod", "2.0.0", m => m["imports"] = new JsonArray(new JsonObject
        {
            ["kind"] = "file", ["from"] = "mods/loot_mod/loot_exclusions.json", ["to"] = "config/loot_exclusions.json",
        })));
        string imported = test.Read(template);
        Check.Equal(2, Output.Esl(test, "exclusions", "list").Json.Object("data")!.Objects("items").Count());
        Check.Equal(2, new Exclusions(test.Install, "standard").Read().Items.Count);
        Check.That(!Directory.Exists(test.PathOf("esl/config/standard")), "reading creates nothing");
        Check.Equal(3, Output.Esl(test, "exclusions", "add", "0x00000003").Json.Object("data")!.Objects("items").Count());
        new Exclusions(test.Install, "standard").Reset();
        Check.Equal(0, new Exclusions(test.Install, "standard").Read().Items.Count);
        Check.Equal(imported, test.Read(template));
        Check.Equal(2, new Exclusions(test.Install, Profiles.Create(test.Install, "Zwei", Array.Empty<string>(), null).Id).Read().Items.Count, "per profile");
    }

    /// <summary>The server part has a list per player and never reads this one.</summary>
    [Test(6)]
    public static void OnlyForTheClient()
    {
        TestInstall server = new TestInstall(Side.Server, "27410843").WithLoader();
        string before = server.Snapshot();
        foreach (string[] args in new[] { new[] { "list" }, new[] { "add", "0xacb994b8" }, new[] { "remove", "0xacb994b8" }, new[] { "reset" } })
        {
            (int code, JsonObject json) = Output.Esl(server, args.Prepend("exclusions").ToArray());
            Check.That(code == 2 && json.Text("error").Contains("esl players exclude"), json.Text("error"));
        }
        Check.Equal(before, server.Snapshot());
    }

    [Test(6)]
    public static void DamagedListUsesTheCopyOrPauses()
    {
        TestInstall test = new TestInstall().WithLoader();
        Exclusions list = new(test.Install, "standard");
        Check.Equal(ExclusionState.Empty, list.Read().State);
        list.Add(new[] { new Exclusion("0x00000001", "x") });
        Check.Equal(ExclusionState.Valid, list.Read().State);

        test.Write(Config + "loot_exclusions.json", "{ damaged");
        Check.Equal(ExclusionState.FromBackup, list.Read().State);
        Check.Equal(1, list.Read().Items.Count);
        list.Add(new[] { new Exclusion("0x00000002", "y") });
        Check.Equal("{ damaged", test.Read(Config + "loot_exclusions.json.bad"));
        Check.That(list.Read() is { State: ExclusionState.Valid, Items.Count: 2 });

        File.Delete(test.PathOf(Config + "loot_exclusions.json"));
        Check.That(list.Read() is { State: ExclusionState.FromBackup, Items.Count: 2 });

        test.Write(Config + "loot_exclusions.json", "{ damaged");
        test.Write(Config + "loot_exclusions.json.bak", """{"schema": 1, "revision": 1, "items": [{"id": "0x00000000"}]}""");
        Check.Equal(ExclusionState.Paused, list.Read().State);
        Check.Fails(ExitCode.InternalError, () => list.Add(new[] { new Exclusion("0x00000003", "z") }));
        Check.That(Output.Esl(test, "exclusions", "list").Json.Texts("messages").Any(m => m.StartsWith("Ausschlussliste beschädigt - Sammeln pausiert", StringComparison.Ordinal)));
        list.Reset();
        Check.That(list.Read() is { State: ExclusionState.Valid, Items.Count: 0 });
    }

    [Test(6)]
    public static void UnknownKeysStayAndLimitsHold()
    {
        TestInstall test = new TestInstall().WithLoader();
        test.Write(Config + "loot_exclusions.json", """{"schema": 1, "revision": 7, "x": 1.50, "items": [{"id": "0x00000001", "extra": true}]}""");
        Exclusions list = new(test.Install, "standard");
        list.Add(new[] { new Exclusion("0x00000001", "again"), new Exclusion("0x00000002", "new") });
        string text = test.Read(Config + "loot_exclusions.json");
        Check.That(text.Contains("1.50") && text.Contains("\"extra\": true") && text.Contains("\"revision\": 8"), text);

        Check.Fails(ExitCode.Usage, () => list.Add(Enumerable.Range(1, Exclusions.MaxItems + 1).Select(i => new Exclusion($"0x{i:X8}", "")).ToList()));
        Check.Equal(2, list.Read().Items.Count);
        list.Add(Enumerable.Range(1, Exclusions.MaxItems).Select(i => new Exclusion($"0x{i:X8}", "")).ToList());
        Check.Equal(Exclusions.MaxItems, list.Read().Items.Count);

        test.Write(Config + "loot_exclusions.json", """{"schema": 2, "revision": 1, "items": [{"id": "0x00000009"}]}""");
        Check.That(list.Read() is { State: ExclusionState.ReadOnly, Items.Count: 1 });
        Check.Fails(ExitCode.InternalError, () => list.Remove("0x00000009"));
        Check.Fails(ExitCode.InternalError, list.Reset);
    }

    /// <summary>The mod takes a list above 1 MB for damaged, so the launcher neither writes nor believes one.</summary>
    [Test(6)]
    public static void NoListThatTheModWouldNotRead()
    {
        const string path = Config + "loot_exclusions.json";
        TestInstall test = new TestInstall().WithLoader();
        Exclusions list = new(test.Install, "standard");
        list.Add(new[] { new Exclusion("0x00000001", "x") });
        string before = test.Read(path), copy = test.Read(path + ".bak");
        int room = Documents.MaxSharedBytes - Packages.Text(before).Length;
        EslException e = Check.Fails(ExitCode.Usage, () => list.Add(new[] { new Exclusion("0x00000002", new string('n', room)) }));
        Check.That(e.Message.Contains("loot_exclusions.json") && e.Message.Contains("größer als 1 MB"), e.Message);
        Check.Equal(before, test.Read(path));
        Check.Equal(copy, test.Read(path + ".bak"));

        // The entry itself needs less than 200 characters around its name.
        list.Add(new[] { new Exclusion("0x00000002", new string('n', room - 200)) });
        Check.That(new FileInfo(test.PathOf(path)).Length is > Documents.MaxSharedBytes - 200 and <= Documents.MaxSharedBytes);
        Check.That(list.Read() is { State: ExclusionState.Valid, Items.Count: 2 });

        test.Write(path, before.TrimEnd() + new string(' ', Documents.MaxSharedBytes));
        test.Write(path + ".bak", copy);
        Check.That(list.Read() is { State: ExclusionState.FromBackup, Items.Count: 1 });
        test.Write(path + ".bak", before.TrimEnd() + new string(' ', Documents.MaxSharedBytes));
        Check.Equal(ExclusionState.Paused, list.Read().State);
        list.Reset();
        Check.That(list.Read() is { State: ExclusionState.Valid, Items.Count: 0 });
    }

    [Test(6)]
    public static void LockedFileGivesExit13()
    {
        TestInstall test = new TestInstall().WithLoader();
        Exclusions list = new(test.Install, "standard");
        list.Add(new[] { new Exclusion("0x00000001", "") });
        using FileLock held = FileLock.ForFile(test.PathOf(Config + "loot_exclusions.json"));
        Check.Fails(ExitCode.OtherOperationRunning, () => list.Remove("0x00000001"));
        Check.Equal(1, list.Read().Items.Count, "reading works without the lock");
    }
}

public static class PermissionTests
{
    private const string Key = "0x0123456789abcdef";
    private const string FilePath = "esl/config/standard/loot_mod_server/loot_server_settings.json";

    private const string Before = "2.0.0";

    private static TestInstall Server(string version = "2.1.0")
    {
        TestInstall test = new TestInstall(Side.Server, "27410843").WithLoader();
        test.Add(Packages.ServerMod(version));
        return test;
    }

    /// <summary>What the mod writes at its first start counts here before that, too, and the first change writes it down.</summary>
    [Test(6)]
    public static void WithoutAFileItCollectsForEveryone()
    {
        TestInstall test = Server();
        ServerPermissions permissions = new(test.Install, "standard");
        Check.That(permissions.ForEveryone() is { IsActive: true, Exclude.Count: 0, Radii.Count: 0 } all && string.Join(",", all.Categories) == "ground_pickables,enemy_corpses");
        Check.That(permissions.CollectsForSomebody() && permissions.Players().Count == 0 && permissions.Limits() is { Enabled: true, ObserveOnly: false, MaxRadius: 8.0 });
        Check.Equal("Alle Spieler: eingeschaltet für ground_pickables, enemy_corpses", Say(test, "list")[1]);
        Check.That(Output.Esl(test, "mod", "settings", ServerPermissions.ModId).Json.Texts("messages").Any(m => m.StartsWith("enabled = true", StringComparison.Ordinal)), "the same on the other page");
        Check.That(!File.Exists(test.PathOf(FilePath)), "looking creates nothing");
        permissions.SetLimits(null, null, null, 6);
        JsonObject root = Documents.Require(test.PathOf(FilePath), "loot_server_settings_2");
        Check.That(root.Flag("enabled") && root.Object("everyone")!.Flag("enabled") && root.Object("limits")!.Number("max_radius_m") == 6 && root.Object("players")!.Count == 0, test.Read(FilePath));

        // The mod before 2.1.0 does nothing without a file, and "everyone" in it means nothing to it.
        test = Server(Before);
        permissions = new ServerPermissions(test.Install, "standard");
        Check.That(!permissions.ForEveryone().IsActive && !permissions.CollectsForSomebody() && !permissions.Limits().Enabled);
        Check.That(Say(test, "list").Single().StartsWith("Server-Teil: aus.", StringComparison.Ordinal));
        (int code, JsonObject json) = Output.Esl(test, "players", "everyone", "on");
        Check.That(code == 2 && json.Text("error") == "Für alle Spieler auf einmal sammelt erst Loot Magnet Server 2.1.0. Hier ist 2.0.0 installiert.", json.Text("error"));
        Check.That(!File.Exists(test.PathOf(FilePath)));
    }

    [Test(6)]
    public static void EveryoneAndOwnSettingsWithTheCli()
    {
        TestInstall test = Server();
        const string other = "0x00000000000000aa";
        ServerPermissions permissions = new(test.Install, "standard");
        Check.That(Say(test, "everyone", "on", "--categories", "enemy_corpses,world_chests", "--radius", "enemy_corpses=6.5").Single().StartsWith("Das Einsammeln für alle Spieler ist eingeschaltet.", StringComparison.Ordinal));
        Say(test, "exclude", "everyone", "add", "0xacb994b8");
        Check.Equal("Alle Spieler: eingeschaltet für enemy_corpses, world_chests; Radius enemy_corpses=6.5 m; ausgenommene Gegenstände: 1", Say(test, "list")[1]);

        // Off for one: an entry of his own. The others go on.
        Say(test, "disable", Key);
        Check.That(!permissions.Players().Single().IsActive && permissions.ForEveryone().IsActive);
        // One change for one: he keeps everything else that counted for him.
        Say(test, "set", other, "--radius", "world_chests=4");
        PlayerPermission own = permissions.Players().Single(p => p.Key == other);
        Check.That(own is { IsActive: true, Exclude.Count: 1 } && own.Radii["enemy_corpses"] == 6.5 && own.Radii["world_chests"] == 4 && string.Join(",", own.Categories) == "enemy_corpses,world_chests");
        Check.That(!permissions.ForEveryone().Radii.ContainsKey("world_chests"));

        List<string> said = Say(test, "everyone", "off");
        Check.That(said.Count == 2 && said[1] == "Für Spieler mit eigenen Einstellungen sammelt der Server weiter.", string.Join("|", said));
        Check.That(!permissions.ForEveryone().IsActive && permissions.Players().Single(p => p.Key == other).IsActive && permissions.CollectsForSomebody());
        Check.That(Say(test, "reset", other).Single().StartsWith("Für den Spieler gilt wieder die Einstellung für alle: aus.", StringComparison.Ordinal));
        Check.That(!permissions.CollectsForSomebody() && permissions.Players().Single().Key == Key);
        Check.Equal(2, Output.Esl(test, "players", "reset", other).Code, "nothing of his own is left");
        Check.Equal(2, Output.Esl(test, "players", "everyone", "maybe").Code);
        Check.Equal(2, Output.Esl(test, "players", "everyone", "on", "--radius", "world_chests=8.5").Code);
        Check.Equal(2, Output.Esl(test, "players", "set", "everyone", "--label", "x").Code, "no name for all");

        Check.That(Say(test, "everyone", "on").Single().Contains("eingeschaltet"));
        Check.Equal("enemy_corpses,world_chests", string.Join(",", permissions.ForEveryone().Categories), "kept while it was off");
        Check.Equal(0, Output.Esl(test, "players", "validate").Code);
    }

    /// <summary>A name must not be an entry: that would end "everyone" for the player.</summary>
    [Test(6)]
    public static void ANameChangesNothingElse()
    {
        TestInstall test = Server();
        ServerPermissions permissions = new(test.Install, "standard");
        permissions.SetLabel(Key, "Beispiel");
        Check.That(permissions.Players().Count == 0 && permissions.Names()[Key] == "Beispiel");
        permissions.Enable(Key);
        Check.Equal("Beispiel", permissions.Players().Single().Label);
        permissions.SetLabel(Key, "Neu");
        permissions.Remove(Key);
        Check.That(permissions.Players().Count == 0 && permissions.Names()[Key] == "Neu");
        permissions.Enable(Key);
        permissions.SetLabel(Key, "");
        Check.Equal("", permissions.Names()[Key], "the old name does not come back");
    }

    /// <summary>A file of 2.0.0 keeps its meaning: nobody else than the players in it. A refused consent stays one.</summary>
    [Test(6)]
    public static void AFileOfTheOldModKeepsItsMeaning()
    {
        TestInstall test = Server(Before);
        new ServerPermissions(test.Install, "standard").Enable(Key);
        JsonObject root = Documents.Require(test.PathOf(FilePath), "loot_server_settings");
        Check.That(root["everyone"] == null && root.Object("players")!.Object(Key)!.Object("consent")!.Flag("confirmed_by_player"), "the old mod needs it");
        test.Add(Packages.ServerMod());
        ServerPermissions permissions = new(test.Install, "standard");
        Check.That(!permissions.ForEveryone().IsActive && permissions.Players().Single().IsActive);
        Check.Fails(ExitCode.Usage, () => permissions.Disable("0x00000000000000aa"));

        root.Object("players")!.Object(Key)!.Object("consent")!["confirmed_by_player"] = false;
        test.Write(FilePath, Documents.ToBytes(root));
        Check.That(!permissions.Players().Single().IsActive);
        permissions.Enable(Key);
        Check.That(permissions.Players().Single().IsActive);
        permissions.Enable(ServerPermissions.Everyone);
        Check.Equal("ground_pickables,enemy_corpses", string.Join(",", permissions.ForEveryone().Categories));
    }

    /// <summary>Back from 2.1.0 to 2.0.0: an entry without a consent is off for that mod, and everything can still be changed here.</summary>
    [Test(6)]
    public static void AFileOfTheNewModWithTheOldMod()
    {
        TestInstall test = Server();
        const string other = "0x00000000000000aa";
        new ServerPermissions(test.Install, "standard").Enable(Key);
        Installer.Install(test.Install, Packages.Zip(Packages.ServerMod(Before)), allowOlder: true);
        ServerPermissions permissions = new(test.Install, "standard");
        Check.That(!permissions.Players().Single().IsActive && !permissions.ForEveryone().IsActive && !permissions.CollectsForSomebody());
        Say(test, "list");
        Say(test, "enable", other);
        Check.Equal(other, permissions.Players().Single(p => p.IsActive).Key);
        Say(test, "enable", Key);
        Check.That(permissions.Players().All(p => p.IsActive));
        Check.That(Documents.Require(test.PathOf(FilePath), "loot_server_settings").Object("players")!.Count == 2, "each one has the consent that the old mod needs");
    }

    private static List<string> Say(TestInstall test, params string[] args)
    {
        (int code, JsonObject json) = Output.Esl(test, args.Prepend("players").ToArray());
        Check.Equal(0, code, json.Text("error"));
        return json.Texts("messages");
    }

    [Test(6)]
    public static void EditableWithTheCli()
    {
        TestInstall test = Server();
        Check.Equal(0, Output.Esl(test, "players", "enable", Key, "--categories", "ground_pickables,enemy_corpses").Code);
        JsonObject root = Documents.Require(test.PathOf(FilePath), "loot_server_settings_2");
        JsonObject player = root.Object("players")!.Object(Key)!;
        Check.That(root.Flag("enabled") && player.Flag("enabled") && player["consent"] == null);
        Check.Equal("ground_pickables,enemy_corpses", string.Join(",", player.Texts("categories")));

        Check.Equal(0, Output.Esl(test, "players", "set", Key, "--radius", "enemy_corpses=6.5", "--label", "Beispiel").Code);
        Check.Equal(2, Output.Esl(test, "players", "set", Key, "--radius", "world_chests=8.5").Code, "chests: at most 8 m");
        Check.Equal(2, Output.Esl(test, "players", "set", Key, "--categories", "everything").Code);
        Check.Equal(0, Output.Esl(test, "players", "exclude", Key, "add", "0xacb994b8").Code);
        Check.Equal(0, Output.Esl(test, "players", "limits", "--observe-only", "on", "--max-radius", "6").Code);
        Check.Equal(2, Output.Esl(test, "players", "limits", "--max-radius", "99").Code);
        root = Documents.Require(test.PathOf(FilePath), "loot_server_settings_2");
        Check.That(root.Flag("observe_only"));
        Check.Equal("0xACB994B8", root.Object("players")!.Object(Key)!.Texts("exclude").Single());

        Check.Equal(0, Output.Esl(test, "players", "disable", Key).Code);
        Check.That(!new ServerPermissions(test.Install, "standard").Players().Single().IsActive);
        Say(test, "everyone", "off");
        Check.Equal(2, Output.Esl(test, "players", "disable", "0x0000000000000001").Code, "nobody collects for him anyway");
        Check.Equal(2, Output.Esl(test, "players", "enable", "0x123").Code);
        Check.Equal(0, Output.Esl(test, "players", "validate").Code);
        Check.Equal(2, Output.Esl(new TestInstall().WithLoader(), "players", "list").Code, "only on the server");
    }

    [Test(6)]
    public static void SingleSettingsWorkBeforeTheFileExists()
    {
        foreach (string key in new[] { "enabled", "observe_only" })
        {
            TestInstall test = Server(Before);
            Check.Equal(0, Output.Esl(test, "mod", "settings", "loot_mod_server").Code);
            Check.That(!File.Exists(test.PathOf(FilePath)), "reading creates nothing");
            (int code, JsonObject json) = Output.Esl(test, "mod", "set", "loot_mod_server", key, "an");
            Check.Equal(0, code, json.Text("error"));
            JsonObject root = Documents.Require(test.PathOf(FilePath), "loot_server_settings");
            Check.That(root.Flag(key) && !root.Flag(key == "enabled" ? "observe_only" : "enabled"), test.Read(FilePath));
            Check.Equal(0, root.Object("players")!.Count, "nobody is switched on");
            Check.Equal(1L, root.Number("revision"));
            Check.Equal(0, Output.Esl(test, "players", "validate").Code);

            // From now on only the one value changes.
            ServerPermissions permissions = new(test.Install, "standard");
            permissions.Enable(Key);
            Check.Equal(0, Output.Esl(test, "mod", "set", "loot_mod_server", key, "aus").Code);
            root = Documents.Require(test.PathOf(FilePath), "loot_server_settings");
            Check.That(!root.Flag(key) && root.Number("revision") == 3 && permissions.Players().Single().IsActive, test.Read(FilePath));
        }
    }

    /// <summary>The first release is meant to work, also if another setting has created the file before.</summary>
    [Test(6)]
    public static void FirstReleaseSwitchesTheServerPartOn()
    {
        TestInstall test = Server(Before);
        Check.Equal(0, Output.Esl(test, "players", "limits", "--max-radius", "6").Code);
        (int code, JsonObject json) = Output.Esl(test, "players", "enable", Key, "--confirmed-by-player");
        ServerPermissions permissions = new(test.Install, "standard");
        Check.That(code == 0 && permissions.Limits() is { Enabled: true, MaxRadius: 6.0 }, test.Read(FilePath));
        Check.That(json.Texts("messages").Single().Contains("Läuft der Server mit diesem Profil und dieser Mod, gilt das innerhalb von 2 Sekunden"), json.Texts("messages").Single());

        // Later the switch belongs to the administrator, and the answer says what is in the way.
        permissions.SetLimits(false, null, null, null);
        (_, json) = Output.Esl(test, "players", "enable", "0x00000000000000aa", "--confirmed-by-player");
        Check.That(!permissions.Limits().Enabled && json.Texts("messages").Single().Contains("Server-Teil ist aus"), json.Texts("messages").Single());
        permissions.SetLimits(true, true, null, null);
        (_, json) = Output.Esl(test, "players", "enable", "0x00000000000000ab", "--confirmed-by-player");
        Check.That(json.Texts("messages").Single().Contains("„Nur prüfen, nichts einsammeln“ ist an"), json.Texts("messages").Single());
    }

    /// <summary>One switch, one name in every command, also with a package that calls it differently. The command that is named works.</summary>
    [Test(6)]
    public static void TheCheckOnlySwitchHasOneNameAndAWayOut()
    {
        TestInstall test = Server();
        string note = $"„Nur prüfen, nichts einsammeln“ ist an. „esl players limits --observe-only off --install \"{test.Folder}\"“ schaltet es aus.";
        test.Add(Packages.WithSettings(Packages.ServerMod(), Packages.Text("""
            {"schema": 1, "fields": [{"file": "loot_server_settings.json", "key": "observe_only", "type": "bool", "label": {"de": "Nur beobachten"}, "default": false, "live": true}]}
            """)));
        Check.That(!string.Join("|", Said("mod", "settings", "loot_mod_server")).Contains(note));
        Check.Equal(note, Said("players", "limits", "--observe-only", "on")[1]);
        Check.Equal("Der Spieler ist eingeschaltet. Gesammelt wird noch nicht: " + note, Said("players", "enable", Key, "--confirmed-by-player").Single());
        Check.Equal("observe_only = true  (Nur prüfen, nichts einsammeln)|" + note, string.Join("|", Said("mod", "settings", "loot_mod_server")));
        Check.Equal(1, Said("players", "limits", "--observe-only", "off", "--side", "server").Count);
        Check.That(!Said("players", "enable", Key, "--confirmed-by-player").Single().Contains("noch nicht"));

        // Another profile than the active one belongs into the command.
        Profiles.Create(test.Install, "Zwei", new[] { "loot_mod_server" }, "standard");
        Check.That(Said("players", "limits", "--observe-only", "on", "--profile", "zwei")[1].Contains($"--install \"{test.Folder}\" --profile zwei“"));

        // The command that is named does it, exactly as it is printed: for a folder and for the server that Steam knows.
        TestInstall inSteam = Server();
        foreach (TestInstall server in new[] { test, inSteam })
            new ServerPermissions(server.Install, "standard").SetLimits(null, true, null, null);
        string steam = Path.GetFullPath(Path.Combine(inSteam.Folder, "..", "..", ".."));
        Check.That(Follow(test.DataRoot, "--install", test.Folder) == (false, true), "not the one in Steam");
        Check.That(Follow(inSteam.DataRoot, "--side", "server") == (false, false));

        (bool ByFolder, bool InSteam) Follow(string dataRoot, params string[] target)
        {
            string printed = Output.Run(dataRoot, new[] { "players", "limits", "--profile", "standard", "--steam-path", steam }.Concat(target).ToArray()).Out;
            string command = System.Text.RegularExpressions.Regex.Match(printed, "„esl ([^“]+)“").Groups[1].Value;
            string[] words = System.Text.RegularExpressions.Regex.Matches(command, "\"([^\"]*)\"|\\S+").Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Value).ToArray();
            // Only so that the test does not look into the real Steam.
            (int code, _, string error) = Output.Run(dataRoot, words.Append("--steam-path").Append(steam).ToArray());
            Check.That(code == 0, $"{command}: {error}");
            return (new ServerPermissions(test.Install, "standard").Limits().ObserveOnly, new ServerPermissions(inSteam.Install, "standard").Limits().ObserveOnly);
        }

        List<string> Said(params string[] args)
        {
            (int code, JsonObject json) = Output.Esl(test, args);
            Check.Equal(0, code, json.Text("error"));
            return json.Texts("messages");
        }
    }

    /// <summary>What is saved, but has no effect or less, is said at once and in the list.</summary>
    [Test(6)]
    public static void SaysWhatTheServerDoesNotApply()
    {
        TestInstall test = Server(Before);
        const string ignored = "mined_drops wertet der Server in dieser Version nicht aus.";
        Check.That(Say("enable", Key, "--confirmed-by-player", "--categories", "mined_drops").Contains(ignored));
        Check.Equal("Gespeichert.", string.Join("|", Say("set", Key, "--radius", "enemy_corpses=8")));
        Check.Equal("Gespeichert.|" + ignored + "|Es gilt die Grenze des Servers: 8.0 m.",
            string.Join("|", Say("set", Key, "--categories", "mined_drops,enemy_corpses", "--radius", "enemy_corpses=10.5", "--label", "Beispiel")));
        Say("exclude", Key, "add", "0xacb994b8");
        Check.Equal($"{Key} Beispiel: eingeschaltet für mined_drops (ohne Wirkung), enemy_corpses; Radius enemy_corpses=10.5 m; ausgenommene Gegenstände: 1", Say("list")[1]);
        Check.That(Say("limits", "--categories", "mined_drops").Single().Contains("mined_drops (ohne Wirkung)"));
        // A new player gets what the server allows, one that is released again keeps his categories.
        Check.That(Say("enable", "0x00000000000000AA", "--confirmed-by-player").Contains(ignored));
        Say("limits", "--categories", "enemy_corpses");
        Check.That(Say("enable", "0x00000000000000aa", "--confirmed-by-player").Contains(ignored));
        Check.That(!Say("enable", "0x00000000000000ab", "--confirmed-by-player").Contains(ignored));

        List<string> Say(params string[] args) => Output.Esl(test, args.Prepend("players").ToArray()).Json.Texts("messages");
    }

    private static void WritePlayers(TestInstall test, params (string Key, string Label)[] players)
    {
        JsonObject root = Documents.ParseObject(System.Text.Encoding.UTF8.GetBytes("""
            {"schema": 1, "revision": 1, "enabled": true, "observe_only": false, "everyone": {"enabled": true, "categories": ["enemy_corpses"]},
             "limits": {"categories": ["ground_pickables", "enemy_corpses"], "max_radius_m": 8.0, "events_per_player_pass": 2, "events_per_tick": 4}, "players": {}}
            """));
        foreach ((string key, string label) in players)
            root.Object("players")![key] = new JsonObject { ["enabled"] = true, ["categories"] = new JsonArray("ground_pickables"), ["label"] = label };
        test.Write(FilePath, Documents.ToBytes(root));
    }

    private static string KeysIn(TestInstall test) => string.Join(",", Documents.Require(test.PathOf(FilePath), "loot_server_settings_2").Object("players")!.Select(p => p.Key));

    /// <summary>The mod reads a key in any spelling since 2.1.0. A change goes into the entry that is there, under its name.</summary>
    [Test(6)]
    public static void AKeyInCapitalLettersIsTheSamePlayer()
    {
        foreach ((string inFile, string typed) in new[] { ("0x0123456789ABCDEF", Key), ("0X0123456789abcdef", "0X0123456789abcdef"), ("0x0123456789aBcDeF", "0x0123456789ABCDEF") })
        {
            TestInstall test = Server();
            ServerPermissions permissions = new(test.Install, "standard");
            WritePlayers(test, (inFile, "Beispiel"));
            Check.Equal("Die Datei ist gültig.", Say(test, "validate").Single());
            Check.Equal($"{Key} Beispiel: eingeschaltet für ground_pickables", Say(test, "list")[2]);
            Say(test, "disable", typed);
            Check.That(!permissions.Players().Single().IsActive && KeysIn(test) == inFile, test.Read(FilePath));
            Say(test, "enable", typed, "--categories", "enemy_corpses");
            Say(test, "set", typed, "--radius", "enemy_corpses=5", "--label", "Neu");
            Say(test, "exclude", typed, "add", "0xacb994b8");
            Say(test, "everyone", "off");
            Say(test, "limits", "--max-radius", "7");
            Check.That(permissions.Players().Single() is { Key: Key, IsActive: true, Label: "Neu", Exclude.Count: 1 } own && own.Radii["enemy_corpses"] == 5 && own.Categories.Single() == "enemy_corpses");
            Check.That(KeysIn(test) == inFile && permissions.Names()[Key] == "Neu", test.Read(FilePath));
            Say(test, "reset", typed);
            Check.That(KeysIn(test) == "" && permissions.Names()[Key] == "Neu", test.Read(FilePath));
        }
        // What is no key stays a mistake.
        TestInstall wrong = Server();
        foreach (string key in new[] { "0x0123456789abcdeg", "0X0000000000000000", "0x0123456789ABCDE" })
        {
            WritePlayers(wrong, (key, ""));
            (int code, JsonObject json) = Output.Esl(wrong, "players", "list");
            Check.That(code == 1 && json.Text("error").Contains($"Der Eintrag „{key}“ hat keinen zulässigen Namen.") && json.Text("error").EndsWith(ServerPermissions.EntryHelp, StringComparison.Ordinal), json.Text("error"));
        }
    }

    /// <summary>The server takes none of two entries, and "everyone" does not count for him either.</summary>
    [Test(6)]
    public static void APlayerThatIsListedTwiceIsOffAndCanBeReset()
    {
        TestInstall test = Server();
        const string other = "0x00000000000000AA";
        ServerPermissions permissions = new(test.Install, "standard");
        WritePlayers(test, (Key, ""), (other, ""), ("0x0123456789ABCDEF", "Beispiel"), ("0X0123456789abcdef", ""));
        Check.That(permissions.Players().Count == 2 && permissions.Players().Single(p => p.IsListedTwice) is { Key: Key, IsActive: false });
        string line = Say(test, "list").Single(m => m.StartsWith(Key, StringComparison.Ordinal));
        Check.That(line.Contains("aus. Er steht mehrfach in der Datei, nur verschieden geschrieben.") && line.Contains($"„esl players reset {Key}“"), line);
        (int code, JsonObject json) = Output.Esl(test, "players", "validate");
        Check.That(code == 2 && json.Texts("messages").Single().StartsWith($"Der Spieler „{Key}“ steht mehrfach in der Datei", StringComparison.Ordinal), string.Join("|", json.Texts("messages")));

        // Nobody knows which one is meant, so nothing is guessed.
        string before = test.Read(FilePath);
        foreach (string[] args in new[] { new[] { "enable", Key }, new[] { "disable", Key }, new[] { "set", Key, "--label", "x" }, new[] { "exclude", Key, "add", "0xacb994b8" } })
        {
            (code, json) = Output.Esl(test, args.Prepend("players").ToArray());
            Check.That(code == 2 && json.Text("error").Contains("esl players reset"), json.Text("error"));
        }
        Check.Equal(before, test.Read(FilePath));

        // The others can be changed all the same.
        Say(test, "disable", other);
        Check.That(permissions.Players().Single(p => p.IsListedTwice).Key == Key && !permissions.Players().Single(p => !p.IsListedTwice).IsActive);

        Say(test, "reset", Key);
        Check.That(KeysIn(test) == other && permissions.Names()[Key] == "Beispiel", test.Read(FilePath));
        Check.Equal(0, Output.Esl(test, "players", "validate").Code);
        Say(test, "enable", Key);
        Check.That(KeysIn(test) == other + "," + Key && permissions.Players().Single(p => p.Key == Key).IsActive);
    }

    /// <summary>The mod before 2.1.0 reads small letters only and leaves out every other entry.</summary>
    [Test(6)]
    public static void TheOldModRefusesAKeyInCapitalLetters()
    {
        foreach (string key in new[] { "0x0123456789ABCDEF", "0X0123456789abcdef" })
        {
            TestInstall test = Server(Before);
            WritePlayers(test, (key, ""));
            string before = test.Read(FilePath), problem = $"„players“: Der Eintrag „{key}“ hat keinen zulässigen Namen.";
            Check.Equal($"„loot_server_settings.json“ ist ungültig. {problem} {ServerPermissions.EntryHelp}", Fails(1, "list"));
            Check.Equal("Die Datei ist ungültig.", Fails(2, "validate"));
            Check.Equal($"Nicht gespeichert, die Angaben sind ungültig. {problem}", Fails(2, "enable", Key));
            Check.Equal($"Nicht gespeichert, die Angaben sind ungültig. {problem}", Fails(2, "limits", "--max-radius", "6"));
            Check.Equal("Dieser Spieler ist noch nicht eingeschaltet.", Fails(2, "disable", Key));
            Check.Equal("Dieser Spieler hat keine eigenen Einstellungen.", Fails(2, "reset", Key));
            Check.Equal(before, test.Read(FilePath));

            string Fails(int expected, params string[] args)
            {
                (int code, JsonObject json) = Output.Esl(test, args.Prepend("players").ToArray());
                Check.Equal(expected, code, json.Text("error"));
                return json.Text("error");
            }
        }
    }

    /// <summary>The page must not replace the permissions of a damaged file with an empty list.</summary>
    [Test(6)]
    public static void SingleSettingLeavesADamagedFileAlone()
    {
        TestInstall test = Server();
        foreach (string text in new[] { "{ damaged", new string(' ', Documents.MaxSharedBytes) + "{}" })
        {
            test.Write(FilePath, text);
            Check.Fails(ExitCode.InternalError, () => Core.Settings.Set(test.Install, "standard", "loot_mod_server", "observe_only", "an"));
            Check.Equal(text, test.Read(FilePath));
            foreach (string[] args in new[] { new[] { "list" }, new[] { "disable", Key } })
            {
                (int code, JsonObject json) = Output.Esl(test, args.Prepend("players").ToArray());
                Check.That(code == 1 && json.Text("error").EndsWith(ServerPermissions.DamagedHelp, StringComparison.Ordinal), json.Text("error"));
            }
        }
        // The way out that the message names.
        File.Delete(test.PathOf(FilePath));
        Check.Equal(0, Output.Esl(test, "players", "list").Code);
    }

    /// <summary>The server goes on with the old file only if more than the entry of a player is wrong (contracts 11 rule 2).</summary>
    [Test(6)]
    public static void SaysWhatTheServerDoesWithAWrongFile()
    {
        const string wrong = "0x00000000000000aa";
        TestInstall test = Server();
        ServerPermissions permissions = new(test.Install, "standard");
        permissions.Enable(Key);
        permissions.Enable(wrong);
        string valid = test.Read(FilePath);
        Expect(ServerPermissions.EntryHelp, root => root.Object("players")!.Object(wrong)!["consent"] = new JsonObject { ["confirmed_by_player"] = true, ["at"] = "24.12.2026" });
        Expect(ServerPermissions.EntryHelp, root => root.Object("everyone")!["radius_m"] = new JsonObject { ["enemy_corpses"] = 99 });
        Expect(ServerPermissions.EntryHelp, root => root["everyone"] = true);
        Expect(ServerPermissions.EntryHelp, root => root.Object("players")![wrong] = 1);
        Expect(ServerPermissions.EntryHelp, root => root.Object("players")!["0xAB"] = root.Object("players")!.Object(wrong)!.DeepClone());
        Expect(ServerPermissions.DamagedHelp, root => root["players"] = new JsonArray());
        Expect(ServerPermissions.DamagedHelp, root => root.Remove("players"));
        Expect(ServerPermissions.DamagedHelp, root => root.Object("limits")!["max_radius_m"] = 99);
        Expect(ServerPermissions.DamagedHelp, root =>
        {
            root["enabled"] = "yes";
            root.Object("players")![wrong] = 1;
        });

        // The server uses a file of a newer version, so it is listed and nothing advises to delete it.
        Write(root => root["schema"] = 2);
        Check.That(permissions.Examine() is { Problems.Count: 1, Help: "" });
        Check.Equal(0, Output.Esl(test, "players", "list").Code);

        void Expect(string help, Action<JsonObject> change)
        {
            Write(change);
            (int code, JsonObject json) = Output.Esl(test, "players", "list");
            Check.That(code == 1 && json.Text("error").EndsWith(help, StringComparison.Ordinal), json.Text("error"));
        }

        void Write(Action<JsonObject> change)
        {
            JsonObject root = Documents.ParseObject(System.Text.Encoding.UTF8.GetBytes(valid));
            change(root);
            test.Write(FilePath, Documents.ToBytes(root));
        }
    }

    [Test(6)]
    public static void InvalidFileIsShownAndNotUsed()
    {
        TestInstall test = Server(Before);
        JsonObject bad = Documents.ParseObject(File.ReadAllBytes(Path.Combine(Sources.Contracts, "examples", "invalid", "server-no-consent.json"))).Object("document")!;
        string key = bad.Object("players")!.First().Key;
        bad.Object("players")!.Object(key)!["consent"] = new JsonObject { ["confirmed_by_player"] = true, ["at"] = "24.12.2026" };
        test.Write(FilePath, Documents.ToBytes(bad));
        Check.Equal(2, Output.Esl(test, "players", "validate").Code);
        Check.Fails(ExitCode.InternalError, () => new ServerPermissions(test.Install, "standard").Players());
        // An unrelated change does not save an invalid file, one that repairs it does.
        string before = test.Read(FilePath);
        Check.Fails(ExitCode.Usage, () => new ServerPermissions(test.Install, "standard").SetLimits(null, true, null, null));
        Check.Equal(before, test.Read(FilePath));
        new ServerPermissions(test.Install, "standard").Enable(key);
        Check.Equal(0, Output.Esl(test, "players", "validate").Code);

        // Without a consent the entry is off, and the next mod does not ask for it.
        bad.Object("players")!.Object(key)!.Remove("consent");
        test.Write(FilePath, Documents.ToBytes(bad));
        Check.That(!new ServerPermissions(test.Install, "standard").Players().Single().Confirmed);
        test.Add(Packages.ServerMod());
        Check.Equal(0, Output.Esl(test, "players", "validate").Code);
        Check.That(new ServerPermissions(test.Install, "standard").Players().Single().Confirmed);
    }

    [Test(6)]
    public static void SeenPlayersAreListedWithRights()
    {
        TestInstall test = Server(), old = Server(Before);
        foreach (TestInstall server in new[] { test, old })
            server.Write("esl/data/loot_mod_server/seen_players.json", """
            {"schema": 1, "players": [{"key": "0x00000000000000aa", "slot": 2, "rights": 2, "first": "2026-12-24T12:00:00Z", "last": "2026-12-24T12:00:00Z", "online": true}]}
            """);
        Check.That(Say(test, "list").Any(m => m.EndsWith("online: es gilt die Einstellung für alle", StringComparison.Ordinal)) && Say(test, "list").Any(m => m.Contains("Rechte seiner Gruppe reichen nicht")));
        Check.That(Say(old, "list").Any(m => m.EndsWith("nicht eingeschaltet", StringComparison.Ordinal)));
    }
}
