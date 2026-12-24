using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using System.Windows.Input;
using Esl.Core;
using Esl.ViewModels;

namespace Esl.Tests;

/// <summary>One test or more for every defect that the independent review of the launcher found.</summary>
public static class RegressionTests
{
    private const string Imported = "esl/config/beide/a_mod/settings.json";

    /// <summary>A mod that takes over one block of the old settings.</summary>
    private static List<ZipItem> WithImport(string version) => Packages.Mod("a_mod", version, m => m["imports"] = new JsonArray(new JsonObject
    {
        ["kind"] = "json-block", ["from"] = "shroudtopia.json", ["pointer"] = "/mods/a_mod", ["to"] = "config/settings.json",
    }));

    /// <summary>The profile has a folder for the mod, so the import adds a file to it.</summary>
    private static TestInstall ReadyForImport()
    {
        TestInstall test = new TestInstall().WithLoader();
        test.Write("shroudtopia.json", """{"mods": {"a_mod": {"x": 1}}}""");
        test.Write("esl/config/beide/a_mod/other.txt", "x");
        return test;
    }

    private static string StartWithoutMods(TestInstall test) => new GameStart(test.Install, "cli") { OpenUri = _ => { } }.WithoutMods();

    private static void Click(Command command) => ((ICommand)command).Execute(null);

    private static void Link(string at, string to)
    {
        string script = Path.Combine(TestFolder.New("script"), "link.bat");
        File.WriteAllText(script, $"@mklink /J \"{at}\" \"{to}\" >nul\r\n");
        using Process process = Process.Start(new ProcessStartInfo("cmd.exe", $"/d /c \"{script}\"") { CreateNoWindow = true, UseShellExecute = false })!;
        process.WaitForExit();
        Check.That(SafeNames.IsLink(at), "junction made");
    }

    // --- "Vanilla" ---

    [Test(5)]
    public static void ChainedDllIsNamedAndNotVanilla()
    {
        TestInstall test = new TestInstall().WithLoader();
        test.Write("dinput8-chain.ini", "[Chain]\r\ncreative.dll\r\n");
        string text = StartWithoutMods(test);
        Check.Equal(ProxyState.Ours, Proxy.StateOf(test.Install));
        Check.That(!text.Contains("Vanilla") && text.Contains("Fremde Loader sind noch aktiv: creative.dll"), text);
    }

    [Test(5)]
    public static void SwitchedOffForeignModIsNamedAndNotVanilla()
    {
        TestInstall test = new TestInstall().WithLoader();
        test.Write("greeneye/auto-loot/mod.json", """{"enabled": false}""");
        Check.That(ForeignScanner.Scan(test.Install).Hits.Single() is { Active: false });
        string text = StartWithoutMods(test);
        Check.That(!text.Contains("Vanilla") && !text.Contains("noch aktiv") && text.Contains("ausgeschaltet"), text);
    }

    // --- taking back a cut-off installation ---

    [Test(2)]
    public static void TakingBackKeepsAFileThatTheUserMade()
    {
        TestInstall test = ReadyForImport();
        InstallTests.CutAt(Journal.StepStaged, () => test.Add(WithImport("1.0.0")));
        test.Write(Imported, "from the user");
        Operation.Begin(test.Install).Dispose();
        Check.Equal("from the user", test.Read(Imported));
    }

    [Test(2)]
    public static void TakingBackKeepsAnImportThatWasChangedSince()
    {
        TestInstall test = ReadyForImport();
        InstallTests.CutAt(Journal.StepNewMoved, () => test.Add(WithImport("1.0.0")));
        Check.That(File.Exists(test.PathOf(Imported)));
        test.Write(Imported, "changed by the user");
        Operation.Begin(test.Install).Dispose();
        Check.Equal("changed by the user", test.Read(Imported));
        Check.That(!File.Exists(test.PathOf("esl/config/_vorlage/a_mod/settings.json")), "the unchanged one goes");
    }

    [Test(2)]
    public static void TargetThatAppearsDuringTheImportStays()
    {
        TestInstall test = ReadyForImport();
        string zip = Packages.Zip(WithImport("1.0.0"));
        Journal.StepReached = step =>
        {
            if (step == Journal.StepOldMoved)
                test.Write(Imported, "from somebody else");
        };
        try
        {
            Check.Fails(ExitCode.RolledBack, () => Installer.Install(test.Install, zip));
        }
        finally
        {
            Journal.StepReached = null;
        }
        Check.Equal("from somebody else", test.Read(Imported));
        Check.That(!Directory.Exists(test.PathOf("esl/mods/a_mod")));
    }

    // --- a cut-off installation is found at the start ---

    private static (TestInstall Test, string Before) CutOff()
    {
        TestInstall test = new TestInstall().WithLoader();
        test.Add(Packages.Mod("a_mod", "1.0.0"));
        string before = test.Snapshot();
        InstallTests.CutAt(Journal.StepOldMoved, () => test.Add(Packages.Mod("a_mod", "2.0.0")));
        return (test, before);
    }

    [Test(2)]
    public static void EveryCommandTakesACutOffInstallationBackFirst()
    {
        foreach (string[] args in new[] { new[] { "status" }, new[] { "verify" }, new[] { "mod", "list" } })
        {
            (TestInstall test, string before) = CutOff();
            (int code, JsonObject json) = Output.Esl(test, args);
            Check.Equal(0, code, args[0]);
            Check.That(json.Texts("messages")[0].Contains("unterbrochene Installation wurde zurückgenommen"), json.ToJsonString());
            Check.That(json.Object("data")!.Text("recovered").Length > 0);
            Check.Equal(before, test.Snapshot(), args[0]);
            Check.That(Output.Esl(test, args).Json.Object("data")!["recovered"] == null, "said once");
        }
    }

    [Test(2)]
    public static void CutOffInstallationIsNamedWhileItCannotBeTakenBack()
    {
        (TestInstall test, string before) = CutOff();
        using (FileLock.TryAcquire(test.Install.State("operation.lock"), TimeSpan.Zero))
        {
            (int code, JsonObject json) = Output.Esl(test, "status");
            Check.Equal(0, code);
            Check.That(json.Texts("messages")[0].Contains("nicht abgeschlossen") && json.Object("data")!.Text("pending").Contains("nicht abgeschlossen"), json.ToJsonString());
        }
        Check.Equal(0, Output.Esl(test, "status").Code);
        Check.Equal(before, test.Snapshot());
    }

    [Test(9)]
    public static void WindowTakesACutOffInstallationBackAndSaysSo() => UiThread.Run(async () =>
    {
        (TestInstall test, string before) = CutOff();
        TestWindow window = await TestWindow.Open(test);
        window.Says("unterbrochene Installation wurde zurückgenommen", Tone.Attention);
        Check.Equal(before, test.Snapshot());
        Check.Equal("a_mod", window.Shell.Mods.Rows.Single().Id);
    });

    [Test(9)]
    public static void WindowNamesACutOffInstallationWhileTheGameRuns() => UiThread.Run(async () =>
    {
        (TestInstall test, _) = CutOff();
        test.WithRealProgram(-1, 0);
        ConsoleSignal.StartHidden(test.Install.ExePath, test.Folder);
        try
        {
            TestWindow window = await TestWindow.Open(test);
            Check.That(window.Shell.Mods.NotReady.Contains("nicht abgeschlossen") && window.Shell.Mods.NotReady.Contains("läuft noch"), window.Shell.Mods.NotReady);
            ServerTests.KillLeftOver(test);
            await window.Shell.PollAsync();
            await window.Shell.Settled();
            window.Says("unterbrochene Installation wurde zurückgenommen", Tone.Attention);
            Check.Equal("a_mod", window.Shell.Mods.Rows.Single().Id);
        }
        finally
        {
            ServerTests.KillLeftOver(test);
        }
    });

    // --- categories of the server ---

    /// <summary>Another administrator saves between the click and the moment the file is free.</summary>
    private static async Task ClickWhileAnotherOneSaves(TestInstall server, TestWindow window, CategoryRow row, Action<JsonObject> other)
    {
        string path = server.PathOf("esl/config/dedicated-server/loot_mod_server/loot_server_settings.json");
        for (int attempt = 0; attempt < 10; ++attempt)
        {
            using (FileLock.ForFile(path))
            {
                Click(row.ToggleCommand);
                await Task.Delay(150);
                JsonObject root = Documents.Require(path, "loot_server_settings");
                other(root);
                Core.Files.WriteAtomic(path, Documents.ToBytes(root));
            }
            await window.Shell.Settled();
            if (window.Shell.Message == null)
                return;
        }
        Check.That(false, "always busy: " + window.Shell.Message!.Text);
    }

    [Test(6)]
    public static void TwoAdministratorsChangeDifferentCategories() => UiThread.Run(async () =>
    {
        const string player = "0x0123456789abcdef";
        TestInstall server = WindowTests.Server();
        ServerPermissions permissions = new(server.Install, "dedicated-server");
        permissions.Enable(player, true, new[] { "ground_pickables" });
        TestWindow window = await TestWindow.Open(server);
        PermissionsViewModel page = window.Shell.Permissions;
        await window.Show(page);
        await ClickWhileAnotherOneSaves(server, window, page.Categories.First(c => c.Id == "world_chests"),
            root => root.Object("limits")!["categories"] = new JsonArray("ground_pickables", "mined_drops", "enemy_corpses", "world_chests"));
        Check.Equal("ground_pickables,mined_drops,enemy_corpses", string.Join(",", permissions.Limits().Categories));
        await ClickWhileAnotherOneSaves(server, window, page.SelectedPlayer!.Categories.First(c => c.Id == "world_chests"),
            root => root.Object("players")!.Object(player)!["categories"] = new JsonArray("ground_pickables", "enemy_corpses"));
        Check.Equal("ground_pickables,enemy_corpses,world_chests", string.Join(",", permissions.Players().Single().Categories));
    });

    // --- packages in the window ---

    [Test(9)]
    public static void PackageThatWasExchangedAfterThePreviewIsNotInstalled() => UiThread.Run(async () =>
    {
        TestInstall test = new TestInstall().WithLoader();
        TestWindow window = await TestWindow.Open(test);
        PackagesViewModel packages = window.Shell.Packages;
        string zip = Packages.Zip(Packages.Mod("a_mod", "1.0.0"));
        window.Desktop.Package = zip;
        await window.Show(packages);
        await window.Press(packages, nameof(packages.OpenCommand));
        File.Copy(Packages.Zip(Packages.Mod("other_mod", "9.9.9")), zip, overwrite: true);
        await window.Press(packages.Plan!, nameof(PlanViewModel.ExecuteCommand));
        Check.Equal(0, ModStore.Load(test.Install).Count);
        window.Says("seit der Vorschau geändert", Tone.Problem);
        Check.That(packages.Plan is { IsPreview: true, Title: "Test other_mod 9.9.9" }, "the preview of the new content");
        await window.Press(packages.Plan!, nameof(PlanViewModel.ExecuteCommand));
        Check.Equal("other_mod", ModStore.Load(test.Install).Single().Id);
    });

    [Test(9)]
    public static void DoubleClickOnInstallKeepsTheWayBack() => UiThread.Run(async () =>
    {
        TestInstall test = new TestInstall().WithLoader();
        test.Add(Packages.Mod("a_mod", "1.0.0"));
        TestWindow window = await TestWindow.Open(test);
        PackagesViewModel packages = window.Shell.Packages;
        window.Desktop.Package = Packages.Zip(Packages.Mod("a_mod", "2.0.0"));
        await window.Show(packages);
        await window.Press(packages, nameof(packages.OpenCommand));
        Command install = packages.Plan!.ExecuteCommand;
        Click(install);
        Check.That(!install.CanExecute(null), "the button is off while it works");
        Click(install);
        await window.Shell.Settled();
        Check.Equal(3, Backups.List(test.Install).Count);
        await window.Press(packages, nameof(packages.UndoCommand));
        Command yes = window.Shell.Question!.YesCommand;
        Click(yes);
        Click(yes);
        await window.Shell.Settled();
        Check.Equal("1.0.0", Ledger.Read(test.Install).VersionOf("a_mod"));
        Check.Equal(4, Backups.List(test.Install).Count);
    });

    [Test(9)]
    public static void DoubleClickStartsAndCreatesOnce() => UiThread.Run(async () =>
    {
        TestInstall test = WindowTests.Client();
        TestWindow window = await TestWindow.Open(test);
        ShellViewModel shell = window.Shell;
        foreach (Command command in new[] { shell.StartCommand, shell.StartWithoutModsCommand })
        {
            window.Desktop.Opened.Clear();
            Click(command);
            Click(command);
            await shell.Settled();
            Check.Equal(1, window.Desktop.Opened.Count);
        }
        await window.Show(shell.ProfileList);
        int before = shell.ProfileList.Rows.Count;
        shell.ProfileList.NewName = "Neu";
        Click(shell.ProfileList.CreateCommand);
        Click(shell.ProfileList.CreateCommand);
        await shell.Settled();
        Command copy = shell.ProfileList.Rows[0].CopyCommand;
        Click(copy);
        Click(copy);
        await shell.Settled();
        Check.Equal(before + 2, shell.ProfileList.Rows.Count);
    });

    // --- damaged ledger ---

    [Test(2)]
    public static void DamagedLedgerIsReplacedByTheLastGoodOne()
    {
        TestInstall test = new TestInstall().WithLoader();
        test.Add(Packages.Mod("a_mod", "1.0.0", null, new ZipItem("old.txt", Packages.Text("old"))));
        string good = test.Read("esl/state/ledger.json");
        test.Write("esl/state/ledger.json", "{\"schema\": 1, \"fil");
        (int code, JsonObject json) = Output.Esl(test, "status");
        Check.Equal(0, code);
        Check.That(json.Texts("messages").Any(m => m.Contains("ledger.json")), json.ToJsonString());
        Check.That(Output.Esl(test, "verify").Json.ToJsonString().Contains("esl/state/ledger.json"));
        Check.Equal(0, Output.Esl(test, "diag", Path.Combine(TestFolder.New("diag"), "bericht.zip")).Code);
        Check.That(StartWithoutMods(test).StartsWith("Vanilla", StringComparison.Ordinal));
        Check.Equal(ProxyState.Off, Proxy.StateOf(test.Install));
        Check.That(test.Read("esl/state/ledger.json") != good, "looking and starting do not write it");

        test.Add(Packages.Mod("a_mod", "2.0.0"));
        Check.That(!File.Exists(test.PathOf("esl/mods/a_mod/old.txt")), "still known as our file");
        Check.Equal("{\"schema\": 1, \"fil", test.Read("esl/state/ledger.json.bad"));
        Check.Equal(0, Verifier.Run(test.Install).Count);
        Installer.Rollback(test.Install, "a_mod");
        Check.Equal("old", test.Read("esl/mods/a_mod/old.txt"));
    }

    [Test(2)]
    public static void DamagedLedgerWithoutACopyCanBeRepairedByInstalling()
    {
        TestInstall test = new TestInstall().WithLoader();
        test.Add(Packages.Mod("a_mod", "1.0.0"));
        test.Write("esl/state/ledger.json", "");
        File.Delete(Path.Combine(test.Install.PrivateDirectory, "ledger.json"));
        (int code, JsonObject json) = Output.Esl(test, "status");
        Check.Equal(0, code);
        Check.That(json.Texts("messages").Any(m => m.Contains("ledger.json") && m.Contains("noch einmal")), json.ToJsonString());
        Check.That(StartWithoutMods(test).StartsWith("Vanilla", StringComparison.Ordinal));
        test.Add(Packages.Loader());
        test.Add(Packages.Mod("a_mod", "1.0.0"));
        Check.Equal(0, Verifier.Run(test.Install).Count);
        Installer.Uninstall(test.Install, "a_mod");
        Installer.Uninstall(test.Install, "loader");
        Check.That(!Directory.Exists(test.PathOf("esl/mods/a_mod")) && !Directory.Exists(test.PathOf("esl/loader")));
    }

    [Test(2)]
    public static void NewerLedgerIsReadAndNeverWritten()
    {
        TestInstall test = new TestInstall().WithLoader();
        test.Write("esl/state/ledger.json", test.Read("esl/state/ledger.json").Replace("\"schema\": 1", "\"schema\": 2"));
        string before = test.Snapshot();
        Check.Equal(0, Output.Esl(test, "status").Code);
        EslException e = Check.Fails(ExitCode.InternalError, () => test.Add(Packages.Mod("a_mod", "1.0.0")));
        Check.That(e.Message.Contains("neueren Version"), e.Message);
        Check.Equal(before, test.Snapshot());
    }

    [Test(9)]
    public static void WindowStaysUsableWithADamagedLedger() => UiThread.Run(async () =>
    {
        TestInstall test = WindowTests.Client();
        TestWindow window = await TestWindow.Open(test);
        test.Write("esl/state/ledger.json", "");
        await window.Press(window.Shell, nameof(ShellViewModel.RefreshCommand));
        Check.That(window.Shell is { HasMessage: false, CanStart: true }, window.Shell.Message?.Text);
        Check.That(window.Shell.Mods.Notices.Any(n => n.Text.Contains("ledger.json")));
        await window.Show(window.Shell.Packages);
        Check.Equal(3, window.Shell.Packages.Installed.Count);
        await window.Press(window.Shell, nameof(ShellViewModel.StartWithoutModsCommand));
        Check.Equal(1, window.Desktop.Opened.Count);
    });

    // --- reset of a profile ---

    [Test(4)]
    public static void ResetWithAnOpenFileChangesNothing()
    {
        TestInstall test = WindowTests.Client();
        const string open = "esl/config/beide/minimap_mod/settings.json";
        test.Write("esl/config/beide/loot_mod/loot_settings.json", """{"a": 1}""");
        test.Write(open, """{"b": 1}""");
        Profiles.SetEnabled(test.Install, "beide", "loot_mod", false);
        string before = test.Snapshot();
        using (new FileStream(test.PathOf(open), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            EslException e = Check.Fails(ExitCode.RolledBack, () => Profiles.Reset(test.Install, "beide"));
            Check.That(e.Message.Contains("nicht zurückgesetzt"), e.Message);
        }
        Check.Equal(before, test.Snapshot());
        Profiles.Reset(test.Install, "beide");
        Check.That(!File.Exists(test.PathOf(open)) && Profiles.Require(test.Install, "beide").IsEnabled("loot_mod"));
    }

    [Test(4)]
    public static void ResetWithALockedProfilePutsTheSettingsBack()
    {
        TestInstall test = WindowTests.Client();
        test.Write("esl/config/beide/loot_mod/loot_settings.json", """{"a": 1}""");
        string before = test.Snapshot();
        using (FileLock.ForFile(test.PathOf("esl/profiles/beide.json")))
            Check.Fails(ExitCode.RolledBack, () => Profiles.Reset(test.Install, "beide"));
        Check.Equal(before, test.Snapshot());
    }

    // --- build of a copy outside Steam ---

    [Test(8)]
    public static void BuildOfACopyOutsideSteam()
    {
        Check.Equal("27410843", BuildOf("enshrouded_server.exe", 22924232, 1797334266));
        Check.Equal("27410447", BuildOf("enshrouded.exe", 35510216, 1797334255));
        Check.Equal(Installation.UnknownBuild, BuildOf("enshrouded.exe", 35510216, 1797334256));
        Check.Equal(Installation.UnknownBuild, BuildOf("enshrouded.exe", 35510217, 1797334255));
        Check.Equal(Installation.UnknownBuild, BuildOf("enshrouded.exe", 22924232, 1797334266));

        static string BuildOf(string exe, long size, uint time)
        {
            string path = Path.Combine(TestFolder.New("copy"), exe);
            byte[] header = new byte[0x200];
            BinaryPrimitives.WriteUInt16LittleEndian(header, 0x5A4D);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0x3C), 0x118);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0x118), 0x4550);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0x118 + 8), time);
            using (FileStream stream = File.Create(path))
            {
                stream.Write(header);
                stream.SetLength(size);
            }
            string build = Installation.Open(Path.GetDirectoryName(path)!, TestFolder.New("data")).Build;
            File.Delete(path);
            return build;
        }
    }

    // --- export of cave trails ---

    [Test(3)]
    public static void ExportOfNewTrailsCanBeTakenBack()
    {
        TestInstall test = WindowTests.Client();
        test.Write("mods/minimap_mod/mod.json", "{}");
        test.Write("esl/data/minimap_mod/cave_trails/w1.bin", "EMCAVE01\u0001\0\0\0");
        test.Write("esl/data/minimap_mod/cave_trails/w2.bin", "EMCAVE01\u0001\0\0\0");
        LegacyExport.Run(test.Install);
        test.Write("mods/minimap_mod/cave_trails/w2.bin", "the old mod went on writing");
        Check.Equal("mods/minimap_mod/cave_trails/w1.bin", string.Join(",", ForeignEdits.Undo(test.Install)));
        Check.Equal("cave_trails/w2.bin,mod.json", string.Join(",", Core.Files.List(test.PathOf("mods/minimap_mod"))));
    }

    // --- diagnosis ---

    private static string Exported(TestInstall test, string? steamPath)
    {
        string zip = Path.Combine(TestFolder.New("diag"), "bericht.zip");
        Diagnosis.Export(test.Install, zip, steamPath);
        using ZipArchive archive = ZipFile.OpenRead(zip);
        using StreamReader reader = new(archive.GetEntry("logs/esl-server.log")!.Open(), Encoding.UTF8);
        return reader.ReadToEnd();
    }

    [Test(8)]
    public static void LongLogStartsWithAWholeLine()
    {
        TestInstall test = new TestInstall(Side.Server, "27410843").WithLoader();
        const int limit = 2 * 1024 * 1024;
        string rest = "Mustermann\\AppData\r\nnext line\r\n";
        test.Write("esl/logs/esl-server.log", "0000000000\r\nC:\\Users\\Erika " + rest + new string('a', limit - rest.Length));
        string text = Exported(test, null);
        Check.That(text.StartsWith("next line\r\n", StringComparison.Ordinal), text[..40]);
    }

    [Test(8)]
    public static void NamesInJsonAndOtherFormsAreReplaced()
    {
        string steam = TestFolder.New("steam");
        Directory.CreateDirectory(Path.Combine(steam, "config"));
        File.WriteAllText(Path.Combine(steam, "config", "loginusers.vdf"), "\"users\" { \"76561190000000077\" { \"AccountName\" \"geheimerlogin\" \"PersonaName\" \"Kaept\\\"n Blau\" } }");
        TestInstall test = new TestInstall(Side.Server, "27410843").WithLoader();
        test.Write("enshrouded_server.json", """{"name": "Omas Höhle \"Eins\"", "password": "ab\"c\\d9"}""");
        test.Write("esl/logs/esl-server.log", string.Join("\n",
            """1 "Omas H\u00f6hle \"Eins\"" """, """2 "Omas Höhle \"Eins\"" """, """3 "Omas H\u00F6hle \u0022Eins\u0022" """, """4 "Kaept\"n Blau" """, """5 "ab\"c\\d9" """,
            "6 key=1122334455667788", "7 key: \"99aabbccddeeff00\"", "8 snapshot 0011223344556677", @"9 /c/Users/maxmuster/x and \\SERVER7\Users\maxmuster\x",
            "10 steamid=76561190000000124_ U:1:12345678"));
        string text = Exported(test, steam);
        foreach (string secret in new[] { "Eins", "Kaept", "Blau", "d9", "1122334455667788", "99aabbccddeeff00", "maxmuster", "76561190000000124", "12345678" })
            Check.That(!text.Contains(secret, StringComparison.OrdinalIgnoreCase), $"{secret} is left in\n{text}");
        Check.That(text.Contains("8 snapshot 0011223344556677"), "numbers of the loader stay");
    }

    // --- settings ---

    [Test(9)]
    public static void SettingIsSavedToTheModThatTheRowShows() => UiThread.Run(async () =>
    {
        TestInstall test = new TestInstall().WithLoader();
        byte[] page = Packages.Text("""{"schema":1,"fields":[{"file":"settings.json","key":"enabled","type":"bool","label":{"de":"An"},"default":true,"live":true}]}""");
        foreach (string id in new[] { "a_mod", "b_mod" })
            test.Add(Packages.Mod(id, "1.0.0", m => m["settings"] = "esl.settings.json", new ZipItem("esl.settings.json", page)));
        TestWindow window = await TestWindow.Open(test);
        SettingsViewModel settings = window.Shell.Settings;
        await window.Show(settings);
        SettingRow row = settings.Fields.Single();
        string shown = settings.SelectedMod!.Id, other = settings.Mods.First(m => m.Id != shown).Id;
        settings.SelectedMod = settings.Mods.First(m => m.Id == other);
        Click(row.ToggleCommand);
        await window.Shell.Settled();
        Check.That(File.Exists(test.PathOf($"esl/config/beide/{shown}/settings.json")) && !File.Exists(test.PathOf($"esl/config/beide/{other}/settings.json")));
    });

    [Test(9)]
    public static void TwoWindowsRememberTheirFolders()
    {
        string data = TestFolder.New("data");
        LauncherSettings first = new(data), second = new(data);
        first.SetFolder(Side.Client, "C:\\A");
        second.SetFolder(Side.Server, "C:\\B");
        LauncherSettings now = new(data);
        Check.Equal("C:\\A", now.FolderOf(Side.Client));
        Check.Equal("C:\\B", now.FolderOf(Side.Server));
        using (FileLock.ForFile(Path.Combine(data, "EnshroudedModloader", "launcher.json")))
            first.RememberSide(Side.Server);
        Check.Equal(Side.Server, first.Side, "a busy file does not stop the switch");
    }

    // --- stop of the server ---

    private static ServerControl RunningServer(TestInstall test)
    {
        ServerControl server = new(test.Install);
        server.Start();
        Stopwatch watch = Stopwatch.StartNew();
        while (server.Phase() != ServerPhase.Running)
        {
            Check.That(watch.Elapsed < TimeSpan.FromSeconds(20), "server does not start");
            Thread.Sleep(50);
        }
        return server;
    }

    [Test(7)]
    public static void HelperThatCannotStartLeavesTheServerStoppable()
    {
        TestInstall test = new TestInstall(Side.Server).WithRealProgram(0, 100);
        try
        {
            ServerControl server = RunningServer(test);
            ConsoleSignal.HelperProgram = Path.Combine(TestFolder.New("empty"), "gone.exe");
            EslException e = Check.Fails(ExitCode.InternalError, () => server.Stop(TimeSpan.FromSeconds(1)));
            Check.That(e.Message.Contains("läuft weiter"), e.Message);
            Check.Equal(ServerPhase.Running, server.Phase());
            ConsoleSignal.HelperProgram = null;
            server.Stop(TimeSpan.FromSeconds(20));
            Check.Equal("1", test.Read("events.txt"));
        }
        finally
        {
            ConsoleSignal.HelperProgram = null;
            ServerTests.KillLeftOver(test);
        }
    }

    [Test(7)]
    public static void HelperThatHangsCountsAsSent()
    {
        TestInstall test = new TestInstall(Side.Server).WithRealProgram(0, 100), hanging = new TestInstall(Side.Server).WithRealProgram(-1, 0);
        TimeSpan limit = ConsoleSignal.HelperLimit;
        string directory = Environment.CurrentDirectory;
        try
        {
            ServerControl server = RunningServer(test);
            // The helper inherits the folder and finds its settings there.
            Environment.CurrentDirectory = hanging.Folder;
            ConsoleSignal.HelperProgram = hanging.Install.ExePath;
            ConsoleSignal.HelperLimit = TimeSpan.FromSeconds(1);
            Stopwatch watch = Stopwatch.StartNew();
            Check.Fails(ExitCode.StopTimedOut, () => server.Stop(TimeSpan.FromSeconds(1)));
            Check.That(watch.Elapsed < TimeSpan.FromSeconds(15), "does not wait for the helper for ever");
            Check.Equal(ServerPhase.Stopping, server.Phase());
            ConsoleSignal.HelperProgram = null;
            Check.Fails(ExitCode.StopTimedOut, () => server.Stop(TimeSpan.FromMilliseconds(200)));
            Check.That(!File.Exists(test.PathOf("events.txt")), "no second signal, because the first may still come");
        }
        finally
        {
            Environment.CurrentDirectory = directory;
            ConsoleSignal.HelperProgram = null;
            ConsoleSignal.HelperLimit = limit;
            ServerTests.KillLeftOver(test);
            ServerTests.KillLeftOver(hanging);
        }
    }

    // --- long paths ---

    [Test(2)]
    public static void PathsBeyond260CharactersWork()
    {
        string parent = Path.Combine(TestFolder.New("lang"), new string('a', 100), new string('b', 100));
        TestInstall test = new(parent: parent);
        test.WithLoader().Add(Packages.Mod("a_mod", "1.0.0"));
        Check.That(test.PathOf("esl/state/ledger.json").Length > 260);
        Check.Equal(0, Output.Esl(test, "verify").Code);
        Check.Equal(0, Output.Esl(test, "profile", "create", "Lang").Code);
        Check.Equal(0, Output.Esl(test, "uninstall", "a_mod").Code);
        string deep = Path.Combine(test.Folder, new string('c', 100));
        Directory.CreateDirectory(deep);
        Check.Equal(deep, Files.FinalPath(deep.ToUpperInvariant()));
    }

    // --- chained DLLs ---

    [Test(2)]
    public static void RemovingTheLoaderNamesTheChainedDlls()
    {
        TestInstall test = new TestInstall().WithLoader();
        test.Write("dinput8-chain.ini", "[Chain]\r\ncreative.dll\r\n");
        Check.That(Installer.PreviewUninstall(test.Install, "loader").Warnings.Any(w => w.Contains("creative.dll")));
        Check.That(Installer.Rollback(test.Install, "loader").Warnings.Any(w => w.Contains("creative.dll")));
        Check.Equal(ProxyState.Missing, Proxy.StateOf(test.Install));
    }

    // --- links ---

    [Test(2)]
    public static void LinkInsideOneModDoesNotBlockTheOthers()
    {
        TestInstall test = new TestInstall().WithLoader();
        test.Add(Packages.Mod("a_mod", "1.0.0", null, new ZipItem("sub/a.txt", Packages.Text("a"))));
        test.Add(Packages.Mod("b_mod", "1.0.0"));
        string outside = TestFolder.New("outside");
        File.WriteAllText(Path.Combine(outside, "a.txt"), "precious");
        Directory.Delete(test.PathOf("esl/mods/a_mod/sub"), true);
        Link(test.PathOf("esl/mods/a_mod/sub"), outside);
        try
        {
            Check.Equal(0, Output.Esl(test, "mod", "list").Code);
            (int code, JsonObject json) = Output.Esl(test, "status");
            Check.Equal(0, code);
            Check.That(json.Texts("messages").Single(m => m.Contains("[a_mod]")).Contains("Verknüpfung") && !json.Texts("messages").Single(m => m.Contains("[b_mod]")).Contains("Verknüpfung"), json.ToJsonString());
            Check.That(Verifier.Run(test.Install).Single() is { Path: "esl/mods/a_mod/sub/a.txt" } finding && finding.Problem.Contains("Verknüpfung"));
            Check.Equal(0, Output.Esl(test, "diag", Path.Combine(TestFolder.New("diag"), "bericht.zip")).Code);
            Check.Equal(0, Output.Esl(test, "uninstall", "b_mod").Code);
            Check.Fails(ExitCode.ForeignFileInTheWay, () => Installer.Uninstall(test.Install, "a_mod"));
            Check.Equal("precious", File.ReadAllText(Path.Combine(outside, "a.txt")));
        }
        finally
        {
            Directory.Delete(test.PathOf("esl/mods/a_mod/sub"));
        }
    }
}
