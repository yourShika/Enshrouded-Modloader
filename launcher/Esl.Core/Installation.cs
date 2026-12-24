using System.Text;

namespace Esl.Core;

/// <summary>One game or server folder with the paths of contracts section 5.</summary>
public sealed class Installation
{
    public const string UnknownBuild = "unknown";
    public const string LoaderOwner = "loader";
    public const string ProxyName = "dinput8.dll";
    public const string ProxyOffName = "dinput8.dll.esl-off";
    public const string TemplateFolder = "_vorlage";

    private Installation(string root, Side side, string build, string dataRoot)
    {
        Root = root;
        Side = side;
        Build = build;
        string key = Files.Sha256(Encoding.UTF8.GetBytes(root.ToLowerInvariant()))[..8];
        PrivateDirectory = Path.Combine(dataRoot, "EnshroudedModloader", key);
    }

    public string Root { get; }
    public Side Side { get; }
    /// <summary>Steam build id or "unknown".</summary>
    public string Build { get; }
    /// <summary>The build as the user reads it.</summary>
    public string BuildText => BuildTextOf(Build);
    /// <summary>Folder of the launcher for this installation, outside the game folder.</summary>
    public string PrivateDirectory { get; }

    public string ExeName => ExeNameOf(Side);
    public string ExePath => Path.Combine(Root, ExeName);
    public string ProxyPath => Path.Combine(Root, ProxyName);
    public string ProxyOffPath => Path.Combine(Root, ProxyOffName);
    public string EslDirectory => Path.Combine(Root, "esl");
    public string LoaderDirectory => Path.Combine(EslDirectory, "loader");
    public string CorePath => Path.Combine(LoaderDirectory, "esl_core.dll");
    /// <summary>Our dinput8.dll does nothing without this file.</summary>
    public bool IsCoreMissing => !File.Exists(CorePath);
    public string ModsDirectory => Path.Combine(EslDirectory, "mods");
    public string ProfilesDirectory => Path.Combine(EslDirectory, "profiles");
    public string ConfigDirectory => Path.Combine(EslDirectory, "config");
    public string DataDirectory => Path.Combine(EslDirectory, "data");
    public string StateDirectory => Path.Combine(EslDirectory, "state");
    public string LogsDirectory => Path.Combine(EslDirectory, "logs");
    public string StagingDirectory => Path.Combine(EslDirectory, "staging");
    public string BackupDirectory => Path.Combine(PrivateDirectory, "backup");

    public string State(string file) => Path.Combine(StateDirectory, file);

    /// <summary>Settings of a mod in a profile. The profile "_vorlage" is the template.</summary>
    public string ConfigOf(string profile, string mod) => Path.Combine(ConfigDirectory, profile, mod);

    public string DataOf(string mod) => Path.Combine(DataDirectory, mod);

    public static string BuildTextOf(string build) => build == UnknownBuild ? "unbekannt" : build;

    public static string ExeNameOf(Side side) => side == Side.Client ? "enshrouded.exe" : "enshrouded_server.exe";

    /// <summary>Folder for backups and launcher data. ESL_LAUNCHER_DATA replaces %LOCALAPPDATA% (tests, portable use).</summary>
    public static string DefaultDataRoot =>
        Environment.GetEnvironmentVariable("ESL_LAUNCHER_DATA") is { Length: > 0 } path
            ? Path.GetFullPath(path)
            : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    // Known programs by size and time stamp (contracts 4.3), for a copy that Steam does not know.
    private static readonly (Side Side, long Size, uint Time, string Build)[] KnownBuilds =
    {
        (Side.Client, 35510216, 1797334255, "27410447"),
        (Side.Server, 22924232, 1797334266, "27410843"),
    };

    private static string BuildOf(string root, Side side)
    {
        string build = Steam.BuildOf(root, side);
        if (build != UnknownBuild)
            return build;
        FileInfo exe = new(Path.Combine(root, ExeNameOf(side)));
        return KnownBuilds.FirstOrDefault(b => b.Side == side && b.Size == exe.Length && b.Time == PortableExecutable.TimeStampOf(exe.FullName)).Build ?? UnknownBuild;
    }

    /// <summary>Opens a folder that holds one of the two programs.</summary>
    public static Installation Open(string folder, string? dataRoot = null)
    {
        string root = Files.FinalPath(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)));
        foreach (Side side in new[] { Side.Client, Side.Server })
        {
            if (File.Exists(Path.Combine(root, ExeNameOf(side))))
                return new Installation(root, side, BuildOf(root, side), dataRoot ?? DefaultDataRoot);
        }
        throw new EslException(ExitCode.InstallNotFound, "In diesem Ordner liegt weder „enshrouded.exe“ noch „enshrouded_server.exe“.");
    }
}
