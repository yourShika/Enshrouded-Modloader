using System.Diagnostics;
using System.IO;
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

    public IReadOnlyList<string> AskPackages()
    {
        OpenFileDialog dialog = new() { Title = "Zip-Datei der Mod wählen", Filter = "Zip-Dateien (*.zip)|*.zip", Multiselect = true };
        return dialog.ShowDialog(owner) == true ? dialog.FileNames : Array.Empty<string>();
    }

    public string? AskReportFile(string suggestedName)
    {
        SaveFileDialog dialog = new() { Title = "Bericht speichern", Filter = "Zip-Datei (*.zip)|*.zip", FileName = suggestedName, DefaultExt = ".zip" };
        return dialog.ShowDialog(owner) == true ? dialog.FileName : null;
    }

    public void ShowFolder(string path) => Open(path);
    public void OpenUri(string uri) => Open(uri);

    public void CopyText(string text, bool isSecret)
    {
        DataObject data = new(DataFormats.UnicodeText, text);
        if (isSecret)
        {
            // The names that Windows gives to "neither history nor cloud nor clipboard programs".
            foreach (string format in new[] { "CanIncludeInClipboardHistory", "CanUploadToCloudClipboard", "ExcludeClipboardContentFromMonitorProcessing" })
                data.SetData(format, new MemoryStream(BitConverter.GetBytes(0)));
        }
        Clipboard.SetDataObject(data, copy: true);
    }

    private static void Open(string target) => Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();
}
