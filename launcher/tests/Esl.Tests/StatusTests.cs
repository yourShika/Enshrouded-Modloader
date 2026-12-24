using System.Text.Json.Nodes;
using Esl.Core;

namespace Esl.Tests;

/// <summary>One test per row of the table in contracts section 6, with a prepared status.json.</summary>
public static class StatusTests
{
    private const long Started = 134113567890123456;
    private static readonly ProcessIdentity Process = new(4242, Started, "enshrouded.exe");

    /// <summary>An installation whose profile was chosen before the prepared process was started.</summary>
    private static TestInstall Prepared(string state, int status, Action<JsonObject>? change = null)
    {
        TestInstall test = new TestInstall().WithLoader();
        test.Add(Packages.FromExample("esl.mod.json"));
        DateTime before = DateTime.FromFileTimeUtc(Started).AddMinutes(-5);
        test.Write("esl/state/mode.json", $$"""{"schema":1,"mode":"profile","profile":"nur-loot","changedAt":"{{before:yyyy-MM-ddTHH:mm:ssZ}}"}""");
        foreach (string file in Directory.GetFiles(test.PathOf("esl/profiles")))
            File.SetLastWriteTimeUtc(file, before);
        JsonObject root = new()
        {
            ["schema"] = 1, ["pid"] = Process.Pid, ["processCreated"] = Process.CreatedText, ["exe"] = "enshrouded.exe", ["exeSize"] = 1,
            ["gameBuild"] = "27410447", ["loaderVersion"] = "0.9.0", ["side"] = "client", ["mode"] = "profile", ["profile"] = "nur-loot",
            ["fallbackReason"] = "", ["ready"] = true, ["updatedAt"] = "2026-12-24T12:01:30Z", ["foreign"] = new JsonArray(),
            ["mods"] = new JsonArray(new JsonObject
            {
                ["id"] = "loot_mod", ["version"] = "2.0.0", ["sha256"] = new string('a', 64), ["state"] = state, ["status"] = status,
                ["testedBuild"] = true, ["reason"] = "Grund vom Loader.", ["modText"] = "Text der Mod.",
            }),
        };
        change?.Invoke(root);
        Check.Equal("", string.Join(" ", Schemas.Validate("status", root)));
        test.Write("esl/state/status.json", Documents.ToBytes(root));
        return test;
    }

    private static ModStatus Of(TestInstall test, ProcessIdentity? process) => StatusReader.Read(test.Install, _ => process).Mods.Single();

    private static ModStatus Expect(ModStatusKind kind, string text, TestInstall test)
    {
        ModStatus status = Of(test, Process);
        Check.Equal(kind, status.Kind);
        Check.Equal(text, status.Text);
        return status;
    }

    [Test(5)]
    public static void NoProcess()
    {
        TestInstall test = Prepared("active", 1);
        Check.Equal("aktiviert", Of(test, null).Text);
        Check.Equal("aktiviert", Of(test, Process with { Created = Started + 1 }).Text, "same number, other process");
        Profiles.SetEnabled(test.Install, "nur-loot", "loot_mod", false);
        Check.Equal("aus", Of(test, null).Text);
        Profiles.SetEnabled(test.Install, "nur-loot", "loot_mod", true);
        ModeSwitch.SwitchOff(test.Install, "cli");
        Check.Equal("aus", Of(test, null).Text);
    }

    [Test(5)]
    public static void ChangedAfterTheStart()
    {
        TestInstall test = Prepared("active", 1);
        Profiles.SetEnabled(test.Install, "nur-loot", "loot_mod", false);
        Expect(ModStatusKind.WaitingForRestart, "wartet auf Neustart", test);
        test = Prepared("active", 1);
        ModeSwitch.UseProfile(test.Install, "beide", "cli");
        Expect(ModStatusKind.WaitingForRestart, "wartet auf Neustart", test);
        test = Prepared("active", 7);
        ModeSwitch.UseProfile(test.Install, "nur-loot", "cli");
        Expect(ModStatusKind.WaitingForRestart, "wartet auf Neustart", test);
    }

    [Test(5)]
    public static void Conflict()
    {
        ModStatus foreign = Expect(ModStatusKind.Conflict, "Konflikt", Prepared("skipped_foreign", 0));
        Check.Equal("Grund vom Loader.", foreign.Detail);
        // Its switches for single mods do not help, only the main one, which this button turns off.
        Check.That(foreign.Remedy.Contains("Shroudtopia ausschalten …"), foreign.Remedy);
        Check.Equal("Grund vom Loader.", Expect(ModStatusKind.Conflict, "Konflikt", Prepared("conflict", 0)).Detail);
        Check.Equal("Text der Mod.", Expect(ModStatusKind.Conflict, "Konflikt", Prepared("active", 5)).Detail);
    }

    [Test(5)]
    public static void Error()
    {
        foreach (string state in new[] { "bad_manifest", "duplicate_id", "wrong_side", "bad_file", "quarantined", "missing_dep", "cycle", "failed", "fallback_off" })
        {
            ModStatus status = Expect(ModStatusKind.Error, "Fehler", Prepared(state, 0));
            Check.Equal("Grund vom Loader.", status.Detail);
            Check.That(status.Remedy.Length > 0, state);
        }
        foreach (int code in new[] { 6, 7 })
        {
            ModStatus status = Expect(ModStatusKind.Error, "Fehler", Prepared("active", code));
            Check.Equal("Text der Mod.", status.Detail);
            Check.That(status.Remedy.Length > 0);
        }
    }

    [Test(5)]
    public static void InactiveOnThisServer() =>
        Check.Equal("Text der Mod.", Expect(ModStatusKind.InactiveOnServer, "auf diesem Server inaktiv", Prepared("active", 3)).Detail);

    [Test(5)]
    public static void ReallyLoaded()
    {
        foreach (int code in new[] { 1, 2 })
            Check.That(!Expect(ModStatusKind.Loaded, "tatsächlich geladen", Prepared("active", code)).IsLimited);
        Check.Equal("Text der Mod.", Expect(ModStatusKind.Loaded, "tatsächlich geladen, eingeschränkt", Prepared("active", 4)).Detail);
    }

    [Test(5)]
    public static void NotTestedMark()
    {
        Check.That(!Expect(ModStatusKind.Loaded, "tatsächlich geladen", Prepared("active", 1)).IsUntested);
        TestInstall test = Prepared("active", 1, s => s["mods"]![0]!["testedBuild"] = false);
        Check.That(Expect(ModStatusKind.Loaded, "tatsächlich geladen", test).IsUntested);
    }

    /// <summary>States without a row in the table: switched off, and loaded but not started yet.</summary>
    [Test(5)]
    public static void DisabledAndLoaded()
    {
        Expect(ModStatusKind.Off, "aus", Prepared("disabled", 0));
        Expect(ModStatusKind.Enabled, "aktiviert", Prepared("loaded", 0));
    }

    [Test(5)]
    public static void FallbackReasonIsShown()
    {
        TestInstall test = Prepared("fallback_off", 0, s => s["fallbackReason"] = "Der letzte Start ist abgestürzt.");
        Check.Equal("Der letzte Start ist abgestürzt.", StatusReader.Read(test.Install, _ => Process).FallbackReason);
        Check.That(Of(test, Process).Remedy.Contains("Der nächste Start versucht es wieder"), Of(test, Process).Remedy);
        test.LockSet("loot_mod");
        Check.That(Of(test, Process).Remedy.Contains("bis du sie änderst oder die Sperre aufhebst"), Of(test, Process).Remedy);
        test.Write("esl/state/status.json", "{ damaged");
        Check.That(!StatusReader.Read(test.Install, _ => Process).Running);
    }

    [Test(5)]
    public static void CliReadsTheRealProcessTable()
    {
        ProcessIdentity self = Processes.Find(Environment.ProcessId)!;
        Check.That(self.CreatedUtc < DateTime.UtcNow && self.CreatedUtc > DateTime.UtcNow.AddHours(-1));
        TestInstall test = Prepared("active", 4, s =>
        {
            s["pid"] = self.Pid;
            s["processCreated"] = self.CreatedText;
        });
        (int code, JsonObject json) = Output.Esl(test, "status");
        Check.Equal(0, code);
        Check.Equal("tatsächlich geladen, eingeschränkt", json.Object("data")!.Objects("mods").Single().Text("status"));
    }
}
