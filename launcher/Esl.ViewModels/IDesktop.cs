namespace Esl.ViewModels;

/// <summary>The few things that need a real desktop. The tests answer them without one.</summary>
public interface IDesktop
{
    /// <summary>Asks for a folder; null if the user cancels.</summary>
    string? AskFolder(string title);

    /// <summary>Asks for zip files to install; empty if the user cancels.</summary>
    IReadOnlyList<string> AskPackages();

    /// <summary>Asks where to save the diagnosis report; null if the user cancels.</summary>
    string? AskReportFile(string suggestedName);

    void ShowFolder(string path);

    /// <summary>Opens a steam:// address or a page in the browser.</summary>
    void OpenUri(string uri);

    /// <summary>Puts a text into the clipboard. A secret one stays out of the clipboard history of Windows.</summary>
    void CopyText(string text, bool isSecret);
}
