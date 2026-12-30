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
        Check.Equal("standard", Profiles.Active(test.Install)!.Id);
        Core.Settings.Set(test.Install, "standard", "loot_mod", "enemy_corpses", "aus");

        Profile copy = Profiles.Copy(test.Install, "standard", "Höhle & Co");
        Check.Equal("hoehle-co", copy.Id);
        Check.That(copy.IsEnabled("loot_mod") && copy.IsEnabled("minimap_mod"));
        Check.That(!ValueOf(copy.Id), "settings are copied");
        Check.Equal("hoehle-co-2", Profiles.Copy(test.Install, "standard", "Höhle & Co").Id);

        Core.Settings.Set(test.Install, copy.Id, "loot_mod", "enemy_corpses", "an");
        Check.That(ValueOf(copy.Id) && !ValueOf("standard"), "own settings");
        Check.That(test.Read($"esl/config/{copy.Id}/loot_mod/loot_settings.json").Contains("1.50"), "unknown keys stay");

        Profiles.Rename(test.Install, copy.Id, "Neuer Name");
        Check.Equal("Neuer Name", Profiles.Require(test.Install, copy.Id).Name);

        Profiles.SetEnabled(test.Install, "standard", "minimap_mod", false);
        string backup = Profiles.Reset(test.Install, "standard");
        Check.That(ValueOf("standard") && !Profiles.Require(test.Install, "standard").IsEnabled("minimap_mod"), "the switches stay");
        Check.That(File.Exists(Path.Combine(test.Install.BackupDirectory, backup, "profil", "standard", "config", "loot_mod", "loot_settings.json")));

        Profiles.SetEnabled(test.Install, "standard", "minimap_mod", true);
        test.Write("esl/config/standard/minimap_mod/settings.json", """{"own": 1}""");
        Core.Settings.Set(test.Install, "standard", "loot_mod", "enemy_corpses", "aus");
        Profiles.Reset(test.Install, "standard", "loot_mod");
        Check.That(ValueOf("standard") && test.Read("esl/config/standard/minimap_mod/settings.json").Contains("own"), "one mod alone");

        Profile empty = Profiles.Create(test.Install, "Leer", Array.Empty<string>(), null);
        Check.Equal(0, empty.EnabledMods.Count);
        Core.Settings.Set(test.Install, "standard", "loot_mod", "enemy_corpses", "aus");
        Profile loot = Profiles.Create(test.Install, "Nur Loot", new[] { "loot_mod" }, "standard");
        Check.Equal("loot_mod", string.Join(",", loot.EnabledMods));
        Check.That(!ValueOf(loot.Id) && ValueOf(empty.Id), "settings of the named profile, else the defaults");
        string before = test.Snapshot();
        Check.Fails(ExitCode.Usage, () => Profiles.Create(test.Install, "x", Array.Empty<string>(), "gone"));
        Check.Fails(ExitCode.Usage, () => Profiles.Create(test.Install, "x", new[] { "gone" }, null));
        Check.Fails(ExitCode.Usage, () => Profiles.Create(test.Install, " ", Array.Empty<string>(), null));
        Check.Equal(before, test.Snapshot());
        Check.Fails(ExitCode.Usage, () => Profiles.Require(test.Install, "../state/mode"));

        bool ValueOf(string profile) => Core.Settings.Read(test.Install, profile, "loot_mod").Single(f => f.Key == "enemy_corpses").Value!.GetValue<bool>();
    }

    [Test(4)]
    public static void SwitchesAndNames()
    {
        TestInstall test = WithLoot();
        Check.Equal("Profil 2", Profiles.SuggestName(test.Install));
        Profiles.Create(test.Install, "profil 2", Array.Empty<string>(), null);
        Check.Equal("Profil 3", Profiles.SuggestName(test.Install));

        Profiles.SetMods(test.Install, "standard", new[] { "minimap_mod" });
        Check.Equal("minimap_mod", string.Join(",", Profiles.Require(test.Install, "standard").EnabledMods));
        test.Add(Packages.Mod("other_loot", "1.0.0", m => m["groups"] = new JsonArray("autoloot")));
        Check.That(Profiles.Require(test.Install, "standard").IsEnabled("other_loot"), "no conflict as long as Loot Magnet is off");
        string before = test.Read("esl/profiles/standard.json");
        EslException e = Check.Fails(ExitCode.DependencyOrConflict, () => Profiles.SetMods(test.Install, "standard", new[] { "loot_mod", "other_loot" }));
        Check.That(e.Message.StartsWith("Nicht gespeichert: „Enshrouded Loot Magnet“ wurde nicht eingeschaltet.", StringComparison.Ordinal), e.Message);
        Check.Fails(ExitCode.DependencyOrConflict, () => Profiles.Create(test.Install, "x", new[] { "loot_mod", "other_loot" }, null));
        Check.Equal(before, test.Read("esl/profiles/standard.json"));
        Profiles.SetMods(test.Install, "standard", new[] { "loot_mod", "minimap_mod" });
        Profiles.SetMods(test.Install, "standard", Array.Empty<string>());
        Check.Equal(0, Profiles.Require(test.Install, "standard").EnabledMods.Count);
    }

    [Test(4)]
    public static void DeletedProfileLiesInTheBackup()
    {
        TestInstall test = WithLoot();
        string only = test.Snapshot();
        EslException e = Check.Fails(ExitCode.Usage, () => Profiles.Delete(test.Install, "standard"));
        Check.That(e.Message.Contains("einziges Profil"), e.Message);
        Check.Equal(only, test.Snapshot());

        Core.Settings.Set(test.Install, "standard", "loot_mod", "enemy_corpses", "aus");
        Profile two = Profiles.Create(test.Install, "Zwei", new[] { "loot_mod" }, "standard");
        Profile three = Profiles.Create(test.Install, "Drei", Array.Empty<string>(), "standard");
        Profiles.Delete(test.Install, three.Id);
        Check.That(ModeSwitch.Read(test.Install) is { On: true, Profile: "standard" }, "another one stays active");

        // An open file: nothing is changed, and the profile stays the active one.
        string before = TestFolder.Snapshot(test.PathOf("esl/config")) + TestFolder.Snapshot(test.PathOf("esl/profiles"));
        using (new FileStream(test.PathOf("esl/config/standard/loot_mod/loot_settings.json"), FileMode.Open, FileAccess.Read, FileShare.Read))
            Check.Fails(ExitCode.RolledBack, () => Profiles.Delete(test.Install, "standard"));
        Check.Equal(before, TestFolder.Snapshot(test.PathOf("esl/config")) + TestFolder.Snapshot(test.PathOf("esl/profiles")));
        Check.Equal("standard", ModeSwitch.Read(test.Install).Profile);

        string backup = Path.Combine(test.Install.BackupDirectory, Profiles.Delete(test.Install, "standard"), "profil", "standard");
        Check.That(File.Exists(Path.Combine(backup, "standard.json")) && File.Exists(Path.Combine(backup, "config", "loot_mod", "loot_settings.json")));
        Check.That(!File.Exists(test.PathOf("esl/profiles/standard.json")) && !Directory.Exists(test.PathOf("esl/config/standard")) && !Directory.Exists(test.Install.StagingDirectory));
        Check.That(ModeSwitch.Read(test.Install) is { On: true } mode && mode.Profile == two.Id && Profiles.Active(test.Install)!.Id == two.Id);
    }

    [Test(4)]
    public static void DeletingTheActiveProfileDoesNotSwitchModsOn()
    {
        TestInstall test = WithLoot();
        Profile two = Profiles.Create(test.Install, "Zwei", new[] { "loot_mod" }, null);
        ModeSwitch.SwitchOff(test.Install, "cli");
        Profiles.Delete(test.Install, "standard");
        Check.That(ModeSwitch.Read(test.Install) is { On: false } mode && mode.Profile == two.Id && Proxy.StateOf(test.Install) == ProxyState.Off);
    }

    /// <summary>Own work in a ready-made profile is never thrown away, and a choice of the user stays.</summary>
    [Test(4)]
    public static void TemplatesWithOwnChangesBecomeOwnProfiles()
    {
        // No mode.json, and by name another profile would come first after the renaming.
        TestInstall test = OldProfiles.Install();
        test.Write("esl/config/_vorlage/loot_mod/loot_settings.json", Settings);
        test.Write("esl/config/_vorlage/minimap_mod/settings.json", "{}");
        test.Write("esl/config/nur-loot/loot_mod/loot_settings.json", Settings);
        test.Write("esl/config/vanilla/minimap_mod/settings.json", """{"own": 1}""");
        Profiles.SetEnabled(test.Install, "nur-minimap", "loot_mod", true);
        Profiles.Rename(test.Install, "nur-minimap", "Mein Profil");
        test.Write("esl/config/beide/loot_mod/loot_settings.json", """{"own": 2}""");
        Profiles.RemoveTemplates(test.Install, "cli");
        Check.Equal("beide:Standard,nur-minimap:Mein Profil,vanilla:Vanilla", string.Join(",", Profiles.List(test.Install).OrderBy(p => p.Id, StringComparer.Ordinal).Select(p => $"{p.Id}:{p.Name}")));
        Check.That(ModeSwitch.Read(test.Install) is { On: true, Profile: "beide" } && test.Read("esl/config/beide/loot_mod/loot_settings.json").Contains("own"));
        Check.That(!test.Read("esl/profiles/vanilla.json").Contains("template") && !Directory.Exists(test.PathOf("esl/config/nur-loot")));
        string saved = Path.Combine(Directory.GetDirectories(test.Install.BackupDirectory).Single(d => Directory.Exists(Path.Combine(d, "profil"))), "profil", "nur-loot");
        Check.That(File.Exists(Path.Combine(saved, "nur-loot.json")) && File.Exists(Path.Combine(saved, "config", "loot_mod", "loot_settings.json")));

        // Off stays off, a name that the user chose stays, and mods that were never there are not named any more.
        test = OldProfiles.Install();
        ModeSwitch.UseProfile(test.Install, "nur-minimap", "cli");
        Profiles.Rename(test.Install, "nur-minimap", "Karte");
        Installer.Uninstall(test.Install, "minimap_mod");
        Directory.Delete(test.Install.BackupDirectory, recursive: true);
        ModeSwitch.SwitchOff(test.Install, "cli");
        string said = Profiles.RemoveTemplates(test.Install, "cli");
        Check.That(Profiles.List(test.Install).Single() is { Id: "nur-minimap", Name: "Karte", Mods.Count: 0 } && !said.Contains("heißt jetzt"), said);
        Check.That(ModeSwitch.Read(test.Install) is { On: false, Profile: "nur-minimap" });

        TestInstall server = new TestInstall(Side.Server).WithLoader();
        server.Add(Packages.FromExample("esl.mod.server.json"));
        File.Delete(server.PathOf("esl/profiles/standard.json"));
        File.Delete(server.PathOf("esl/state/mode.json"));
        OldProfiles.Write(server, "dedicated-server", "Dedicated Server", "loot_mod_server");
        Check.Equal("Dein Profil „Dedicated Server“ heißt jetzt „Standard“, Mods und Einstellungen sind gleich geblieben.", Profiles.RemoveTemplates(server.Install));
        Check.Equal("Startet mit dem Server", StatusReader.Read(server.Install).Mods.Single().Text);
    }

    /// <summary>A mod that is only removed at the moment comes back as it was. Each trace of it is enough.</summary>
    [Test(4)]
    public static void CleanUpKeepsTheSwitchOfARemovedMod()
    {
        TestInstall test = OldProfiles.Install();
        test.Write("esl/config/_vorlage/loot_mod/loot_settings.json", Settings);
        test.Write("esl/config/nur-loot/loot_mod/loot_settings.json", """{"own": 1}""");
        ModeSwitch.UseProfile(test.Install, "beide", "cli");
        Installer.Uninstall(test.Install, "loot_mod");
        Profiles.RemoveTemplates(test.Install, "cli");
        Installer.Rollback(test.Install, "loot_mod");
        Check.That(new[] { "beide", "nur-loot" }.All(p => Profiles.Require(test.Install, p).IsEnabled("loot_mod")), "on as before");
        Check.That(StatusReader.Read(test.Install).Mods.All(m => m.Kind == ModStatusKind.Enabled));

        foreach (string trace in new[] { "esl/config/beide/loot_mod", "esl/config/_vorlage/loot_mod", "esl/data/loot_mod", "" })
        {
            test = OldProfiles.Install();
            ModeSwitch.UseProfile(test.Install, "beide", "cli");
            Installer.Uninstall(test.Install, "loot_mod");
            Directory.Delete(test.Install.BackupDirectory, recursive: true);
            if (trace.Length > 0)
                Directory.CreateDirectory(test.PathOf(trace));
            Profiles.RemoveTemplates(test.Install, "cli");
            Check.That(Profiles.Require(test.Install, "beide").IsEnabled("loot_mod") == trace.Length > 0, trace);
        }
    }

    /// <summary>Old versions also noted the template in profiles that the user made himself.</summary>
    [Test(4)]
    public static void OwnProfileMadeFromATemplateStays()
    {
        TestInstall test = OldProfiles.Install();
        OldProfiles.Write(test, "mein-loot", "Mein Loot", "loot_mod");
        test.Write("esl/profiles/mein-loot.json", test.Read("esl/profiles/mein-loot.json").Replace("\"template\": \"mein-loot\"", "\"template\": \"nur-loot\""));
        Check.That(test.Read("esl/profiles/mein-loot.json").Contains("nur-loot"));
        string said = Profiles.RemoveTemplates(test.Install);
        Check.That(!said.Contains("Mein Loot"), said);
        Check.Equal("Mein Loot,Standard", string.Join(",", Profiles.List(test.Install).Select(p => p.Name)));
        Check.Equal("", Profiles.RemoveTemplates(test.Install));
    }

    /// <summary>A damaged mode.json names no profile. The renaming must not make another one the active one.</summary>
    [Test(4)]
    public static void CleanUpKeepsTheActiveProfileWithADamagedModeFile()
    {
        TestInstall test = OldProfiles.Install();
        Profiles.SetEnabled(test.Install, "nur-loot", "minimap_mod", true);
        test.Write("esl/state/mode.json", "{ damaged");
        Check.Equal("beide", Profiles.Active(test.Install)!.Id);
        Profiles.RemoveTemplates(test.Install);
        Check.Equal("beide", Profiles.Active(test.Install)!.Id);
        Check.That(!ModeSwitch.Read(test.Install).On, "damaged counts as off");
    }

    /// <summary>One profile with an open file does not hold up the others, and what was done is still said.</summary>
    [Test(4)]
    public static void CleanUpGoesOnAfterAnOpenFile()
    {
        TestInstall test = OldProfiles.Install();
        test.Write("esl/config/_vorlage/loot_mod/loot_settings.json", Settings);
        test.Write("esl/config/nur-loot/loot_mod/loot_settings.json", Settings);
        using (new FileStream(test.PathOf("esl/config/nur-loot/loot_mod/loot_settings.json"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            string said = Profiles.RemoveTemplates(test.Install);
            Check.That(said.Contains("„Standard“") && said.Contains("„Nur Minimap“, „Vanilla“") && !said.Contains("„Nur Loot“"), said);
        }
        Check.Equal("Nur Loot,Standard", string.Join(",", Profiles.List(test.Install).Select(p => p.Name)));
        string later = Profiles.RemoveTemplates(test.Install);
        Check.That(later.StartsWith("Das mitgelieferte Profil „Nur Loot“ hast du nie geändert.", StringComparison.Ordinal), later);
        Check.Equal("Standard", Profiles.List(test.Install).Single().Name);
    }

    [Test(8)]
    public static void ProfileAndModsCommands()
    {
        TestInstall test = OldProfiles.Install();
        (int code, JsonObject json) = Output.Esl(test, "status");
        Check.That(code == 0 && json.Object("data")!.Text("oldProfiles").Contains("„Standard“"), json.ToJsonString());
        Check.Equal("Enabled,Enabled", string.Join(",", json.Object("data")!.Objects("mods").Select(m => m.Text("kind"))));
        Check.Equal(null, Output.Esl(test, "status").Json.Object("data")!["oldProfiles"], "said once");

        Check.Equal(0, Output.Esl(test, "mods", "off").Code);
        Check.That(!ModeSwitch.Read(test.Install).On);
        Check.That(Output.Esl(test, "mod", "enable", "loot_mod").Json.Texts("messages").Single().Contains("„esl mods on“"));
        Check.Equal(0, Output.Esl(test, "mods", "on").Code);
        Check.That(ModeSwitch.Read(test.Install) is { On: true, Profile: "beide" });
        Check.Equal(2, Output.Esl(test, "mods", "maybe").Code);
        Check.Equal(3, Output.Esl(new TestInstall(), "mods", "off").Code);

        Check.Equal("zwei", Output.Esl(test, "profile", "create", "Zwei").Json.Object("data")!.Text("id"));
        Check.Equal(2, Profiles.Require(test.Install, "zwei").EnabledMods.Count, "like the active one");
        Check.Equal(0, Output.Esl(test, "profile", "create", "Drei", "--mods", "loot_mod", "--settings-from", "zwei").Code);
        Check.Equal("loot_mod", string.Join(",", Profiles.Require(test.Install, "drei").EnabledMods));
        Check.Equal(2, Output.Esl(test, "profile", "create", "Vier", "--template", "beide").Code, "no templates any more");
        Check.Equal(0, Output.Esl(test, "profile", "reset", "drei", "--mod", "loot_mod").Code);
        (code, json) = Output.Esl(test, "profile", "delete", "beide");
        Check.That(code == 0 && json.Object("data")!.Text("active") == "zwei" && json.Texts("messages").Single().Contains("Jetzt gilt „Zwei“."), json.ToJsonString());
        Check.Equal(0, Output.Esl(test, "profile", "delete", "drei").Code);
        Check.Equal(2, Output.Esl(test, "profile", "delete", "zwei").Code, "the last one stays");
        Check.That(!Output.Run(test.DataRoot, "--help").Out.Contains("template"));
    }

    [Test(4)]
    public static void ClientChangesLeaveServerFilesAlone()
    {
        // Both are found by the same Steam library, but the folders and backups are separate.
        TestInstall client = WithLoot();
        TestInstall server = new TestInstall(Side.Server).WithLoader();
        server.Add(Packages.FromExample("esl.mod.server.json"));
        new ServerPermissions(server.Install, "standard").Enable("0x0123456789abcdef");
        string before = TestFolder.Snapshot(server.Folder) + TestFolder.Snapshot(server.DataRoot);
        Check.Equal("standard", string.Join(",", Profiles.List(server.Install).Select(p => p.Id)));

        Profile copy = Profiles.Copy(client.Install, "standard", "Kopie");
        Core.Settings.Set(client.Install, copy.Id, "loot_mod", "corpse_radius_m", "3,5");
        Profiles.SetEnabled(client.Install, copy.Id, "loot_mod", false);
        Profiles.Reset(client.Install, copy.Id);
        ModeSwitch.UseProfile(client.Install, copy.Id, "cli");
        ModeSwitch.SwitchOff(client.Install, "cli");
        new Exclusions(client.Install, copy.Id).Add(new[] { new Exclusion("0xACB994B8", "x") });
        Check.Equal(before, TestFolder.Snapshot(server.Folder) + TestFolder.Snapshot(server.DataRoot));

        // A client profile that was copied into the server folder is not used there.
        server.Write("esl/profiles/kopie.json", client.Read("esl/profiles/kopie.json"));
        Check.Equal(1, Profiles.List(server.Install).Count);
        Check.Fails(ExitCode.Usage, () => ModeSwitch.UseProfile(server.Install, "kopie", "cli"));
    }

    /// <summary>Both packages extracted by hand: loader and mods, and no file that says what is on.</summary>
    private static TestInstall Extracted(Side side = Side.Server, ushort loader = 12, params string[] mods)
    {
        TestInstall test = new(side);
        foreach (ZipItem file in Packages.NewLoader(side, loader).Concat(mods.SelectMany(m => Packages.InPlace(Packages.Mod(m, "1.0.0"), m))))
            test.Write(file.Name, file.Data);
        return test;
    }

    [Test(4)]
    public static void AServerWithoutFilesHasAllModsOn()
    {
        TestInstall server = Extracted(mods: new[] { "a_mod", "b_mod" });
        server.Write("esl/mods/c_mod/esl.mod.json", "{ damaged");
        string before = server.Snapshot();
        Check.That(ModeSwitch.Read(server.Install) is { On: true, Profile: "standard" });
        Check.That(Profiles.List(server.Install).Single() is { Id: "standard", Name: "Standard" } profile && string.Join(",", profile.EnabledMods.Order()) == "a_mod,b_mod");
        Check.Equal("Startet mit dem Server,Startet mit dem Server", string.Join(",", StatusReader.Read(server.Install).Mods.Where(m => m.Id != "c_mod").Select(m => m.Text)));
        Check.Equal(0, Output.Esl(server, "status").Code);
        Check.Equal(before, server.Snapshot(), "looking creates nothing");

        // The first change writes down what was on.
        Profiles.SetEnabled(server.Install, "standard", "a_mod", false);
        Check.That(ModeSwitch.Read(server.Install) is { On: true, Profile: "standard" } && File.Exists(server.PathOf("esl/state/mode.json")));
        Check.Equal("b_mod", string.Join(",", Profiles.Active(server.Install)!.EnabledMods));

        // Whatever the first change is.
        foreach ((string expected, Action<Installation> change) in new (string, Action<Installation>)[]
        {
            ("standard", i => Profiles.Create(i, "Standard", Array.Empty<string>(), null)),
            ("standard", i => Profiles.Copy(i, "standard", "Kopie")),
            ("standard", i => Profiles.Rename(i, "standard", "Meine Welt")),
            ("", i => ModeSwitch.SwitchOff(i, "cli")),
        })
        {
            server = Extracted(mods: new[] { "a_mod", "b_mod" });
            change(server.Install);
            Check.That(ModeSwitch.Read(server.Install).On == (expected.Length > 0));
            Check.Equal("a_mod,b_mod", string.Join(",", Profiles.Require(server.Install, "standard").EnabledMods.Order()));
        }
        ModeSwitch.UseProfile(server.Install, "standard", "cli");
        Check.Equal("Startet mit dem Server,Startet mit dem Server", string.Join(",", StatusReader.Read(server.Install).Mods.Select(m => m.Text)), "off and on again");

        // A new mod comes to those that are on already.
        server = Extracted(mods: "a_mod");
        server.Add(Packages.Mod("b_mod", "1.0.0"));
        Check.Equal("a_mod,b_mod", string.Join(",", Profiles.Active(server.Install)!.EnabledMods.Order()));

        // A profile without mode.json does not count for the loader, but its other entries stay.
        server = Extracted(mods: "a_mod");
        server.Write("esl/profiles/standard.json", """{"schema": 1, "id": "standard", "name": "Höhle", "side": "server", "mods": {"a_mod": {"enabled": false}, "weg": {"enabled": false}}}""");
        Check.That(Profiles.Active(server.Install) is { Name: "Höhle" } own && own.IsEnabled("a_mod"));
        Profiles.Rename(server.Install, "standard", "Berg");
        Check.That(Profiles.Active(server.Install)!.IsEnabled("a_mod") && server.Read("esl/profiles/standard.json").Contains("\"weg\""));

        // One of the game, for example from a copied folder: the loader ignores it, and so does the first change.
        server = Extracted(mods: new[] { "a_mod", "b_mod" });
        server.Write("esl/profiles/standard.json", """{"schema": 1, "id": "standard", "name": "Standard", "side": "client", "mods": {"c_mod": {"enabled": true}}}""");
        Profiles.SetEnabled(server.Install, "standard", "b_mod", false);
        Check.That(ModeSwitch.Read(server.Install) is { On: true, Profile: "standard" } && string.Join(",", Profiles.EnabledAtStart(server.Install, "standard")) == "a_mod");
        Check.That(server.Read("esl/profiles/standard.json.bad").Contains("c_mod"), "the old one is kept");

        // A damaged one is for whoever wants to repair it. Then nothing changes at all.
        server = Extracted(mods: "a_mod");
        server.Write("esl/profiles/standard.json", "{");
        Check.Fails(ExitCode.InternalError, () => Profiles.SetEnabled(server.Install, "standard", "a_mod", false));
        Check.That(!File.Exists(server.PathOf("esl/state/mode.json")));
    }

    /// <summary>Not for the game, not with an older loader and not if a file says something.</summary>
    [Test(4)]
    public static void OnlyTheNewLoaderOfAServerNeedsNoFiles()
    {
        foreach (TestInstall test in new[] { Extracted(Side.Client, 12, "a_mod"), Extracted(Side.Server, 11, "a_mod") })
            Check.That(!ModeSwitch.Read(test.Install).On && Profiles.List(test.Install).Count == 0);
        TestInstall server = Extracted(mods: "a_mod");
        server.Write("esl/state/mode.json", """{"schema": 1, "mode": "off"}""");
        Check.That(!ModeSwitch.Read(server.Install).On && Profiles.List(server.Install).Count == 0);
        server.Write("esl/state/mode.json", "{ damaged");
        Check.That(!ModeSwitch.Read(server.Install).On);
    }

    [Test(4)]
    public static void ConflictingModIsNotSwitchedOn()
    {
        TestInstall test = WithLoot();
        test.Add(Packages.Mod("other_loot", "1.0.0", m => m["groups"] = new JsonArray("autoloot")));
        EslException e = Check.Fails(ExitCode.DependencyOrConflict, () => Profiles.SetEnabled(test.Install, "standard", "other_loot", true));
        Check.That(e.Message.Contains("Enshrouded Loot Magnet"), e.Message);
        Check.That(!Profiles.Require(test.Install, "standard").IsEnabled("other_loot"));
        // Only the other mod names the conflict: it must not stop starting without a word.
        test.Add(Packages.Mod("picky", "1.0.0", m => m["conflicts"] = new JsonArray(new JsonObject { ["id"] = "late" })));
        OperationReport report = test.Add(Packages.Mod("late", "1.0.0"));
        Check.That(report.Warnings.Any(w => w.StartsWith("„Test late“ wurde nicht eingeschaltet, weil „Test picky“ dann nicht mehr startet.", StringComparison.Ordinal)), string.Join("|", report.Warnings));
        Check.That(Profiles.Require(test.Install, "standard") is Profile kept && kept.IsEnabled("picky") && !kept.IsEnabled("late"));
        test.Add(Packages.Mod("needs", "1.0.0", m => m["requires"] = new JsonArray(new JsonObject { ["id"] = "gone" })));
        Check.Fails(ExitCode.DependencyOrConflict, () => Profiles.SetEnabled(test.Install, "standard", "needs", true));
        Profiles.SetEnabled(test.Install, Profiles.Create(test.Install, "Nur Minimap", new[] { "minimap_mod" }, null).Id, "other_loot", true);
    }

    [Test(4)]
    public static void SettingsAreCheckedBeforeSaving()
    {
        TestInstall test = WithLoot();
        void Bad(string key, string value) => Check.Fails(ExitCode.Usage, () => Core.Settings.Set(test.Install, "standard", "loot_mod", key, value));
        Bad("corpse_radius_m", "1.9");
        Bad("corpse_radius_m", "12,1");
        Bad("corpse_radius_m", "NaN");
        Bad("corpse_radius_m", "1e1");
        Bad("enemy_corpses", "vielleicht");
        Bad("menu_key", "F12");
        Bad("menu_key", "F1");
        Bad("menu_key", "Num0");
        Bad("unknown", "1");
        Check.Equal("7.5", Core.Settings.Set(test.Install, "standard", "loot_mod", "corpse_radius_m", "7,5").ValueText);
        Check.Equal("F10", Core.Settings.Set(test.Install, "standard", "loot_mod", "menu_key", "f10").ValueText);
        Check.Equal("F10", Documents.Require(test.PathOf("esl/config/standard/loot_mod/loot_menu.json"), "loot_menu").Text("menu_key"));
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
            string path = test.PathOf("esl/config/standard/loot_mod/loot_menu.json");
            Core.Settings.Set(test.Install, "standard", "loot_mod", key, value);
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
        string path = test.PathOf("esl/config/standard/loot_mod/loot_menu.json");
        List<string> wrong = new();
        foreach ((string old, string expected) in new[]
        {
            ("""{"loot_menu_key": "f6", "toggle_key": "F9"}""", "F6"), ("""{"loot_menu_key": "Page Up"}""", "PageUp"), ("""{"loot_menu_key": "ins"}""", "Insert"),
            ("""{"toggle_key": "F9"}""", "F8"), ("""{"loot_menu_key": "F9", "toggle_key": "F9"}""", "F8"),
            ("""{"loot_menu_key": "F12", "toggle_key": "F7"}""", "F9"), ("""{"loot_menu_key": 6}""", "F9"), ("{}", "F9"),
        })
        {
            test.Write("shroudtopia.json", $$"""{"active": false, "mods": {"minimap_mod": {{old}} } }""");
            string shown = Core.Settings.Read(test.Install, "standard", "loot_mod").Single(f => f.Key == "menu_key").ValueText;
            // Another value is the first one that is set.
            Core.Settings.Set(test.Install, "standard", "loot_mod", "position", "center");
            string stored = Documents.Require(path, "loot_menu").Text("menu_key");
            if (shown != expected || stored != expected)
                wrong.Add($"{old}: shown {shown}, stored {stored}");
            File.Delete(path);
        }
        Check.Equal("", string.Join("\n", wrong));
        // A file that exists has the last word, also without a key.
        test.Write("shroudtopia.json", """{"mods": {"minimap_mod": {"loot_menu_key": "F6"}}}""");
        test.Write("esl/config/standard/loot_mod/loot_menu.json", """{"schema": 1, "menu_key": "F10"}""");
        Check.Equal("F10", Core.Settings.Read(test.Install, "standard", "loot_mod").Single(f => f.Key == "menu_key").ValueText);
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
        const string file = "esl/config/standard/loot_mod/loot_settings.json";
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
        Core.Settings.Set(test.Install, "standard", "loot_mod", "extra_corpse_delay_s", "0");
        Check.Equal("0.0", Delay().ValueText);
        Check.That(test.Read(file).Contains("\"corpse_delay_s\": 3.0"), "the old key stays");

        SettingField Delay() => Core.Settings.Read(test.Install, "standard", "loot_mod").Single();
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
        const string file = "esl/config/standard/minimap_mod/settings.json";
        EslException e = Check.Fails(ExitCode.Usage, () => Core.Settings.Set(test.Install, "standard", "minimap_mod", "toggle_key", "f7"));
        Check.That(e.Message.Contains("F7 ist schon die Taste für „Höhlenansicht“"), e.Message);
        Check.That(!File.Exists(test.PathOf(file)));
        test.Write(file, """{"toggle_key": "page up"}""");
        Check.Fails(ExitCode.Usage, () => Core.Settings.Set(test.Install, "standard", "minimap_mod", "cave_view_key", "PageUp"));
        Core.Settings.Set(test.Install, "standard", "minimap_mod", "cave_view_key", "F7");

        (int code, JsonObject json) = Output.Esl(test, "mod", "set", "minimap_mod", "toggle_key", "F9");
        Check.Equal(0, code);
        Check.That(json.Texts("messages").Any(m => m.Contains("F9 ist auch die Taste für „Taste für das Menü“ (Enshrouded Loot Magnet)")), json.ToJsonString());
        Check.Equal(1, Output.Esl(test, "mod", "set", "minimap_mod", "toggle_key", "F10").Json.Texts("messages").Count);
        Profiles.SetEnabled(test.Install, "standard", "loot_mod", false);
        Check.Equal(1, Output.Esl(test, "mod", "set", "minimap_mod", "toggle_key", "F9").Json.Texts("messages").Count, "a mod that is off does not count");
    }

    [Test(4)]
    public static void StartWritesModeAndNamesWhatIsStillActive()
    {
        TestInstall test = WithLoot();
        List<string> opened = new();
        Profiles.Create(test.Install, "Nur Loot", new[] { "loot_mod" }, null);
        GameStart start = new(test.Install, "launcher") { OpenUri = opened.Add };
        start.WithProfile("nur-loot");
        Check.Equal("steam://rungameid/1203620", string.Join(",", opened));
        Check.That(ModeSwitch.Read(test.Install) is { On: true, Profile: "nur-loot" });
        Check.That(start.WithoutMods().StartsWith("Ohne Mods.", StringComparison.Ordinal));
        Check.Equal(ProxyState.Off, Proxy.StateOf(test.Install));

        test.Write("winmm.dll", "MZ shroudtopia.dll");
        test.Write("shroudtopia.dll", "MZ");
        string text = start.WithoutMods();
        Check.That(!text.Contains("Ohne Mods") && text.Contains("Die Mods des ESL Loaders sind aus. Andere Loader starten trotzdem") && text.Contains("Shroudtopia"), text);
        TestInstall plain = new();
        plain.Write("powrprof.dll", "MZ unknown");
        text = new GameStart(plain.Install, "launcher") { OpenUri = opened.Add }.WithoutMods();
        Check.That(!text.Contains("Ohne Mods") && text.Contains("powrprof.dll"), text);
        Check.That(!Directory.Exists(plain.PathOf("esl")), "nothing is created");
    }
}
