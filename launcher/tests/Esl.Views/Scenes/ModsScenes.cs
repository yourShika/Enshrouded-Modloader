using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Esl.Core;
using Esl.Launcher.Controls;
using Esl.Tests;
using Esl.ViewModels;

namespace Esl.Views.Scenes;

/// <summary>The frame of the window, the list of mods, profiles and installing.</summary>
internal static class ModsScenes
{
    public static async Task Draw(Stage stage)
    {
        ShellViewModel notStarted = new(new FakeDesktop(), null, TestFolder.New("window"));
        stage.Use(notStarted);
        stage.Shoot("mods-00-laedt");
        TestWindow window = await TestWindow.Open();
        stage.Use(window.Shell);
        stage.Shoot("mods-01-nicht-gefunden");

        TestInstall fresh = new();
        window = await TestWindow.Open(fresh);
        ShellViewModel shell = window.Shell;
        stage.Use(shell);
        stage.Shoot("mods-02-nicht-eingerichtet");
        string loader = Packages.Zip(Packages.Loader());
        shell.FindLoader = side => side == Side.Client ? loader : null;
        string loot = Packages.Zip(Packages.FromExample("esl.mod.json"));
        shell.DragEnter(new[] { loot });
        stage.Shoot("mods-03-ziehen");
        shell.DragLeave();
        shell.DragEnter(new[] { TestFolder.New("Loot-Magnet") });
        stage.Shoot("mods-04-ziehen-ordner");
        await window.Enter(() => _ = shell.DropAsync(new[] { loot }));
        stage.Shoot("mods-05-installieren");
        await window.Press(shell.Dialog!, nameof(DialogViewModel.CloseCommand));
        await window.Press(shell, nameof(shell.SetUpCommand));
        await window.Accept();
        stage.Shoot("mods-06-keine-mods");

        TestInstall client = Samples.PreparedClient();
        ModeSwitch.SwitchOff(client.Install, "launcher");
        window = await TestWindow.Open(client);
        shell = window.Shell;
        stage.Use(shell);
        stage.Shoot("mods-07-ausgeschaltet");
        await window.Press(shell.Mods.Notices.Single(n => n.ActionText == "Wieder einschalten"), nameof(Notice.ActionCommand));
        stage.Shoot("mods-08-liste");
        shell.Open(new WindowTests.SampleDialog(shell));
        await window.Accept();
        stage.Shoot("mods-09-dialog");
        await window.Press(shell.Dialog!, nameof(DialogViewModel.CloseCommand));

        await window.Press(shell.Mods, nameof(ModsViewModel.NewProfileCommand));
        stage.Shoot("mods-10-neues-profil");
        await window.Accept();
        client.Write("esl/profiles/profil-2.json", client.Read("esl/profiles/profil-2.json").Replace("\"versuch\"", "\"verschwunden\""));
        await window.Press(shell, nameof(shell.RefreshCommand));
        await window.Press(shell.Mods, nameof(ModsViewModel.EditProfileCommand));
        stage.Shoot("mods-11-profil-bearbeiten");
        await window.Press(shell.Dialog!, nameof(DialogViewModel.ExtraCommand));
        stage.Shoot("mods-12-profil-loeschen");
        await window.Answer(yes: true);

        File.Delete(client.PathOf("esl/mods/loot_mod/loot_mod.dll"));
        string stranger = Packages.Zip(new List<ZipItem> { new("mods/fremd/fremd.dll", Packages.Text("x")), new("liesmich.txt", Packages.Text("x")) });
        window.Desktop.Packages = new[] { loot, loader, stranger };
        await window.Press(shell, nameof(shell.AddModCommand));
        stage.Shoot("mods-13-mehrere-dateien");
        await window.Press(shell.Dialog!, nameof(DialogViewModel.CloseCommand));
        window.Desktop.Packages = new[] { stranger };
        await window.Press(shell, nameof(shell.AddModCommand));
        stage.Shoot("mods-14-kein-paket");
        await window.Press(shell.Dialog!, nameof(DialogViewModel.CloseCommand));
        window.Desktop.Packages = new[] { loot };
        await window.Press(shell, nameof(shell.AddModCommand));
        stage.Find<Expander>("Was genau geändert wird").IsExpanded = true;
        stage.Shoot("mods-15-paket-genau");
        await window.Accept();
        stage.Shoot("mods-16-installiert");
        await window.Press(shell, nameof(shell.CloseMessageCommand));
        client.Write("esl/state/ledger.json", "{ damaged");
        await window.Press(shell, nameof(shell.RefreshCommand));
        stage.Shoot("mods-17-verzeichnis-beschaedigt");

        window = await TestWindow.Open(WindowTests.Server());
        stage.Use(window.Shell);
        await window.Show(window.Shell.Mods);
        stage.Shoot("mods-18-server");
        stage.Shoot("mods-19-menue", stage.Find<MenuButton>("Weitere Aktionen für Enshrouded Loot Magnet Server").ContextMenu, 280);
        window = await TestWindow.Open(new TestInstall(Side.Server, "27410843").WithLoader());
        stage.Use(window.Shell);
        await window.Show(window.Shell.Mods);
        stage.Shoot("mods-20-server-keine-mods");

        await DrawRunning(stage);
        await DrawManyProfiles(stage);
    }

    /// <summary>What most players see: everything is fine, first before and then during the game.</summary>
    private static async Task DrawRunning(Stage stage)
    {
        TestInstall client = WindowTests.Client().WithRealProgram(-1, 0);
        ModeSwitch.UseProfile(client.Install, "standard", "launcher");
        TestWindow window = await TestWindow.Open(client);
        ShellViewModel shell = window.Shell;
        stage.Use(shell);
        stage.Shoot("mods-21-alles-gut");
        await WindowTests.WhileItRuns(client, async () =>
        {
            await window.Press(shell, nameof(shell.RefreshCommand));
            stage.Shoot("mods-22-spiel-laeuft");
            await window.Press(shell.Mods.Rows[1], nameof(ModRow.ToggleCommand));
            stage.Shoot("mods-23-spiel-laeuft-geaendert");
        });
    }

    /// <summary>The open list of profiles, with a name as long as it may be.</summary>
    private static async Task DrawManyProfiles(Stage stage)
    {
        TestInstall client = WindowTests.Client();
        foreach (string name in new[] { "Abends mit Freunden", "Nur Karte", "Ein sehr langer Name, der gerade noch in ein Profil passt" })
            Profiles.Create(client.Install, name, new[] { "minimap_mod" }, null);
        ModeSwitch.UseProfile(client.Install, Profiles.List(client.Install).First(p => p.Name.StartsWith("Ein", StringComparison.Ordinal)).Id, "launcher");
        TestWindow window = await TestWindow.Open(client);
        stage.Use(window.Shell);
        stage.Shoot("mods-24-langer-name");
        ComboBox list = stage.Find<ComboBox>("Profil");
        stage.Shoot("mods-25-profilliste", (FrameworkElement)((Popup)list.Template.FindName("PART_Popup", list)).Child, 480);
    }

    /// <summary>The smallest window, and texts that Windows shows at 150 %.</summary>
    public static async Task Sizes(Stage stage, string kind)
    {
        TestWindow window = await TestWindow.Open(Samples.PreparedClient());
        ShellViewModel shell = window.Shell;
        stage.Use(shell);
        stage.Shoot($"{kind}-mods");
        await window.Press(shell.Mods, nameof(ModsViewModel.EditProfileCommand));
        stage.Shoot($"{kind}-profil");
        await window.Press(shell.Dialog!, nameof(DialogViewModel.CloseCommand));
        await window.Enter(() => _ = shell.DropAsync(new[] { Packages.Zip(Packages.FromExample("esl.mod.json")), Packages.Zip(Packages.Loader()) }));
        stage.Shoot($"{kind}-installieren");
        window = await TestWindow.Open(new TestInstall().WithLoader());
        stage.Use(window.Shell);
        stage.Shoot($"{kind}-keine-mods");
        window = await TestWindow.Open(new TestInstall());
        stage.Use(window.Shell);
        stage.Shoot($"{kind}-nicht-eingerichtet");
        if (kind != "gross")
            return;
        // Both at once is the hardest case.
        TestInstall client = Samples.PreparedClient();
        ModeSwitch.SwitchOff(client.Install, "launcher");
        window = await TestWindow.Open(client);
        stage.Use(window.Shell);
        stage.UseSmallestWindow();
        stage.Shoot("gross-klein-mods");
        await window.Press(window.Shell.Mods, nameof(ModsViewModel.NewProfileCommand));
        stage.Shoot("gross-klein-profil");
    }
}
