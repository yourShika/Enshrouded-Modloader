using System.Text.Json.Nodes;
using Esl.Core;

namespace Esl.Tests;

public static class ImportTests
{
    private const string Template = "esl/config/_vorlage/";

    /// <summary>The user's real settings and trails, copied into a temporary installation.</summary>
    private static TestInstall WithOldInstallation()
    {
        TestInstall test = new();
        CopyFile(test, "shroudtopia.json");
        CopyFile(test, "mods/loot_mod/loot_settings.json");
        string trails = Sources.Baseline("mods/minimap_mod/cave_trails");
        foreach (string file in Core.Files.List(trails))
            CopyFile(test, "mods/minimap_mod/cave_trails/" + file);
        return test.WithLoader();
    }

    private static void CopyFile(TestInstall test, string relative)
    {
        string source = Sources.Baseline(relative);
        test.Write(relative, File.ReadAllBytes(source));
        File.SetLastWriteTimeUtc(test.PathOf(relative), File.GetLastWriteTimeUtc(source));
    }

    private static bool IsSource(string file) => file == "shroudtopia.json" || file.StartsWith("mods/", StringComparison.Ordinal);

    [Test(3)]
    public static void RealSettingsArriveWithEqualValues()
    {
        TestInstall test = WithOldInstallation();
        string sources = TestFolder.Snapshot(test.Folder, IsSource);
        OperationReport loot = test.Add(Packages.FromExample("esl.mod.json"));
        OperationReport map = test.Add(Packages.FromExample("esl.mod.minimap.json"));
        Check.Equal("copied", loot.Imports.Single().Result);
        Check.Equal("copied,copied", string.Join(",", map.Imports.Select(i => i.Result)));

        Check.Equal(Core.Files.Sha256(test.PathOf("mods/loot_mod/loot_settings.json")), Core.Files.Sha256(test.PathOf(Template + "loot_mod/loot_settings.json")));
        JsonNode? block = Documents.Read(test.PathOf("shroudtopia.json"), null).Root!["mods"]!["minimap_mod"];
        JsonObject arrived = Documents.Read(test.PathOf(Template + "minimap_mod/settings.json"), null).Root!;
        Check.Equal(8, arrived.Count);
        Check.That(JsonNode.DeepEquals(block, arrived));
        Check.Equal(TestFolder.Snapshot(test.PathOf("mods/minimap_mod/cave_trails")), TestFolder.Snapshot(test.PathOf("esl/data/minimap_mod/cave_trails")));
        Check.Equal(sources, TestFolder.Snapshot(test.Folder, IsSource), "sources");

        string all = test.Snapshot();
        Check.Equal("kept_existing", Installer.Import(test.Install, "loot_mod").Single().Result);
        Installer.Import(test.Install, "minimap_mod");
        Check.Equal(all, test.Snapshot(), "second run");
        Check.Equal(sources, TestFolder.Snapshot(Sources.Baseline("."), f => IsSource(f) && sources.Contains(f + " ")), "the saved originals");
    }

    [Test(3)]
    public static void ExistingDataStays()
    {
        TestInstall test = new TestInstall().WithLoader();
        test.Write("mods/loot_mod/loot_settings.json", """{"ground_pickables": false}""");
        test.Write(Template + "loot_mod/loot_settings.json", """{"own": 1}""");
        Check.Equal("kept_existing", test.Add(Packages.FromExample("esl.mod.json")).Imports.Single().Result);
        Check.Equal("""{"own": 1}""", test.Read(Template + "loot_mod/loot_settings.json"));
    }

    [Test(3)]
    public static void MissingAndDamagedSourcesAreNoError()
    {
        TestInstall test = new TestInstall().WithLoader();
        test.Write("shroudtopia.json", "{ damaged");
        Check.Equal("missing", test.Add(Packages.FromExample("esl.mod.json")).Imports.Single().Result);
        Check.Equal("unreadable,missing", string.Join(",", test.Add(Packages.FromExample("esl.mod.minimap.json")).Imports.Select(i => i.Result)));
        Check.Equal("{ damaged", test.Read("shroudtopia.json"));

        // Later, by the command "import": a profile that has a folder for the mod gets the file, too.
        test.Write("shroudtopia.json", """{"mods": {"minimap_mod": {"position": "top-left"}}}""");
        test.Write("esl/config/standard/minimap_mod/other.json", "{}");
        Check.Equal("copied,missing", string.Join(",", Installer.Import(test.Install, "minimap_mod").Select(i => i.Result)));
        Check.Equal(test.Read(Template + "minimap_mod/settings.json"), test.Read("esl/config/standard/minimap_mod/settings.json"));
    }

    [Test(3)]
    public static void ExportLegacyCopiesNewerTrailsAfterABackup()
    {
        TestInstall test = new TestInstall().WithLoader();
        byte[] Trail(byte version, byte content) => "EMCAVE01"u8.ToArray().Concat(new byte[] { version, 0, 0, 0, content }).ToArray();
        void Put(string path, byte[] data, int age)
        {
            test.Write(path, data);
            File.SetLastWriteTimeUtc(test.PathOf(path), DateTime.UtcNow.AddHours(-age));
        }

        const string own = "esl/data/minimap_mod/cave_trails/", old = "mods/minimap_mod/cave_trails/";
        Put(own + "online.bin", Trail(1, 7), 1);
        Put(old + "online.bin", Trail(1, 3), 5);
        Put(own + "local-0.bin", Trail(2, 7), 1);
        Put(own + "local-1.bin", Trail(1, 7), 9);
        Put(old + "local-1.bin", Trail(1, 9), 2);
        Put(own + "v1/online.bin", Trail(1, 1), 1);
        string before = TestFolder.Snapshot(test.PathOf("mods"));

        (int code, JsonObject json) = Output.Esl(test, "export-legacy", "minimap_mod");
        Check.Equal(2, code);
        Check.Equal(before, TestFolder.Snapshot(test.PathOf("mods")), "without the permission");
        Check.Equal(2, json.Object("data")!.Objects("files").Count());
        Check.That(json.ToJsonString().Contains("leeren H"), "warns about version 2");

        Check.Equal(0, Output.Esl(test, "export-legacy", "minimap_mod", "--allow-foreign-edit").Code);
        Check.Equal(TestFolder.Snapshot(test.PathOf(own), f => f is "online.bin" or "local-0.bin"), TestFolder.Snapshot(test.PathOf(old), f => f is "online.bin" or "local-0.bin"));
        Check.Equal(File.GetLastWriteTimeUtc(test.PathOf(own + "online.bin")), File.GetLastWriteTimeUtc(test.PathOf(old + "online.bin")));
        Check.Equal((byte)9, File.ReadAllBytes(test.PathOf(old + "local-1.bin"))[^1], "newer one there stays");
        Check.Equal(0, LegacyExport.Plan(test.Install).Count);

        // Everything that the export did: the replaced file and the added one.
        Check.Equal($"{old}local-0.bin,{old}online.bin", string.Join(",", ForeignEdits.Undo(test.Install)));
        Check.Equal(before, TestFolder.Snapshot(test.PathOf("mods")));
        Check.Equal((byte)3, File.ReadAllBytes(test.PathOf(old + "online.bin"))[^1]);
    }

    [Test(3)]
    public static void ShroudtopiaSwitchChangesOnlyItsOwnBytes()
    {
        TestInstall test = new TestInstall().WithLoader();
        test.Write("winmm.dll", "MZ shroudtopia.dll");
        test.Write("shroudtopia.dll", "MZ");
        test.Write("mods/other/mod.json", """{"id": "other"}""");
        const string text = "{\r\n  \"mods\": { \"x\": { \"active\": true } },\r\n  \"active\" :  true ,\r\n  \"n\": 1.50\r\n}";
        test.Write("shroudtopia.json", text);

        (int code, JsonObject json) = Output.Esl(test, "foreign", "shroudtopia-off");
        Check.Equal(2, code);
        Check.That(json.Texts("messages")[0].StartsWith("„Shroudtopia“ ausschalten", StringComparison.Ordinal), json.Texts("messages")[0]);
        Check.Equal(text, test.Read("shroudtopia.json"));
        Check.Equal(0, Output.Esl(test, "foreign", "shroudtopia-off", "--allow-foreign-edit").Code);
        Check.Equal(text.Replace(":  true ,", ":  false ,"), test.Read("shroudtopia.json"));
        Check.That(!ForeignScanner.IsShroudtopiaActive(test.Folder));
        string off = test.Snapshot();
        (code, json) = Output.Esl(test, "foreign", "undo");
        Check.That(code == 2 && json.Texts("messages").SingleOrDefault() == "Wird zurückgenommen: Shroudtopia ausgeschaltet (shroudtopia.json)", string.Join(" ", json.Texts("messages")));
        Check.Equal(off, test.Snapshot(), "only shown");
        Check.Equal(0, Output.Esl(test, "foreign", "undo", "--allow-foreign-edit").Code);
        Check.Equal(text, test.Read("shroudtopia.json"));
        Check.Equal(2, Output.Esl(test, "foreign", "undo").Code, "nothing left");

        // Shroudtopia rewrites its file; then only the switch goes back.
        SwitchOff();
        test.Write("shroudtopia.json", """{"active":false,"n":2}""");
        ForeignEdits.Undo(test.Install);
        Check.Equal("""{"active":true,"n":2}""", test.Read("shroudtopia.json"));
        Check.Fails(ExitCode.Usage, () => ForeignEdits.Undo(test.Install));

        // Without a file the default is on; undo removes the file again.
        File.Delete(test.PathOf("shroudtopia.json"));
        SwitchOff();
        Check.That(!ForeignScanner.IsShroudtopiaActive(test.Folder));
        ForeignEdits.Undo(test.Install);
        Check.That(!File.Exists(test.PathOf("shroudtopia.json")));
        test.Write("shroudtopia.json", "{ damaged");
        Check.Fails(ExitCode.Usage, SwitchOff);
        Check.Equal("{ damaged", test.Read("shroudtopia.json"));

        void SwitchOff() => OtherLoaders.SwitchLoader(test.Install, OtherLoaders.Shroudtopia, false);
    }

    [Test(11)]
    public static void OldLootPackageInOurStoreKeepsItsSettings()
    {
        TestInstall test = new TestInstall().WithLoader();
        Installer.Install(test.Install, Packages.FromBaseline("loot_mod", "loot_settings.json"));
        Check.Equal(0, Verifier.Run(test.Install).Count);
        // The old build writes into its own folder; the copy in "mods" is older and must not win.
        byte[] settings = File.ReadAllBytes(Sources.Baseline("mods/loot_mod/loot_settings.json"));
        test.Write("esl/mods/loot_mod/loot_settings.json", settings);
        test.Write("mods/loot_mod/loot_settings.json", "{}");
        OperationReport report = test.Add(Packages.FromExample("esl.mod.json"));
        Check.Equal("2.0.0", report.NewVersion);
        Check.Equal(Core.Files.Sha256(settings), Core.Files.Sha256(test.PathOf(Template + "loot_mod/loot_settings.json")));
        Check.Equal(Core.Files.Sha256(settings), Core.Files.Sha256(test.PathOf("esl/mods/loot_mod/loot_settings.json")), "stays in the package, too");
        Check.Equal(0, Verifier.Run(test.Install).Count);
    }

    [Test(11)]
    public static void OldMinimapPackageInOurStoreKeepsItsTrails()
    {
        TestInstall test = new TestInstall().WithLoader();
        Installer.Install(test.Install, Packages.FromBaseline("minimap_mod", "cave_trails"));
        string source = Sources.Baseline("mods/minimap_mod/cave_trails");
        foreach (string file in Core.Files.List(source))
            test.Write("esl/mods/minimap_mod/cave_trails/" + file, File.ReadAllBytes(Core.Files.Join(source, file)));
        string trails = TestFolder.Snapshot(source);
        Check.That(trails.Length > 0);
        test.Add(Packages.FromExample("esl.mod.minimap.json"));
        Check.Equal(trails, TestFolder.Snapshot(test.PathOf("esl/data/minimap_mod/cave_trails")));
        Check.Equal(trails, TestFolder.Snapshot(test.PathOf("esl/mods/minimap_mod/cave_trails")));

        // Back to the old version and again to the new one: nothing gets lost.
        Installer.Rollback(test.Install, "minimap_mod");
        Check.Equal(trails, TestFolder.Snapshot(test.PathOf("esl/mods/minimap_mod/cave_trails")));
        test.Add(Packages.FromExample("esl.mod.minimap.json"));
        Check.Equal(trails, TestFolder.Snapshot(test.PathOf("esl/data/minimap_mod/cave_trails")));
    }

    /// <summary>Through the adapter they would keep settings and lists where the launcher does not look.</summary>
    [Test(11)]
    public static void ShroudtopiaPackageOfAnOwnNewModIsRefused()
    {
        foreach (string id in new[] { "loot_mod", "minimap_mod" })
        {
            TestInstall test = new TestInstall().WithLoader();
            EslException e = Check.Fails(ExitCode.InvalidPackage, () => test.Add(Classic(id, "2.0.0")));
            Check.That(e.Message.Contains("-esl.zip"), e.Message);
            Check.That(!Directory.Exists(test.PathOf("esl/mods/" + id)));
            test.Add(Classic(id, "1.9.9"));
        }
        new TestInstall().WithLoader().Add(Classic("other_mod", "2.0.0"));

        static ZipItem[] Classic(string id, string version) => new[]
        {
            new ZipItem($"mods/{id}/mod.json", Packages.Text($$"""{"id": "{{id}}", "name": "Mod", "version": "{{version}}"}""")),
            new ZipItem($"mods/{id}/{id}.dll", FakeDll.Build(new[] { "CreateModInstance", "EslModOpen" }, "new")),
        };
    }

    /// <summary>The same rule without the user's files, so that it is always tested.</summary>
    [Test(11)]
    public static void OldPackageWithInventedFiles()
    {
        foreach ((string id, string file, string arrives, string example) in new[]
        {
            ("loot_mod", "loot_settings.json", Template + "loot_mod/loot_settings.json", "esl.mod.json"),
            ("minimap_mod", "cave_trails/online.bin", "esl/data/minimap_mod/cave_trails/online.bin", "esl.mod.minimap.json"),
        })
        {
            TestInstall test = new TestInstall().WithLoader();
            OperationReport report = test.Add(new[]
            {
                new ZipItem($"mods/{id}/mod.json", Packages.Text($$"""{"id": "{{id}}", "name": "Alt", "version": "1.0"}""")),
                new ZipItem($"mods/{id}/{id}.dll", FakeDll.Build(new[] { "CreateModInstance" }, "old")),
                new ZipItem($"mods/{id}/{file}", Packages.Text("from the package")),
                new ZipItem("LICENSE.txt", Packages.Text("licence")),
            });
            Check.Equal("1.0.0", report.NewVersion);
            Check.That(report.Notes.Any(n => n.Contains("Herkunft nicht geprüft")));
            Check.That(ModStore.Require(test.Install, id).IsExperimental);
            test.Write($"esl/mods/{id}/{file}", """{"changed": "by the game"}""");
            test.Add(Packages.FromExample(example));
            Check.Equal("""{"changed": "by the game"}""", test.Read(arrives));
            Check.Equal("""{"changed": "by the game"}""", test.Read($"esl/mods/{id}/{file}"));
        }
    }
}
