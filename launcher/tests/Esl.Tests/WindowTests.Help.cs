using Esl.Core;
using Esl.ViewModels;

namespace Esl.Tests;

/// <summary>Navigation to the help, log and report.</summary>
public static partial class WindowTests
{
    [Test(9)]
    public static void NavigationAndHelp() => UiThread.Run(async () =>
    {
        TestInstall client = Client(), server = Server();
        server.Write("mods/fremd/mod.json", """{"id": "fremd"}""");
        server.Write("shroudtopia.dll", "x");
        server.Write("winmm.dll", Packages.Text("shroudtopia.dll"));
        TestWindow window = await TestWindow.Open(client, server);
        ShellViewModel shell = window.Shell;
        Check.Equal(2, shell.Entries.Count(e => e.Page == shell.Others), "other loaders on the server are found at once");

        // One click goes to the other side, and the help keeps it.
        await window.Enter(() => shell.SelectedEntry = shell.Entries.First(e => e.Page == shell.ServerRoles));
        Check.That(shell is { IsServer: true, ShowsPage: true } && shell.Folder == server.Folder);
        await window.Show(shell.Help);
        Check.That(shell.IsServer && shell.Help.SelectedTab == shell.Help.Installation && shell.Help.Installation.IsTab);
        await window.Press(shell, nameof(shell.SelectClientCommand));
        Check.That(shell.IsClient && shell.SelectedPage == shell.Help && shell.Help.Installation.Installed.Count == 2);
        await window.Press(shell.Help, nameof(HelpViewModel.GuideCommand));
        Check.That(window.Desktop.Opened.Single().StartsWith("https://github.com/", StringComparison.Ordinal));
        await window.Show(shell.ServerOverview);
        await window.Press(shell.ServerOverview, nameof(ServerOverviewViewModel.LogCommand));
        Check.That(shell.SelectedPage == shell.Help && shell.Help.SelectedTab == shell.Help.Log);

        await window.Press(shell, nameof(shell.SelectClientCommand));

        // Two quick clicks: the last one counts, and an open detail does not hold it up.
        await window.ShowMod("minimap_mod");
        await window.Enter(() =>
        {
            shell.SelectedEntry = shell.Entries.First(e => e.Page == shell.Mods && e.Side == shell.SelectedEntry.Side);
            shell.SelectedEntry = shell.Entries.First(e => e.Page == shell.Help);
        });
        Check.That(shell.SelectedPage == shell.Help && shell.Mods.Detail == null);

        // The chosen entry again: back from a detail.
        await window.ShowMod("minimap_mod");
        await window.Enter(() => shell.SelectedEntry = shell.SelectedEntry);
        Check.That(shell.SelectedPage.Shown == shell.Mods);
    });

    [Test(9)]
    public static void LogView() => UiThread.Run(async () =>
    {
        TestInstall client = Client();
        TestWindow window = await TestWindow.Open(client);
        LogViewModel page = window.Shell.Help.Log;
        await window.Show(page);
        Check.That(!page.IsReady);
        client.Write("esl/logs/esl-client.log.1", "2026-12-23T10:00:00.000Z INFO  [loader] alt\n");
        File.SetLastWriteTimeUtc(client.PathOf("esl/logs/esl-client.log.1"), DateTime.UtcNow.AddDays(-1));
        client.Write("esl/logs/esl-client.log", "2026-12-24T10:00:00.000Z INFO  [loader] start\n2026-12-24T10:00:01.000Z WARN  [loot_mod] ERROR im Text\n2026-12-24T10:00:02.000Z ERROR [loader] kaputt\n");
        await window.Shell.PollAsync();
        await window.Shell.Settled();
        Check.That(page is { IsReady: true, Summary: "3 Zeilen." } && page.SelectedFile!.Name.StartsWith("Letzter Start", StringComparison.Ordinal));
        await window.Press(page, nameof(page.ProblemsCommand));
        Check.That(page.OnlyProblems && page.Text.Split('\n').Length == 2);
        page.Filter = "KAPUTT";
        Check.Equal("1 Zeile.", page.Summary);
        await window.Press(page, nameof(page.ProblemsCommand));
        page.Filter = "";
        await window.Enter(() => page.SelectedFile = page.Files[1]);
        Check.That(page.Text.EndsWith("alt", StringComparison.Ordinal));
        await window.Press(page, nameof(page.FolderCommand));
        Check.Equal(client.Install.LogsDirectory, window.Desktop.Opened.Single());
    });

    [Test(9)]
    public static void DiagnosisAndVerify() => UiThread.Run(async () =>
    {
        TestInstall client = Client();
        TestWindow window = await TestWindow.Open(client);
        DiagnosisViewModel page = window.Shell.Help.Report;
        await window.Show(page);
        await window.Press(page, nameof(page.ExportCommand));
        Check.That(!page.HasReport, "cancelled");
        window.Desktop.ReportFile = Path.Combine(TestFolder.New("report"), "bericht.zip");
        await window.Press(page, nameof(page.ExportCommand));
        Check.That(page.HasReport && File.Exists(page.ReportPath) && page.ReportFiles.Contains("uebersicht.txt"));
        await window.Press(page, nameof(page.ShowReportCommand));
        Check.Equal(Path.GetDirectoryName(window.Desktop.ReportFile), window.Desktop.Opened.Single());

        await window.Press(page, nameof(page.VerifyCommand));
        Check.Equal("Alle installierten Dateien sind unverändert.", page.VerifyText);
        client.Write("esl/mods/loot_mod/loot_layer.dll", "changed");
        await window.Press(page, nameof(page.VerifyCommand));
        Check.That(page.Findings.Any(f => f.StartsWith("esl/mods/loot_mod/loot_layer.dll", StringComparison.Ordinal)));
    });
}
