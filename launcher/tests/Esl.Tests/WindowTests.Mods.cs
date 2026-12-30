using System.Text.Json.Nodes;
using Esl.Core;
using Esl.ViewModels;

namespace Esl.Tests;

/// <summary>The list of mods, profiles, installing and removing.</summary>
public static partial class WindowTests
{
    [Test(9)]
    public static void ModSwitchesAndLinks() => UiThread.Run(async () =>
    {
        TestInstall client = Client();
        TestWindow window = await TestWindow.Open(client);
        ShellViewModel shell = window.Shell;
        ModRow loot = shell.Mods.Rows.First(r => r.Id == "loot_mod"), minimap = shell.Mods.Rows.First(r => r.Id == "minimap_mod");
        Check.That(loot is { IsOn: true, StatusText: "Startet mit dem Spiel", Version: "2.0.0", HasDetail: true, IsUntested: false });
        Check.That(!minimap.IsQuarantined);

        List<string?> raised = new();
        loot.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        await window.Press(loot, nameof(ModRow.ToggleCommand));
        Check.That(!loot.IsOn && !Profiles.Require(client.Install, "standard").IsEnabled("loot_mod"));
        window.Says("im Profil „Standard“ ausgeschaltet", Tone.Good);
        Check.That(ReferenceEquals(loot, shell.Mods.Rows.First(r => r.Id == "loot_mod")), "the row stays, so the focus does, too");
        await window.Press(loot, nameof(ModRow.ToggleCommand));
        Check.That(loot.IsOn);

        // A refused switch goes back: the row reports although nothing changed.
        await window.Press(loot, nameof(ModRow.ToggleCommand));
        client.Write("powrprof.dll", "x");
        client.Write("plugins/AutolootCoop.dll", "x");
        raised.Clear();
        await window.Press(loot, nameof(ModRow.ToggleCommand));
        Check.That(!loot.IsOn && raised.Count > 0);
        window.Says("wurde nicht eingeschaltet", Tone.Problem);

        ModDetailViewModel detail = shell.ModDetail;
        await window.Press(loot, nameof(ModRow.SettingsCommand));
        Check.That(shell.SelectedPage.Shown == detail && detail is { HasParent: true, HasSeveralTabs: true, Title: "Enshrouded Loot Magnet" } && detail.SelectedTab == detail.Settings);
        await window.Enter(() => detail.SelectedTab = detail.Exclusions);
        Check.That(detail.Exclusions is { IsReady: true, IsTab: true });
        shell.Open(new SampleDialog(shell));
        await window.Press(detail, nameof(PageViewModel.BackCommand));
        Check.That(shell.SelectedPage.Shown == detail, "the page behind a dialog stays");
        await window.Press(shell.Dialog!, nameof(DialogViewModel.CloseCommand));
        await window.Press(detail, nameof(PageViewModel.BackCommand));
        Check.That(shell.SelectedPage.Shown == shell.Mods && !detail.HasParent);
        await window.Press(minimap, nameof(ModRow.SettingsCommand));
        Check.That(detail is { Title: "Enshrouded Minimap Plus", HasSeveralTabs: false } && detail.SelectedTab == detail.Settings, "each mod starts with its first tab");

        string hash = ModStore.Load(client.Install).First(m => m.Id == "minimap_mod").EntrySha256;
        client.Write("esl/state/quarantine.json", $$"""{"schema": 1, "mods": [{"id": "minimap_mod", "sha256": "{{hash}}", "reason": "crash_in_start", "since": "2026-12-24T12:00:00Z"}], "snapshots": []}""");
        Check.That(Quarantine.Read(client.Install).Count == 1, "the prepared file fits the schema");
        await window.Show(shell.Mods);
        Check.That(minimap is { IsQuarantined: true, StatusText: "Fehler", Tone: Tone.Problem });
        await window.Press(minimap, nameof(ModRow.ReleaseCommand));
        Check.Equal("minimap_mod", Documents.Require(client.PathOf("esl/state/mode.json"), "mode").Texts("clearQuarantine").Single());
        Check.That(!minimap.IsQuarantined, "the button goes when the lock ends with the next start");
    });

    /// <summary>The rarer actions behind the three dots.</summary>
    [Test(9)]
    public static void MenuOfAMod() => UiThread.Run(async () =>
    {
        const string settings = LootFolder + "loot_settings.json", list = LootFolder + "loot_exclusions.json";
        TestInstall client = Client(), server = Server();
        TestWindow window = await TestWindow.Open(client, server);
        ShellViewModel shell = window.Shell;
        ModRow loot = shell.Mods.Rows.First(r => r.Id == "loot_mod");
        await window.Press(loot, nameof(ModRow.ShowFolderCommand));
        Check.Equal(client.PathOf("esl/mods/loot_mod").Replace('/', '\\'), window.Desktop.Opened.Single().Replace('/', '\\'));

        client.Write(settings, """{"changed": true}""");
        client.Write(list, """{"changed": true}""");
        Check.That(loot.HasSettings);
        await window.Press(loot, nameof(ModRow.ResetCommand));
        Check.That(shell.Question is { Title: "Einstellungen auf Vorgabe setzen?", IsDangerous: true } asked && asked.Text.Contains("„Nie einsammeln“") && asked.Text.Contains("nur das Profil „Standard“"), shell.Question?.Text);
        await window.Answer(yes: false);
        Check.That(client.Read(settings).Contains("changed"));
        await window.Press(loot, nameof(ModRow.ResetCommand));
        await window.Answer(yes: true);
        window.Says("„Enshrouded Loot Magnet“ hat im Profil „Standard“ wieder die Einstellungen der Vorgabe.", Tone.Good);
        Check.That(!File.Exists(client.PathOf(settings)) || !client.Read(settings).Contains("changed"));
        Check.That(!File.Exists(client.PathOf(list)) || !client.Read(list).Contains("changed"));

        // On the server the list of players goes with it. That has to be said.
        await window.Press(shell, nameof(shell.SelectServerCommand));
        await window.Show(shell.Mods);
        await window.Press(shell.Mods.Rows.Single(), nameof(ModRow.ResetCommand));
        Check.That(shell.Question!.Text.Contains("sammelt der Server wieder für alle Spieler, und"), shell.Question.Text);
        await window.Answer(yes: false);
    });

    /// <summary>What the user complained about: the switch was on, and next to it stood "aus".</summary>
    [Test(9)]
    public static void SwitchAndWordsNeverContradictEachOther() => UiThread.Run(async () =>
    {
        TestInstall client = Client();
        TestWindow window = await TestWindow.Open(client);
        ShellViewModel shell = window.Shell;
        ModRow loot = shell.Mods.Rows.First(r => r.Id == "loot_mod"), minimap = shell.Mods.Rows.First(r => r.Id == "minimap_mod");
        await window.Press(minimap, nameof(ModRow.ToggleCommand));
        await Look("Startet mit dem Spiel", Tone.Good, hasNotice: false);

        ModeSwitch.SwitchOff(client.Install, "cli");
        await Look("Pausiert", Tone.Attention, hasNotice: true);
        Check.That(shell.Mods.Notices.Single() is { ActionText: "Wieder einschalten" } off && off.Text.Contains("Deine Auswahl bleibt gespeichert"));
        await window.Press(shell.Mods.Notices.Single(), nameof(Notice.ActionCommand));
        await Look("Startet mit dem Spiel", Tone.Good, hasNotice: false);

        byte[] proxy = File.ReadAllBytes(client.PathOf("dinput8.dll")), core = File.ReadAllBytes(client.PathOf("esl/loader/esl_core.dll"));
        client.Write("dinput8.dll", "x");
        await Look("Pausiert", Tone.Attention, hasNotice: true);
        File.Delete(client.PathOf("dinput8.dll"));
        await Look("Pausiert", Tone.Attention, hasNotice: true);
        client.Write("dinput8.dll", proxy);
        File.Delete(client.PathOf("esl/loader/esl_core.dll"));
        await Look("Pausiert", Tone.Attention, hasNotice: true);
        client.Write("esl/loader/esl_core.dll", core);

        // The chosen profile is gone. Without a button there would be no way out: the list already shows the other one.
        ModeSwitch.UseProfile(client.Install, Profiles.Create(client.Install, "Weg", Array.Empty<string>(), null).Id, "cli");
        File.Delete(client.PathOf("esl/profiles/weg.json"));
        await Look("Pausiert", Tone.Attention, hasNotice: true);
        await window.Press(shell.Mods.Notices.Single(n => n.ActionText == "„Standard“ verwenden"), nameof(Notice.ActionCommand));
        await Look("Startet mit dem Spiel", Tone.Good, hasNotice: false);

        // The game runs with other mods than the chosen ones.
        WriteStatus(client, Processes.Find(Environment.ProcessId)!, ("loot_mod", "active"), ("minimap_mod", "active"));
        await Look("Läuft", Tone.Good, hasNotice: true, "Ab dem nächsten Start ausgeschaltet");
        Check.That(shell.Mods.Notices.Single().Text == "Das Spiel läuft noch mit der alten Auswahl. Deine Änderung gilt ab dem nächsten Start.", shell.Mods.Notices.Single().Text);
        await window.Press(minimap, nameof(ModRow.ToggleCommand));
        window.Says("„Enshrouded Minimap Plus“ ist im Profil „Standard“ eingeschaltet.", Tone.Good);
        Check.That(minimap.StatusText == "Läuft" && loot.StatusText == "Läuft" && shell.Mods.Notices.Count == 0, "taken back, so nothing waits any more");
        await window.Press(minimap, nameof(ModRow.ToggleCommand));
        ModeSwitch.SwitchOff(client.Install, "cli");
        await Look("Ab dem nächsten Start pausiert", Tone.Neutral, hasNotice: true, "Ab dem nächsten Start ausgeschaltet");
        Check.That(shell.Mods.Notices.Single().Text.StartsWith("Das Spiel läuft noch mit Mods.", StringComparison.Ordinal));

        // Loot is on, the minimap is off.
        async Task Look(string words, Tone tone, bool hasNotice, string offWords = "Ausgeschaltet")
        {
            await window.Press(shell, nameof(shell.RefreshCommand));
            Check.That(loot.IsOn && loot.StatusText == words && loot.Tone == tone, $"{loot.StatusText}, {loot.Tone}");
            Check.That(!minimap.IsOn && minimap.StatusText == offWords && minimap.Tone == Tone.Neutral, minimap.StatusText);
            Check.That(loot.Explanation.Length == 0, "what the notice says is not said again: " + loot.Explanation);
            Check.That(!hasNotice || words == "Läuft" || loot.FullExplanation.Length > 0, "the page of the mod has no notice, so it says it");
            Check.Equal(hasNotice, shell.Mods.Notices.Count == 1);
        }
    });

    /// <summary>For the pictures: the program of a prepared client runs without a window and reports both mods as active.</summary>
    internal static async Task WhileItRuns(TestInstall client, Func<Task> work)
    {
        try
        {
            ConsoleSignal.StartHidden(client.Install.ExePath, client.Folder);
            WriteStatus(client, Processes.FindByPath(client.Install.ExePath).First(), ("loot_mod", "active"), ("minimap_mod", "active"));
            await work();
        }
        finally
        {
            ServerTests.KillLeftOver(client);
        }
    }

    /// <summary>A status.json of a program that runs with the profile "Standard".</summary>
    internal static void WriteStatus(TestInstall test, ProcessIdentity process, params (string Id, string State)[] mods)
    {
        JsonObject root = new()
        {
            ["schema"] = 1, ["pid"] = process.Pid, ["processCreated"] = process.CreatedText, ["exe"] = "enshrouded.exe", ["exeSize"] = 1,
            ["gameBuild"] = "27410447", ["loaderVersion"] = "0.9.0", ["side"] = "client", ["mode"] = "profile", ["profile"] = "standard",
            ["fallbackReason"] = "", ["ready"] = true, ["updatedAt"] = "2026-12-24T12:01:30Z", ["foreign"] = new JsonArray(),
            ["mods"] = new JsonArray(mods.Select(m => (JsonNode)new JsonObject
            {
                ["id"] = m.Id, ["version"] = "2.0.0", ["sha256"] = new string('a', 64), ["state"] = m.State, ["status"] = m.State == "active" ? 1 : 0,
                ["testedBuild"] = true, ["reason"] = "", ["modText"] = "",
            }).ToArray()),
        };
        Check.Equal("", string.Join(" ", Schemas.Validate("status", root)));
        test.Write("esl/state/status.json", Documents.ToBytes(root));
    }

    /// <summary>Mods that run through another loader are counted below the list, whether they are ours or not.</summary>
    [Test(9)]
    public static void ModsOfOtherLoadersAreNamed() => UiThread.Run(async () =>
    {
        TestInstall client = Client();
        client.Write("shroudtopia.dll", "x");
        client.Write("winmm.dll", Packages.Text("shroudtopia.dll"));
        client.Write("shroudtopia.json", """{"active": true}""");
        client.Write("mods/eins/eins.dll", "x");
        client.Write("mods/eins/mod.json", """{"id": "eins"}""");
        TestWindow window = await TestWindow.Open(client);
        ModsViewModel mods = window.Shell.Mods;
        Check.That(mods.Notices.Count == 0 && mods.Elsewhere.Single() is { Text: "Über Shroudtopia läuft noch 1 Mod.", Tone: Tone.Neutral }, mods.Elsewhere.FirstOrDefault()?.Text);
        client.Write("mods/zwei/zwei.dll", "x");
        client.Write("mods/zwei/mod.json", """{"id": "zwei"}""");
        await window.Press(window.Shell, nameof(ShellViewModel.RefreshCommand));
        Check.Equal("Über Shroudtopia laufen noch 2 Mods.", mods.Elsewhere.Single().Text);
        await window.Press(mods.Elsewhere.Single(), nameof(Notice.ActionCommand));
        Check.That(window.Shell.SelectedPage == window.Shell.Others);
        await window.Show(mods);
        client.Write("shroudtopia.json", """{"active": false}""");
        await window.Press(window.Shell, nameof(ShellViewModel.RefreshCommand));
        Check.Equal(0, mods.Elsewhere.Count);
    });

    /// <summary>Without mods the page says where to get some, and only those for this side.</summary>
    [Test(9)]
    public static void EmptyPageNamesMods() => UiThread.Run(async () =>
    {
        TestInstall client = new TestInstall().WithLoader(), server = new TestInstall(Side.Server, "27410843").WithLoader();
        TestWindow window = await TestWindow.Open(client, server);
        ModsViewModel mods = window.Shell.Mods;
        Check.That(mods.IsEmpty && mods.Tips.Select(t => t.Name).SequenceEqual(new[] { "Enshrouded Loot Magnet", "Enshrouded Minimap Plus" }) && window.Desktop.Opened.Count == 0);
        await window.Press(mods.Tips[1], nameof(ModTip.OpenCommand));
        Check.Equal("https://github.com/yourShika/Enshrouded-Minimap-Plus/releases", window.Desktop.Opened.Single());
        await window.Press(window.Shell, nameof(ShellViewModel.SelectServerCommand));
        await window.Show(mods);
        Check.That(mods.IsEmpty && mods.Tips.Single() is { Name: "Enshrouded Loot Magnet" } tip && tip.Text.Contains("Server"), "the minimap has no part for the server");
    });

    /// <summary>Who switches a mod on wants it to start, also if all mods were off.</summary>
    [Test(9)]
    public static void SwitchingAModOnSwitchesTheModsOn() => UiThread.Run(async () =>
    {
        TestInstall client = Client();
        TestWindow window = await TestWindow.Open(client);
        ShellViewModel shell = window.Shell;
        ModRow loot = shell.Mods.Rows.First(r => r.Id == "loot_mod");
        await window.Press(loot, nameof(ModRow.ToggleCommand));
        Check.Equal("Nächster Start: 1 Mod, Profil „Standard“", shell.StateDetail);
        await window.Press(shell, nameof(shell.StartWithoutModsCommand));
        Check.That(shell.IsSwitchedOff && Proxy.StateOf(client.Install) == ProxyState.Off);
        await window.Press(loot, nameof(ModRow.ToggleCommand));
        window.Says("eingeschaltet. Die Mods sind damit wieder eingeschaltet.", Tone.Good);
        Check.That(!shell.IsSwitchedOff && shell.StateDetail == "Nächster Start: 2 Mods, Profil „Standard“" && loot.StatusText == "Startet mit dem Spiel", shell.StateDetail);

        // Only what will really start is counted, and an obstacle is said.
        client.Write("powrprof.dll", "x");
        client.Write("plugins/AutolootCoop.dll", "x");
        await window.Press(shell, nameof(shell.RefreshCommand));
        Check.Equal("Nächster Start: 1 Mod, Profil „Standard“", shell.StateDetail);
        await window.Press(loot, nameof(ModRow.ToggleCommand));
        File.Delete(client.PathOf("plugins/AutolootCoop.dll"));
        client.Write("dinput8.dll", "x");
        await window.Press(loot, nameof(ModRow.ToggleCommand));
        Check.That(loot.IsOn);
        window.Says("Im Spielordner liegt eine fremde „dinput8.dll“", Tone.Attention);
    });

    /// <summary>A new mod that cannot start stays off, and the reason is said once.</summary>
    [Test(9)]
    public static void NewModThatStaysOff() => UiThread.Run(async () =>
    {
        TestInstall client = new TestInstall().WithLoader();
        client.Write("powrprof.dll", "x");
        client.Write("plugins/AutolootCoop.dll", "x");
        TestWindow window = await TestWindow.Open(client);
        window.Desktop.Packages = new[] { Packages.Zip(Packages.FromExample("esl.mod.json")) };
        await window.Press(window.Shell, nameof(ShellViewModel.AddModCommand));
        await window.Accept();
        window.Says("Enshrouded Loot Magnet 2.0.0 ist installiert. „Enshrouded Loot Magnet“ wurde nicht eingeschaltet.", Tone.Attention);
        Check.That(!window.Shell.Mods.Rows.Single().IsOn);
    });

    [Test(9)]
    public static void ProfileDialog() => UiThread.Run(async () =>
    {
        TestInstall client = Client(), server = Server();
        string serverBefore = server.Snapshot();
        TestWindow window = await TestWindow.Open(client, server);
        ShellViewModel shell = window.Shell;

        // Two clicks: like the present one, with a name that is free, and used at once.
        await window.Press(shell.Mods, nameof(ModsViewModel.NewProfileCommand));
        ProfileDialogViewModel dialog = (ProfileDialogViewModel)shell.Dialog!;
        Check.That(dialog is { Name: "Profil 2", AcceptText: "Anlegen", HasExtra: false, Mods.Count: 2 } && dialog.Mods.All(m => m.IsOn));
        dialog.Mods.First(m => m.Name == "Enshrouded Loot Magnet").IsOn = false;
        await window.Accept();
        Check.That(shell is { HasDialog: false, SelectedProfile.Name: "Profil 2" } && Profiles.Require(client.Install, "profil-2").EnabledMods.SetEquals(new[] { "minimap_mod" }), shell.Message?.Text);
        window.Says("„Profil 2“ ist angelegt und ausgewählt.", Tone.Good);
        await window.Press(shell.Mods, nameof(ModsViewModel.NewProfileCommand));
        dialog = (ProfileDialogViewModel)shell.Dialog!;
        Check.That(dialog is { Name: "Profil 3", Hint: "Jedes Profil merkt sich eigene Einstellungen. Am Anfang sind es die von „Profil 2“." } && dialog.Mods.Count(m => m.IsOn) == 1, dialog.Hint);
        dialog.Name = " standard";
        await window.Accept();
        Check.That(shell.Dialog == dialog && dialog.Problem == "Ein Profil „Standard“ gibt es schon. Bitte nimm einen anderen Namen.", dialog.Problem);
        await window.Press(dialog, nameof(DialogViewModel.CloseCommand));
        Check.Equal(2, shell.Profiles.Count);

        // A refusal keeps the dialog and changes nothing.
        await window.Press(shell.Mods, nameof(ModsViewModel.EditProfileCommand));
        dialog = (ProfileDialogViewModel)shell.Dialog!;
        Check.That(dialog is { Name: "Profil 2", AcceptText: "Speichern", ExtraText: "Profil löschen …" } && dialog.Mods.Count(m => m.IsOn) == 1);
        dialog.Name = "Standard";
        await window.Accept();
        Check.That(shell.Dialog == dialog && dialog.Problem.Contains("gibt es schon") && Profiles.Require(client.Install, "profil-2").Name == "Profil 2", dialog.Problem);
        dialog.Name = " ";
        await window.Accept();
        Check.That(shell.Dialog == dialog && dialog.Problem.Contains("1 bis 60 Zeichen"), dialog.Problem);
        client.Write("powrprof.dll", "x");
        client.Write("plugins/AutolootCoop.dll", "x");
        dialog.Name = "Abends";
        dialog.Mods.First(m => !m.IsOn).IsOn = true;
        await window.Accept();
        Check.That(dialog.Problem.Contains("wurde nicht eingeschaltet") && Profiles.Require(client.Install, "profil-2") is { Name: "Profil 2" } same && same.EnabledMods.Count == 1, dialog.Problem);
        File.Delete(client.PathOf("plugins/AutolootCoop.dll"));
        await window.Accept();
        Check.That(shell is { HasDialog: false, SelectedProfile.Name: "Abends" } && Profiles.Require(client.Install, "profil-2").EnabledMods.Count == 2);

        await window.Press(shell.Mods, nameof(ModsViewModel.EditProfileCommand));
        await window.Press(shell.Dialog!, nameof(DialogViewModel.ExtraCommand));
        Check.That(shell.Question is { Title: "Profil „Abends“ löschen?", IsDangerous: true });
        await window.Answer(yes: false);
        Check.That(shell.HasDialog);
        await window.Press(shell.Dialog!, nameof(DialogViewModel.ExtraCommand));
        await window.Answer(yes: true);
        window.Says("Das Profil „Abends“ ist gelöscht. Jetzt gilt „Standard“.", Tone.Good);
        Check.That(shell is { HasDialog: false, SelectedProfile.Name: "Standard", Profiles.Count: 1 });
        await window.Press(shell.Mods, nameof(ModsViewModel.EditProfileCommand));
        Check.That(shell.Dialog is { HasExtra: false }, "the only one stays");
        Check.Equal(serverBefore, server.Snapshot(), "the server is not touched");
    });

    [Test(9)]
    public static void MissingModsAndMissingCoreAreNamed() => UiThread.Run(async () =>
    {
        TestInstall client = new TestInstall().WithLoader();
        client.Add(Packages.FromExample("esl.mod.minimap.json"));
        Installer.Uninstall(client.Install, "minimap_mod");
        client.Add(Packages.FromExample("esl.mod.json"));
        Profiles.Create(client.Install, "Nur Loot", new[] { "loot_mod" }, null);
        TestWindow window = await TestWindow.Open(client);
        ShellViewModel shell = window.Shell;
        await window.Enter(() => shell.SelectedProfile = shell.Profiles.First(p => p.Name == "Nur Loot"));
        Check.That(!shell.Message!.Text.Contains("Nicht installiert"), shell.Message.Text);
        await window.Enter(() => shell.SelectedProfile = shell.Profiles.First(p => p.Name == "Standard"));
        window.Says("Nicht installiert: Enshrouded Minimap Plus.", Tone.Good);

        // A mod that is gone stays in the profile until the user takes it out.
        await window.Press(shell.Mods, nameof(ModsViewModel.EditProfileCommand));
        ProfileModRow gone = ((ProfileDialogViewModel)shell.Dialog!).Mods.Single(m => m.Name == "minimap_mod (nicht installiert)");
        await window.Accept();
        Check.That(Profiles.Require(client.Install, "standard").EnabledMods.SetEquals(new[] { "loot_mod", "minimap_mod" }), "saved without a change");
        await window.Press(shell.Mods, nameof(ModsViewModel.NewProfileCommand));
        Check.That(((ProfileDialogViewModel)shell.Dialog!).Mods.Single().Name == "Enshrouded Loot Magnet");
        await window.Press(shell.Dialog!, nameof(DialogViewModel.CloseCommand));
        await window.Press(shell.Mods, nameof(ModsViewModel.EditProfileCommand));
        gone = ((ProfileDialogViewModel)shell.Dialog!).Mods.Single(m => m.Name == gone.Name);
        gone.IsOn = false;
        await window.Accept();
        Check.That(Profiles.Require(client.Install, "standard").EnabledMods.SetEquals(new[] { "loot_mod" }));

        Check.That(shell.LoaderText == "Eingerichtet" && !shell.Mods.Notices.Any(n => n.Text.Contains("esl_core.dll")));
        File.Delete(client.PathOf("esl/loader/esl_core.dll"));
        await shell.PollAsync();
        await shell.Settled();
        Check.That(shell is { LoaderText: "Unvollständig", StateDetail: "Ohne Mods: ESL Loader ist unvollständig" });
        Check.That(shell.Mods.Notices.Single(n => n.Text.Contains("esl_core.dll")) is { Tone: Tone.Problem, HasAction: true });
        ModeSwitch.SwitchOff(client.Install, "cli");
        await window.Press(shell, nameof(ShellViewModel.RefreshCommand));
        Check.That(shell.LoaderText == "Unvollständig" && !shell.Mods.Notices.Any(n => n.ActionText == "Wieder einschalten"), "a start alone would not help");
    });

    /// <summary>The ready-made profiles of 0.9 go when the window opens. It is said once.</summary>
    [Test(9)]
    public static void OldProfilesAreTakenOver() => UiThread.Run(async () =>
    {
        TestInstall client = OldProfiles.Install();
        TestWindow window = await TestWindow.Open(client);
        ShellViewModel shell = window.Shell;
        window.Says("„Beide“ heißt jetzt „Standard“", Tone.Neutral);
        Check.That(shell is { SelectedProfile.Name: "Standard", Profiles.Count: 1, StateDetail: "Nächster Start: 2 Mods, Profil „Standard“" }, shell.StateDetail);
        await window.Press(shell, nameof(shell.CloseMessageCommand));
        await window.Press(shell, nameof(shell.RefreshCommand));
        Check.That(!shell.HasMessage);

        // Another program is at work there: it is said, and the window works.
        client = OldProfiles.Install();
        using (FileLock.TryAcquire(client.Install.State("operation.lock"), TimeSpan.Zero)!)
        {
            window = await TestWindow.Open(client);
            window.Says("Die alten Profile konnten nicht angepasst werden.", Tone.Attention);
            Check.That(window.Shell is { IsSetUp: true, HasLoadProblem: false, Profiles.Count: > 0 });
        }
    });

    /// <summary>The loader says "die Sperre im ESL Loader aufhebst" also if no single mod is to blame.</summary>
    [Test(9)]
    public static void LockedSetIsReleased() => UiThread.Run(async () =>
    {
        TestInstall client = Client();
        TestWindow window = await TestWindow.Open(client);
        ModsViewModel mods = window.Shell.Mods;
        Check.That(!mods.Notices.Any(n => n.ActionText == "Sperre aufheben"));
        // Another set than the chosen one starts normally: nothing to say.
        client.LockSet("loot_mod");
        await window.Press(window.Shell, nameof(ShellViewModel.RefreshCommand));
        Check.That(!mods.Notices.Any(n => n.ActionText == "Sperre aufheben"), "another set is locked");
        client.LockSet("minimap_mod", "loot_mod");
        await window.Press(window.Shell, nameof(ShellViewModel.RefreshCommand));
        await window.Press(mods.Notices.Single(n => n.ActionText == "Sperre aufheben"), nameof(Notice.ActionCommand));
        window.Says("Die Sperre ist aufgehoben", Tone.Good);
        Check.That(ModeSwitch.IsReleaseWaiting(client.Install) && !mods.Notices.Any(n => n.ActionText == "Sperre aufheben"));
    });

    [Test(9)]
    public static void EmptyInstallationIsSetUp() => UiThread.Run(async () =>
    {
        TestInstall client = new();
        TestWindow window = await TestWindow.Open(client);
        ShellViewModel shell = window.Shell;
        Check.That(shell.Mods is { NeedsLoader: true, IsEmpty: false } && shell is { IsSetUp: false, CanStart: true, ShowsStartWithMods: false, ShowsStartWithoutMods: false });
        Check.Equal("Ohne Mods: ESL Loader ist noch nicht eingerichtet", shell.StateDetail);

        string before = client.Snapshot();
        window.Desktop.Packages = new[] { Packages.Zip(Packages.Loader()) };
        await window.Press(shell, nameof(shell.SetUpCommand));
        InstallViewModel dialog = (InstallViewModel)shell.Dialog!;
        Check.That(dialog is { Title: "ESL Loader installieren?", AcceptText: "Installieren", SideNote: "" } && dialog.Rows.Single().Version == "0.9.0" && dialog.Rows.Single().Changes.Any(c => c is { Path: "dinput8.dll", Action: "neu" }));
        Check.Equal(before, client.Snapshot(), "looking changes nothing");
        await window.Press(dialog, nameof(DialogViewModel.CloseCommand));
        Check.That(shell is { HasDialog: false, IsFree: true });
        await window.Press(shell, nameof(shell.SetUpCommand));
        await window.Accept();
        Check.That(!shell.HasDialog);
        window.Says("ESL Loader 0.9.0 ist eingerichtet.", Tone.Good);
        Check.That(shell is { IsSetUp: true, IsSwitchedOff: false, LoaderText: "Eingerichtet" } && shell.Mods is { NeedsLoader: false, IsEmpty: true });
    });

    /// <summary>The loader that came with the program goes along with the first mod and comes first.</summary>
    [Test(9)]
    public static void FirstModBringsTheLoader() => UiThread.Run(async () =>
    {
        TestInstall client = new();
        string loader = Packages.Zip(Packages.Loader());
        TestWindow window = await TestWindow.Open(client);
        ShellViewModel shell = window.Shell;
        await window.Enter(() => _ = shell.DropAsync(new[] { Packages.Zip(Packages.FromExample("esl.mod.json")) }));
        InstallViewModel dialog = (InstallViewModel)shell.Dialog!;
        Check.That(dialog.Rows.Single().Warnings.Contains(Installer.LoaderIsMissing), "without a loader at hand it is said");
        await window.Press(dialog, nameof(DialogViewModel.CloseCommand));

        shell.FindLoader = side => side == Side.Client ? loader : null;
        await window.Enter(() => _ = shell.DropAsync(new[] { Packages.Zip(Packages.FromExample("esl.mod.json")), Packages.Zip(Packages.FromExample("esl.mod.minimap.json")) }));
        dialog = (InstallViewModel)shell.Dialog!;
        Check.Equal("ESL Loader,Enshrouded Loot Magnet,Enshrouded Minimap Plus", string.Join(",", dialog.Rows.Select(r => r.Name)));
        Check.That(dialog.Title == "3 Pakete installieren?" && dialog.Rows.All(r => !r.Warnings.Contains(Installer.LoaderIsMissing)));
        await window.Accept();
        Check.That(shell is { IsSetUp: true, IsSwitchedOff: false } && shell.Mods.Rows.Count == 2 && ModeSwitch.Read(client.Install).On, shell.Message?.Text);
        window.Says("Loot Magnet 2.0.0 ist installiert", Tone.Good);
    });

    /// <summary>Who switched the mods off keeps that, also if the loader comes back. A copy from the browser is still for the server.</summary>
    [Test(9)]
    public static void LoaderComesBackSwitchedOff() => UiThread.Run(async () =>
    {
        TestInstall client = Client(), server = Server();
        ModeSwitch.UseProfile(client.Install, "standard", "cli");
        ModeSwitch.SwitchOff(client.Install, "cli");
        Installer.Uninstall(client.Install, Installation.LoaderOwner);
        TestWindow window = await TestWindow.Open(client, server);
        ShellViewModel shell = window.Shell;
        window.Desktop.Packages = new[] { Packages.Zip(Packages.Loader(1)) };
        await window.Press(shell, nameof(shell.SetUpCommand));
        await window.Accept();
        Check.That(shell is { IsSetUp: true, IsSwitchedOff: true } && !ModeSwitch.Read(client.Install).On, shell.Message?.Text);

        string copy = Path.Combine(TestFolder.New("downloads"), "ESL-Loader-0.9.0-server (1).zip");
        File.Copy(Packages.Zip(Packages.Loader()), copy);
        await window.Enter(() => _ = shell.DropAsync(new[] { copy }));
        Check.That(((InstallViewModel)shell.Dialog!).SideNote.StartsWith("Das gehört zum Server.", StringComparison.Ordinal));
    });

    [Test(9)]
    public static void DraggedFiles() => UiThread.Run(async () =>
    {
        TestInstall client = Client(), server = Server();
        TestWindow window = await TestWindow.Open(client, server);
        ShellViewModel shell = window.Shell;
        string folder = TestFolder.New("Loot-Magnet"), stranger = Packages.Zip(new List<ZipItem> { new("mods/fremd/fremd.dll", Packages.Text("x")), new("liesmich.txt", Packages.Text("x")) });

        Check.That(!shell.DragEnter(new[] { folder }) && shell.Drop is { IsPossible: false, Title: "Das ist kein Mod-Paket" });
        shell.DragLeave();
        Check.That(!shell.HasDrop && !shell.DragEnter(Array.Empty<string>()) && shell.HasDrop, "a link is no file");
        await window.Enter(() => _ = shell.DropAsync(new[] { folder }));
        Check.That(shell is { HasDrop: false, HasDialog: false });
        Check.That(shell.DragEnter(new[] { stranger }) && shell.Drop is { IsPossible: true, Title: "Loslassen zum Installieren" });
        await window.Enter(() => _ = shell.DropAsync(new[] { stranger }));
        InstallViewModel dialog = (InstallViewModel)shell.Dialog!;
        Check.That(dialog is { Title: "Das lässt sich nicht installieren", HasAccept: false, CloseText: "Schließen" } && dialog.Advice.Contains("Loot-Magnet"));
        Check.That(dialog.Rows.Single().Problem.EndsWith("In der Datei liegt: mods, liesmich.txt.", StringComparison.Ordinal), dialog.Rows.Single().Problem);
        Check.That(!shell.DragEnter(new[] { stranger }) && !shell.HasDrop, "the dialog comes first");
        await window.Press(dialog, nameof(DialogViewModel.CloseCommand));

        // For the other side: said before, and shown afterwards.
        string serverPart = Packages.Zip(Packages.ServerMod());
        await window.Enter(() => _ = shell.DropAsync(new[] { serverPart, stranger, serverPart }));
        dialog = (InstallViewModel)shell.Dialog!;
        Check.That(dialog.SideNote.StartsWith("Das gehört zum Server.", StringComparison.Ordinal) && dialog.Rows.Select(r => r.HasProblem).SequenceEqual(new[] { false, true, true }));
        Check.That(dialog.Rows[0].Effect == "Ist schon installiert, alle Dateien stimmen. Für den Server.", dialog.Rows[0].Effect);
        await window.Accept();
        Check.That(shell.IsServer && shell.SelectedPage == shell.Mods, shell.Message?.Text);

        // Only one of both sides is known.
        window = await TestWindow.Open(Client());
        await window.Enter(() => _ = window.Shell.DropAsync(new[] { serverPart }));
        Check.That(((InstallViewModel)window.Shell.Dialog!).Rows.Single().Problem.StartsWith("Das gehört zum Server, aber dessen Ordner ist nicht bekannt.", StringComparison.Ordinal));
    });

    /// <summary>What the user agreed to is what gets installed.</summary>
    [Test(9)]
    public static void ChangedPackageIsShownAgain() => UiThread.Run(async () =>
    {
        TestInstall client = new TestInstall().WithLoader();
        TestWindow window = await TestWindow.Open(client);
        ShellViewModel shell = window.Shell;
        string zip = Packages.Zip(Packages.Mod("eins", "1.0.0"));
        window.Desktop.Packages = new[] { zip };
        await window.Press(shell, nameof(shell.AddModCommand));
        File.Copy(Packages.Zip(Packages.Mod("eins", "1.1.0")), zip, overwrite: true);
        await window.Accept();
        Check.That(shell.Dialog is InstallViewModel { HasProblem: true } again && again.Rows.Single().Version == "1.1.0" && ModStore.Find(client.Install, "eins") == null);
        await window.Accept();
        Check.That(!shell.HasDialog && ModStore.Find(client.Install, "eins") != null);

        window.Desktop.Packages = new[] { Packages.Zip(Packages.Mod("eins", "1.0.0")) };
        await window.Press(shell, nameof(shell.AddModCommand));
        InstallViewModel older = (InstallViewModel)shell.Dialog!;
        Check.That(older is { Title: "Test eins: ältere Version installieren?", AcceptText: "Trotzdem installieren" } && older.Rows.Single().Warnings.Contains("Installiert ist die neuere Version 1.1.0."), older.Title);
        await window.Accept();
        Check.Equal("1.0.0", ModStore.Find(client.Install, "eins")!.Version.ToString());
    });

    [Test(9)]
    public static void InstallConflictRemoveUndo() => UiThread.Run(async () =>
    {
        TestInstall client = new TestInstall().WithLoader();
        client.Write("mods/loot_mod/loot_settings.json", """{"enemy_corpses": false}""");
        TestWindow window = await TestWindow.Open(client);
        ShellViewModel shell = window.Shell;
        InstallationViewModel page = shell.Help.Installation;

        // A conflict is said before the installation.
        client.Write("powrprof.dll", "x");
        client.Write("plugins/AutolootCoop.dll", "x");
        window.Desktop.Packages = new[] { Packages.Zip(Packages.FromExample("esl.mod.json")) };
        await window.Press(shell, nameof(shell.AddModCommand));
        InstallRow row = ((InstallViewModel)shell.Dialog!).Rows.Single();
        Check.That(row.Warnings.Any(w => w.Contains("So würde die Mod nicht starten")), string.Join(" ", row.Warnings));
        await window.Press(shell.Dialog!, nameof(DialogViewModel.CloseCommand));
        File.Delete(client.PathOf("plugins/AutolootCoop.dll"));
        await window.Press(shell, nameof(shell.AddModCommand));
        Check.That(((InstallViewModel)shell.Dialog!).Rows.Single().Warnings.All(w => !w.Contains("nicht starten")));
        await window.Accept();
        window.Says("wurde übernommen", Tone.Good);

        await window.Show(page);
        Check.That(page is { CanRemoveLoader: true, SetUpText: "Reparieren", LoaderVersion: "0.9.0", HasNothingInstalled: false });
        InstalledRow loot = page.Installed.Single();
        Check.That(loot is { CanImport: true, Version: "2.0.0", Name: "Enshrouded Loot Magnet" });
        await window.Press(loot, nameof(InstalledRow.ImportCommand));
        window.Says("Es gibt schon eigene Daten", Tone.Good);
        await window.Press(loot, nameof(InstalledRow.RemoveCommand));
        Check.That(shell.Question is { Title: "Enshrouded Loot Magnet entfernen?", IsDangerous: true });
        await window.Answer(yes: false);
        Check.That(ModStore.Find(client.Install, "loot_mod") != null);
        await window.Show(shell.Mods);
        await window.Press(shell.Mods.Rows.Single(), nameof(ModRow.RemoveCommand));
        await window.Answer(yes: true);
        window.Says("Enshrouded Loot Magnet ist entfernt. Unter „Hilfe“ kannst du das zurücknehmen.", Tone.Good);
        Check.That(ModStore.Find(client.Install, "loot_mod") == null && shell.Mods.IsEmpty);

        await window.Show(page);
        Check.That(page.UndoText.StartsWith("Enshrouded Loot Magnet entfernt, ", StringComparison.Ordinal), page.UndoText);
        await window.Press(page, nameof(page.UndoCommand));
        await window.Answer(yes: false);
        Check.That(ModStore.Find(client.Install, "loot_mod") == null);
        await window.Press(page, nameof(page.UndoCommand));
        await window.Answer(yes: true);
        Check.That(ModStore.Find(client.Install, "loot_mod") != null && page.Installed.Count == 1);
        Check.That(page.UndoText.StartsWith("Enshrouded Loot Magnet zurückgenommen, ", StringComparison.Ordinal), page.UndoText);
        Check.Equal("Enshrouded Loot Magnet entfernt|Enshrouded Loot Magnet installiert|ESL Loader installiert", string.Join("|", page.History.Select(h => h.Text)), "without the last one");

        await window.Press(page, nameof(page.RemoveLoaderCommand));
        await window.Answer(yes: true);
        Check.That(page is { CanRemoveLoader: false, SetUpText: "ESL Loader einrichten" } && !shell.IsSetUp, shell.Message?.Text);
    });
}
