using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using Esl.Core;

namespace Esl.Tests;

public static class InstallTests
{
    /// <summary>Stands for a power cut: not caught by the installer, nothing is cleaned up.</summary>
    private sealed class PowerCut : Exception
    {
    }

    internal static void CutAt(string step, Action action)
    {
        Journal.StepReached = reached =>
        {
            if (reached == step)
                throw new PowerCut();
        };
        try
        {
            action();
            throw new InvalidOperationException("not cut at " + step);
        }
        catch (PowerCut)
        {
        }
        finally
        {
            Journal.StepReached = null;
        }
    }

    private static readonly string[] Steps = { Journal.StepStaged, Journal.StepOldMoved, Journal.StepNewMoved, Journal.StepLedgerWritten };

    /// <summary>Only what must be the same after going back; the ledger has times in it but is restored by bytes.</summary>
    private static TestInstall Prepared()
    {
        TestInstall test = new TestInstall().WithLoader();
        test.Write("shroudtopia.json", """{"mods": {"a_mod": {"x": 1}}}""");
        test.Add(Packages.Mod("a_mod", "1.0.0", null, new ZipItem("old.txt", Packages.Text("old"))));
        test.Write("esl/mods/a_mod/mine.txt", "from the user");
        return test;
    }

    private static List<ZipItem> Version2() => Packages.Mod("a_mod", "2.0.0", m => m["imports"] = new JsonArray(new JsonObject
    {
        ["kind"] = "json-block", ["from"] = "shroudtopia.json", ["pointer"] = "/mods/a_mod", ["to"] = "config/settings.json",
    }), new ZipItem("new.txt", Packages.Text("new")));

    [Test(2)]
    public static void InstallUpdateUninstall()
    {
        TestInstall test = Prepared();
        Check.Equal("old", test.Read("esl/mods/a_mod/old.txt"));
        OperationReport report = test.Add(Version2());
        Check.Equal("1.0.0", report.OldVersion);
        Check.That(!File.Exists(test.PathOf("esl/mods/a_mod/old.txt")), "old file removed");
        Check.Equal("from the user", test.Read("esl/mods/a_mod/mine.txt"));
        Check.Equal(1L, Documents.Read(test.PathOf("esl/config/_vorlage/a_mod/settings.json"), null).Root!.Number("x"));
        Check.Equal(ModState.Load, Profiles.Preview(test.Install, new HashSet<string> { "a_mod" }).Decisions["a_mod"].State);
        Check.Equal(0, Verifier.Run(test.Install).Count);
        Installer.Uninstall(test.Install, "a_mod");
        Check.Equal("mine.txt", string.Join(",", Core.Files.List(test.PathOf("esl/mods/a_mod"))));
        Check.That(File.Exists(test.PathOf("esl/config/_vorlage/a_mod/settings.json")), "settings stay");
        Check.That(!Ledger.Read(test.Install).Entries("a_mod").Any());
        Check.That(!Directory.Exists(test.Install.StagingDirectory) && !File.Exists(test.Install.State("journal.json")));
    }

    [Test(2)]
    public static void CutAfterEveryStepEndsInOldOrNewState()
    {
        foreach ((string name, Action<TestInstall> run) in new (string, Action<TestInstall>)[]
        {
            ("update", t => t.Add(Version2())),
            ("uninstall", t => Installer.Uninstall(t.Install, "a_mod")),
            ("rollback", t => Installer.Rollback(t.Install, "a_mod")),
            ("loader", t => t.Add(Packages.Loader(1))),
            ("loader removed", t => Installer.Uninstall(t.Install, "loader")),
        })
        {
            foreach (string step in Steps)
            {
                TestInstall test = Prepared();
                string before = test.Snapshot();
                CutAt(step, () => run(test));
                Check.That(File.Exists(test.Install.State("journal.json")), "journal is there");
                Check.Equal(step, Documents.Require(test.Install.State("journal.json"), "journal").Text("step"));
                using (Operation operation = Operation.Begin(test.Install))
                    Check.That(operation.Recovered != null);
                Check.That(!File.Exists(test.Install.State("journal.json")) && !Directory.Exists(test.Install.StagingDirectory));
                string after = test.Snapshot();
                if (step != Journal.StepLedgerWritten)
                {
                    Check.Equal(before, after, $"{name} cut at {step}");
                    continue;
                }
                TestInstall complete = Prepared();
                run(complete);
                Check.Equal(WithoutLedger(complete), WithoutLedger(test), $"{name} finished");
                Check.That(before != after);
                Check.Equal(0, Verifier.Run(test.Install).Count);
            }
        }

        static string WithoutLedger(TestInstall test) => TestFolder.Snapshot(test.Folder, f => f is not ("esl/state/ledger.json" or "esl/state/mode.json"));
    }

    [Test(2)]
    public static void CutDuringTakingBackIsTakenBackAgain()
    {
        // Every state that a cut inside the taking back can leave: the single moves by hand.
        for (int done = 0; done < 3; ++done)
        {
            TestInstall test = Prepared();
            string before = test.Snapshot();
            CutAt(Journal.StepNewMoved, () => test.Add(Version2()));
            string staging = Directory.GetDirectories(test.Install.StagingDirectory).Single();
            if (done > 0)
                Directory.Move(test.PathOf("esl/mods/a_mod"), Path.Combine(staging, "new"));
            if (done > 1)
                Directory.Move(Path.Combine(staging, "old", "esl+mods+a_mod"), test.PathOf("esl/mods/a_mod"));
            Operation.Begin(test.Install).Dispose();
            Check.Equal(before, test.Snapshot(), $"after {done} moves");
        }
    }

    [Test(2)]
    public static void ErrorIsTakenBackWithExitCode11()
    {
        TestInstall test = Prepared();
        string before = test.Snapshot();
        using (new FileStream(test.PathOf("esl/mods/a_mod/old.txt"), FileMode.Open, FileAccess.Read, FileShare.Read))
            Check.Fails(ExitCode.RolledBack, () => test.Add(Version2()));
        Check.Equal(before, test.Snapshot());
        Check.That(!File.Exists(test.Install.State("journal.json")));
        test.Add(Version2());
    }

    [Test(2)]
    public static void ChangedAndForeignFilesStay()
    {
        TestInstall test = Prepared();
        test.Write("esl/mods/a_mod/old.txt", "changed by the user");
        OperationReport report = test.Add(Version2());
        Check.Equal("changed by the user", test.Read("esl/mods/a_mod/old.txt"));
        Check.That(report.Warnings.Any(w => w.Contains("old.txt") && w.Contains("verändert")));

        test.Write("esl/mods/a_mod/new.txt", "changed, too");
        test.Write("esl/loader/other.txt", "not ours");
        Installer.Uninstall(test.Install, "a_mod");
        Installer.Uninstall(test.Install, "loader");
        Check.Equal("mine.txt,new.txt,old.txt", string.Join(",", Core.Files.List(test.PathOf("esl/mods/a_mod"))));
        Check.Equal("other.txt", string.Join(",", Core.Files.List(test.PathOf("esl/loader"))));
        Check.That(!File.Exists(test.PathOf("dinput8.dll")));
    }

    [Test(2)]
    public static void ForeignDinput8IsNeverOverwritten()
    {
        TestInstall test = new();
        test.Write("dinput8.dll", FakeDll.Build(new[] { "DirectInput8Create" }, "kiln", true, "Kiln"));
        string before = test.Snapshot();
        EslException e = Check.Fails(ExitCode.ForeignFileInTheWay, () => test.Add(Packages.Loader()));
        Check.That(e.Message.Contains("„dinput8-chain.ini“ unter „[Chain]“"), "a name without the section has no effect");
        Check.Equal(before, test.Snapshot());

        test = new TestInstall().WithLoader();
        test.Write("dinput8.dll", FakeDll.Build(new[] { "DirectInput8Create" }, "kiln", true, "Kiln"));
        Check.Fails(ExitCode.ForeignFileInTheWay, () => ModeSwitch.UseProfile(test.Install, "standard", "cli"));
        Check.Fails(ExitCode.ForeignFileInTheWay, () => Installer.Rollback(test.Install, "loader"));
        Installer.Uninstall(test.Install, "loader");
        Check.That(File.Exists(test.PathOf("dinput8.dll")), "foreign file stays");
    }

    [Test(2)]
    public static void RollbackOfInstallUpdateAndRollback()
    {
        TestInstall test = Prepared();
        string version1 = TestFolder.Snapshot(test.PathOf("esl/mods"));
        test.Add(Version2());
        string version2 = TestFolder.Snapshot(test.PathOf("esl/mods"));
        Installer.Rollback(test.Install, "a_mod");
        Check.Equal(version1, TestFolder.Snapshot(test.PathOf("esl/mods")));
        Check.Equal("1.0.0", Ledger.Read(test.Install).VersionOf("a_mod"));
        Check.Equal(0, Verifier.Run(test.Install).Count);
        Installer.Rollback(test.Install, null);
        Check.Equal(version2, TestFolder.Snapshot(test.PathOf("esl/mods")));
        Check.Equal("2.0.0", Ledger.Read(test.Install).VersionOf("a_mod"));

        TestInstall fresh = new TestInstall().WithLoader();
        fresh.Add(Packages.Mod("b_mod", "1.0.0"));
        Installer.Rollback(fresh.Install, "b_mod");
        Check.That(!Directory.Exists(fresh.PathOf("esl/mods/b_mod")));
        Installer.Rollback(fresh.Install, "loader");
        Check.That(!File.Exists(fresh.PathOf("dinput8.dll")) && !Directory.Exists(fresh.PathOf("esl/loader")));
    }

    [Test(2)]
    public static void HostileZipsAreRefused()
    {
        TestInstall test = new TestInstall().WithLoader();
        string before = test.Snapshot();
        List<ZipItem> good = Packages.Mod("a_mod", "1.0.0", null, new ZipItem("a.txt", Packages.Text("text"), 0, Stored: true));
        ZipItem Extra(string name) => new(name, Packages.Text("x"));

        foreach (string name in new[]
        {
            "../x.txt", "sub/../../x.txt", "/x.txt", "C:/x.txt", "sub\\x.txt", "a.txt:stream", "con.txt", "sub/NUL", "lpt1.dll", "t. ", "t.", "sub /x", "a\u0001b",
            "A.TXT", "sub//x", "./x", "unlisted.txt", "a.txt/b", "../",
        })
        {
            Refuse(name, good.Append(Extra(name)));
        }
        Refuse("link", good.Append(new ZipItem("link", Packages.Text("..\\..\\target"), 0xA1FF)));
        Refuse("listed link", good.Select(i => i.Name == "a.txt" ? i with { UnixMode = 0xA1FF } : i));
        Refuse("missing file", good.Where(i => i.Name != "a.txt"));
        Refuse("wrong content", good.Select(i => i.Name == "a.txt" ? i with { Data = Packages.Text("other") } : i));
        Refuse("no manifest", good.Where(i => i.Name != Manifest.FileName));
        Refuse("32 bit", Packages.Mod("a_mod", "1.0.0", m => m["entry"]!["file"] = "x.dll", new ZipItem("x.dll", FakeDll.Build(new[] { "EslModOpen" }, "", x64: false))));
        Refuse("no program", Packages.Mod("a_mod", "1.0.0", m => m["entry"]!["file"] = "x.dll", new ZipItem("x.dll", Packages.Text("MZ"))));
        Refuse("no export", Packages.Mod("a_mod", "1.0.0", m => m["entry"]!["file"] = "x.dll", new ZipItem("x.dll", FakeDll.Build(new[] { "Other" }))));
        Refuse("too many", good.Concat(Enumerable.Range(0, Package.MaxEntries).Select(i => Extra($"f{i}"))));
        Refuse("loader id", Packages.Mod("loader", "1.0.0"));
        Refuse("import out of the folder", Packages.Mod("a_mod", "1.0.0", m => m["imports"] = Import("shroudtopia.json", "config/../../x.json")));
        Refuse("import of a server secret", Packages.Mod("a_mod", "1.0.0", m => m["imports"] = Import("enshrouded_server.json", "config/x.json")));
        List<ZipItem> inPlace = Packages.InPlace(good, "a_mod");
        Refuse("in place, other folder", Packages.InPlace(good, "b_mod"));
        Refuse("in place, a file beside it", inPlace.Append(Extra("liesmich.txt")));
        Refuse("in place, settings of the server", inPlace.Append(Extra("esl/config/standard/a_mod/a.json")));
        Refuse("in place, two mods", inPlace.Concat(Packages.InPlace(Packages.Mod("b_mod", "1.0.0"), "b_mod")));
        Refuse("in place, listed file missing", inPlace.Where(i => !i.Name.EndsWith("a.txt", StringComparison.Ordinal)));
        Refuse("files out of the folder", Packages.Mod("a_mod", "1.0.0", m => m["files"]!["../../winmm.dll"] = new string('a', 64)));

        byte[] bytes = File.ReadAllBytes(Packages.Zip(good));
        RefuseBytes("cut off", bytes[..(bytes.Length / 2)]);
        RefuseBytes("no zip", Packages.Text("not a zip"));
        RefuseBytes("empty", Array.Empty<byte>());
        // A stored entry with other bytes: .NET reads it without any complaint, only the hash finds it.
        int at = bytes.AsSpan().IndexOf("a.txt"u8) + "a.txt".Length;
        Check.Equal("text", Encoding.ASCII.GetString(bytes, at, 4));
        bytes[at] = (byte)'T';
        RefuseBytes("corrupted stored entry", bytes);
        bytes = File.ReadAllBytes(Packages.Zip(new[]
        {
            new ZipItem("mods/x_mod/mod.json", Packages.Text("""{"id": "x_mod", "name": "x", "version": "1.0.0"}""")),
            new ZipItem("mods/x_mod/x_mod.dll", FakeDll.Build(new[] { "CreateModInstance" }, "content"), 0, Stored: true),
        }));
        ++bytes[bytes.AsSpan().IndexOf("content"u8)];
        RefuseBytes("corrupted stored entry without a hash list", bytes);

        Check.Equal(before, test.Snapshot());

        void Refuse(string name, IEnumerable<ZipItem> items) => RefuseFile(name, Packages.Zip(items));

        void RefuseBytes(string name, byte[] data)
        {
            string path = Path.Combine(TestFolder.New("zip"), "paket.zip");
            File.WriteAllBytes(path, data);
            RefuseFile(name, path);
        }

        void RefuseFile(string name, string path)
        {
            EslException e = Check.Fails(ExitCode.InvalidPackage, () => Installer.Install(test.Install, path), name);
            Check.Fails(ExitCode.InvalidPackage, () => Installer.PreviewInstall(test.Install, path), name);
            Console.WriteLine($"      {name.Replace("\u0001", "<01>")}: {e.Message}");
        }

        static JsonArray Import(string from, string to) => new(new JsonObject { ["kind"] = "file", ["from"] = from, ["to"] = to });
    }

    /// <summary>Zips of other loaders are named, with the place where they belong. The layouts are those of the real packages.</summary>
    [Test(2)]
    public static void PackagesOfOtherLoadersAreNamed()
    {
        TestInstall test = new TestInstall().WithLoader();
        string before = test.Snapshot();
        ZipItem Item(string name, string text = "x") => new(name, Packages.Text(text));
        const string mod = """{"id": "x", "name": "X", "version": "1.0.0"}""";
        foreach ((string name, ZipItem[] items) in new (string, ZipItem[])[]
        {
            ("Greeneye", new[] { Item("dbgcore.dll", "Greeneye Loader"), Item("greeneye/auto-loot/mod.json", mod), Item("kiln/mods/auto-loot-controls/kiln.mod.json") }),
            ("Greeneye", new[] { Item("greeneye/town-portal/mod.json", mod) }),
            ("AutolootCoop", new[] { Item("powrprof.dll", "PluginLoader.log"), Item("plugins/AutolootCoop.dll", "AutolootCoop"), Item("AutolootCoop.ini") }),
            ("Shroudtopia", new[] { Item("winmm.dll", "shroudtopia.dll"), Item("shroudtopia.dll"), Item("shroudtopia.json", "{}"), Item("mods/basics_mod/mod.json", mod) }),
            ("ShroudForge", new[] { Item("winmm.dll", "shroudforge/"), Item("dbghelp.dll", "shroudforge/ EML_CONSOLE"), Item("shroudforge/version.json"), Item("mods/sf-survival/mod.json", mod) }),
            ("EML", new[] { Item("dbghelp.dll", "EML_CONSOLE") }),
            ("Kiln", new[] { Item("dinput8.dll"), Item("kiln/kiln.json") }),
        })
        {
            EslException e = Check.Fails(ExitCode.InvalidPackage, () => Installer.PreviewInstall(test.Install, Packages.Zip(items)), name);
            Check.That(e is OtherLoaderPackageException && e.Message.StartsWith($"Das ist ein Paket für {name}, nicht für ESL Loader. Entpacke es in den Ordner", StringComparison.Ordinal), e.Message);
            Check.Equal(name is "EML" or "ShroudForge", e.Message.Contains("Spieldateien"), name);
        }
        // A mod in Lua, as EML and ShroudForge have them.
        EslException lua = Check.Fails(ExitCode.InvalidPackage, () => Installer.PreviewInstall(test.Install, Packages.Zip(new[] { Item("mods/x/mod.json", mod), Item("mods/x/src/mod.lua") })));
        Check.That(lua.Message.Contains("„X“ ist keine Mod für Shroudtopia"), lua.Message);
        EslException two = Check.Fails(ExitCode.InvalidPackage, () => Installer.PreviewInstall(test.Install, Packages.Zip(new[] { Item("mods/a/mod.json", mod), Item("mods/b/mod.json", mod) })));
        Check.That(two.Message.Contains("mehrere Mods: a, b"), two.Message);
        Check.Equal(before, test.Snapshot());
    }

    /// <summary>A single mod for Shroudtopia, as people really pack it: backslashes, no folder "mods", an id with a space.</summary>
    [Test(2)]
    public static void AClassicModMayBePackedDifferently()
    {
        byte[] dll = FakeDll.Build(new[] { "CreateModInstance" });
        TestInstall test = new TestInstall().WithLoader();
        test.Write("shroudtopia.json", """{"mods": {"Flight Mod": {"speed": 2}}}""");
        OperationReport report = test.Add(new[]
        {
            new ZipItem("flight_mod\\mod.json", Packages.Text("""{"id": "Flight Mod", "name": "Glider Flight", "version": "1.0.0", "author": "Jemand"}""")),
            new ZipItem("flight_mod\\bin\\flight_mod.dll", dll), new ZipItem("LICENSE", Packages.Text("x")),
        });
        Manifest manifest = ModStore.Find(test.Install, "flight_mod")!;
        Check.Equal("bin/flight_mod.dll", manifest.EntryFile);
        Check.That(manifest.Replaces.Single() == "Flight Mod" && manifest.Authors.Single() == "Jemand" && report.Notes.Contains("Wird nicht installiert: LICENSE"));
        Check.Equal(2L, Documents.Read(test.PathOf("esl/config/_vorlage/flight_mod/settings.json"), null).Root!.Number("speed"));
        // The path checks run on the changed name.
        foreach (string name in new[] { "x\\..\\..\\mod.json", "\\x\\mod.json", "x\\con.txt" })
            Check.Fails(ExitCode.InvalidPackage, () => test.Add(new[] { new ZipItem(name, dll) }), name);
        Check.Fails(ExitCode.InvalidPackage, () => test.Add(new[] { new ZipItem("x\\a.txt", dll), new ZipItem("x/a.txt", dll) }));
    }

    /// <summary>An id is only a word: another mod with the same one is no update. An older version needs a yes.</summary>
    [Test(2)]
    public static void AnotherModWithTheSameIdIsRefused()
    {
        TestInstall test = new TestInstall().WithLoader();
        ZipItem[] Classic(string name, string version, string author) => new[]
        {
            new ZipItem("minimap_mod/mod.json", Packages.Text($$"""{"id": "minimap_mod", "name": "{{name}}", "version": "{{version}}", "authors": ["{{author}}"]}""")),
            new ZipItem("minimap_mod/minimap_mod.dll", FakeDll.Build(new[] { "CreateModInstance" }, version)),
        };
        // Our own package says that it continues the old one.
        test.Add(Classic("Embervale Minimap", "0.4.46", "Jemand"));
        test.Add(Packages.FromExample("esl.mod.minimap.json"));
        string before = test.Snapshot();
        EslException e = Check.Fails(ExitCode.DependencyOrConflict, () => test.Add(Classic("Embervale Minimap", "0.4.47", "Jemand")));
        Check.That(e.Message.Contains("„Embervale Minimap“ 0.4.47 von Jemand") && e.Message.Contains(ModStore.Find(test.Install, "minimap_mod")!.Name), e.Message);
        Check.Equal(before, test.Snapshot());

        test.Add(Packages.Mod("eins", "2.0.0", m => m["authors"] = new JsonArray("A", "B")));
        Check.Fails(ExitCode.DependencyOrConflict, () => test.Add(Packages.Mod("eins", "3.0.0", m => m["authors"] = new JsonArray("C"))));
        Check.Fails(ExitCode.DependencyOrConflict, () => test.Add(Packages.Mod("eins", "3.0.0", m => m["name"] = "Andere")));
        test.Add(Packages.Mod("eins", "3.0.0", m => m["authors"] = new JsonArray("B")));

        string older = Packages.Zip(Packages.Mod("eins", "2.5.0"));
        Check.Fails(ExitCode.Usage, () => Installer.Install(test.Install, older));
        (int code, JsonObject json) = Output.Esl(test, "install", older);
        Check.That(code == (int)ExitCode.Usage && json.Text("error").Contains("--older"), json.Text("error"));
        Check.Equal(0, Output.Esl(test, "install", older, "--older").Code);
        Check.Equal("2.5.0", ModStore.Find(test.Install, "eins")!.Version.ToString());
    }

    [Test(2)]
    public static void SizeBombIsRefusedBeforeUnpacking()
    {
        string path = Path.Combine(TestFolder.New("zip"), "bomb.zip");
        using (System.IO.Compression.ZipArchive zip = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Create))
        {
            byte[] block = new byte[1024 * 1024];
            using Stream stream = zip.CreateEntry("zeros.bin").Open();
            for (long written = 0; written <= Package.MaxBytes; written += block.Length)
                stream.Write(block);
        }
        Check.That(new FileInfo(path).Length < 4 * 1024 * 1024);
        Stopwatch watch = Stopwatch.StartNew();
        Check.Fails(ExitCode.InvalidPackage, () => Package.Open(path));
        Check.That(watch.ElapsedMilliseconds < 2000);
    }

    [Test(2)]
    public static void LinkedFoldersAreNotTouched()
    {
        TestInstall test = new TestInstall().WithLoader();
        string outside = TestFolder.New("outside");
        // A junction needs no rights; mklink is part of the command interpreter.
        Directory.CreateDirectory(test.PathOf("esl"));
        string script = Path.Combine(outside, "link.bat");
        File.WriteAllText(script, $"@mklink /J \"{test.PathOf("esl\\mods")}\" \"{outside}\" >nul\r\n");
        using (Process process = Process.Start(new ProcessStartInfo("cmd.exe", $"/d /c \"{script}\"") { CreateNoWindow = true, UseShellExecute = false })!)
            process.WaitForExit();
        Check.That(SafeNames.IsLink(test.PathOf("esl/mods")), "junction made");
        Check.Fails(ExitCode.ForeignFileInTheWay, () => test.Add(Packages.Mod("a_mod", "1.0.0")));
        Check.Equal("link.bat", string.Join(",", Core.Files.List(outside)));
        Directory.Delete(test.PathOf("esl/mods"));
    }

    [Test(2)]
    public static void SecondOperationGetsExit13AndTouchesNothing()
    {
        TestInstall test = Prepared();
        string zip = Packages.Zip(Version2());
        CutAt(Journal.StepOldMoved, () => test.Add(Version2()));
        string between = test.Snapshot();
        FileLock holder = FileLock.TryAcquire(test.Install.State("operation.lock"), TimeSpan.Zero)!;
        foreach (string[] args in new[] { new[] { "install", zip }, new[] { "uninstall", "a_mod" }, new[] { "rollback" }, new[] { "import", "a_mod" }, new[] { "start", "--no-mods" } })
            Check.Equal(13, Output.Esl(test, args).Code, args[0]);
        Check.Equal(between, TestFolder.Snapshot(test.Folder, f => !f.StartsWith("esl/staging/", StringComparison.Ordinal) && !f.EndsWith("operation.lock", StringComparison.Ordinal)));
        Check.That(File.Exists(test.Install.State("journal.json")), "nobody else rolls back");
        holder.Dispose();
        Check.Equal(0, Output.Esl(test, "install", zip).Code);
        Check.Equal("2.0.0", Ledger.Read(test.Install).VersionOf("a_mod"));
    }

    [Test(2)]
    public static void RefusesWhileTheProgramOfThisFolderRuns()
    {
        TestInstall test = Prepared().WithRealProgram(0, 0);
        test.Add(Version2());
        OldProfiles.Write(test, "vanilla", "Vanilla");
        ProcessIdentity process = ConsoleSignal.StartHidden(test.Install.ExePath, test.Folder);
        try
        {
            string before = TestFolder.Snapshot(test.PathOf("esl/mods"));
            Check.Fails(ExitCode.GameRunning, () => test.Add(Version2()));
            Check.Fails(ExitCode.GameRunning, () => Installer.Uninstall(test.Install, "a_mod"));
            Check.Fails(ExitCode.GameRunning, () => Installer.Rollback(test.Install, null));
            Check.Equal(before, TestFolder.Snapshot(test.PathOf("esl/mods")));
            Check.Equal(12, Output.Esl(test, "profile", "use", "standard").Code);
            // The settings of a profile may be in use.
            Check.Fails(ExitCode.GameRunning, () => Profiles.Delete(test.Install, "vanilla"));
            Check.Equal("", Profiles.RemoveTemplates(test.Install));
            Check.Equal(2, Profiles.List(test.Install).Count);
        }
        finally
        {
            Process.GetProcessById(process.Pid).Kill();
        }
    }

    [Test(2)]
    public static void PreviewChangesNothingAndNamesConflicts()
    {
        TestInstall test = Prepared();
        string before = test.Snapshot();
        OperationReport report = Installer.PreviewInstall(test.Install, Packages.Zip(Version2()));
        Check.Equal(before, test.Snapshot());
        Check.That(report.Changes.Contains(new PlannedChange("esl/mods/a_mod/old.txt", "entfernt")));
        Check.That(report.Changes.Contains(new PlannedChange("esl/mods/a_mod/new.txt", "neu")));
        Check.That(report.Changes.Contains(new PlannedChange("esl/mods/a_mod/a_mod.dll", "ersetzt")));
        Check.That(report.Changes.Contains(new PlannedChange("esl/mods/a_mod/mine.txt", "bleibt")));

        test.Write("powrprof.dll", "x");
        test.Write("plugins/AutolootCoop.dll", "x");
        report = Installer.PreviewInstall(test.Install, Packages.Zip(Packages.FromExample("esl.mod.json")));
        Check.That(report.Warnings.Any(w => w.Contains("AutolootCoop")), string.Join("|", report.Warnings));
        EslException e = Check.Fails(ExitCode.DependencyOrConflict, () => Installer.PreviewInstall(new TestInstall(Side.Server).Install, Packages.Zip(Packages.FromExample("esl.mod.json"))));
        Check.That(e.Message.Contains("„Loot-Magnet-Server“"), "names the package for the server");
        e = Check.Fails(ExitCode.DependencyOrConflict, () => Installer.PreviewInstall(new TestInstall(Side.Server).Install, Packages.Zip(Packages.FromExample("esl.mod.minimap.json"))));
        Check.That(!e.Message.Contains("Loot-Magnet"), e.Message);
    }

    [Test(2)]
    public static void LoaderPackageHasToFitTheSide()
    {
        TestInstall client = new(), server = new(Side.Server);
        EslException e = Check.Fails(ExitCode.DependencyOrConflict, () => server.Add(Packages.NewLoader(Side.Client)));
        Check.That(e.Message.Contains("für das Spiel") && e.Message.Contains("„-server“"), e.Message);
        e = Check.Fails(ExitCode.DependencyOrConflict, () => client.Add(Packages.NewLoader(Side.Server)));
        Check.That(e.Message.Contains("für den Server") && e.Message.Contains("„-client“"), e.Message);
        Check.That(!File.Exists(client.PathOf("dinput8.dll")) && !File.Exists(server.PathOf("dinput8.dll")), "nothing was written");
        client.Add(Packages.Loader(1));                      // before 0.11.0 one package fits both
        server.Add(Packages.Loader(1));
        Check.Equal("0.11.0", client.Add(Packages.NewLoader(Side.Client)).NewVersion);
        Check.Equal("0.11.0", server.Add(Packages.NewLoader(Side.Server)).NewVersion);
        Check.That(File.Exists(client.PathOf("esl/loader/overlay/esl_overlay.dll")) && !Directory.Exists(server.PathOf("esl/loader/overlay")));
    }

    [Test(2)]
    public static void LoaderPackageIsCheckedByHashAndName()
    {
        TestInstall test = new();
        Check.Fails(ExitCode.InvalidPackage, () => test.Add(Packages.Loader(0, "Other")));
        Check.Fails(ExitCode.InvalidPackage, () => test.Add(Packages.Loader().Append(new ZipItem("esl/loader/more.dll", Packages.Text("x")))));
        Check.Fails(ExitCode.InvalidPackage, () => test.Add(Packages.Loader().Select(i => i.Name == "esl/loader/foreign.json" ? i with { Data = Packages.Text("{}") } : i)));
        string zip = Packages.Zip(Packages.Loader(6).Where(i => !i.Name.EndsWith(".sha256.txt", StringComparison.Ordinal)));
        string sums = Path.ChangeExtension(zip, ".sha256.txt");
        File.WriteAllText(sums, $"{new string('0', 64)}  paket.zip\n");
        Check.Fails(ExitCode.InvalidPackage, () => Installer.Install(test.Install, zip));
        Check.That(!Directory.Exists(test.PathOf("esl/loader")) && !File.Exists(test.PathOf("dinput8.dll")));
        File.WriteAllText(sums, $"{Core.Files.Sha256(zip)}  paket.zip\n");
        Check.Equal("0.9.6", Installer.Install(test.Install, zip).NewVersion);
        OperationReport report = test.Add(Packages.Loader(7));
        Check.Equal("0.9.7", report.NewVersion);
        Check.Equal(ProxyState.Ours, Proxy.StateOf(test.Install));
        Check.Equal("standard", Profiles.List(test.Install).Single().Id);
        Check.That(ModeSwitch.Read(test.Install) is { On: true, Profile: "standard" }, "installed means on");
    }

    [Test(2)]
    public static void ANewModIsSwitchedOnAndAnUpdateLeavesTheSwitch()
    {
        TestInstall test = new TestInstall().WithLoader();
        OperationReport report = test.Add(Packages.Mod("a_mod", "1.0.0"));
        Check.That(report.Notes.Contains("„Test a_mod“ ist im Profil „Standard“ eingeschaltet.") && IsOn("a_mod"), string.Join("|", report.Notes));
        Profiles.SetEnabled(test.Install, "standard", "a_mod", false);
        report = test.Add(Packages.Mod("a_mod", "1.1.0"));
        Check.That(!IsOn("a_mod") && !report.Notes.Any(n => n.Contains("eingeschaltet")), "an update leaves the switch");

        // "Off" is a choice of the user, and he is told about it.
        ModeSwitch.SwitchOff(test.Install, "cli");
        report = test.Add(Packages.Mod("b_mod", "1.0.0"));
        Check.That(IsOn("b_mod") && !ModeSwitch.Read(test.Install).On && Proxy.StateOf(test.Install) == ProxyState.Off);
        Check.That(report.Notes.Contains("Mods sind gerade insgesamt ausgeschaltet."), string.Join("|", report.Notes));

        // Removed and installed again counts as new, in the profile that is active now.
        Installer.Uninstall(test.Install, "a_mod");
        test.Add(Packages.Mod("a_mod", "1.1.0"));
        Check.That(IsOn("a_mod"));

        bool IsOn(string mod) => Profiles.Require(test.Install, "standard").IsEnabled(mod);
    }

    [Test(2)]
    public static void AConflictingModStaysOffAndSaysWhy()
    {
        TestInstall test = new TestInstall().WithLoader();
        test.Add(Packages.FromExample("esl.mod.json"));
        OperationReport report = test.Add(Packages.Mod("other_loot", "1.0.0", m => m["groups"] = new JsonArray("autoloot")));
        Check.That(report.Warnings.Any(w => w.StartsWith("„Test other_loot“ wurde nicht eingeschaltet.", StringComparison.Ordinal) && w.Contains("Enshrouded Loot Magnet")), string.Join("|", report.Warnings));
        Profile profile = Profiles.Require(test.Install, "standard");
        Check.That(profile.IsEnabled("loot_mod") && !profile.IsEnabled("other_loot"));
        Check.Equal(ModStatusKind.Off, StatusReader.Read(test.Install).Mods.Single(m => m.Id == "other_loot").Kind);
    }

    /// <summary>The mod first, the loader later, and a package copied by hand before there was any profile.</summary>
    [Test(2)]
    public static void AnyOrderOfInstallingEndsWithEverythingOn()
    {
        TestInstall test = new();
        test.Add(Packages.Mod("a_mod", "1.0.0"));
        Check.That(ModeSwitch.Read(test.Install) is { On: true, Profile: "standard" });
        Check.That(StatusReader.Read(test.Install).Mods.Single() is { Text: "Pausiert", Detail: "Der ESL Loader ist noch nicht eingerichtet." });
        test.WithLoader();
        Check.Equal("Startet mit dem Spiel", StatusReader.Read(test.Install).Mods.Single().Text);

        TestInstall byHand = new();
        foreach (ZipItem file in Packages.Mod("b_mod", "1.0.0"))
            byHand.Write("esl/mods/b_mod/" + file.Name, file.Data);
        byHand.WithLoader();
        Check.That(StatusReader.Read(byHand.Install).Mods.Single() is { Id: "b_mod", Text: "Startet mit dem Spiel" });
    }

    /// <summary>The loader may be there without us knowing it: extracted by hand, or switched off.</summary>
    [Test(2)]
    public static void OnlyAMissingLoaderIsReported()
    {
        TestInstall test = new(Side.Server);
        Check.That(test.Add(Packages.ServerMod()).Warnings.Contains(Installer.LoaderIsMissing));
        foreach (ZipItem file in Packages.NewLoader(Side.Server))
            test.Write(file.Name, file.Data);
        Check.That(!test.Add(Packages.ServerMod("2.1.1")).Warnings.Contains(Installer.LoaderIsMissing));
        ModeSwitch.SwitchOff(test.Install, "cli");
        Check.That(Proxy.StateOf(test.Install) == ProxyState.Off && !test.Add(Packages.ServerMod("2.1.2")).Warnings.Contains(Installer.LoaderIsMissing));
    }

    /// <summary>The package to be extracted into the server folder: installed by us it is the same, and one over the other is an update.</summary>
    [Test(2)]
    public static void PackageForExtractingInstallsLikeAnyOther()
    {
        TestInstall flat = new TestInstall(Side.Server).WithLoader(), server = new TestInstall(Side.Server).WithLoader();
        flat.Add(Packages.ServerMod());
        OperationReport report = server.Add(Packages.InPlace(Packages.ServerMod("2.0.0"), "loot_mod_server"));
        Check.That(report is { Mod: "loot_mod_server", NewVersion: "2.0.0" } && Profiles.Active(server.Install)!.IsEnabled("loot_mod_server"));
        Check.Equal("2.0.0", server.Add(Packages.InPlace(Packages.ServerMod(), "loot_mod_server")).OldVersion);
        Check.Equal(string.Join("|", Core.Files.List(flat.PathOf("esl/mods"))), string.Join("|", Core.Files.List(server.PathOf("esl/mods"))));
        Check.Equal("loot_mod_server", string.Join(",", ModStore.Load(server.Install).Select(m => m.Id)));

        // Extracted by hand and then updated here: the settings stay.
        TestInstall byHand = new TestInstall(Side.Server).WithLoader();
        foreach (ZipItem file in Packages.InPlace(Packages.ServerMod(), "loot_mod_server"))
            byHand.Write(file.Name, file.Data);
        new ServerPermissions(byHand.Install, "standard").Disable(ServerPermissions.Everyone);
        byHand.Add(Packages.InPlace(Packages.ServerMod("2.1.1"), "loot_mod_server"));
        Check.That(ModStore.Find(byHand.Install, "loot_mod_server")!.Version.ToString() == "2.1.1" && !new ServerPermissions(byHand.Install, "standard").ForEveryone().IsActive);
    }

    [Test(2)]
    public static void BundledLoaderIsFoundByItsName()
    {
        string folder = TestFolder.New("pakete"), before = BundledLoader.Folder;
        try
        {
            BundledLoader.Folder = Path.Combine(folder, "missing");
            Check.Equal(null, BundledLoader.Find(Side.Client));
            BundledLoader.Folder = folder;
            foreach (string name in new[] { "ESL-Loader-v0.9.12-client.zip", "ESL-Loader-v0.10.0-client.zip", "ESL-Loader-v0.9.0-server.zip", "Enshrouded-Loot-Magnet-Server-v2.1.0-esl.zip", "ESL-Loader-vx-client.zip", "Other-v9.0.0-client.zip" })
                File.Copy(Packages.Zip(Packages.Loader(12)), Path.Combine(folder, name));
            Check.Equal("ESL-Loader-v0.10.0-client.zip", Path.GetFileName(BundledLoader.Find(Side.Client)));
            Check.Equal("ESL-Loader-v0.9.0-server.zip", Path.GetFileName(BundledLoader.Find(Side.Server)));

            TestInstall client = new(), server = new TestInstall(Side.Server).WithLoader();
            Check.That(!BundledLoader.IsNewer(client.Install), "nothing is installed yet");
            Installer.Install(client.Install, BundledLoader.Find(Side.Client)!);
            Check.That(BundledLoader.IsNewer(client.Install), "0.10.0 is more than 0.9.12");
            ModeSwitch.SwitchOff(client.Install, "cli");
            Check.That(BundledLoader.IsNewer(client.Install), "also if it is switched off");
            Check.That(!BundledLoader.IsNewer(server.Install), "the same version");
        }
        finally
        {
            BundledLoader.Folder = before;
        }
    }

    [Test(2)]
    public static void OffSwitchRenamesOrUsesModeFile()
    {
        TestInstall test = new TestInstall().WithLoader();
        ModeSwitch.UseProfile(test.Install, "standard", "cli");
        ModeSwitch.SwitchOff(test.Install, "cli");
        Check.Equal(ProxyState.Off, Proxy.StateOf(test.Install));
        test.Add(Packages.Loader(1));
        Check.Equal(ProxyState.Off, Proxy.StateOf(test.Install), "an update does not switch it on");
        Check.Equal(0, Verifier.Run(test.Install).Count);
        ModeSwitch.UseProfile(test.Install, "standard", "cli");
        Check.Equal(ProxyState.Ours, Proxy.StateOf(test.Install));

        test.Write("dinput8-chain.ini", "; comment\r\n[Chain]\r\n; off.dll\r\ncreative.dll ; Creative Mode\r\n..\\x.dll\r\n[Other]\r\nno.dll\r\n");
        Check.Equal("creative.dll", string.Join(",", Proxy.ChainedDlls(test.Install)));
        ModeSwitch.SwitchOff(test.Install, "cli");
        Check.Equal(ProxyState.Ours, Proxy.StateOf(test.Install), "foreign chained DLLs keep running");
        Check.That(!ModeSwitch.Read(test.Install).On);
    }

    [Test(2)]
    public static void ManipulatedJournalIsNotFollowed()
    {
        TestInstall test = Prepared();
        test.Write("save.dat", "important");
        test.Write("esl/state/journal.json", """
            {"schema":1,"operation":"install","mod":"a_mod","staging":"x","backup":"y","step":"staged","startedAt":"2026-12-24T11:58:10Z",
             "targets":[{"path":"save.dat","had":false,"new":"new"}],"created":["save.dat"]}
            """);
        Check.Fails(ExitCode.InternalError, () => Operation.Begin(test.Install));
        Check.Equal("important", test.Read("save.dat"));
    }
}
