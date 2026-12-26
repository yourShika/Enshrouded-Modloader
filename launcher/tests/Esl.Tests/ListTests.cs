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

    private static TestInstall Server()
    {
        TestInstall test = new TestInstall(Side.Server, "27410843").WithLoader();
        test.Add(Packages.ServerMod());
        return test;
    }

    [Test(6)]
    public static void EditableWithTheCli()
    {
        TestInstall test = Server();
        (int code, JsonObject json) = Output.Esl(test, "players", "enable", Key);
        Check.That(code == 2 && json.Text("error").Contains("--confirmed-by-player"), "without the confirmation: " + json.Text("error"));
        Check.That(!File.Exists(test.PathOf(FilePath)));
        Check.Equal(0, Output.Esl(test, "players", "enable", Key, "--confirmed-by-player", "--categories", "ground_pickables,enemy_corpses").Code);
        JsonObject root = Documents.Require(test.PathOf(FilePath), "loot_server_settings");
        JsonObject player = root.Object("players")!.Object(Key)!;
        Check.That(root.Flag("enabled") && player.Flag("enabled") && player.Object("consent")!.Flag("confirmed_by_player"));
        Check.Equal("ground_pickables,enemy_corpses", string.Join(",", player.Texts("categories")));

        Check.Equal(0, Output.Esl(test, "players", "set", Key, "--radius", "enemy_corpses=6.5", "--label", "Beispiel").Code);
        Check.Equal(2, Output.Esl(test, "players", "set", Key, "--radius", "world_chests=8.5").Code, "chests: at most 8 m");
        Check.Equal(2, Output.Esl(test, "players", "set", Key, "--categories", "everything").Code);
        Check.Equal(0, Output.Esl(test, "players", "exclude", Key, "add", "0xacb994b8").Code);
        Check.Equal(0, Output.Esl(test, "players", "limits", "--observe-only", "on", "--max-radius", "6").Code);
        Check.Equal(2, Output.Esl(test, "players", "limits", "--max-radius", "99").Code);
        root = Documents.Require(test.PathOf(FilePath), "loot_server_settings");
        Check.That(root.Flag("observe_only"));
        Check.Equal("0xACB994B8", root.Object("players")!.Object(Key)!.Texts("exclude").Single());

        Check.Equal(0, Output.Esl(test, "players", "disable", Key).Code);
        Check.That(!new ServerPermissions(test.Install, "standard").Players().Single().IsActive);
        Check.Equal(2, Output.Esl(test, "players", "disable", "0x0000000000000001").Code, "unknown player");
        Check.Equal(2, Output.Esl(test, "players", "enable", "0x123", "--confirmed-by-player").Code);
        Check.Equal(0, Output.Esl(test, "players", "validate").Code);
        Check.Equal(2, Output.Esl(new TestInstall().WithLoader(), "players", "list").Code, "only on the server");
    }

    [Test(6)]
    public static void SingleSettingsWorkBeforeTheFileExists()
    {
        foreach (string key in new[] { "enabled", "observe_only" })
        {
            TestInstall test = Server();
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
            permissions.Enable(Key, true, null);
            Check.Equal(0, Output.Esl(test, "mod", "set", "loot_mod_server", key, "aus").Code);
            root = Documents.Require(test.PathOf(FilePath), "loot_server_settings");
            Check.That(!root.Flag(key) && root.Number("revision") == 3 && permissions.Players().Single().IsActive, test.Read(FilePath));
        }
    }

    /// <summary>The first release is meant to work, also if another setting has created the file before.</summary>
    [Test(6)]
    public static void FirstReleaseSwitchesTheServerPartOn()
    {
        TestInstall test = Server();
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
        TestInstall test = Server();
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
        permissions.Enable(Key, true, null);
        permissions.Enable(wrong, true, null);
        string valid = test.Read(FilePath);
        Expect(ServerPermissions.PlayerHelp, root => root.Object("players")!.Object(wrong)!.Object("consent")!["at"] = "24.12.2026");
        Expect(ServerPermissions.PlayerHelp, root => root.Object("players")![wrong] = 1);
        Expect(ServerPermissions.PlayerHelp, root => root.Object("players")!["0xAB"] = root.Object("players")!.Object(wrong)!.DeepClone());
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
        TestInstall test = Server();
        JsonObject bad = Documents.ParseObject(File.ReadAllBytes(Path.Combine(Sources.Contracts, "examples", "invalid", "server-no-consent.json"))).Object("document")!;
        test.Write(FilePath, Documents.ToBytes(bad));
        Check.Equal(2, Output.Esl(test, "players", "validate").Code);
        Check.Fails(ExitCode.InternalError, () => new ServerPermissions(test.Install, "standard").Players());
        // An unrelated change does not save an invalid file, one that repairs it does.
        string before = test.Read(FilePath);
        Check.Fails(ExitCode.Usage, () => new ServerPermissions(test.Install, "standard").SetLimits(null, true, null, null));
        Check.Equal(before, test.Read(FilePath));
        string key = bad.Object("players")!.First().Key;
        new ServerPermissions(test.Install, "standard").Enable(key, true, null);
        Check.Equal(0, Output.Esl(test, "players", "validate").Code);
    }

    [Test(6)]
    public static void SeenPlayersAreListedWithRights()
    {
        TestInstall test = Server();
        test.Write("esl/data/loot_mod_server/seen_players.json", """
            {"schema": 1, "players": [{"key": "0x00000000000000aa", "slot": 2, "rights": 2, "first": "2026-12-24T12:00:00Z", "last": "2026-12-24T12:00:00Z", "online": true}]}
            """);
        (int code, JsonObject json) = Output.Esl(test, "players", "list");
        Check.Equal(0, code);
        Check.That(json.Texts("messages").Any(m => m.Contains("nicht eingeschaltet")) && json.Texts("messages").Any(m => m.Contains("Rechte seiner Gruppe reichen nicht")));
    }
}
