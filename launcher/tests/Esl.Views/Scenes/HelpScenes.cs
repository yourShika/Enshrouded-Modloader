using System.IO;
using System.Windows.Controls;
using Esl.Core;
using Esl.Tests;
using Esl.ViewModels;

namespace Esl.Views.Scenes;

/// <summary>The help with its tabs.</summary>
internal static class HelpScenes
{
    public static async Task Draw(Stage stage)
    {
        TestInstall client = Samples.PreparedClient();
        TestWindow window = await TestWindow.Open(client);
        ShellViewModel shell = window.Shell;
        stage.Use(shell);
        await window.Show(shell.Help.Installation);
        stage.Shoot("hilfe-01-installation");
        stage.ScrollToEnd();
        stage.Find<Expander>("Frühere Änderungen").IsExpanded = true;
        stage.ScrollToEnd();
        stage.Shoot("hilfe-02-installation-unten");
        await window.Show(shell.Help.Log);
        stage.Shoot("hilfe-03-protokoll");
        await window.Show(shell.Help.Report);
        window.Desktop.ReportFile = Path.Combine(TestFolder.New("bericht"), "bericht.zip");
        await window.Press(shell.Help.Report, nameof(DiagnosisViewModel.ExportCommand));
        client.Write("esl/mods/loot_mod/loot_layer.dll", "changed");
        await window.Press(shell.Help.Report, nameof(DiagnosisViewModel.VerifyCommand));
        await window.Press(shell, nameof(shell.CloseMessageCommand));
        stage.Shoot("hilfe-04-bericht");
        await window.Press(shell, nameof(shell.SelectServerCommand));
        await window.Show(shell.Help.Installation);
        stage.Shoot("hilfe-05-ohne-server");
    }

    /// <summary>The smallest window, and texts that Windows shows at 150 %.</summary>
    public static async Task Sizes(Stage stage, string kind)
    {
        TestWindow window = await TestWindow.Open(Samples.PreparedClient());
        ShellViewModel shell = window.Shell;
        stage.Use(shell);
        foreach ((PageViewModel page, string name) in new (PageViewModel, string)[] { (shell.Help.Installation, "installation"), (shell.Help.Log, "protokoll"), (shell.Help.Report, "bericht") })
        {
            await window.Show(page);
            stage.Shoot($"{kind}-{name}");
        }
    }
}
