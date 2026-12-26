using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using Esl.Core;
using Esl.ViewModels;

namespace Esl.Tests;

/// <summary>One test or more for every defect that the review of 0.10.0 found.</summary>
public static class SafetyTests
{
    private static readonly byte[] NotJson = "{ kaputt"u8.ToArray();

    // --- on and off ---

    [Test(5)]
    public static void AStartWithoutTheLoaderSwitchesNothingOff()
    {
        // A server that has no loader yet: the copies of its world lie in the folder "esl" already.
        TestInstall fresh = new();
        fresh.Write("esl/backups/welten/x/meta.json", "{}");
        Start(fresh);
        Check.That(!File.Exists(fresh.PathOf("esl/state/mode.json")), "nobody switched anything off");
        fresh.WithLoader();
        fresh.Add(Packages.Mod("a_mod", "1.0.0"));
        Check.That(ModeSwitch.Read(fresh.Install).On, "the first mod is on");

        // The loader is broken, so the start goes without it. After the repair everything is as before.
        File.Delete(fresh.PathOf("esl/loader/esl_core.dll"));
        Start(fresh);
        fresh.WithLoader();
        Check.That(ModeSwitch.Read(fresh.Install).On && Proxy.StateOf(fresh.Install) == ProxyState.Ours, "the user never switched the mods off");
        Start(fresh);
        Check.That(!ModeSwitch.Read(fresh.Install).On, "now he does");

        static void Start(TestInstall test) => new GameStart(test.Install, "launcher") { OpenUri = _ => { } }.WithoutMods();
    }

    // --- lost input ---

    [Test(9)]
    public static void SavingOneFieldLeavesTheTextOfTheNextOne() => UiThread.Run(async () =>
    {
        TestInstall client = WindowTests.ClientWithAllKinds();
        TestWindow window = await TestWindow.Open(client);
        SettingsViewModel page = window.Shell.ModDetail.Settings;
        await window.ShowMod("loot_mod");
        SettingRow world = page.AdvancedFields[1], budget = page.AdvancedFields[2];
        // The window writes a value that is said to have changed over what is being typed.
        List<string> said = Follow(budget);
        await window.Enter(() => world.Text = "Meine Welt");
        await window.Press(window.Shell, nameof(ShellViewModel.RefreshCommand));
        Check.Equal("", string.Join(",", said));
        await window.Enter(() => budget.Text = "4000");
        Check.That(budget.Text == "4000" && said.Count > 0);

        TestInstall server = WindowTests.Server();
        window = await TestWindow.Open(server);
        await window.ShowMod("loot_mod_server", window.Shell.ModDetail.Players);
        PlayersViewModel players = window.Shell.ModDetail.Players;
        said = Follow(players.Players[1]);
        await window.Enter(() => players.Players[0].Label = "Freund");
        Check.That(!said.Contains(nameof(PlayerRow.Label)) && !said.Contains("alles"), string.Join(",", said));
    });

    [Test(9)]
    public static void AChosenValueIsShownAtOnce() => UiThread.Run(async () =>
    {
        TestWindow window = await TestWindow.Open(WindowTests.ReadyServer());
        ServerSettingsViewModel page = window.Shell.ServerSettings;
        await window.Show(page);
        List<string> box = Follow(page.Preset), said = Follow(page);
        page.Preset.Value = page.PresetChoices.Single(c => c.Id == ServerConfig.OwnPreset);
        // Before it is saved. Later it could undo what is typed after it.
        Check.Equal(nameof(page.Preset.Value), string.Join(",", box));
        Check.That(said.Contains(nameof(page.PresetHelp)), "the text below the box follows");
        await window.Shell.Settled();
        await page.Preset.Saving;
        Check.Equal(nameof(page.Preset.Value), string.Join(",", box));
        Check.That(page.UsesOwnValues && page.PresetHelp == "Du stellst jeden Wert selbst ein.", page.PresetHelp);
    });

    [Test(9)]
    public static void ARefusedValueGoesBackInTheWindow() => UiThread.Run(async () =>
    {
        TestInstall server = WindowTests.Server();
        TestWindow window = await TestWindow.Open(server);
        ServerPermissions permissions = new(server.Install, "standard");
        permissions.SetLimits(true, false, null, null);
        await window.ShowMod("loot_mod_server", window.Shell.ModDetail.Settings);
        ServerLimitsViewModel limits = window.Shell.ModDetail.Settings.Limits!;
        List<string> said = Follow(limits);
        using (new FileStream(server.PathOf("esl/config/standard/loot_mod_server/loot_server_settings.json.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            await window.Enter(() => limits.MaxRadius = 5);
        Check.That(window.Shell.Message is { Tone: Tone.Problem } && limits.MaxRadius == 8, window.Shell.Message?.Text);
        Check.That(said.Count > 0, "the slider goes back");
    });

    [Test(9)]
    public static void AnActionEndsWithThePageThatItMade() => UiThread.Run(async () =>
    {
        TestInstall server = WindowTests.ReadyServer();
        TestWindow window = await TestWindow.Open(server);
        await window.Show(window.Shell.ServerSettings);
        ServerConfig.SetText(server.Install, "name", "Neuer Name");
        // The second reading makes the first one worthless. Whoever waited for that one would see the old name.
        Task first = window.Shell.RefreshAsync(), second = window.Shell.RefreshAsync();
        await first;
        Check.Equal("Neuer Name", window.Shell.ServerSettings.Name.Value);
        await second;
    });

    [Test(9)]
    public static void AnOpenDialogIsNotReplaced() => UiThread.Run(async () =>
    {
        TestInstall client = WindowTests.Client();
        TestWindow window = await TestWindow.Open(client);
        ShellViewModel shell = window.Shell;
        // Both were clicked before the first one was there.
        Task profile = ProfileDialogViewModel.OpenNew(shell), install = shell.ShowInstall(new[] { Packages.Zip(Packages.Mod("a_mod", "1.0.0")) });
        await Task.WhenAll(profile, install);
        await shell.Settled();
        Check.That(shell.Dialog is ProfileDialogViewModel, shell.Dialog?.Title);

        shell.Ask("Erste Frage", "", "Ja", () => Task.CompletedTask);
        shell.Ask("Zweite Frage", "", "Ja", () => throw new InvalidOperationException("nobody has read it"));
        Check.Equal("Erste Frage", shell.Question!.Title);
        await window.Answer(yes: true);
    });

    // --- files that somebody else holds or has damaged ---

    [Test(9)]
    public static void TheClockSurvivesALockedFile() => UiThread.Run(async () =>
    {
        TestInstall server = WindowTests.ReadyServer();
        TestWindow window = await TestWindow.Open(server);
        await window.Show(window.Shell.ServerOverview);
        using (new FileStream(server.PathOf(ServerConfig.FileName), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            for (int i = 0; i < 3; ++i)
                await window.Shell.PollAsync();
            Check.That(!window.Shell.HasMessage, window.Shell.Message?.Text);
        }
        ServerConfig.SetText(server.Install, "name", "Danach");
        await window.Shell.PollAsync();
        await window.Shell.Settled();
        Check.Equal("Danach", window.Shell.ServerOverview.ServerName);
    });

    [Test(9)]
    public static void TheClockSaysAProblemOnce() => UiThread.Run(async () =>
    {
        TestInstall client = WindowTests.ClientWithAllKinds();
        TestWindow window = await TestWindow.Open(client);
        ShellViewModel shell = window.Shell;
        await window.ShowMod("loot_mod");
        await window.Enter(() => shell.ModDetail.Settings.Fields[2].Number = 7);
        string file = client.PathOf("esl/config/standard/loot_mod/loot_settings.json");
        using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            File.SetLastWriteTimeUtc(client.PathOf("esl/state/mode.json"), DateTime.UtcNow);
            await Poll();
            window.Says("wird gerade von einem anderen Programm benutzt", Tone.Problem);
            await window.Press(shell, nameof(shell.CloseMessageCommand));
            await Poll();
            Check.That(!shell.HasMessage, "said once, not every two seconds");
            await window.Press(shell, nameof(shell.RefreshCommand));
            Check.That(shell.HasMessage, "who asks gets an answer");
        }
        Core.Files.WriteAtomic(file, Packages.Text("""{"corpse_radius_m": 3.0}"""));
        await Poll();
        Check.Equal(3.0, shell.ModDetail.Settings.Fields[2].Number);

        async Task Poll()
        {
            await shell.PollAsync();
            await shell.Settled();
        }
    });

    [Test(9)]
    public static void TheWindowOpensWithoutItsOwnSettings() => UiThread.Run(async () =>
    {
        string data = TestFolder.New("window"), path = Path.Combine(data, "EnshroudedModloader", "launcher.json");
        Core.Files.WriteAtomic(path, Packages.Text("""{"schema": 1, "side": "server"}"""));
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            TestWindow window = await TestWindow.Open(data, null);
            Check.That(window.Shell is { IsClient: true, IsLoading: false });
        }
        Core.Files.WriteAtomic(path, NotJson);
        Check.That((await TestWindow.Open(data, null)).Shell is { IsClient: true, IsLoading: false });
    });

    [Test(9)]
    public static void EmptyValuesInTheFileOfTheServer() => UiThread.Run(async () =>
    {
        TestInstall server = WindowTests.ReadyServer();
        JsonObject file = Documents.ParseObject(File.ReadAllBytes(server.PathOf(ServerConfig.FileName)));
        file["voiceChatMode"] = "";
        file["gameSettingsPreset"] = "";
        server.Write(ServerConfig.FileName, Documents.ToBytes(file));
        TestWindow window = await TestWindow.Open(server);
        await window.Show(window.Shell.ServerSettings);
        Check.That(window.Shell.ServerSettings.HasSettings && !window.Shell.HasMessage, window.Shell.Message?.Text);
        await window.Show(window.Shell.ServerOverview);
        Check.That(window.Shell.ServerOverview.HasFacts && !window.Shell.HasMessage, window.Shell.Message?.Text);
    });

    [Test(6)]
    public static void ADamagedRecordOfTheServerIsNoRecord()
    {
        TestInstall server = WindowTests.ReadyServer();
        server.Write("logs/enshrouded_server.log", "kurz");
        string path = Path.Combine(server.Install.PrivateDirectory, "server.json");
        foreach ((string key, JsonNode value) in new (string, JsonNode)[] { ("logTail", "keine Zahl"), ("logSize", -5), ("logTail", new string('A', 512)), ("created", "9223372036854775807"), ("created", "-1"), ("log", "\0") })
        {
            JsonObject record = new()
            {
                ["schema"] = 1, ["pid"] = 4, ["created"] = DateTime.UtcNow.ToFileTimeUtc().ToString(), ["path"] = server.Install.ExePath,
                ["log"] = server.PathOf("logs/enshrouded_server.log"), ["logSize"] = 1, ["logTail"] = "", ["stopSentAt"] = "",
            };
            record[key] = value;
            Core.Files.WriteAtomic(path, Documents.ToBytes(record));
            ServerControl control = new(server.Install);
            Check.Equal(ServerPhase.Stopped, control.Phase());
            control.EndedByItself();
            Check.That(!control.IsOnline());
        }
    }

    /// <summary>Signing out of Windows ends the server, and so does shutting down with fast startup, which does not count as a new start.</summary>
    [Test(6)]
    public static void SigningOutIsNoCrashOfTheServer()
    {
        TestInstall server = WindowTests.ReadyServer();
        DateTime started = DateTime.UtcNow.AddMinutes(-1);
        Core.Files.WriteAtomic(Path.Combine(server.Install.PrivateDirectory, "server.json"), Documents.ToBytes(new JsonObject
        {
            ["schema"] = 1, ["pid"] = 4, ["created"] = started.ToFileTimeUtc().ToString(), ["path"] = server.Install.ExePath,
            ["log"] = server.PathOf("logs/enshrouded_server.log"), ["logSize"] = 0, ["logTail"] = "", ["stopSentAt"] = "",
        }));
        ServerControl control = new(server.Install);
        DateTime? real = ServerControl.ReadSignIn();
        Check.That(real == null || (real < DateTime.UtcNow && real > DateTime.UtcNow.AddYears(-1)), $"{real:O}");
        try
        {
            ServerControl.SignedInAt = () => started.AddSeconds(30);
            Check.That(control.EndedByItself() == null, "signed in after the start");
            ServerControl.SignedInAt = () => started.AddHours(-1);
            Check.That(control.EndedByItself() != null, "in the same session");
            ServerControl.SignedInAt = () => null;
            Check.That(control.EndedByItself() != null, "not known");

            // From here on with what the start writes down.
            server.WithRealProgram(0, 0);
            Check.That(!IsCrash(DateTime.UtcNow.AddHours(-1), DateTime.UtcNow.AddMinutes(1)), "another sign-in");
            DateTime signIn = DateTime.UtcNow.AddHours(-1);
            Check.That(IsCrash(signIn, signIn), "still the same one");
            Check.That(IsCrash(null, DateTime.UtcNow.AddMinutes(1)), "started by a task before anybody signed in: it goes on running");
        }
        finally
        {
            ServerControl.SignedInAt = ServerControl.ReadSignIn;
            ServerTests.KillLeftOver(server);
        }

        bool IsCrash(DateTime? atStart, DateTime? later)
        {
            ServerControl.SignedInAt = () => atStart;
            control.Start();
            ServerControl.SignedInAt = () => later;
            Check.That(control.EndedByItself() == null, "runs");
            ServerTests.KillLeftOver(server);
            return control.EndedByItself() != null;
        }
    }

    [Test(6)]
    public static void AnOldCopyThatStaysIsNoReasonToRefuseAChange()
    {
        TestInstall server = WindowTests.Server();
        ServerConfig.CreateDefault(server.Install, "Höhle der Beispiele");
        string folder = ServerConfig.CopyDirectory(server.Install);
        Directory.CreateDirectory(folder);
        string old = Path.Combine(folder, "enshrouded_server-20200101-000000-000.json");
        for (int i = 0; i < 30; ++i)
            File.WriteAllText(old.Replace("-000.json", $"-{i:000}.json"), "{}");
        File.SetAttributes(old, FileAttributes.ReadOnly);
        try
        {
            ServerConfig.SetText(server.Install, "name", "Geht");
            Check.Equal("Geht", ServerConfig.Read(server.Install).Name);
        }
        finally
        {
            if (File.Exists(old))
                File.SetAttributes(old, FileAttributes.Normal);
        }
    }

    // --- updating ---

    [Test(9)]
    public static void AnOlderLoaderInTheFolderIsNamed() => UiThread.Run(async () =>
    {
        string folder = TestFolder.New("pakete"), before = BundledLoader.Folder;
        try
        {
            BundledLoader.Folder = folder;
            File.Copy(Packages.Zip(Packages.Loader(12)), Path.Combine(folder, "ESL-Loader-v0.9.12-client.zip"));
            TestInstall client = WindowTests.Client();
            TestWindow window = await TestWindow.Open(client);
            await window.Show(window.Shell.Mods);
            Notice notice = window.Shell.Mods.Notices.Single();
            Check.That(notice is { ActionText: "Aktualisieren" } && notice.Text.Contains("ältere Version von ESL Loader"), notice.Text);
            await window.Press(window.Shell, nameof(ShellViewModel.SetUpCommand));
            await window.Accept();
            Check.That(window.Shell.Mods.Notices.Count == 0 && ModSwitchIsOn(client));
        }
        finally
        {
            BundledLoader.Folder = before;
        }

        static bool ModSwitchIsOn(TestInstall test) => ModeSwitch.Read(test.Install).On && ModStore.Load(test.Install).Count == 2;
    });

    // --- Windows says no ---

    [Test(8)]
    public static void AFileInUseIsSaidInGerman()
    {
        string path = Path.Combine(TestFolder.New("locked"), "x.json");
        File.WriteAllText(path, "{}");
        using FileStream held = new(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        string text = Check.Fails(ExitCode.InternalError, () => Documents.Read(path, null)).Message;
        Check.That(text.EndsWith("wird gerade von einem anderen Programm benutzt.", StringComparison.Ordinal), text);
        Check.That(SafeNames.PathProblem("a/COM¹.txt") != null && SafeNames.PathProblem("lpt³") != null);
    }

    [Test(9)]
    public static void WhatWindowsRefusesIsSaidInPlainWords() => UiThread.Run(async () =>
    {
        TestWindow window = await TestWindow.Open(WindowTests.ReadyServer());
        window.Shell.Report(new COMException("OpenClipboard Failed", unchecked((int)0x800401D0)));
        window.Says("Zwischenablage", Tone.Problem);
        window.Shell.Report(new Win32Exception(2));
        Check.That(!window.Shell.Message!.Text.Contains("Interner Fehler") && !window.Shell.Message.Text.Contains("Win32Exception"), window.Shell.Message.Text);
    });

    // --- packages from strangers ---

    [Test(3)]
    public static void DamagedPackagesAreRefusedAndNeverCrash()
    {
        byte[] good = File.ReadAllBytes(Packages.Zip(Packages.Mod("a_mod", "1.0.0", null, new ZipItem("extra.json", Packages.Text("""{"a": 1}""")))));
        string path = Path.Combine(TestFolder.New("zip"), "paket.zip");
        Random random = new(20261225);
        byte[] nasty = { 0x00, 0xFF, 0x7F, 0x80, 0x01 };
        for (int i = 0; i < 400; ++i)
        {
            byte[] data = (byte[])good.Clone();
            for (int n = random.Next(1, 6); n > 0; --n)
                data[random.Next(data.Length)] = random.Next(2) == 0 ? nasty[random.Next(nasty.Length)] : (byte)random.Next(256);
            if (random.Next(8) == 0)
                data = data[..random.Next(data.Length)];
            Try(data);
        }
        // Only the directory at the end, where sizes and places stand.
        int directory = good.AsSpan().LastIndexOf("PK\u0001\u0002"u8);
        for (int at = good.AsSpan().IndexOf("PK\u0001\u0002"u8); at < good.Length; ++at)
        {
            foreach (byte value in nasty)
            {
                byte[] data = (byte[])good.Clone();
                data[at] = value;
                Try(data);
            }
        }
        Check.That(directory > 0);

        void Try(byte[] data)
        {
            File.WriteAllBytes(path, data);
            try
            {
                using Package package = Package.Open(path);
            }
            catch (Exception e) when (e is EslException or IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    [Test(3)]
    public static void DamagedDllsAreReadWithoutACrash()
    {
        byte[] good = FakeDll.Build(new[] { "CreateModInstance", "EslModOpen" }, "x");
        Random random = new(20261225);
        for (int i = 0; i < 20000; ++i)
        {
            byte[] data = (byte[])good.Clone();
            for (int n = random.Next(1, 8); n > 0; --n)
                data[random.Next(Math.Min(data.Length, 1024))] = random.Next(2) == 0 ? (byte)0xFF : (byte)random.Next(256);
            PortableExecutable.TryRead(data);
        }
    }

    /// <summary>Names of what the window is told to read again. An empty name stands for everything.</summary>
    private static List<string> Follow(INotifyPropertyChanged row)
    {
        List<string> said = new();
        row.PropertyChanged += (_, e) => said.Add(e.PropertyName is { Length: > 0 } name ? name : "alles");
        return said;
    }
}
