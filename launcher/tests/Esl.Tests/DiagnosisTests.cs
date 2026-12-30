using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Esl.Core;

namespace Esl.Tests;

public static class DetectionTests
{
    private const string Owner = "76561190000000001";

    /// <summary>Steam folder with two libraries, client in one, server in the other. The vdf does not name the server.</summary>
    private static (string Steam, string Library) Steam()
    {
        string steam = TestFolder.New("steam"), library = TestFolder.New("library");
        Put(steam, "steamapps/libraryfolders.vdf", $$"""
            "libraryfolders"
            {
            	"0"
            	{
            		"path"		"{{steam.Replace("\\", "\\\\")}}"
            		"apps"
            		{
            			"228980"		"1"
            		}
            	}
            	"1"
            	{
            		"path"		"{{library.Replace("\\", "\\\\")}}"
            		"label"		""
            		"apps"
            		{
            			"1203620"		"123"
            		}
            	}
            }
            """);
        Put(library, "steamapps/appmanifest_1203620.acf", Acf("1203620", "Enshrouded", "27410447", "4"));
        Put(library, "steamapps/appmanifest_2278520.acf", Acf("2278520", "EnshroudedServer", "27410843", "1026"));
        Put(library, "steamapps/common/Enshrouded/enshrouded.exe", "x");
        Put(library, "steamapps/common/EnshroudedServer/enshrouded_server.exe", "x");
        return (steam, library);
    }

    private static void Put(string root, string relative, string text)
    {
        string path = Core.Files.Join(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private static string Acf(string app, string folder, string build, string flags) =>
        $"\"AppState\"\n{{\n\t\"appid\"\t\t\"{app}\"\n\t\"StateFlags\"\t\t\"{flags}\"\n\t\"installdir\"\t\t\"{folder}\"\n\t\"buildid\"\t\t\"{build}\"\n\t\"LastOwner\"\t\t\"{Owner}\"\n\t\"UserConfig\"\n\t{{\n\t}}\n}}\n";

    [Test(8)]
    public static void ClientAndServerFromCopiedFiles()
    {
        (string steam, string library) = Steam();
        List<SteamInstall> found = Core.Steam.Find(steam);
        Check.Equal(2, found.Count);
        Check.Equal(new SteamInstall(Side.Client, Path.Combine(library, "steamapps", "common", "Enshrouded"), "27410447", true), found[0]);
        Check.Equal(new SteamInstall(Side.Server, Path.Combine(library, "steamapps", "common", "EnshroudedServer"), "27410843", false), found[1]);
        Check.Equal("27410447", Installation.Open(found[0].Folder, TestFolder.New("data")).Build);

        (int code, string text, string error) = Output.Run(TestFolder.New("data"), "detect", "--steam-path", steam);
        Check.Equal(0, code);
        Check.That(text.Contains("27410447") && text.Contains("27410843") && text.Contains("noch nicht fertig"));
        Check.That(!(text + error).Contains(Owner));
        (code, text, error) = Output.Run(TestFolder.New("data"), "status", "--side", "server", "--steam-path", steam, "--json");
        Check.Equal(0, code);
        Check.That(text.Contains("27410843") && !(text + error).Contains(Owner));
        Check.That(!Directory.Exists(Path.Combine(found[1].Folder, "esl")), "looking creates nothing");
        Check.Equal(3, Output.Run(TestFolder.New("data"), "detect", "--steam-path", TestFolder.New("empty")).Code);
    }

    /// <summary>The loader reads the same cases (TestSteamBuild in tests/core_test.cpp).</summary>
    [Test(8)]
    public static void BuildNumberIsFoundLikeInTheLoader()
    {
        JsonArray cases = (JsonArray)JsonNode.Parse(File.ReadAllBytes(Path.Combine(Sources.Repository, "tests", "fixtures", "game-build.json")))!;
        List<string> wrong = new();
        foreach (JsonObject item in cases.OfType<JsonObject>())
        {
            string root = TestFolder.New("build"), folder = Core.Files.Join(root, item.Text("install"));
            Put(folder, item.Text("side") == "server" ? "enshrouded_server.exe" : "enshrouded.exe", "not a program");
            foreach ((string path, JsonNode? text) in item.Object("files")!)
                Put(root, path, text!.GetValue<string>());
            string build = Installation.Open(folder, TestFolder.New("data")).Build;
            if (build != item.Text("build"))
                wrong.Add($"{item.Text("name")}: {build}");
        }
        Check.Equal("", string.Join("\n", wrong));
    }

    [Test(8)]
    public static void DamagedSteamFilesAreNoError()
    {
        (string steam, string library) = Steam();
        Put(library, "steamapps/appmanifest_1203620.acf", "\"AppState\" { \"installdir\" \"..\\\\..\\\\x\" ");
        Check.Equal(Side.Server, Core.Steam.Find(steam).Single().Side);
        foreach (string text in new[] { "", "}", "{", "\"", "\"a\"", "\"libraryfolders\" { \"0\" {", "\"a\" { \"b\" \"\\" })
        {
            VdfNode.Parse(text);
            Put(steam, "steamapps/libraryfolders.vdf", text);
            Core.Steam.Find(steam);
        }
    }
}

public static class DiagnosisTests
{
    [Test(8)]
    public static void NothingPlantedLeavesThePc()
    {
        string steam = TestFolder.New("steam");
        Directory.CreateDirectory(Path.Combine(steam, "config"));
        File.WriteAllText(Path.Combine(steam, "config", "loginusers.vdf"), """
            "users" { "76561190000000077" { "AccountName" "geheimerlogin" "PersonaName" "Käpt'n Blaubart" } }
            """);
        TestInstall test = new TestInstall(Side.Server, "27410843").WithLoader();
        test.Add(Packages.FromExample("esl.mod.server.json"));
        test.Write("enshrouded_server.json", """
            {"name": "Omas Höhle", "ip": "203.0.113.9", "queryPort": 15637, "password": "altesPw",
             "userGroups": [{"name": "Admin", "password": "Streng+Geheim"}, {"name": "Gast", "password": "x9!"}]}
            """);
        const string key = "0x1122334455667788", noEntry = "0x2233445566778899";
        ServerPermissions permissions = new(test.Install, "standard");
        permissions.Enable(key);
        permissions.Set(key, null, new Dictionary<string, double?>(), "Tante Erna");
        permissions.SetLabel(noEntry, "Onkel Paul");
        test.Write("esl/data/loot_mod_server/seen_players.json", """
            {"schema": 1, "players": [{"key": "0x99aabbccddeeff00", "slot": 2, "rights": 15, "first": "2026-12-24T12:00:00Z", "last": "2026-12-24T12:00:00Z", "online": true}]}
            """);
        string user = Environment.UserName, computer = Environment.MachineName;
        string[] planted =
        {
            "76561190000000077", "geheimerlogin", "Käpt'n Blaubart", "Omas Höhle", "203.0.113.9", "198.51.100.23", "2001:db8::17", "fe80::1", "altesPw", "Streng+Geheim", "x9!",
            key, "1122334455667788", "1234605616436508552", "Tante Erna", noEntry, "Onkel Paul", "0x99aabbccddeeff00", "99AABBCCDDEEFF00", "76561190000000123", "[U:1:12345678]", "STEAM_0:1:12345", "erna@example.org",
            @"C:\Users\somebody", "C:/Users/somebody", user, computer, test.Folder,
        };
        test.Write("esl/logs/esl-20261224.log", string.Join("\r\n", planted.Select(p => $"2026-12-24T12:00:00Z info [core] <{p}> connected")) + "\r\nversion 0.9.0, build 27410843, 12:34:56\r\n");
        test.Write("esl/logs/other.txt", "not on the list");
        test.Write("esl/state/session.json", Documents.ToBytes(new JsonObject { ["schema"] = 1, ["path"] = test.Folder, ["user"] = user }));

        string zip = Path.Combine(TestFolder.New("diag"), "bericht.zip");
        (int code, string text, string error) = Output.Run(test.DataRoot, "diag", zip, "--install", test.Folder, "--steam-path", steam);
        Check.Equal(0, code, error);
        StringBuilder all = new(text + error);
        List<string> names = new();
        using (ZipArchive archive = ZipFile.OpenRead(zip))
        {
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                names.Add(entry.FullName);
                using StreamReader reader = new(entry.Open(), Encoding.UTF8);
                all.Append(entry.FullName).Append('\n').Append(reader.ReadToEnd());
            }
        }
        string content = all.ToString();
        foreach (string secret in planted)
            Check.That(!content.Contains(secret, StringComparison.OrdinalIgnoreCase), "still there: " + secret);
        Check.That(!content.Contains("somebody"));
        Check.That(content.Contains("version 0.9.0, build 27410843, 12:34:56"), "useful parts stay");
        Check.That(names.Contains("logs/esl-20261224.log") && names.Contains("uebersicht.txt") && names.Contains("state/ledger.json"));
        Check.That(!names.Any(n => n.Contains("enshrouded_server") || n.Contains("seen_players") || n.Contains("loot_server_settings") || n.Contains("other.txt")), string.Join(" ", names));
        Console.WriteLine($"      {planted.Length} planted values, {names.Count} files: {string.Join(", ", names)}");
    }
}

public static class CliTests
{
    [Test(8)]
    public static void WrongCommandLinesChangeNothing()
    {
        TestInstall test = new TestInstall().WithLoader();
        string before = test.Snapshot();
        foreach (string[] args in new[]
        {
            new[] { "x" }, new[] { "profile" }, new[] { "profile", "x" }, new[] { "profile", "use" }, new[] { "profile", "use", "gone" }, new[] { "profile", "use", "standard", "more" },
            new[] { "profile", "use", "standard", "--dry-run" }, new[] { "install" }, new[] { "install", "gone.zip" }, new[] { "uninstall", "gone" }, new[] { "mod", "enable", "gone" },
            new[] { "start", "--no-mods", "--profile", "standard" }, new[] { "stop" }, new[] { "kill", "--confirm" }, new[] { "quarantine", "release", "loot_mod" }, new[] { "status", "--unknown", "1" }, new[] { "foreign", "undo" },
        })
        {
            (int code, JsonObject json) = Output.Esl(test, args);
            Check.Equal(2, code, string.Join(" ", args));
            Check.That(json.Text("error").EndsWith('.'), json.Text("error"));
        }
        Check.Equal(before, test.Snapshot());
        Check.Equal(2, Output.Run(test.DataRoot).Code);
        Check.Equal(3, Output.Run(test.DataRoot, "status", "--install", TestFolder.New("empty")).Code);
        Check.That(Output.Run(test.DataRoot, "--help") is { Code: 0 } help && help.Out.Contains("uebernehmen") == false && help.Out.Contains("übernehmen"));
    }

    [Test(8)]
    public static void VerifyReportsDamage()
    {
        TestInstall test = new TestInstall().WithLoader();
        test.Add(Packages.Mod("a_mod", "1.0.0", null, new ZipItem("a.txt", Packages.Text("a"))));
        Check.Equal(0, Output.Esl(test, "verify").Code);
        test.Write("esl/mods/a_mod/a.txt", "b");
        Check.Equal(4, Output.Esl(test, "verify").Code);
        test.Write("dinput8.dll", FakeDll.Build(new[] { "DirectInput8Create" }, "other", true, "Other"));
        Check.Equal(6, Output.Esl(test, "verify").Code);

        // Copied by hand: nothing is recorded, but dinput8.dll alone does nothing.
        test = new TestInstall();
        test.Write("dinput8.dll", Packages.Loader().First(f => f.Name == "dinput8.dll").Data);
        (int code, JsonObject json) = Output.Esl(test, "verify");
        Check.Equal(4, code);
        Check.Equal("esl/loader/esl_core.dll: fehlt", json.Texts("messages").Single());
        test.WithLoader();
        Check.Equal(0, Output.Esl(test, "verify").Code);
        File.Delete(test.PathOf("esl/loader/esl_core.dll"));
        Check.Equal(1, Verifier.Run(test.Install).Count, "said once");
    }

    [Test(8)]
    public static void WhatIsNoPackageGetsItsOwnText()
    {
        TestInstall test = new();
        string zip = Packages.Zip(Packages.Loader()), folder = Path.GetDirectoryName(zip)!;
        (int code, JsonObject json) = Output.Esl(test, "install", folder);
        Check.That(code == 2 && json.Text("error") == "Das ist ein Ordner. Bitte die Zip-Datei selbst angeben, nicht entpackt.", json.Text("error"));
        string file = Path.Combine(folder, "loot_mod.dll");
        File.WriteAllText(file, "MZ");
        (code, json) = Output.Esl(test, "install", file);
        Check.That(code == 4 && json.Text("error") == "Paket abgelehnt: Das ist keine Zip-Datei. Bitte die Zip-Datei selbst angeben, nicht entpackt.", json.Text("error"));
        foreach (int length in new[] { 0, 300 })
        {
            File.WriteAllBytes(file, File.ReadAllBytes(zip)[..length]);
            (code, json) = Output.Esl(test, "install", file);
            Check.That(code == 4 && json.Text("error").Contains("beschädigt oder unvollständig"), json.Text("error"));
        }
    }

    [Test(8)]
    public static void SameVersionAgainSaysSo()
    {
        const string text = "Diese Version ist schon installiert. Alle Dateien stimmen.";
        TestInstall test = new();
        string loader = Packages.Zip(Packages.Loader()), mod = Packages.Zip(Packages.Mod("a_mod", "1.0.0"));
        foreach (string zip in new[] { loader, mod })
        {
            Check.That(!Says("install", zip), "first time");
            Check.That(Says("install", zip, "--dry-run") && Says("install", zip));
        }
        ModeSwitch.SwitchOff(test.Install, "cli");
        Check.That(Says("install", loader, "--dry-run"), "also if it is switched off");
        test.Write("esl/mods/a_mod/a_mod.dll", "x");
        Check.That(!Says("install", mod, "--dry-run"), "a changed file is replaced");

        bool Says(params string[] args) => Output.Esl(test, args).Json.Texts("messages").Contains(text);
    }

    [Test(8)]
    public static void ProfilesNameMissingMods()
    {
        TestInstall test = new TestInstall().WithLoader();
        test.Add(Packages.FromExample("esl.mod.json"));
        List<string> list = Output.Esl(test, "profile", "list").Json.Texts("messages");
        Check.Equal("* standard: Standard (loot_mod)", string.Join("|", list));
        Check.Equal(1, Output.Esl(test, "profile", "use", "standard").Json.Texts("messages").Count);
        Installer.Uninstall(test.Install, "loot_mod");
        Check.Equal("* standard: Standard (loot_mod (nicht installiert))", string.Join("|", Output.Esl(test, "profile", "list").Json.Texts("messages")));
        (int code, JsonObject json) = Output.Esl(test, "profile", "use", "standard");
        Check.That(code == 0 && json.Texts("messages")[0] == "Nicht installiert: loot_mod.", string.Join("|", json.Texts("messages")));
    }

    [Test(8)]
    public static void SwitchedOffShroudtopiaLoadsNothing()
    {
        TestInstall test = new TestInstall().WithLoader();
        test.Write("shroudtopia.dll", "x");
        test.Write("winmm.dll", "shroudtopia.dll");
        test.Write("shroudtopia.json", """{"active": true}""");
        Check.Equal("Shroudtopia (shroudtopia): an. Lädt Mods aus dem Ordner „mods“.", Line());
        Check.Equal(0, Output.Esl(test, "foreign", "shroudtopia-off", "--allow-foreign-edit").Code);
        Check.Equal("Shroudtopia (shroudtopia): aus. Lädt Mods aus dem Ordner „mods“.", Line());
        Check.Equal(0, ForeignScanner.Scan(test.Install).StillActive().Count);
        string zip = Path.Combine(TestFolder.New("diag"), "bericht.zip");
        Diagnosis.Export(test.Install, zip, null);
        using ZipArchive report = ZipFile.OpenRead(zip);
        using StreamReader reader = new(report.GetEntry("uebersicht.txt")!.Open());
        string text = reader.ReadToEnd();
        Check.That(text.Contains("Fremd: Shroudtopia (winmm.dll), inaktiv"), text);

        string Line() => Output.Esl(test, "foreign", "list").Json.Texts("messages")[0];
    }

    [Test(8)]
    public static void NoEnglishInCommonMessages()
    {
        TestInstall test = new(build: "x");
        (_, JsonObject json) = Output.Esl(test, "status");
        Check.That(json.Texts("messages")[0] == "Spiel, Build unbekannt" && json.Object("data")!.Text("build") == "unknown", json.Texts("messages")[0]);

        string folder = TestFolder.New("errors"), gone = Path.Combine(folder, "it's gone", "x.txt");
        Check.Equal($"Kein Zugriff auf „{folder}“.", TextOf(folder));
        Check.Equal($"„{gone}“ wurde nicht gefunden.", TextOf(gone));
        Check.Equal($"„{Path.Combine(folder, "x.txt")}“ wurde nicht gefunden.", TextOf(Path.Combine(folder, "x.txt")));
        Check.Equal("Kein Zugriff.", FileErrors.TextOf(new UnauthorizedAccessException("no")));
        Check.Equal("other", FileErrors.TextOf(new IOException("other")));

        static string TextOf(string path)
        {
            try
            {
                File.ReadAllBytes(path);
                return "";
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return FileErrors.TextOf(e);
            }
        }
    }

    [Test(8)]
    public static void QuarantineIsReleasedThroughTheModeFile()
    {
        TestInstall test = new TestInstall().WithLoader();
        test.Write("esl/state/quarantine.json", $$"""{"schema": 1, "mods": [{"id": "loot_mod", "sha256": "{{new string('a', 64)}}", "reason": "crash_in_start", "since": "2026-12-24T12:00:09Z"}]}""");
        string before = test.Read("esl/state/quarantine.json");
        (int code, JsonObject json) = Output.Esl(test, "quarantine", "release", "loot_mod");
        Check.Equal(0, code, json.Text("error"));
        Check.Equal(before, test.Read("esl/state/quarantine.json"), "belongs to the core");
        Check.Equal("loot_mod", Documents.Require(test.PathOf("esl/state/mode.json"), "mode").Texts("clearQuarantine").Single());
    }

    [Test(8)]
    public static void LockedSetIsListedAndReleased()
    {
        TestInstall test = new TestInstall().WithLoader();
        test.Add(Packages.FromExample("esl.mod.json"));
        Check.Equal(2, Output.Esl(test, "quarantine", "release", "loot_mod").Code, "nothing is locked");
        test.LockSet("loot_mod");
        (_, JsonObject json) = Output.Esl(test, "quarantine", "list");
        Check.That(json.Texts("messages").Single().StartsWith("Die jetzige Auswahl von Mods ist gesperrt.", StringComparison.Ordinal), json.Texts("messages").Single());
        Profiles.SetEnabled(test.Install, "standard", "loot_mod", false);
        (_, json) = Output.Esl(test, "quarantine", "list");
        Check.That(json.Texts("messages").Single().StartsWith("Eine andere Auswahl von Mods ist gesperrt.", StringComparison.Ordinal), json.Texts("messages").Single());
        Check.That(json.Object("data")!.Flag("setLocked") && !json.Object("data")!.Flag("activeSetLocked", true));
        Check.Equal(2, Output.Esl(test, "quarantine", "release", "other_mod").Code, "not installed");
        Check.Equal(0, Output.Esl(test, "quarantine", "release", "loot_mod").Code);
        Check.That(ModeSwitch.IsReleaseWaiting(test.Install));
    }
}
