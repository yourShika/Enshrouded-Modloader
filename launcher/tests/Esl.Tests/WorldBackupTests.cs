using System.Text.Json.Nodes;
using Esl.Core;

namespace Esl.Tests;

/// <summary>Backups of the world of a dedicated server, with invented files.</summary>
public static class WorldBackupTests
{
    private const string World = "savegame/world0.ksd";

    private static TestInstall Server(string world = "Welt 1")
    {
        TestInstall test = new(Side.Server);
        test.Write(ServerConfig.FileName, """{"name": "Test", "saveDirectory": "./savegame", "userGroups": [{"name": "Admin", "password": "geheim-1"}]}""");
        test.Write(World, world);
        test.Write("savegame/backup/world0.ksd.backup-0", "vom Server");
        return test;
    }

    private static string BackupFolder(TestInstall test, WorldBackup backup) => Path.Combine(WorldBackups.DirectoryOf(test.Install), backup.Id);

    [Test(21)]
    public static void AutomaticOnesOnlyIfTheWorldHasChanged()
    {
        TestInstall test = Server();
        for (int i = 0; i < 3; ++i)
            Check.Equal("", WorldBackups.BeforeStart(test.Install));
        WorldBackup first = WorldBackups.List(test.Install).Single();
        Check.That(first is { Kind: WorldBackupKind.BeforeStart, Bytes: 6 } && (DateTime.UtcNow - first.At).TotalSeconds < 60);
        Check.Equal("backup.json welt/world0.ksd", string.Join(" ", Core.Files.List(BackupFolder(test, first))));

        WorldBackup own = WorldBackups.Create(test.Install, WorldBackupKind.Manual);
        for (int i = 0; i < 13; ++i)
        {
            test.Write(World, $"Welt {i} neu");
            Check.Equal("", WorldBackups.BeforeStart(test.Install));
        }
        List<WorldBackup> all = WorldBackups.List(test.Install);
        Check.Equal(10, all.Count(b => b.Kind == WorldBackupKind.BeforeStart));
        Check.Equal(own.Id, all.Single(b => b.Kind == WorldBackupKind.Manual).Id);
        Check.Equal("Welt 12 neu", File.ReadAllText(Path.Combine(BackupFolder(test, all[0]), "welt", "world0.ksd")));
        Check.Equal("Welt 12 neu", test.Read(World), "the save in place is not touched");
        WorldBackups.Delete(test.Install, own.Id);
        Check.Fails(ExitCode.Usage, () => WorldBackups.Delete(test.Install, own.Id));
    }

    [Test(21)]
    public static void NothingToSaveIsNoProblem()
    {
        TestInstall test = new(Side.Server);
        Check.Equal("", WorldBackups.BeforeStart(test.Install));
        Check.That(!Directory.Exists(test.PathOf("esl")), "no folder for nothing");
        Check.Fails(ExitCode.Usage, () => WorldBackups.Create(test.Install, WorldBackupKind.Manual));

        // The server folder itself as save folder: gigabytes of game data would be copied.
        test.Write(ServerConfig.FileName, """{"name": "Test", "saveDirectory": "./"}""");
        Check.That(WorldBackups.BeforeStart(test.Install).Contains("nicht in einem eigenen Ordner"), WorldBackups.BeforeStart(test.Install));
        Check.Equal(0, WorldBackups.List(test.Install).Count);
    }

    [Test(21)]
    public static void AFailedBackupIsAWarning()
    {
        TestInstall test = Server();
        using (new FileStream(test.PathOf(World), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            string text = WorldBackups.BeforeStart(test.Install);
            Check.That(text.StartsWith("Der Spielstand wurde vor dem Start nicht gesichert:"), text);
        }
        Check.Equal(0, Directory.GetDirectories(WorldBackups.DirectoryOf(test.Install)).Length, "nothing half is left");
        // Something half from a power cut is not shown and goes with the next backup.
        test.Write("esl/backups/welten/20260101-000000.unfertig/welt/world0.ksd", "halb");
        Check.Equal(0, WorldBackups.List(test.Install).Count);
        WorldBackups.Create(test.Install, WorldBackupKind.Manual);
        Check.Equal(1, Directory.GetDirectories(WorldBackups.DirectoryOf(test.Install)).Length);
    }

    [Test(21)]
    public static void RestoreSavesThePresentStateFirst()
    {
        TestInstall test = Server();
        WorldBackup old = WorldBackups.Create(test.Install, WorldBackupKind.Manual);
        DateTime time = File.GetLastWriteTimeUtc(test.PathOf(World));
        test.Write(World, "Welt 2");
        test.Write("savegame/world1.ksd", "zweite");
        WorldBackup before = WorldBackups.Restore(test.Install, old.Id)!;
        Check.Equal("Welt 1", test.Read(World));
        Check.Equal(time, File.GetLastWriteTimeUtc(test.PathOf(World)));
        Check.Equal("backup/world0.ksd.backup-0 world0.ksd", string.Join(" ", Core.Files.List(test.PathOf("savegame"))));
        Check.Equal(WorldBackupKind.BeforeRestore, before.Kind);
        WorldBackups.Restore(test.Install, before.Id);
        Check.Equal("", WorldBackups.BeforeStart(test.Install));
        Check.Equal(3, WorldBackups.List(test.Install).Count, "this state is saved already");
        Check.Equal("Welt 2zweite", test.Read(World) + test.Read("savegame/world1.ksd"));

        // A damaged backup and one that leads out of the folder change nothing.
        string state = TestFolder.Snapshot(test.PathOf("savegame"));
        File.WriteAllText(Path.Combine(BackupFolder(test, old), "welt", "world0.ksd"), "kaputt");
        Check.Fails(ExitCode.InternalError, () => WorldBackups.Restore(test.Install, old.Id));
        string info = Path.Combine(BackupFolder(test, before), "backup.json");
        File.WriteAllText(info, File.ReadAllText(info).Replace("\"world1.ksd\"", "\"../world1.ksd\""));
        Check.Fails(ExitCode.InvalidPackage, () => WorldBackups.Restore(test.Install, before.Id));
        Check.Fails(ExitCode.Usage, () => WorldBackups.Restore(test.Install, "gibt-es-nicht"));
        Check.Equal(state, TestFolder.Snapshot(test.PathOf("savegame")));
    }

    /// <summary>A restore that fails in the middle must not leave a mixture of two worlds.</summary>
    [Test(21)]
    public static void ARestoreThatFailsChangesNothing()
    {
        TestInstall test = Server();
        test.Write("savegame/a.ksd", "a 1");
        test.Write("savegame/sub/world1.ksd", "zweite 1");
        WorldBackup old = WorldBackups.Create(test.Install, WorldBackupKind.Manual);
        Directory.Delete(test.PathOf("savegame/sub"), recursive: true);
        test.Write("savegame/a.ksd", "a 2");
        test.Write("savegame/later.ksd", "später");
        test.Write(World, "Welt 2");
        string state = TestFolder.Snapshot(test.PathOf("savegame"));
        // Somebody reads the last file to be replaced, then one that has to go.
        foreach (string file in new[] { World, "savegame/later.ksd" })
        {
            using (new FileStream(test.PathOf(file), FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                EslException e = Check.Fails(ExitCode.InternalError, () => WorldBackups.Restore(test.Install, old.Id));
                Check.That(e.Message.Contains("es gilt weiter der bisherige"), e.Message);
            }
            Check.Equal(state, TestFolder.Snapshot(test.PathOf("savegame")), file);
        }

        // Another program is starting the server right now.
        using (FileLock.TryAcquire(Path.Combine(test.Install.PrivateDirectory, "server.json.lock"), TimeSpan.Zero))
        {
            Check.Fails(ExitCode.OtherOperationRunning, () => WorldBackups.Restore(test.Install, old.Id));
            Check.Fails(ExitCode.OtherOperationRunning, () => ServerConfig.SetNumber(test.Install, "slotCount", 3));
        }
        Check.Equal(state, TestFolder.Snapshot(test.PathOf("savegame")));

        // The folder of a saved file does not have to be there.
        WorldBackups.Restore(test.Install, old.Id);
        Check.Equal("Welt 1 a 1 zweite 1", $"{test.Read(World)} {test.Read("savegame/a.ksd")} {test.Read("savegame/sub/world1.ksd")}");
        Check.That(!File.Exists(test.PathOf("savegame/later.ksd")));

        // A list without files would empty the save folder.
        File.WriteAllText(Path.Combine(BackupFolder(test, old), "backup.json"), """{"schema": 1, "kind": "Manual", "files": []}""");
        Check.Fails(ExitCode.InternalError, () => WorldBackups.Restore(test.Install, old.Id));
        Check.Equal("Welt 1", test.Read(World));
    }

    /// <summary>Without readable settings nobody knows where the server keeps the world.</summary>
    [Test(21)]
    public static void NoGuessAboutTheSaveFolder()
    {
        TestInstall test = Server();
        WorldBackup old = WorldBackups.Create(test.Install, WorldBackupKind.Manual);
        test.Write(World, "Welt 2");
        test.Write(ServerConfig.FileName, "{ kaputt");
        Check.That(WorldBackups.BeforeStart(test.Install).Contains("nicht gesichert"), "a start says so");
        Check.Fails(ExitCode.InternalError, () => WorldBackups.Create(test.Install, WorldBackupKind.Manual));
        Check.Fails(ExitCode.InternalError, () => WorldBackups.Restore(test.Install, old.Id));
        Check.Equal("Welt 2", test.Read(World));

        // Only names are compared here. A real try with a whole drive would be dangerous if this rule ever broke.
        foreach (string folder in new[] { Path.GetPathRoot(test.Folder)!, @"Q:\", Path.GetDirectoryName(test.Folder)!, test.Folder, test.PathOf("esl"), WorldBackups.DirectoryOf(test.Install) })
            Check.That(!WorldBackups.IsOwnFolder(test.Install, folder), folder);
        foreach (string folder in new[] { test.PathOf("savegame"), test.Folder + "-welt", test.PathOf("esl-welt") })
            Check.That(WorldBackups.IsOwnFolder(test.Install, folder), folder);
    }

    [Test(21)]
    public static void AStartSavesTheWorldAndNamesBadSettings()
    {
        TestInstall test = Server().WithRealProgram(0, 0).WithLoader();
        try
        {
            string profile = Profiles.Active(test.Install)!.Id;
            Check.Equal(0, Output.Esl(test, "start", "--profile", profile).Code);
            Check.Equal(WorldBackupKind.BeforeStart, WorldBackups.List(test.Install).Single().Kind);
            string world = test.Read(World);
            EslException e = Check.Fails(ExitCode.GameRunning, () => WorldBackups.Restore(test.Install, WorldBackups.List(test.Install)[0].Id));
            Check.That(e.Message.StartsWith("Bitte stoppe zuerst den Server."), e.Message);
            Check.Equal(world, test.Read(World));
            // Saving by hand works while it runs.
            (int code, JsonObject json) = Output.Esl(test, "server", "backup", "create");
            Check.Equal(0, code);
            Check.That(json.Texts("messages").Any(m => m.StartsWith("Der Server läuft.")));
            string id = json.Object("data")!.Object("backup")!.Text("id");
            ServerTests.KillLeftOver(test);

            Check.Equal(2, Output.Esl(test, "server", "backup", "restore", id).Code, "needs --confirm");
            Check.Equal(0, Output.Esl(test, "server", "backup", "restore", id, "--confirm").Code);
            Check.Equal(3, Output.Esl(test, "server", "backup", "list").Json.Object("data")!.Objects("backups").Count());

            test.Write(ServerConfig.FileName, """{"name": "Test", "userGroups": [{"name": "A", "password": "x"}, {"name": "B", "password": "x"}]}""");
            string text = string.Join(" ", new GameStart(test.Install, "cli").WithProfile(profile));
            Check.That(text.Contains("beendet sich vielleicht") && text.Contains("dasselbe Passwort"), text);
        }
        finally
        {
            ServerTests.KillLeftOver(test);
        }
    }
}
