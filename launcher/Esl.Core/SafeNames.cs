using System.Text.RegularExpressions;

namespace Esl.Core;

/// <summary>Rules for names and relative paths that come from packages and files.</summary>
public static class SafeNames
{
    private static readonly Regex Id = new(@"\A[a-z][a-z0-9_-]{0,39}\z", RegexOptions.CultureInvariant);
    private static readonly HashSet<string> Devices = new(StringComparer.OrdinalIgnoreCase)
    {
        "con", "prn", "aux", "nul", "conin$", "conout$",
        "com0", "com1", "com2", "com3", "com4", "com5", "com6", "com7", "com8", "com9",
        "lpt0", "lpt1", "lpt2", "lpt3", "lpt4", "lpt5", "lpt6", "lpt7", "lpt8", "lpt9",
        // Windows also takes the small raised digits.
        "com¹", "com²", "com³", "lpt¹", "lpt²", "lpt³",
    };

    public static bool IsId(string? text) => text != null && Id.IsMatch(text) && !IsDevice(text);

    /// <summary>A Windows device name, also with an extension ("nul.txt").</summary>
    public static bool IsDevice(string segment) => Devices.Contains(segment.Split('.')[0].TrimEnd(' '));

    /// <summary>Returns null if the relative path (forward slashes) is harmless, else the reason in German.</summary>
    public static string? PathProblem(string path)
    {
        if (path.Length == 0)
            return "leerer Name";
        if (path.Length > 240)
            return "Name zu lang";
        if (path.Any(c => c < ' ' || c == 0x7f))
            return "Steuerzeichen im Namen";
        if (path.Contains('\\'))
            return "Rückstrich im Namen";
        if (path.IndexOfAny(new[] { ':', '*', '?', '"', '<', '>', '|' }) >= 0)
            return "unerlaubtes Zeichen im Namen";
        if (path.StartsWith('/'))
            return "absoluter Pfad";
        foreach (string segment in path.Split('/'))
        {
            if (segment.Length == 0)
                return "leerer Ordnername";
            if (segment is "." or "..")
                return "Pfad führt aus dem Ordner hinaus";
            if (segment[^1] is '.' or ' ')
                return "Punkt oder Leerzeichen am Ende eines Namens";
            if (IsDevice(segment))
                return "reservierter Gerätename";
        }
        return null;
    }

    /// <summary>
    /// Full path of a relative path below a root. Refuses everything that leaves the root, also through
    /// a link in an existing part of the path.
    /// </summary>
    public static string Resolve(string root, string relative)
    {
        string? problem = PathProblem(relative);
        if (problem != null)
            throw new EslException(ExitCode.InvalidPackage, $"Unzulässiger Pfad „{relative}“: {problem}.");
        string rootFull = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        string full = Path.GetFullPath(Path.Combine(rootFull, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (!full.StartsWith(rootFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new EslException(ExitCode.InvalidPackage, $"Unzulässiger Pfad „{relative}“: Er führt aus dem Ordner hinaus.");
        for (string? part = full; part != null && part.Length > rootFull.Length; part = Path.GetDirectoryName(part))
        {
            if (IsLink(part))
                throw new EslException(ExitCode.ForeignFileInTheWay, $"„{Relative(rootFull, part)}“ ist eine Verknüpfung. Aus Sicherheitsgründen wird dort nichts geändert.");
        }
        return full;
    }

    public static bool IsLink(string path)
    {
        FileInfo info = new(path);
        return (info.Exists || Directory.Exists(path)) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
    }

    /// <summary>Relative path with forward slashes.</summary>
    public static string Relative(string root, string full) => Path.GetRelativePath(root, full).Replace(Path.DirectorySeparatorChar, '/');
}
