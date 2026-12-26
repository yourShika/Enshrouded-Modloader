namespace Esl.Core;

/// <summary>Exit codes of the CLI (documented in docs/launcher-cli.md). The window shows the text only.</summary>
public enum ExitCode
{
    Ok = 0,
    InternalError = 1,
    Usage = 2,
    InstallNotFound = 3,
    InvalidPackage = 4,
    DependencyOrConflict = 5,
    ForeignFileInTheWay = 6,
    GameRunning = 7,
    StartFailed = 8,
    StopTimedOut = 9,
    NotTheManagedProcess = 10,
    RolledBack = 11,
    RestartNeeded = 12,
    OtherOperationRunning = 13,
}

/// <summary>A refused or failed action. The message is plain German text for the user.</summary>
public class EslException : Exception
{
    public EslException(ExitCode code, string message, Exception? inner = null) : base(message, inner) => Code = code;

    public ExitCode Code { get; }
}

/// <summary>German texts for the common errors of Windows with files. .NET has only English ones.</summary>
public static class FileErrors
{
    private const int SharingViolation = unchecked((int)0x80070020), LockViolation = unchecked((int)0x80070021),
        DiskFull = unchecked((int)0x80070070), HandleDiskFull = unchecked((int)0x80070027);

    public static string TextOf(Exception e)
    {
        // The path stands in quotes in the English text.
        int first = e.Message.IndexOf('\''), last = e.Message.LastIndexOf('\'');
        string path = last > first ? $"„{e.Message[(first + 1)..last]}“" : "";
        return e switch
        {
            UnauthorizedAccessException => path.Length > 0 ? $"Kein Zugriff auf {path}." : "Kein Zugriff.",
            DirectoryNotFoundException or FileNotFoundException => path.Length > 0 ? $"{path} wurde nicht gefunden." : "Ordner oder Datei nicht gefunden.",
            { HResult: SharingViolation or LockViolation } => $"{(path.Length > 0 ? path : "Die Datei")} wird gerade von einem anderen Programm benutzt.",
            { HResult: DiskFull or HandleDiskFull } => "Auf dem Laufwerk ist kein Platz mehr.",
            _ => e.Message,
        };
    }
}

/// <summary>A zip for another loader. The message says where it belongs.</summary>
public sealed class OtherLoaderPackageException : EslException
{
    public OtherLoaderPackageException(string loader, bool changesGameFiles) : base(ExitCode.InvalidPackage,
        $"Das ist ein Paket für {loader}, nicht für ESL Loader. Entpacke es in den Ordner vom Spiel oder Server. Danach findest du es unter „Andere Loader“."
        + (changesGameFiles ? $" Achtung: {loader} ändert auch Spieldateien." : ""))
    {
    }
}

/// <summary>The zip is not the one that the user saw in the preview.</summary>
public sealed class PackageChangedException : EslException
{
    public PackageChangedException(string path) : base(ExitCode.InvalidPackage, "Die Paketdatei wurde seit der Vorschau geändert. Es wurde nichts installiert.") => Path = path;

    public string Path { get; }
}
