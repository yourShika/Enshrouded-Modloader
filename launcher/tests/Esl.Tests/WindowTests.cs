using System.Reflection;
using System.Text.Json.Nodes;
using System.Windows.Input;
using Esl.Core;
using Esl.ViewModels;

namespace Esl.Tests;

/// <summary>The view models behind every button and page, without a window.</summary>
public static partial class WindowTests
{
    private const string LootFolder = "esl/config/standard/loot_mod/";
    private const string Player = "0x0123456789abcdef";
    private const string OtherPlayer = "0x00000000000000ff";

    /// <summary>A client with loader and both 2.0.0 mods.</summary>
    internal static TestInstall Client()
    {
        TestInstall test = new TestInstall().WithLoader();
        test.Add(Packages.FromExample("esl.mod.minimap.json"));
        test.Add(Packages.FromExample("esl.mod.json"));
        return test;
    }

    internal static TestInstall Server(string version = "2.1.0")
    {
        TestInstall test = new TestInstall(Side.Server, "27410843").WithLoader();
        test.Add(Packages.ServerMod(version));
        test.Write("esl/data/loot_mod_server/seen_players.json", $$"""
            {"schema": 1, "players": [
              {"key": "{{Player}}", "slot": 1, "rights": 15, "first": "2026-12-24T10:00:00Z", "last": "2026-12-24T12:00:00Z", "online": true},
              {"key": "{{OtherPlayer}}", "slot": 2, "rights": 1, "first": "2026-12-24T10:00:00Z", "last": "2026-12-24T11:00:00Z", "online": false}]}
            """);
        return test;
    }

    [Test(9)]
    public static void FindsTheTargetsAndSwitchesBetweenThem() => UiThread.Run(async () =>
    {
        TestInstall client = Client(), server = Server();
        TestWindow window = await TestWindow.Open(client, server);
        ShellViewModel shell = window.Shell;
        Check.That(shell is { IsClient: true, IsServer: false, BuildText: "27410447", LoaderText: "Eingerichtet", StateTitle: "Enshrouded läuft nicht", StateDetail: "Nächster Start: 2 Mods, Profil „Standard“" });
        Check.Equal(client.Folder, shell.Folder);
        Check.Equal("Standard", shell.SelectedProfile!.Name);
        Check.Equal("Standard", string.Join(",", shell.Profiles.Select(p => p.Name)));
        Check.Equal("Spiel: Mods,Spiel: Andere Loader,Server: Übersicht,Server: Mods,Server: Rollen,Server: Einstellungen,Hilfe", string.Join(",", shell.Entries));

        await window.ShowMod("loot_mod", shell.ModDetail.Exclusions);
        await window.Press(shell, nameof(shell.SelectServerCommand));
        Check.That(shell is { IsServer: true, BuildText: "27410843", StartText: "_Server starten", StateTitle: "Server ist aus" });
        Check.Equal(server.Folder, shell.Folder);
        Check.Equal("Standard", shell.SelectedProfile!.Name);
        Check.That(shell.SelectedPage.Shown == shell.Mods && shell.SelectedEntry.Side == Side.Server, "the settings of a mod of the other side are left");
        Check.Equal("loot_mod_server", shell.Mods.Rows.Single().Id);
        await window.Press(shell, nameof(shell.SelectClientCommand));
        Check.Equal(2, shell.Mods.Rows.Count);
        await window.Press(shell, nameof(shell.ShowFolderCommand));
        Check.Equal(client.Folder, window.Desktop.Opened.Single());
    });

    [Test(9)]
    public static void SteamFolderAndOwnFolder() => UiThread.Run(async () =>
    {
        TestInstall steam = Client(), other = new TestInstall(build: "1"), server = Server();
        string data = TestFolder.New("window");
        TestWindow window = await TestWindow.Open(data, Path.GetFullPath(Path.Combine(steam.Folder, "..", "..", "..")));
        ShellViewModel shell = window.Shell;
        Check.Equal(steam.Folder, shell.Folder);
        Check.That(!shell.IsOwnFolder);

        window.Desktop.Folder = null;
        await window.Press(shell, nameof(shell.ChooseFolderCommand));
        Check.Equal(steam.Folder, shell.Folder, "cancelled");
        window.Desktop.Folder = TestFolder.New("empty");
        await window.Press(shell, nameof(shell.ChooseFolderCommand));
        window.Says("weder „enshrouded.exe“ noch „enshrouded_server.exe“", Tone.Problem);
        Check.Equal(steam.Folder, shell.Folder);
        window.Desktop.Folder = other.Folder;
        await window.Press(shell, nameof(shell.ChooseFolderCommand));
        Check.That(shell.Folder == other.Folder && shell.IsOwnFolder && shell.BuildText == "1");
        Check.That(shell.Mods is { NeedsLoader: true, IsEmpty: false });

        // The folder of the other target switches to it.
        window.Desktop.Folder = server.Folder;
        await window.Press(shell, nameof(shell.ChooseFolderCommand));
        Check.That(shell.IsServer && shell.Folder == server.Folder);
        window.Says("In diesem Ordner liegt der Dedicated Server", Tone.Neutral);

        // Both choices are remembered.
        shell = (window = await TestWindow.Open(data, null)).Shell;
        Check.That(shell.IsServer && shell.Folder == server.Folder);
        await window.Press(shell, nameof(shell.SelectClientCommand));
        Check.Equal(other.Folder, shell.Folder);
        await window.Press(shell, nameof(shell.UseSteamFolderCommand));
        Check.That(!shell.HasInstall && !shell.CanStart && !shell.IsOwnFolder, "no Steam in this window");
    });

    [Test(9)]
    public static void NothingFound() => UiThread.Run(async () =>
    {
        TestWindow window = await TestWindow.Open();
        Check.That(window.Shell is { HasInstall: false, CanStart: false, CanStop: false, CanKill: false, HasProfiles: false, HasMessage: false });
        Check.That(window.Shell.FolderProblem.StartsWith("In deiner Steam-Bibliothek ist das Spiel nicht zu finden.", StringComparison.Ordinal) && window.Shell.FolderProblem.Contains("„enshrouded.exe“"));
        // Every page and the timer have to live with it.
        foreach (NavEntry entry in window.Shell.Entries.ToList())
        {
            await window.Enter(() => window.Shell.SelectedEntry = entry);
            Check.That(window.Shell.SelectedEntry == entry && window.Shell.ShowsPage == (entry.Page == window.Shell.Help || entry.Page == window.Shell.ServerOverview) && window.Shell.ShowsMissing != window.Shell.ShowsPage, entry.ToString());
        }
        await window.Shell.PollAsync();
        await window.Press(window.Shell, nameof(ShellViewModel.StartCommand));
        await window.Press(window.Shell, nameof(ShellViewModel.StartWithoutModsCommand));
        await window.Press(window.Shell, nameof(ShellViewModel.StartWithModsCommand));
        await window.Press(window.Shell, nameof(ShellViewModel.AddModCommand));
        await window.Press(window.Shell, nameof(ShellViewModel.SetUpCommand));
        Check.That(!window.Shell.HasMessage && window.Shell.IsFree, window.Shell.Message?.Text);
        // A page of the server points to the one that explains how to get a server.
        await window.Press(window.Shell, nameof(ShellViewModel.SelectServerCommand));
        await window.Show(window.Shell.ServerRoles);
        Check.That(window.Shell.ShowsMissing && window.Shell.MissingText.Contains("„Übersicht“"));
        await window.Press(window.Shell, nameof(ShellViewModel.ShowOverviewCommand));
        Check.That(window.Shell.SelectedPage == window.Shell.ServerOverview && window.Shell.ShowsPage);
    });

    [Test(9)]
    public static void StartWithProfileAndWithoutMods() => UiThread.Run(async () =>
    {
        TestInstall client = Client();
        Profiles.Create(client.Install, "Nur Loot", new[] { "loot_mod" }, "standard");
        ModeSwitch.SwitchOff(client.Install, "cli");
        TestWindow window = await TestWindow.Open(client);
        ShellViewModel shell = window.Shell;
        // Switched off: the big button does what the bar says, the other one is beside it.
        Check.That(shell is { ShowsStart: true, ShowsStartWithMods: true, ShowsStartWithoutMods: false, ShowsStop: false, StartText: "_Ohne Mods spielen", StartWithModsText: "_Mit Mods spielen" });
        await window.Press(shell, nameof(shell.StartCommand));
        window.Says("Ohne Mods. Andere Loader wurden nicht gefunden.", Tone.Neutral);
        Check.That(!ModeSwitch.Read(client.Install).On);
        window.Desktop.Opened.Clear();
        Check.That(shell.Mods.Notices.Single().Text.StartsWith("Alle Mods sind gerade ausgeschaltet.", StringComparison.Ordinal));
        await window.Press(shell.Mods.Notices.Single(), nameof(Notice.ActionCommand));
        window.Says("Die Mods sind damit wieder eingeschaltet.", Tone.Good);
        Check.Equal("Nächster Start: 2 Mods, Profil „Standard“", shell.StateDetail);
        Check.That(shell is { ShowsStart: true, ShowsStartWithMods: false, ShowsStartWithoutMods: true, StartText: "_Spielen" });
        ModeSwitch.SwitchOff(client.Install, "cli");
        await window.Press(shell, nameof(shell.RefreshCommand));
        await window.Press(shell, nameof(shell.StartWithModsCommand));
        Check.Equal(Steam.ClientStartUri, window.Desktop.Opened.Single());
        window.Says("mit dem Profil „Standard“", Tone.Good);
        Check.That(ModeSwitch.Read(client.Install) is { On: true, Profile: "standard" });
        Check.Equal("Eingerichtet", shell.LoaderText);
        Check.Equal(0, shell.Mods.Notices.Count);

        await window.Press(shell, nameof(shell.StartWithoutModsCommand));
        Check.Equal(2, window.Desktop.Opened.Count);
        window.Says("Ohne Mods. Andere Loader wurden nicht gefunden.", Tone.Neutral);
        Check.Equal(ProxyState.Off, Proxy.StateOf(client.Install));
        Check.Equal("Mods sind ausgeschaltet", shell.StateDetail);
        Check.Equal("Standard", shell.SelectedProfile!.Name, "the profile is remembered");
        await window.Enter(() => shell.SelectedProfile = shell.Profiles.First(p => p.Id == "nur-loot"));
        Check.That(ModeSwitch.Read(client.Install) is { On: true, Profile: "nur-loot" } && Proxy.StateOf(client.Install) == ProxyState.Ours);
        window.Says("Die Mods sind damit wieder eingeschaltet.", Tone.Good);
        await window.Enter(() => shell.SelectedProfile = shell.Profiles.First(p => p.Id == "standard"));
        Check.That(!shell.Message!.Text.Contains("wieder eingeschaltet"), shell.Message.Text);

        client.Write("greeneye/loader.log", "x");
        client.Write("dbgcore.dll", "Greeneye Loader");
        await window.Press(shell, nameof(shell.StartWithoutModsCommand));
        window.Says("Die Mods des ESL Loaders sind aus. Andere Loader starten trotzdem", Tone.Neutral);
        await window.Press(shell, nameof(shell.CloseMessageCommand));
        Check.That(!shell.HasMessage);
    });

    [Test(9)]
    public static void RemarksComeBeforeTheStart() => UiThread.Run(async () =>
    {
        TestInstall client = new TestInstall().WithLoader();
        client.Add(Packages.Mod("both_sides", "1.0.0", m =>
        {
            m["counterpart"]!["required"] = true;
            m["counterpart"]!["note"]!["de"] = "Der Server braucht sie auch.";
        }));
        ModeSwitch.UseProfile(client.Install, Profiles.Active(client.Install)!.Id, "cli");
        TestWindow window = await TestWindow.Open(client);
        ShellViewModel shell = window.Shell;
        Check.That(shell.Mods.Rows.Single().IsOn);
        await window.Press(shell, nameof(shell.StartCommand));
        Check.That(shell.Question!.Text.Contains("Der Server braucht sie auch."), shell.Question.Text);
        Check.Equal(0, window.Desktop.Opened.Count, "nothing starts before the answer");
        await window.Answer(yes: false);
        Check.Equal(0, window.Desktop.Opened.Count);
        await window.Press(shell, nameof(shell.StartCommand));
        await window.Answer(yes: true);
        Check.Equal(1, window.Desktop.Opened.Count);
    });

    /// <summary>A screen reader reads ToString of a list row: that must not be the name of the class.</summary>
    [Test(9)]
    public static void EveryListRowHasAReadableName()
    {
        // The ToString that the compiler writes for a record lists the class and all fields.
        string[] silent = typeof(ModRow).Assembly.GetTypes().Append(typeof(PlannedChange))
            .Where(t => t.IsPublic && (t == typeof(PlannedChange) || t.Name.EndsWith("Row") || t.Name.EndsWith("Hit") || t.Name.EndsWith("Notice") || t.Name.EndsWith("Entry")))
            .Where(t => t.GetMethod("ToString", Type.EmptyTypes) is not { } text || text.DeclaringType == typeof(object)
                || text.IsDefined(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute), false))
            .Select(t => t.Name).ToArray();
        Check.Equal("", string.Join(", ", silent), "rows without a name");
    }

    /// <summary>Good news goes by itself, a problem waits for the user.</summary>
    [Test(9)]
    public static void MessagesCloseByThemselves() => UiThread.Run(async () =>
    {
        TestWindow window = await TestWindow.Open(Client());
        ShellViewModel shell = window.Shell;
        shell.Show("Gut", Tone.Good);
        shell.CloseOldMessage();
        shell.CloseOldMessage(TimeSpan.FromSeconds(7));
        Check.That(shell.HasMessage);
        shell.CloseOldMessage(TimeSpan.FromSeconds(8));
        Check.That(!shell.HasMessage);
        shell.Show("Schlecht", Tone.Problem);
        shell.CloseOldMessage(TimeSpan.FromHours(1));
        Check.That(shell.HasMessage);
    });

    /// <summary>The frame that every dialog stands on.</summary>
    [Test(9)]
    public static void DialogRefusesAndCloses() => UiThread.Run(async () =>
    {
        TestWindow window = await TestWindow.Open(Client());
        ShellViewModel shell = window.Shell;
        SampleDialog dialog = new(shell);
        shell.Open(dialog);
        Check.That(shell is { HasDialog: true, IsFree: false } && dialog is { HasAccept: true, HasExtra: true, CloseText: "Abbrechen", HasProblem: false });
        await window.Accept();
        Check.That(shell is { HasDialog: true, HasMessage: false } && dialog.Problem == "Diesen Namen gibt es schon.", "the refusal stands in the dialog");
        dialog.Allow(false);
        await window.Press(dialog, nameof(dialog.AcceptCommand));
        Check.Equal(1, dialog.Accepted, "not while it is off");
        await window.Press(dialog, nameof(dialog.ExtraCommand));
        Check.That(shell is { HasDialog: true, HasQuestion: true }, "the question comes on top");
        await window.Answer(yes: true);
        Check.That(shell.IsFree);

        // "Abbrechen" would cancel nothing, and nobody would see the refusal.
        dialog = new SampleDialog(shell);
        shell.Open(dialog);
        dialog.AcceptCommand.Execute(null);
        Check.That(!dialog.IsIdle);
        await window.Press(dialog, nameof(dialog.CloseCommand));
        Check.That(shell.Dialog == dialog && dialog is { IsIdle: true, HasProblem: true });
        await window.Press(dialog, nameof(dialog.CloseCommand));
        Check.That(shell.IsFree);
    });

    internal sealed class SampleDialog : DialogViewModel
    {
        public SampleDialog(ShellViewModel shell) : base(shell, "Profil bearbeiten") { }

        /// <summary>Drawn as the content, because no template belongs to this class.</summary>
        public override string ToString() => "Hier steht der Inhalt des Dialogs.";

        public override string AcceptText => "Speichern";
        public override string ExtraText => "Löschen …";
        public int Accepted { get; private set; }

        public void Allow(bool isAllowed) => CanAccept = isAllowed;

        protected override Task AcceptAsync()
        {
            ++Accepted;
            return RunAsync("Wird gespeichert …", () => throw new EslException(ExitCode.Usage, "Diesen Namen gibt es schon."));
        }

        protected override Task ExtraAsync()
        {
            Shell.Ask("Löschen?", "", "Löschen", () =>
            {
                Close();
                return Task.CompletedTask;
            });
            return Task.CompletedTask;
        }
    }

    /// <summary>The game goes on running, and the window says that changes need a restart.</summary>
    [Test(9)]
    public static void RunningClient() => UiThread.Run(async () =>
    {
        TestInstall client = Client().WithRealProgram(-1, 0);
        TestWindow window = await TestWindow.Open(client);
        ShellViewModel shell = window.Shell;
        ModeSwitch.UseProfile(client.Install, "standard", "cli");
        try
        {
            // The program looks for its settings in its own folder.
            ConsoleSignal.StartHidden(client.Install.ExePath, client.Folder);
            await shell.PollAsync();
            await shell.Settled();
            Check.That(shell is { StateTitle: "Enshrouded läuft", CanStart: false, ShowsStart: false, ShowsStartWithoutMods: false, ShowsStop: false });
            await window.Press(shell.Mods.Rows[0], nameof(ModRow.ToggleCommand));
            window.Says("Das gilt erst, wenn du das Spiel neu startest.", Tone.Attention);
            window.Desktop.Packages = new[] { Packages.Zip(Packages.Mod("eins", "1.0.0")) };
            await window.Press(shell, nameof(shell.AddModCommand));
            await window.Accept();
            Check.That(shell.Dialog is { Problem: "Das Spiel läuft noch. Bitte zuerst beenden." }, "the dialog stays, so that it can be tried again");
        }
        finally
        {
            ServerTests.KillLeftOver(client);
        }
    });

    [Test(9)]
    public static void PollReadsOnlyAfterAChange() => UiThread.Run(async () =>
    {
        TestInstall client = Client();
        Profiles.Create(client.Install, "Nur Loot", new[] { "loot_mod" }, null);
        TestWindow window = await TestWindow.Open(client);
        int reads = 0;
        window.Shell.PropertyChanged += (_, e) => reads += e.PropertyName == nameof(ShellViewModel.LoaderText) ? 1 : 0;
        for (int i = 0; i < 3; ++i)
            await window.Shell.PollAsync();
        Check.Equal(0, reads);
        Check.Equal(0, Output.Esl(client, "profile", "use", "nur-loot").Code);
        await window.Shell.PollAsync();
        await window.Shell.Settled();
        Check.Equal(1, reads);
        Check.Equal("Nur Loot", window.Shell.SelectedProfile!.Name);
        Check.That(window.Shell.Mods.Rows.First(r => r.Id == "minimap_mod") is { IsOn: false });
    });

    /// <summary>Runs after all others: a new button without a test is noticed here.</summary>
    [Test(10)]
    public static void EveryCommandWasPressedByATest()
    {
        if (TestWindow.Pressed.Count < 5)
            throw new SkipException("only together with the tests of criteria 6 and 9");
        List<string> missing = CommandNames().Except(TestWindow.Pressed).ToList();
        Check.That(missing.Count == 0, "never pressed: " + string.Join(", ", missing));
        Console.WriteLine($"      {CommandNames().Count} commands, all pressed");
    }

    /// <summary>All commands of all view models.</summary>
    internal static List<string> CommandNames() => typeof(ShellViewModel).Assembly.GetTypes().Where(t => t.IsPublic)
        .SelectMany(t => t.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly).Where(p => typeof(ICommand).IsAssignableFrom(p.PropertyType)).Select(p => $"{t.Name}.{p.Name}")).Order(StringComparer.Ordinal).ToList();
}
