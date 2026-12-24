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

/// <summary>The zip is not the one that the user saw in the preview.</summary>
public sealed class PackageChangedException : EslException
{
    public PackageChangedException(string path) : base(ExitCode.InvalidPackage, "Die Paketdatei wurde seit der Vorschau geändert. Es wurde nichts installiert.") => Path = path;

    public string Path { get; }
}
