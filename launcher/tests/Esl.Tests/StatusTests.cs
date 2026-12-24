using System.Text.Json.Nodes;
using Esl.Core;

namespace Esl.Tests;

/// <summary>One test per row of the table in contracts section 6, with a prepared status.json.</summary>
public static class StatusTests
{
    private const long Started = 134113567890123456;
    private static readonly ProcessIdentity Process = new(4242, Started, "enshrouded.exe");

    /// <summary>An installation whose prepared process was started with the chosen profile.</summary>
    private static TestInstall Prepared(string state, int status, Action<JsonObject>? change = null)
    {
        TestInstall test = new TestInstall().WithLoader();
        test.Add(Packages.FromExample("esl.mod.json"));
        DateTime before = DateTime.FromFileTimeUtc(Started).AddMinutes(-5);
        test.Write("esl/state/mode.json", $$"""{"schema":1,"mode":"profile","profile":"nur-loot","changedAt":"{{before:yyyy-MM-ddTHH:mm:ssZ}}"}""");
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
        ModeSwitch.SwitchOff(test.Install, "cli");
        Expect(ModStatusKind.WaitingForRestart, "wartet auf Neustart", test);
        test = Prepared("quarantined", 0);
        ModeSwitch.ReleaseQuarantine(test.Install, "loot_mod", "cli");
        Expect(ModStatusKind.WaitingForRestart, "wartet auf Neustart", test);
    }

    /// <summary>What runs is what is chosen again, so the message of the mod is shown and no restart is asked for.</summary>
    [Test(5)]
    public static void ChangeThatWasTakenBack()
    {
        TestInstall test = Prepared("active", 4);
        ModeSwitch.UseProfile(test.Install, "nur-loot", "cli");
        Check.Equal("Text der Mod.", Expect(ModStatusKind.Loaded, "tatsächlich geladen, eingeschränkt", test).Detail);
        ModeSwitch.UseProfile(test.Install, "beide", "cli");
        ModeSwitch.UseProfile(test.Install, "nur-loot", "cli");
        Expect(ModStatusKind.Loaded, "tatsächlich geladen, eingeschränkt", test);
        Profiles.SetEnabled(test.Install, "nur-loot", "loot_mod", false);
        Profiles.SetEnabled(test.Install, "nur-loot", "loot_mod", true);
        Profiles.Rename(test.Install, "nur-loot", "Anders");
        Expect(ModStatusKind.Loaded, "tatsächlich geladen, eingeschränkt", test);

        // A second folder with the same mod: the core names the folder, the profile the id.
        test = Prepared("duplicate_id", 0, s => s["mods"]![0]!["id"] = "copy");
        Directory.Move(test.PathOf("esl/mods/loot_mod"), test.PathOf("esl/mods/copy"));
        Expect(ModStatusKind.Error, "Fehler", test);
    }

    /// <summary>
    /// The core cannot use the chosen profile and reports all mods as off. A restart changes nothing, and the
    /// other profile that the launcher shows instead does not count.
    /// </summary>
    [Test(5)]
    public static void ProfileThatTheCoreCannotUse()
    {
        const string path = "esl/profiles/nur-loot.json";
        TestInstall test = Prepared("disabled", 0, s => s["mode"] = "safe");
        string valid = test.Read(path);
        foreach (string text in new[] { "{ damaged", valid.Replace("\"schema\": 1", "\"schema\": 2"), valid.Replace("\"client\"", "\"server\"") })
        {
            Check.That(text != valid);
            test.Write(path, text);
            Expect(ModStatusKind.Off, "aus", test);
        }
        File.Delete(test.PathOf(path));
        Check.That(Profiles.Active(test.Install)!.IsEnabled("loot_mod"), "another profile stands in");
        Expect(ModStatusKind.Off, "aus", test);
        // Repaired: now a restart helps.
        test.Write(path, valid);
        Expect(ModStatusKind.WaitingForRestart, "wartet auf Neustart", test);

        // Lost while the mod runs: the next start is without it.
        test = Prepared("active", 1);
        File.Delete(test.PathOf(path));
        Expect(ModStatusKind.WaitingForRestart, "wartet auf Neustart", test);
    }

    /// <summary>Without a whole loader nothing starts, whatever the profile says.</summary>
    [Test(5)]
    public static void NothingIsPlannedWithoutTheLoader()
    {
        TestInstall test = Prepared("active", 1);
        File.Delete(test.PathOf("esl/loader/esl_core.dll"));
        Check.That(Of(test, null) is { Text: "aus", Detail: "Der Modloader ist unvollständig." });
        (int code, JsonObject json) = Output.Esl(test, "status");
        Check.That(code == 0 && json.Object("data")!.Flag("coreMissing"));
        Check.That(json.Texts("messages").Contains("Modloader: unvollständig, esl/loader/esl_core.dll fehlt. Bitte den Modloader neu installieren."), string.Join("|", json.Texts("messages")));
        test.WithLoader();
        Check.Equal("aktiviert", Of(test, null).Text);
        Installer.Uninstall(test.Install, "loader");
        Check.That(Of(test, null) is { Text: "aus", Detail: "Der Modloader ist nicht installiert." });
        Check.That(!Output.Esl(test, "status").Json.Object("data")!.Flag("coreMissing"), "not installed at all is another case");
        test.Write("dinput8.dll", FakeDll.Build(new[] { "DirectInput8Create" }, "kiln", true, "Kiln"));
        Check.That(Of(test, null) is { Text: "aus", Detail: "„dinput8.dll“ gehört einem anderen Programm." });
        Profiles.SetEnabled(test.Install, "nur-loot", "loot_mod", false);
        Check.That(Of(test, null) is { Text: "aus", Detail: "" }, "off in the profile needs no other reason");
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
        TestInstall test = Prepared("disabled", 0);
        Expect(ModStatusKind.WaitingForRestart, "wartet auf Neustart", test);
        Profiles.SetEnabled(test.Install, "nur-loot", "loot_mod", false);
        Expect(ModStatusKind.Off, "aus", test);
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
