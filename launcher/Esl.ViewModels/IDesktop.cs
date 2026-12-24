namespace Esl.ViewModels;

/// <summary>The few things that need a real desktop. The tests answer them without one.</summary>
public interface IDesktop
{
    /// <summary>Asks for a folder; null if the user cancels.</summary>
    string? AskFolder(string title);

    /// <summary>Asks for a zip file to install; null if the user cancels.</summary>
    string? AskPackage();

    /// <summary>Asks where to save the diagnosis report; null if the user cancels.</summary>
    string? AskReportFile(string suggestedName);

    void ShowFolder(string path);

    /// <summary>Opens the steam:// address that starts the game.</summary>
    void OpenUri(string uri);
}
