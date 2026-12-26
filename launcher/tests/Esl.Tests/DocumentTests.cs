using System.Text.Json;
using System.Text.Json.Nodes;
using Esl.Core;

namespace Esl.Tests;

public static class DocumentTests
{
    private static readonly string Examples = Path.Combine(Sources.Contracts, "examples");

    // "esl.mod.minimap" is checked with "esl.mod".
    private static string SchemaOf(string file)
    {
        string name = Path.GetFileNameWithoutExtension(file);
        return name.StartsWith("esl.mod", StringComparison.Ordinal) ? "esl.mod" : name;
    }

    [Test(1)]
    public static void AllExamplesLoadAndWriteBackWithoutLoss()
    {
        string folder = TestFolder.New("examples");
        string[] files = Directory.GetFiles(Examples, "*.json");
        Check.That(files.Length >= 18);
        foreach (string file in files)
        {
            JsonObject original = Documents.ParseObject(File.ReadAllBytes(file));
            original["unbekannt"] = new JsonObject { ["x"] = JsonNode.Parse("[1, 2.50, 1e3, 12345678901234567890, \"ä\\u0000\", null]") };
            Document read = Documents.Classify(original, SchemaOf(file));
            Check.That(read.IsValid, $"{file}: {read.Problem}");
            string copy = Path.Combine(folder, Path.GetFileName(file));
            Documents.Write(copy, SchemaOf(file), read.Root!);
            byte[] written = File.ReadAllBytes(copy);
            Check.That(written[0] == '{', "no BOM");
            JsonObject again = Documents.ParseObject(written);
            Check.That(JsonNode.DeepEquals(original, again), file);
            Check.Equal(original.ToJsonString(), again.ToJsonString());
        }
    }

    [Test(1)]
    public static void AllInvalidExamplesAreRefusedInGerman()
    {
        string[] files = Directory.GetFiles(Path.Combine(Examples, "invalid"), "*.json");
        Check.Equal(14, files.Length);
        foreach (string file in files)
        {
            JsonObject test = Documents.ParseObject(File.ReadAllBytes(file));
            JsonObject document = test.Object("document")!;
            Document result = Documents.Classify(document, test.Text("schemaName"));
            Check.That(!result.IsValid, file);
            Check.That(result.Problem.EndsWith('.') && result.Problem.Contains('„') || result.Problem.Contains("neueren Version"), $"{file}: {result.Problem}");
            Console.WriteLine($"      {Path.GetFileName(file)}: {result.Problem}");
        }
    }

    [Test(1)]
    public static void RulesThatASchemaCannotSay()
    {
        Refused("Startdatei", m => ((JsonObject)m["files"]!).Remove("a_mod.dll"));
        Refused("Einstellungsbeschreibung", m => m["settings"] = "esl.settings.json");
        Refused("abi", m => m.Remove("abi"));
        Refused("doppelt", m => m["files"]!["A_MOD.dll"] = new string('a', 64));
        Refused("Gerätename", m => m["files"]!["nul.txt"] = new string('a', 64));
        Refused("Gerätename", m => m["files"]!["sub/COM1"] = new string('a', 64));
        Refused("Gerätename", m => m["id"] = "con");
        Refused("eigenen Dateiliste", m => m["files"]![Manifest.FileName] = new string('a', 64));
        Refused("zulässige Form", m => m["id"] = "a_mod\n");

        static void Refused(string expected, Action<JsonObject> change)
        {
            JsonObject root = Packages.ManifestOf("a_mod", "1.0.0", "a_mod.dll");
            root["files"]!["a_mod.dll"] = new string('a', 64);
            Check.That(Manifest.TryCreate(root, out string none) != null, none);
            change(root);
            Check.That(Manifest.TryCreate(root, out string problem) == null, "accepted: " + expected);
            Check.That(problem.Contains(expected, StringComparison.OrdinalIgnoreCase), problem);
        }
    }

    [Test(1)]
    public static void NewerSchemaIsReadButNeverWritten()
    {
        TestInstall test = new TestInstall().WithLoader();
        test.Write("esl/state/mode.json", """{"schema": 2, "mode": "profile", "profile": "standard"}""");
        Check.That(!ModeSwitch.Read(test.Install).On, "a newer mode.json counts as off");
        Check.Fails(ExitCode.InternalError, () => ModeSwitch.UseProfile(test.Install, "standard", "cli"));
        Check.That(test.Read("esl/state/mode.json").Contains("\"schema\": 2"));
    }

    [Test(1)]
    public static void DamagedFileIsKeptOnceAsBad()
    {
        TestInstall test = new TestInstall().WithLoader();
        test.Write("esl/state/mode.json", "{ first");
        ModeSwitch.UseProfile(test.Install, "standard", "cli");
        test.Write("esl/state/mode.json", "{ second");
        ModeSwitch.UseProfile(test.Install, "standard", "cli");
        Check.Equal("{ first", test.Read("esl/state/mode.json.bad"));
        Check.That(ModeSwitch.Read(test.Install) is { On: true, Profile: "standard" });
    }

    [Test(1)]
    public static void ModeOffForMissingDamagedOrWithoutProfile()
    {
        TestInstall test = new();
        Check.That(!ModeSwitch.Read(test.Install).On);
        foreach (string text in new[] { "", "[]", "{\"schema\":1,\"mode\":\"profile\"}", "{\"schema\":1,\"mode\":\"profile\",\"profile\":\"../x\"}", "{\"schema\":1,\"schema\":1,\"mode\":\"off\"}" })
        {
            test.Write("esl/state/mode.json", text);
            Check.That(!ModeSwitch.Read(test.Install).On, text);
        }
    }

    /// <summary>The loader reads the same cases (test_mode_file in tests/fakegame_test.py).</summary>
    [Test(1)]
    public static void ModeFileMeansTheSameAsForTheLoader()
    {
        JsonArray cases = (JsonArray)JsonNode.Parse(File.ReadAllBytes(Path.Combine(Sources.Repository, "tests", "fixtures", "mode.json")))!;
        TestInstall test = new TestInstall().WithLoader();
        List<string> wrong = new();
        foreach (JsonObject item in cases.OfType<JsonObject>())
        {
            string text = item.Text("text"), name = item.Text("name");
            test.Write("esl/state/mode.json", text);
            LoadMode before = ModeSwitch.Read(test.Install);
            if (before.On != item.Flag("on") || (before.On && before.Profile != "test"))
                wrong.Add($"{name}: {before}");
            // A release never changes the mode. What it cannot keep, it leaves alone.
            bool isReleased = true;
            try
            {
                ModeSwitch.ReleaseQuarantine(test.Install, "loot_mod", "cli");
            }
            catch (EslException)
            {
                isReleased = false;
            }
            if (ModeSwitch.Read(test.Install) != before || ModeSwitch.IsReleaseWaiting(test.Install) != isReleased
                || (item.Flag("on") && !isReleased) || (!isReleased && test.Read("esl/state/mode.json") != text.TrimStart('\uFEFF')))
                wrong.Add($"{name}: after the release {test.Read("esl/state/mode.json")}");
        }
        Check.Equal("", string.Join("\n", wrong));

        test.Write("esl/state/mode.json", "{ damaged");
        (int code, JsonObject json) = Output.Esl(test, "quarantine", "release", "loot_mod");
        Check.Equal(2, code, "nothing is locked");
        test.Write("esl/state/quarantine.json", $$"""{"schema": 1, "mods": [{"id": "loot_mod", "sha256": "{{new string('a', 64)}}", "reason": "crash_in_start", "since": "2026-12-24T12:00:09Z"}]}""");
        (code, json) = Output.Esl(test, "quarantine", "release", "loot_mod");
        Check.That(code == 1 && json.Text("error").Contains("zuerst ein Profil wählen"), json.Text("error"));
        Check.Equal("{ damaged", test.Read("esl/state/mode.json"));
    }

    [Test(1)]
    public static void ReaderAcceptsBomAndRefusesOtherEncodings()
    {
        Check.Equal(1L, Documents.ParseObject(new byte[] { 0xEF, 0xBB, 0xBF, (byte)'{', (byte)'"', (byte)'a', (byte)'"', (byte)':', (byte)'1', (byte)'}' }).Number("a"));
        try
        {
            Documents.ParseObject(new byte[] { (byte)'{', (byte)'"', 0xE4, (byte)'"', (byte)':', (byte)'1', (byte)'}' });
        }
        catch (JsonException)
        {
            return;
        }
        throw new InvalidOperationException("ANSI text accepted");
    }

    [Test(1)]
    public static void VersionsAndRanges()
    {
        Check.That(VersionRange.Parse(">=0.9.0 <2.0.0").Contains(ModVersion.Parse("0.10.0")));
        Check.That(!VersionRange.Parse(">=0.9.0 <2.0.0").Contains(ModVersion.Parse("2.0.0")));
        Check.That(VersionRange.Parse("=1.2.3").Contains(ModVersion.Parse("1.2.3")));
        Check.That(!VersionRange.Parse(">1.2.3").Contains(ModVersion.Parse("1.2.3")));
        Check.That(VersionRange.Parse("<=1.2.3").Contains(ModVersion.Parse("1.2.3")));
        foreach (string bad in new[] { "", "1.0.0", ">=1.0", ">=1.0.0  <2.0.0", "~1.0.0", ">=1.0.0 " })
            Check.That(!VersionRange.TryParse(bad, out _), $"range <{bad}>");
        foreach (string bad in new[] { "", "1.0", "1.0.0.0", "1.0.a", "-1.0.0", "1..0" })
            Check.That(!ModVersion.TryParse(bad, out _), $"version <{bad}>");
    }
}
