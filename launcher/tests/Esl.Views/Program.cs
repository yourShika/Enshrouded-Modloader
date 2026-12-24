using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Esl.Core;
using Esl.Launcher;
using Esl.Tests;
using Esl.ViewModels;

namespace Esl.Views;

/// <summary>
/// Shows every page of the launcher to nobody: laid out in memory, drawn by the processor, saved as pictures.
/// Fails if a binding is wrong, a button does nothing, a command has no button or a text is cut off.
/// Arguments: folder for the pictures, optionally a real esl.settings.json for the page of the minimap.
/// </summary>
internal static class Program
{
    private static string? settingsFile;

    [STAThread]
    private static int Main(string[] args)
    {
        if (ConsoleSignal.RunAsHelper(args) is int signal)
            return signal;
        string folder = Path.GetFullPath(args[0]);
        settingsFile = args.Length > 1 ? args[1] : null;
        Directory.CreateDirectory(folder);
        foreach (string old in Directory.GetFiles(folder, "*.png"))
            File.Delete(old);
        // The folder of the game is part of the pictures: keep the name of the user out of them.
        string work = Path.Combine(folder, "tmp");
        Directory.CreateDirectory(work);
        Environment.SetEnvironmentVariable("TMP", work);
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        BindingErrors.Watch();
        App app = new() { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.InitializeComponent();
        int code = 1;
        app.Dispatcher.InvokeAsync(async () =>
        {
            try
            {
                await Client(new Stage(folder, isDark: false));
                await Server(new Stage(folder, isDark: false));
                await Client(new Stage(folder, isDark: true));
                await Server(new Stage(folder, isDark: true));
                await SwitchesFollowTheirCommand(new Stage(folder, isDark: false));
                await WheelOverAListScrollsThePage(new Stage(folder, isDark: false));
                WindowIsComplete();
                code = Report();
            }
            catch (Exception e)
            {
                Console.WriteLine(e);
            }
            TestFolder.DeleteAll();
            Directory.Delete(work, recursive: true);
            app.Shutdown();
        });
        app.Run();
        return code;
    }

    private static int Report()
    {
        List<string> commands = WindowTests.CommandNames();
        foreach (string command in commands.Except(Stage.Bound))
            Stage.Problems.Add($"{command} is not bound to any control");
        foreach (string problem in Stage.Problems.Distinct())
            Console.WriteLine("FAIL  " + problem);
        Console.WriteLine($"{Stage.Bound.Count} of {commands.Count} commands are bound to a control, {Stage.Problems.Distinct().Count()} problems");
        return Stage.Problems.Count == 0 ? 0 : 1;
    }

    private static async Task Client(Stage stage)
    {
        TestWindow window = await TestWindow.Open();
        stage.Use(window.Shell);
        stage.Shoot("client-00-nicht-gefunden");

        TestInstall fresh = new();
        window = await TestWindow.Open(fresh);
        stage.Use(window.Shell);
        stage.Shoot("client-01-leer");

        TestInstall client = PreparedClient();
        window = await TestWindow.Open(client);
        ShellViewModel shell = window.Shell;
        stage.Use(shell);
        await window.Press(shell.Mods.Rows[0], nameof(ModRow.ToggleCommand));
        await window.Press(shell.Mods.Rows[0], nameof(ModRow.ToggleCommand));
        stage.Shoot("client-02-mods");
        stage.Resize(944, 601);
        stage.Shoot("client-03-mods-klein");
        stage.Resize(1164, 761);

        shell.Settings.Choose("minimap_mod");
        await window.Show(shell.Settings);
        stage.Shoot("client-04-einstellungen");
        shell.Settings.Choose("loot_mod");
        await window.Press(shell, nameof(shell.CloseMessageCommand));
        await window.Show(shell.Mods);
        await window.Show(shell.Settings);
        await window.Enter(() => shell.Settings.Fields[1].Text = "50");
        await window.Press(shell.Settings.Fields[0], nameof(SettingRow.ToggleCommand));
        await window.Enter(() => shell.Settings.Fields[1].Text = "50");
        stage.Shoot("client-05-einstellungen-fehler");

        await window.Press(shell, nameof(shell.CloseMessageCommand));
        await window.Show(shell.Exclusions);
        await window.Enter(() => shell.Exclusions.Picker.SearchText = "fackel");
        await window.Press(shell.Exclusions.Picker.Hits[0], nameof(ItemHit.AddCommand));
        await window.Press(shell, nameof(shell.CloseMessageCommand));
        stage.Shoot("client-06-ausschluesse");
        foreach (string file in new[] { "loot_exclusions.json", "loot_exclusions.json.bak" })
            client.Write("esl/config/beide/loot_mod/" + file, "{ damaged");
        await window.Press(shell, nameof(shell.RefreshCommand));
        stage.Shoot("client-07-ausschluesse-beschaedigt");
        await window.Press(shell.Exclusions, nameof(ExclusionsViewModel.ResetCommand));
        stage.Shoot("client-08-rueckfrage");
        await window.Answer(yes: true);
        await window.Press(shell, nameof(shell.CloseMessageCommand));

        await window.Show(shell.Permissions);
        stage.Shoot("client-09-freigaben");
        await window.Show(shell.ProfileList);
        shell.ProfileList.SelectedRow = shell.ProfileList.Rows.First(r => r.Id == "nur-loot");
        stage.Shoot("client-10-profile");

        await window.Show(shell.Packages);
        File.Delete(client.PathOf("esl/mods/loot_mod/loot_mod.dll"));
        window.Desktop.Package = Packages.Zip(Packages.FromExample("esl.mod.json"));
        await window.Press(shell.Packages, nameof(PackagesViewModel.OpenCommand));
        stage.Find<Expander>("Dateien").IsExpanded = true;
        stage.Shoot("client-11-paket-vorschau");
        await window.Press(shell.Packages.Plan!, nameof(PlanViewModel.ExecuteCommand));
        stage.ScrollToEnd();
        stage.Shoot("client-12-paket-fertig");

        await window.Press(shell, nameof(shell.CloseMessageCommand));
        await window.Show(shell.Others);
        await window.Press(shell.Others, nameof(OthersViewModel.SwitchOffCommand));
        await window.Answer(yes: true);
        stage.Shoot("client-13-andere-loader");
        client.Write("shroudtopia.json", """{"active": true, "mods": {}}""");
        await window.Press(shell, nameof(shell.RefreshCommand));
        await window.Press(shell, nameof(shell.CloseMessageCommand));
        stage.Shoot("client-14-andere-loader-aktiv");
        await window.Show(shell.Log);
        stage.Shoot("client-15-protokoll");
        await window.Show(shell.Diagnosis);
        window.Desktop.ReportFile = Path.Combine(TestFolder.New("bericht"), "bericht.zip");
        await window.Press(shell.Diagnosis, nameof(DiagnosisViewModel.ExportCommand));
        client.Write("esl/mods/loot_mod/loot_layer.dll", "changed");
        await window.Press(shell.Diagnosis, nameof(DiagnosisViewModel.VerifyCommand));
        await window.Press(shell, nameof(shell.CloseMessageCommand));
        stage.Shoot("client-16-diagnose");
        client.Write("esl/state/ledger.json", "{ damaged");
        await window.Press(shell, nameof(shell.RefreshCommand));
        await window.Show(shell.Mods);
        stage.Shoot("client-17-liste-beschaedigt");
    }

    private static async Task Server(Stage stage)
    {
        TestInstall server = WindowTests.Server().WithRealProgram(1500, 0), client = PreparedClient();
        server.Write("esl/logs/esl-server.log", "2026-12-24T10:00:00.000Z INFO  [loader] start\n");
        TestWindow window = await TestWindow.Open(server, client);
        ShellViewModel shell = window.Shell;
        stage.Use(shell);
        stage.Shoot("server-01-mods");
        await window.Show(shell.Permissions);
        stage.Shoot("server-02-freigaben");
        PlayerRow player = shell.Permissions.SelectedPlayer!;
        await window.Enter(() => player.HasAgreed = true);
        await window.Press(player, nameof(PlayerRow.EnableCommand));
        await window.Enter(() => player.Label = "Beispiel");
        await window.Press(shell, nameof(shell.CloseMessageCommand));
        await window.Enter(() => player.Picker.SearchText = "stein");
        await window.Press(player.Picker.Hits[0], nameof(ItemHit.AddCommand));
        await window.Enter(() => player.Picker.SearchText = "fackel");
        stage.Shoot("server-03-freigegeben");
        stage.ScrollToEnd();
        stage.Shoot("server-04-freigegeben-unten");
        shell.Permissions.SelectedPlayer = shell.Permissions.Players[1];
        stage.Shoot("server-05-rechte-fehlen");

        await window.Show(shell.Mods);
        try
        {
            await window.Press(shell, nameof(shell.StartCommand));
            if (shell.HasQuestion)
                await window.Answer(yes: true);
            stage.Shoot("server-06-startet-noch");
            for (int i = 0; i < 200 && !shell.CanStop; ++i)
            {
                await Task.Delay(50);
                await shell.PollAsync();
            }
            stage.Shoot("server-07-laeuft");
            stage.Resize(944, 601);
            await window.Press(shell, nameof(shell.KillCommand));
            stage.Shoot("server-08-sofort-beenden");
            await window.Answer(yes: false);
            await window.Press(shell, nameof(shell.StopCommand));
            Check.Equal("1", server.Read("events.txt"));
        }
        finally
        {
            ServerTests.KillLeftOver(server);
        }
        stage.Shoot("server-09-beendet-klein");
    }

    /// <summary>Switches run their command, for a screen reader, too, and show the truth after a refusal.</summary>
    private static async Task SwitchesFollowTheirCommand(Stage stage)
    {
        TestInstall client = WindowTests.Client();
        TestWindow window = await TestWindow.Open(client);
        stage.Use(window.Shell);
        ModRow loot = window.Shell.Mods.Rows.First(r => r.Id == "loot_mod");
        CommandToggle toggle = stage.Find<CommandToggle>(loot.SwitchName);
        Check.Equal(true, toggle.IsChecked);
        await Toggle();
        Check.That(!loot.IsOn && toggle.IsChecked == false);
        client.Write("plugins/AutolootCoop.dll", "x");
        await Toggle();
        window.Says("wurde nicht eingeschaltet", Tone.Problem);
        Check.That(!loot.IsOn && toggle.IsChecked == false, "refused, so it stays off");
        Console.WriteLine("ok    switches follow their command");

        async Task Toggle()
        {
            ((IToggleProvider)UIElementAutomationPeer.CreatePeerForElement(toggle).GetPattern(PatternInterface.Toggle)).Toggle();
            await window.Shell.Settled();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        }
    }

    private static async Task WheelOverAListScrollsThePage(Stage stage)
    {
        TestWindow window = await TestWindow.Open(WindowTests.Client());
        stage.Use(window.Shell);
        stage.Resize(944, 400);
        window.Shell.Settings.Choose("loot_mod");
        await window.Show(window.Shell.Settings);
        ComboBox list = stage.Find<ComboBox>("Taste für das Menü");
        DependencyObject parent = list;
        while (parent is not ScrollViewer)
            parent = VisualTreeHelper.GetParent(parent);
        MouseWheelEventArgs wheel = new(Mouse.PrimaryDevice, 0, -Mouse.MouseWheelDeltaForOneLine) { RoutedEvent = UIElement.PreviewMouseWheelEvent };
        list.RaiseEvent(wheel);
        stage.Find<ComboBox>("Taste für das Menü");
        Check.That(wheel.Handled && ((ScrollViewer)parent).VerticalOffset > 0, $"offset {((ScrollViewer)parent).VerticalOffset}");
        Check.Equal("F9", window.Shell.Settings.Fields[2].Text);
        Console.WriteLine("ok    the wheel over a closed list scrolls the page");
    }

    /// <summary>Creates the real window object, which reads nothing and has no handle before it is shown.</summary>
    private static void WindowIsComplete()
    {
        MainWindow window = new();
        Check.That(window.View.DataContext is ShellViewModel && new WindowInteropHelper(window).Handle == IntPtr.Zero);
        Check.That(window is { Title: "Enshrouded Modloader", MinWidth: 960, MinHeight: 640 });
        Console.WriteLine("ok    the window can be created");
    }

    /// <summary>A client with everything a page can show, among it Shroudtopia and a locked mod.</summary>
    private static TestInstall PreparedClient()
    {
        TestInstall client = new TestInstall().WithLoader();
        List<ZipItem> minimap = Packages.FromExample("esl.mod.minimap.json");
        if (settingsFile != null)
            minimap = WithSettings(minimap, File.ReadAllBytes(settingsFile));
        client.Add(minimap);
        client.Add(Packages.FromExample("esl.mod.json"));
        client.Add(Packages.Mod("versuch", "0.3.0", m =>
        {
            m["name"] = "Versuchsmod";
            m["game"]!["tested"] = new JsonArray("1");
        }));
        client.Write("esl/data/loot_mod/item_catalog.json", ExclusionTests.Catalog);
        client.Write("shroudtopia.dll", "x");
        client.Write("winmm.dll", Packages.Text("shroudtopia.dll"));
        client.Write("shroudtopia.json", """{"active": true, "mods": {}}""");
        client.Write("mods/minimap_mod/mod.json", """{"id": "minimap_mod"}""");
        client.Write("esl/data/minimap_mod/cave_trails/a.bin", "EMCAVE01\x02\0\0\0");
        client.Write("esl/logs/esl-client.log", string.Concat(Enumerable.Range(0, 60).Select(i =>
            $"2026-12-24T10:00:{i:00}.000Z {(i % 20 == 7 ? "WARN " : "INFO ")} [{(i % 3 == 0 ? "minimap_mod" : "loader")}] Beispielzeile {i} mit etwas mehr Text, damit auch lange Zeilen im Bild zu sehen sind und gescrollt werden muss.\n")));
        string hash = ModStore.Load(client.Install).First(m => m.Id == "loot_mod").EntrySha256;
        client.Write("esl/state/quarantine.json", $$"""{"schema": 1, "mods": [{"id": "loot_mod", "sha256": "{{hash}}", "reason": "crash_in_start", "since": "2026-12-24T12:00:00Z"}], "snapshots": []}""");
        return client;
    }

    private static List<ZipItem> WithSettings(List<ZipItem> package, byte[] settings)
    {
        JsonObject manifest = Documents.ParseObject(package.First(f => f.Name == Manifest.FileName).Data);
        manifest["files"]!["esl.settings.json"] = Core.Files.Sha256(settings);
        return package.Where(f => f.Name != "esl.settings.json" && f.Name != Manifest.FileName)
            .Append(new ZipItem("esl.settings.json", settings)).Append(new ZipItem(Manifest.FileName, Documents.ToBytes(manifest))).ToList();
    }
}
