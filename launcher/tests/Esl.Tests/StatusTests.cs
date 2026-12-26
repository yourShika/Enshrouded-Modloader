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
        Check.Equal("andere", Profiles.Create(test.Install, "Andere", new[] { "loot_mod" }, null).Id);
        DateTime before = DateTime.FromFileTimeUtc(Started).AddMinutes(-5);
        test.Write("esl/state/mode.json", $$"""{"schema":1,"mode":"profile","profile":"standard","changedAt":"{{before:yyyy-MM-ddTHH:mm:ssZ}}"}""");
        JsonObject root = new()
        {
            ["schema"] = 1, ["pid"] = Process.Pid, ["processCreated"] = Process.CreatedText, ["exe"] = "enshrouded.exe", ["exeSize"] = 1,
            ["gameBuild"] = "27410447", ["loaderVersion"] = "0.9.0", ["side"] = "client", ["mode"] = "profile", ["profile"] = "standard",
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
        Check.Equal("Startet mit dem Spiel", Of(test, null).Text);
        Check.Equal("Startet mit dem Spiel", Of(test, Process with { Created = Started + 1 }).Text, "same number, other process");
        Profiles.SetEnabled(test.Install, "standard", "loot_mod", false);
        Check.Equal("Ausgeschaltet", Of(test, null).Text);
        Profiles.SetEnabled(test.Install, "standard", "loot_mod", true);
        ModeSwitch.SwitchOff(test.Install, "cli");
        Check.That(Of(test, null) is { Kind: ModStatusKind.Paused, Text: "Pausiert", Detail: "Mods sind gerade insgesamt ausgeschaltet." });
    }

    [Test(5)]
    public static void ServerHasItsOwnWords()
    {
        TestInstall server = new TestInstall(Side.Server, "27410843").WithLoader();
        server.Add(Packages.ServerMod());
        Check.Equal("Startet mit dem Server", StatusReader.Read(server.Install).Mods.Single().Text);
        server.Write("esl/mods/loot_mod_server/esl.mod.json", "{ damaged");
        Check.That(!StatusReader.Read(server.Install).Mods.Single().Remedy.Contains("Spiel"));
    }

    /// <summary>What was seen in version 0.9: four ready-made profiles, no mode.json, a switch that is on and "aus" next to it.</summary>
    [Test(5)]
    public static void OldInstallationWithTemplatesIsCleanedUp()
    {
        TestInstall test = OldProfiles.Install();
        Profiles.SetEnabled(test.Install, "beide", "loot_mod", false);
        Profiles.SetEnabled(test.Install, "beide", "loot_mod", true);
        Check.Equal(4, Profiles.List(test.Install).Count);
        Check.That(StatusReader.Read(test.Install).Mods.All(m => m.Kind == ModStatusKind.Paused), "never called off while the switch is on");

        string said = Profiles.RemoveTemplates(test.Install);
        Check.That(said.Contains("„Beide“ heißt jetzt „Standard“") && said.Contains("„Nur Loot“, „Nur Minimap“, „Vanilla“"), said);
        Check.Equal("Standard", string.Join(",", Profiles.List(test.Install).Select(p => p.Name)));
        Check.That(ModeSwitch.Read(test.Install) is { On: true, Profile: "beide" });
        Check.Equal("Startet mit dem Spiel,Startet mit dem Spiel", string.Join(",", StatusReader.Read(test.Install).Mods.Select(m => m.Text)));
        string after = test.Snapshot();
        Check.Equal("", Profiles.RemoveTemplates(test.Install), "only once");
        Check.Equal(after, test.Snapshot());
    }

    /// <summary>Whatever is wrong, a mod that is on in the profile is never called off.</summary>
    [Test(5)]
    public static void OnInTheProfileIsNeverCalledOff()
    {
        List<string> wrong = new();
        foreach ((string name, Action<TestInstall> change) in new (string, Action<TestInstall>)[]
        {
            ("no mode.json", t => File.Delete(t.PathOf("esl/state/mode.json"))),
            ("damaged mode.json", t => t.Write("esl/state/mode.json", "{ damaged")),
            ("switched off", t => ModeSwitch.SwitchOff(t.Install, "cli")),
            ("no core", t => File.Delete(t.PathOf("esl/loader/esl_core.dll"))),
            ("no proxy", t => File.Delete(t.PathOf("dinput8.dll"))),
            ("damaged profile", t => t.Write("esl/profiles/standard.json", "{ damaged")),
            ("locked set", t => t.LockSet("loot_mod")),
            ("damaged mod", t => t.Write("esl/mods/loot_mod/loot_mod.dll", "x")),
            ("foreign mod", t =>
            {
                t.Write("powrprof.dll", "x");
                t.Write("plugins/AutolootCoop.dll", "x");
            }),
        })
        {
            foreach (string state in new[] { "active", "disabled", "fallback_off" })
            {
                foreach (ProcessIdentity? process in new[] { null, Process })
                {
                    TestInstall test = Prepared(state, state == "active" ? 1 : 0);
                    change(test);
                    ModStatus status = Of(test, process);
                    if (status.Kind == ModStatusKind.Off || (process == null && (status.Kind == ModStatusKind.Enabled || status.Detail.Length == 0)))
                        wrong.Add($"{name}, {state}, {(process == null ? "not running" : "running")}: {status.Text} {status.Detail}");
                }
            }
        }
        Check.Equal("", string.Join("\n", wrong));
    }

    /// <summary>A safe start reports no mods at all: nothing runs, and that is said with the reason.</summary>
    [Test(5)]
    public static void SafeStartIsPaused()
    {
        TestInstall test = Prepared("active", 1, s =>
        {
            s["mode"] = "safe";
            s["fallbackReason"] = "Installation nicht abgeschlossen";
            s["mods"] = new JsonArray();
        });
        Check.That(Of(test, Process) is { Kind: ModStatusKind.Paused, Detail: "Installation nicht abgeschlossen" }, Of(test, Process).ToString());
    }

    [Test(5)]
    public static void ReleaseThatWaitsIsNoError()
    {
        TestInstall test = Prepared("active", 1);
        string hash = ModStore.Load(test.Install).Single().EntrySha256;
        test.Write("esl/state/quarantine.json", $$"""{"schema": 1, "mods": [{"id": "loot_mod", "sha256": "{{hash}}", "reason": "crash_in_start", "since": "2026-12-24T12:00:00Z"}], "snapshots": []}""");
        Check.That(Of(test, null) is { Kind: ModStatusKind.Error, Remedy.Length: > 0 });
        ModeSwitch.ReleaseQuarantine(test.Install, "loot_mod", "cli");
        Check.That(Of(test, null) is { Kind: ModStatusKind.Enabled, Detail: "Die Sperre endet mit dem nächsten Start." });
        test = Prepared("active", 1);
        test.LockSet("loot_mod");
        Check.That(Of(test, null) is { Kind: ModStatusKind.Paused } locked && locked.Detail.Contains("gesperrt"));
        ModeSwitch.ReleaseQuarantine(test.Install, "loot_mod", "cli");
        Check.Equal(ModStatusKind.Enabled, Of(test, null).Kind);
    }

    [Test(5)]
    public static void ChangedAfterTheStart()
    {
        TestInstall test = Prepared("active", 1);
        Profiles.SetEnabled(test.Install, "standard", "loot_mod", false);
        Expect(ModStatusKind.WaitingForRestart, "Ab dem nächsten Start", test);
        test = Prepared("active", 1);
        ModeSwitch.UseProfile(test.Install, "andere", "cli");
        Expect(ModStatusKind.Loaded, "Läuft", test);
        Check.That(StatusReader.Read(test.Install, _ => Process).IsChanged, "the same mod, but with the settings of the other profile");
        test = Prepared("active", 7);
        ModeSwitch.SwitchOff(test.Install, "cli");
        Expect(ModStatusKind.WaitingForRestart, "Ab dem nächsten Start", test);
        test = Prepared("quarantined", 0);
        ModeSwitch.ReleaseQuarantine(test.Install, "loot_mod", "cli");
        Expect(ModStatusKind.WaitingForRestart, "Ab dem nächsten Start", test);
    }

    /// <summary>What runs is what is chosen again, so the message of the mod is shown and no restart is asked for.</summary>
    [Test(5)]
    public static void ChangeThatWasTakenBack()
    {
        TestInstall test = Prepared("active", 4);
        ModeSwitch.UseProfile(test.Install, "standard", "cli");
        Check.Equal("Text der Mod.", Expect(ModStatusKind.Loaded, "Läuft eingeschränkt", test).Detail);
        ModeSwitch.UseProfile(test.Install, "andere", "cli");
        ModeSwitch.UseProfile(test.Install, "standard", "cli");
        Expect(ModStatusKind.Loaded, "Läuft eingeschränkt", test);
        Profiles.SetEnabled(test.Install, "standard", "loot_mod", false);
        Profiles.SetEnabled(test.Install, "standard", "loot_mod", true);
        Profiles.Rename(test.Install, "standard", "Anders");
        Expect(ModStatusKind.Loaded, "Läuft eingeschränkt", test);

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
        const string path = "esl/profiles/standard.json";
        TestInstall test = Prepared("disabled", 0, s => s["mode"] = "safe");
        string valid = test.Read(path);
        foreach (string text in new[] { "{ damaged", valid.Replace("\"schema\": 1", "\"schema\": 2"), valid.Replace("\"client\"", "\"server\"") })
        {
            Check.That(text != valid);
            test.Write(path, text);
            Check.Equal("Das gewählte Profil fehlt oder ist beschädigt.", Expect(ModStatusKind.Paused, "Pausiert", test).Detail);
        }
        File.Delete(test.PathOf(path));
        Check.That(Profiles.Active(test.Install)!.IsEnabled("loot_mod"), "another profile stands in");
        Expect(ModStatusKind.Paused, "Pausiert", test);
        // Repaired: now a restart helps.
        test.Write(path, valid);
        Expect(ModStatusKind.WaitingForRestart, "Ab dem nächsten Start", test);

        // Lost while the mod runs: the next start is without it.
        test = Prepared("active", 1);
        File.Delete(test.PathOf(path));
        Expect(ModStatusKind.WaitingForRestart, "Ab dem nächsten Start", test);
    }

    /// <summary>Without a whole loader nothing starts, whatever the profile says.</summary>
    [Test(5)]
    public static void NothingIsPlannedWithoutTheLoader()
    {
        TestInstall test = Prepared("active", 1);
        File.Delete(test.PathOf("esl/loader/esl_core.dll"));
        Check.That(Of(test, null) is { Text: "Pausiert", Detail: "Der ESL Loader ist unvollständig." });
        (int code, JsonObject json) = Output.Esl(test, "status");
        Check.That(code == 0 && json.Object("data")!.Flag("coreMissing"));
        Check.That(json.Texts("messages").Contains("ESL Loader: unvollständig, esl/loader/esl_core.dll fehlt. Bitte den ESL Loader neu einrichten."), string.Join("|", json.Texts("messages")));
        test.WithLoader();
        Check.Equal("Startet mit dem Spiel", Of(test, null).Text);
        Installer.Uninstall(test.Install, "loader");
        Check.That(Of(test, null) is { Text: "Pausiert", Detail: "Der ESL Loader ist noch nicht eingerichtet." });
        Check.That(!Output.Esl(test, "status").Json.Object("data")!.Flag("coreMissing"), "not installed at all is another case");
        test.Write("dinput8.dll", FakeDll.Build(new[] { "DirectInput8Create" }, "kiln", true, "Kiln"));
        Check.That(Of(test, null) is { Text: "Pausiert", Detail: "„dinput8.dll“ gehört einem anderen Programm." });
        Profiles.SetEnabled(test.Install, "standard", "loot_mod", false);
        Check.That(Of(test, null) is { Text: "Ausgeschaltet", Detail: "" }, "off in the profile needs no other reason");
    }

    [Test(5)]
    public static void Conflict()
    {
        ModStatus foreign = Expect(ModStatusKind.Conflict, "Konflikt", Prepared("skipped_foreign", 0));
        Check.Equal("Grund vom Loader.", foreign.Detail);
        Check.That(foreign.Remedy.Contains("„Andere Loader“"), foreign.Remedy);
        Check.Equal("Grund vom Loader.", Expect(ModStatusKind.Conflict, "Konflikt", Prepared("conflict", 0)).Detail);
        Check.Equal("Text der Mod.", Expect(ModStatusKind.Conflict, "Konflikt", Prepared("active", 5)).Detail);
    }

    /// <summary>The user did what the remedy says. The mod that stays on then waits for the next start and is no error any more.</summary>
    [Test(5)]
    public static void SolvedByASwitchWhileTheProgramRuns()
    {
        TestInstall test = new TestInstall().WithLoader();
        test.Add(Packages.Mod("one", "1.0.0", m => m["conflicts"] = Reference("two")));
        test.Add(Packages.Mod("two", "1.0.0", m => m["conflicts"] = Reference("one")));
        test.Add(Packages.Mod("base", "1.0.0"));
        test.Add(Packages.Mod("needs", "1.0.0", m => m["requires"] = Reference("base")));
        test.Add(Packages.Mod("left", "1.0.0", m => m["requires"] = Reference("right")));
        test.Add(Packages.Mod("right", "1.0.0", m => m["requires"] = Reference("left")));

        Start(("one", "conflict"), ("two", "conflict"));
        Check.Equal("Konflikt", Of("one").Text);
        Profiles.SetEnabled(test.Install, "standard", "two", false);
        Check.That(Of("one") is { Kind: ModStatusKind.WaitingForRestart, Text: "Ab dem nächsten Start" } one && !$"{one.Detail} {one.Remedy}".Contains("nur eine"), Of("one").ToString());

        Start(("needs", "missing_dep"), ("base", "disabled"));
        Check.Equal("Fehler", Of("needs").Text);
        Profiles.SetEnabled(test.Install, "standard", "base", true);
        Check.Equal(ModStatusKind.WaitingForRestart, Of("needs").Kind);

        // Another change solves nothing. And one half of a cycle still does not start, but now for another reason.
        Start(("one", "conflict"), ("two", "conflict"), ("base", "disabled"));
        Profiles.SetEnabled(test.Install, "standard", "base", true);
        Check.Equal(ModStatusKind.Conflict, Of("one").Kind);
        Start(("left", "cycle"), ("right", "cycle"));
        Profiles.SetEnabled(test.Install, "standard", "right", false);
        Check.That(Of("left") is { Kind: ModStatusKind.Error, Remedy: "Bitte installieren oder einschalten, was fehlt." }, Of("left").ToString());

        // Reasons that only showed while it ran: no switch explains them, so no other change takes them away.
        test.Add(Packages.Mod("other", "1.0.0"));
        Start(("base", "failed"), ("needs", "missing_dep"), ("one", "conflict"), ("other", "active"));
        List<ModStatus> before = StatusReader.Read(test.Install, _ => Process).Mods.Where(m => m.Id is "needs" or "one").ToList();
        Check.Equal("Fehler,Konflikt", string.Join(",", before.Select(m => m.Text)));
        Profiles.SetEnabled(test.Install, "standard", "other", false);
        Check.That(StatusReader.Read(test.Install, _ => Process).IsChanged && before.SequenceEqual(new[] { Of("needs"), Of("one") }), $"{Of("needs")} {Of("one")}");
        ModeSwitch.UseProfile(test.Install, Profiles.Copy(test.Install, "standard", "Kopie").Id, "cli");
        Check.That(before.SequenceEqual(new[] { Of("needs"), Of("one") }), $"{Of("needs")} {Of("one")}");

        static JsonArray Reference(string id) => new(new JsonObject { ["id"] = id });

        // Written by hand, because the profile refuses to switch on what cannot start.
        void Start(params (string Id, string State)[] mods)
        {
            string switches = string.Join(", ", mods.Select(m => $$"""  "{{m.Id}}": {"enabled": {{(m.State == "disabled" ? "false" : "true")}}}"""));
            test.Write("esl/profiles/standard.json", $$"""{"schema": 1, "id": "standard", "name": "Standard", "side": "client", "mods": { {{switches}} } }""");
            WindowTests.WriteStatus(test, Process, mods);
        }

        ModStatus Of(string id) => StatusReader.Read(test.Install, _ => Process).Mods.Single(m => m.Id == id);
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

    /// <summary>Some reasons of the core already end with what to do.</summary>
    [Test(5)]
    public static void NothingIsSaidTwice()
    {
        TestInstall missing = new TestInstall().WithLoader();
        missing.Add(Packages.Mod("a_mod", "1.0.0"));
        ModeSwitch.UseProfile(missing.Install, "standard", "launcher");
        File.Delete(Directory.GetFiles(missing.PathOf("esl/mods/a_mod"), "*.dll").Single());
        ModStatus status = StatusReader.Read(missing.Install).Mods.Single();
        Check.That(status.Kind == ModStatusKind.Error && $"{status.Detail} {status.Remedy}".Split("neu installieren").Length == 2, $"{status.Detail}|{status.Remedy}");
        ModStatus conflict = new("a", "A", "1", Side.Client, ModStatusKind.Conflict, "\"b\" sammelt auch. Bitte nur eine einschalten.", "Bitte nur eine einschalten.", false, false);
        Check.Equal("", conflict.Remedy);
    }

    [Test(5)]
    public static void InactiveOnThisServer() =>
        Check.Equal("Text der Mod.", Expect(ModStatusKind.InactiveOnServer, "Auf diesem Server ohne Wirkung", Prepared("active", 3)).Detail);

    [Test(5)]
    public static void ReallyLoaded()
    {
        foreach (int code in new[] { 1, 2 })
            Check.That(!Expect(ModStatusKind.Loaded, "Läuft", Prepared("active", code)).IsLimited);
        Check.Equal("Text der Mod.", Expect(ModStatusKind.Loaded, "Läuft eingeschränkt", Prepared("active", 4)).Detail);
    }

    [Test(5)]
    public static void NotTestedMark()
    {
        Check.That(!Expect(ModStatusKind.Loaded, "Läuft", Prepared("active", 1)).IsUntested);
        TestInstall test = Prepared("active", 1, s => s["mods"]![0]!["testedBuild"] = false);
        Check.That(Expect(ModStatusKind.Loaded, "Läuft", test).IsUntested);
    }

    /// <summary>States without a row in the table: switched off, and loaded but not started yet.</summary>
    [Test(5)]
    public static void DisabledAndLoaded()
    {
        TestInstall test = Prepared("disabled", 0);
        Expect(ModStatusKind.WaitingForRestart, "Ab dem nächsten Start", test);
        Profiles.SetEnabled(test.Install, "standard", "loot_mod", false);
        Expect(ModStatusKind.Off, "Ausgeschaltet", test);
        Expect(ModStatusKind.Enabled, "Startet mit dem Spiel", Prepared("loaded", 0));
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
        Check.Equal("Läuft eingeschränkt", json.Object("data")!.Objects("mods").Single().Text("status"));
    }
}
