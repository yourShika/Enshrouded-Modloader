using System.Diagnostics;
using System.Windows;
using Esl.ViewModels;
using Microsoft.Win32;

namespace Esl.Launcher;

/// <summary>The dialogs of Windows.</summary>
internal sealed class Desktop : IDesktop
{
    private readonly Window owner;

    public Desktop(Window owner) => this.owner = owner;

    public string? AskFolder(string title)
    {
        OpenFolderDialog dialog = new() { Title = title };
        return dialog.ShowDialog(owner) == true ? dialog.FolderName : null;
    }

    public string? AskPackage()
    {
        OpenFileDialog dialog = new() { Title = "Paket wählen", Filter = "Pakete (*.zip)|*.zip" };
        return dialog.ShowDialog(owner) == true ? dialog.FileName : null;
    }

    public string? AskReportFile(string suggestedName)
    {
        SaveFileDialog dialog = new() { Title = "Bericht speichern", Filter = "Zip-Datei (*.zip)|*.zip", FileName = suggestedName, DefaultExt = ".zip" };
        return dialog.ShowDialog(owner) == true ? dialog.FileName : null;
    }

    public void ShowFolder(string path) => Open(path);
    public void OpenUri(string uri) => Open(uri);

    private static void Open(string target) => Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();
}
