using System.Text.Json.Nodes;
using Esl.Core;

namespace Esl.Tests;

public static class ProfileTests
{
    private const string Settings = """{"enemy_corpses": true, "future": [1.50]}""";

    private static TestInstall WithLoot()
    {
        TestInstall test = new TestInstall().WithLoader();
        test.Write("mods/loot_mod/loot_settings.json", Settings);
        test.Add(Packages.FromExample("esl.mod.json"));
        test.Add(Packages.FromExample("esl.mod.minimap.json"));
        return test;
    }

    [Test(4)]
    public static void CreateCopyRenameReset()
    {
        TestInstall test = WithLoot();
        Check.Equal("beide", Profiles.Active(test.Install)!.Id);
        Core.Settings.Set(test.Install, "beide", "loot_mod", "enemy_corpses", "aus");

        Profile copy = Profiles.Copy(test.Install, "beide", "Höhle & Co");
        Check.Equal("hoehle-co", copy.Id);
        Check.That(copy.IsEnabled("loot_mod") && copy.IsEnabled("minimap_mod"));
        Check.That(!ValueOf(copy.Id), "settings are copied");
        Check.Equal("hoehle-co-2", Profiles.Copy(test.Install, "beide", "Höhle & Co").Id);

        Core.Settings.Set(test.Install, copy.Id, "loot_mod", "enemy_corpses", "an");
        Check.That(ValueOf(copy.Id) && !ValueOf("beide"), "own settings");
        Check.That(test.Read($"esl/config/{copy.Id}/loot_mod/loot_settings.json").Contains("1.50"), "unknown keys stay");

        Profiles.Rename(test.Install, copy.Id, "Neuer Name");
        Check.Equal("Neuer Name", Profiles.Require(test.Install, copy.Id).Name);

        Profiles.SetEnabled(test.Install, "beide", "minimap_mod", false);
        string backup = Profiles.Reset(test.Install, "beide");
        Check.That(ValueOf("beide") && Profiles.Require(test.Install, "beide").IsEnabled("minimap_mod"));
        Check.That(File.Exists(Path.Combine(test.Install.BackupDirectory, backup, "profil", "beide", "config", "loot_mod", "loot_settings.json")));

        Profile empty = Profiles.Create(test.Install, "Leer", null);
        Check.Equal(0, empty.EnabledMods.Count);
        Check.Equal("loot_mod", string.Join(",", Profiles.Create(test.Install, "Mit Vorlage", "nur-loot").EnabledMods));
        Check.Fails(ExitCode.Usage, () => Profiles.Create(test.Install, "x", "dedicated-server"));
        Check.Fails(ExitCode.Usage, () => Profiles.Create(test.Install, " ", null));
        Check.Fails(ExitCode.Usage, () => Profiles.Require(test.Install, "../state/mode"));

        bool ValueOf(string profile) => Core.Settings.Read(test.Install, profile, "loot_mod").Single(f => f.Key == "enemy_corpses").Value!.GetValue<bool>();
    }

    [Test(4)]
    public static void ClientChangesLeaveServerFilesAlone()
    {
        // Both are found by the same Steam library, but the folders and backups are separate.
        TestInstall client = WithLoot();
        TestInstall server = new TestInstall(Side.Server).WithLoader();
        server.Add(Packages.FromExample("esl.mod.server.json"));
        new ServerPermissions(server.Install, "dedicated-server").Enable("0x0123456789abcdef", true, null);
        string before = TestFolder.Snapshot(server.Folder) + TestFolder.Snapshot(server.DataRoot);
        Check.Equal("dedicated-server", string.Join(",", Profiles.List(server.Install).Select(p => p.Id)));

        Profile copy = Profiles.Copy(client.Install, "beide", "dedicated-server");
        Core.Settings.Set(client.Install, copy.Id, "loot_mod", "corpse_radius_m", "3,5");
        Profiles.SetEnabled(client.Install, copy.Id, "loot_mod", false);
        Profiles.Reset(client.Install, copy.Id);
        ModeSwitch.UseProfile(client.Install, copy.Id, "cli");
        ModeSwitch.SwitchOff(client.Install, "cli");
        new Exclusions(client.Install, copy.Id).Add(new[] { new Exclusion("0xACB994B8", "x") });
        Check.Equal(before, TestFolder.Snapshot(server.Folder) + TestFolder.Snapshot(server.DataRoot));

        // A client profile that was copied into the server folder is not used there.
        server.Write("esl/profiles/beide.json", client.Read("esl/profiles/beide.json"));
        Check.Equal(1, Profiles.List(server.Install).Count);
        Check.Fails(ExitCode.Usage, () => ModeSwitch.UseProfile(server.Install, "beide", "cli"));
    }

    [Test(4)]
    public static void ConflictingModIsNotSwitchedOn()
    {
        TestInstall test = WithLoot();
        test.Add(Packages.Mod("other_loot", "1.0.0", m => m["groups"] = new JsonArray("autoloot")));
        EslException e = Check.Fails(ExitCode.DependencyOrConflict, () => Profiles.SetEnabled(test.Install, "beide", "other_loot", true));
        Check.That(e.Message.Contains("Enshrouded Loot Magnet"), e.Message);
        Check.That(!Profiles.Require(test.Install, "beide").IsEnabled("other_loot"));
        test.Add(Packages.Mod("needs", "1.0.0", m => m["requires"] = new JsonArray(new JsonObject { ["id"] = "gone" })));
        Check.Fails(ExitCode.DependencyOrConflict, () => Profiles.SetEnabled(test.Install, "beide", "needs", true));
        Profiles.SetEnabled(test.Install, "nur-minimap", "other_loot", true);
    }

    [Test(4)]
    public static void SettingsAreCheckedBeforeSaving()
    {
        TestInstall test = WithLoot();
        void Bad(string key, string value) => Check.Fails(ExitCode.Usage, () => Core.Settings.Set(test.Install, "beide", "loot_mod", key, value));
        Bad("corpse_radius_m", "1.9");
        Bad("corpse_radius_m", "12,1");
        Bad("corpse_radius_m", "NaN");
        Bad("corpse_radius_m", "1e1");
        Bad("enemy_corpses", "vielleicht");
        Bad("menu_key", "F12");
        Bad("menu_key", "F1");
        Bad("menu_key", "Num0");
        Bad("unknown", "1");
        Check.Equal("7.5", Core.Settings.Set(test.Install, "beide", "loot_mod", "corpse_radius_m", "7,5").ValueText);
        Check.Equal("F10", Core.Settings.Set(test.Install, "beide", "loot_mod", "menu_key", "f10").ValueText);
        Check.Equal("F10", Documents.Require(test.PathOf("esl/config/beide/loot_mod/loot_menu.json"), "loot_menu").Text("menu_key"));
    }

    private static TestInstall WithMenuSettings()
    {
        TestInstall test = new TestInstall().WithLoader();
        test.Add(Packages.WithSettings(Packages.FromExample("esl.mod.json"), Packages.Text("""
            {"schema": 1, "fields": [
              {"file": "loot_menu.json", "key": "menu_key", "type": "key", "label": {"de": "Taste"}, "default": "F9", "live": true},
              {"file": "loot_menu.json", "key": "position", "type": "enum", "label": {"de": "Platz"}, "default": "left-center", "values": ["left-center", "center"], "live": true}]}
            """)));
        return test;
    }

    /// <summary>Every field of a settings page can be the first one that is set. The file is whole then.</summary>
    [Test(4)]
    public static void FirstSettingCreatesAWholeFile()
    {
        TestInstall test = WithMenuSettings();
        foreach ((string key, string value) in new[] { ("position", "center"), ("menu_key", "F8") })
        {
            string path = test.PathOf("esl/config/beide/loot_mod/loot_menu.json");
            Core.Settings.Set(test.Install, "beide", "loot_mod", key, value);
            JsonObject menu = Documents.Require(path, "loot_menu");
            Check.Equal(key == "menu_key" ? "F8 left-center" : "F9 center", $"{menu.Text("menu_key")} {menu.Text("position")}");
            File.Delete(path);
        }
    }

    /// <summary>The mod does the same when it creates the file (LegacyKey in its menu_config.cpp).</summary>
    [Test(4)]
    public static void NewMenuFileKeepsTheKeyOfTheOldMinimap()
    {
        TestInstall test = WithMenuSettings();
        string path = test.PathOf("esl/config/beide/loot_mod/loot_menu.json");
        List<string> wrong = new();
        foreach ((string old, string expected) in new[]
        {
            ("""{"loot_menu_key": "f6", "toggle_key": "F9"}""", "F6"), ("""{"loot_menu_key": "Page Up"}""", "PageUp"), ("""{"loot_menu_key": "ins"}""", "Insert"),
            ("""{"toggle_key": "F9"}""", "F8"), ("""{"loot_menu_key": "F9", "toggle_key": "F9"}""", "F8"),
            ("""{"loot_menu_key": "F12", "toggle_key": "F7"}""", "F9"), ("""{"loot_menu_key": 6}""", "F9"), ("{}", "F9"),
        })
        {
            test.Write("shroudtopia.json", $$"""{"active": false, "mods": {"minimap_mod": {{old}} } }""");
            string shown = Core.Settings.Read(test.Install, "beide", "loot_mod").Single(f => f.Key == "menu_key").ValueText;
            // Another value is the first one that is set.
            Core.Settings.Set(test.Install, "beide", "loot_mod", "position", "center");
            string stored = Documents.Require(path, "loot_menu").Text("menu_key");
            if (shown != expected || stored != expected)
                wrong.Add($"{old}: shown {shown}, stored {stored}");
            File.Delete(path);
        }
        Check.Equal("", string.Join("\n", wrong));
        // A file that exists has the last word, also without a key.
        test.Write("shroudtopia.json", """{"mods": {"minimap_mod": {"loot_menu_key": "F6"}}}""");
        test.Write("esl/config/beide/loot_mod/loot_menu.json", """{"schema": 1, "menu_key": "F10"}""");
        Check.Equal("F10", Core.Settings.Read(test.Install, "beide", "loot_mod").Single(f => f.Key == "menu_key").ValueText);
    }

    /// <summary>The mod reads it like this (ParseJson in its loot_settings.cpp) and does not write the file when it loads it.</summary>
    [Test(4)]
    public static void OldCorpseDelayIsShownAsTheExtraDelay()
    {
        TestInstall test = new TestInstall().WithLoader();
        test.Add(Packages.WithSettings(Packages.FromExample("esl.mod.json"), Packages.Text("""
            {"schema": 1, "fields": [
              {"file": "loot_settings.json", "key": "extra_corpse_delay_s", "type": "float", "label": {"de": "Wartezeit"}, "default": 0.0, "min": 0.0, "max": 5.0, "live": true}]}
            """)));
        const string file = "esl/config/beide/loot_mod/loot_settings.json";
        List<string> wrong = new();
        foreach ((string old, string expected) in new[]
        {
            ("""{"corpse_delay_s": 3.0}""", "3.0"), ("""{"corpse_delay_s": 1.0}""", "0.0"), ("""{"corpse_delay_s": 1.5, "extra_corpse_delay_s": 0.0}""", "0.0"),
            ("""{"corpse_delay_s": 9}""", "5.0"), ("""{"corpse_delay_s": 2, "extra_corpse_delay_s": "x"}""", "2"), ("""{"corpse_delay_s": "3"}""", "0.0"), ("{}", "0.0"),
        })
        {
            test.Write(file, old);
            string shown = Delay().ValueText;
            if (shown != expected)
                wrong.Add($"{old}: {shown}");
        }
        Check.Equal("", string.Join("\n", wrong));

        test.Write(file, """{"corpse_delay_s": 3.0}""");
        Core.Settings.Set(test.Install, "beide", "loot_mod", "extra_corpse_delay_s", "0");
        Check.Equal("0.0", Delay().ValueText);
        Check.That(test.Read(file).Contains("\"corpse_delay_s\": 3.0"), "the old key stays");

        SettingField Delay() => Core.Settings.Read(test.Install, "beide", "loot_mod").Single();
    }

    /// <summary>One mod quietly takes another key then, so it is refused. Two mods both react, so that is only said.</summary>
    [Test(4)]
    public static void OneKeyForTwoThings()
    {
        TestInstall test = WithLoot();
        test.Add(Packages.WithSettings(Packages.FromExample("esl.mod.minimap.json"), Packages.Text("""
            {"schema": 1, "fields": [
              {"file": "settings.json", "key": "toggle_key", "type": "key", "label": {"de": "Ein und aus"}, "default": "F10", "live": true},
              {"file": "settings.json", "key": "cave_view_key", "type": "key", "label": {"de": "Höhlenansicht"}, "default": "F7", "live": true}]}
            """)));
        const string file = "esl/config/beide/minimap_mod/settings.json";
        EslException e = Check.Fails(ExitCode.Usage, () => Core.Settings.Set(test.Install, "beide", "minimap_mod", "toggle_key", "f7"));
        Check.That(e.Message.Contains("F7 ist schon die Taste für „Höhlenansicht“"), e.Message);
        Check.That(!File.Exists(test.PathOf(file)));
        test.Write(file, """{"toggle_key": "page up"}""");
        Check.Fails(ExitCode.Usage, () => Core.Settings.Set(test.Install, "beide", "minimap_mod", "cave_view_key", "PageUp"));
        Core.Settings.Set(test.Install, "beide", "minimap_mod", "cave_view_key", "F7");

        (int code, JsonObject json) = Output.Esl(test, "mod", "set", "minimap_mod", "toggle_key", "F9");
        Check.Equal(0, code);
        Check.That(json.Texts("messages").Any(m => m.Contains("F9 ist auch die Taste für „Taste für das Menü“ (Enshrouded Loot Magnet)")), json.ToJsonString());
        Check.Equal(1, Output.Esl(test, "mod", "set", "minimap_mod", "toggle_key", "F10").Json.Texts("messages").Count);
        Profiles.SetEnabled(test.Install, "beide", "loot_mod", false);
        Check.Equal(1, Output.Esl(test, "mod", "set", "minimap_mod", "toggle_key", "F9").Json.Texts("messages").Count, "a mod that is off does not count");
    }

    [Test(4)]
    public static void StartWritesModeAndNamesWhatIsStillActive()
    {
        TestInstall test = WithLoot();
        List<string> opened = new();
        GameStart start = new(test.Install, "launcher") { OpenUri = opened.Add };
        start.WithProfile("nur-loot");
        Check.Equal("steam://rungameid/1203620", string.Join(",", opened));
        Check.That(ModeSwitch.Read(test.Install) is { On: true, Profile: "nur-loot" });
        Check.That(start.WithoutMods().StartsWith("Vanilla", StringComparison.Ordinal));
        Check.Equal(ProxyState.Off, Proxy.StateOf(test.Install));

        test.Write("winmm.dll", "MZ shroudtopia.dll");
        test.Write("shroudtopia.dll", "MZ");
        string text = start.WithoutMods();
        Check.That(!text.Contains("Vanilla") && text.Contains("Eigene Mods aus. Fremde Loader sind noch aktiv") && text.Contains("Shroudtopia"), text);
        TestInstall plain = new();
        plain.Write("powrprof.dll", "MZ unknown");
        text = new GameStart(plain.Install, "launcher") { OpenUri = opened.Add }.WithoutMods();
        Check.That(!text.Contains("Vanilla") && text.Contains("powrprof.dll"), text);
        Check.That(!Directory.Exists(plain.PathOf("esl")), "nothing is created");
    }
}
