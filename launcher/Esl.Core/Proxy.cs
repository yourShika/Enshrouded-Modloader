namespace Esl.Core;

public enum ProxyState
{
    /// <summary>Our dinput8.dll is in place, the loader starts with the game.</summary>
    Ours,
    /// <summary>Ours, but renamed: a start without any of our code.</summary>
    Off,
    /// <summary>Another program owns the name.</summary>
    Foreign,
    Missing,
}

/// <summary>Our entry file dinput8.dll. A foreign file of this name is never touched.</summary>
public static class Proxy
{
    /// <summary>In the version resource of our DLLs. Old and new programs recognise our files by it, so it never changes.</summary>
    public const string ProductName = "Enshrouded Modloader";

    /// <summary>The name that the user reads.</summary>
    public const string DisplayName = "ESL Loader";

    public static ProxyState StateOf(Installation install)
    {
        if (File.Exists(install.ProxyPath))
            return IsOurs(install, install.ProxyPath) ? ProxyState.Ours : ProxyState.Foreign;
        return File.Exists(install.ProxyOffPath) && IsOurs(install, install.ProxyOffPath) ? ProxyState.Off : ProxyState.Missing;
    }

    /// <summary>Ours is a file with the recorded hash or with our version resource. Nothing is executed.</summary>
    public static bool IsOurs(Installation install, string path) =>
        Ledger.Read(install).HashOf(Installation.ProxyName) == Files.Sha256(path)
        || Files.VersionOf(path).ProductName == ProductName;

    /// <summary>Version x.y.z of a dinput8.dll of ours.</summary>
    internal static ModVersion VersionOf(string path)
    {
        System.Diagnostics.FileVersionInfo info = Files.VersionOf(path);
        return new ModVersion((ulong)info.FileMajorPart, (ulong)info.FileMinorPart, (ulong)info.FileBuildPart);
    }

    /// <summary>DLLs of other mods that our dinput8.dll starts, too (dinput8-chain.ini).</summary>
    public static List<string> ChainedDlls(Installation install) => ChainedDlls(install.Root);

    internal static List<string> ChainedDlls(string root)
    {
        string path = Path.Combine(root, "dinput8-chain.ini");
        List<string> dlls = new();
        if (!File.Exists(path))
            return dlls;
        bool inSection = false;
        foreach (string raw in System.Text.Encoding.UTF8.GetString(Files.ReadAll(path)).TrimStart('\uFEFF').Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] is ';' or '#' || line.StartsWith("//", StringComparison.Ordinal))
                continue;
            if (line[0] == '[')
            {
                inSection = line.Equals("[Chain]", StringComparison.OrdinalIgnoreCase);
                continue;
            }
            int comment = new[] { " ;", "\t;", " #", "\t#", " //", "\t//" }.Select(c => line.IndexOf(c, StringComparison.Ordinal)).Where(i => i >= 0).DefaultIfEmpty(line.Length).Min();
            string name = line[..comment].Trim().Replace('\\', '/');
            if (inSection && name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) && SafeNames.PathProblem(name) == null)
                dlls.Add(name);
        }
        return dlls;
    }
}
