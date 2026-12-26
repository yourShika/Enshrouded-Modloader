using Microsoft.Win32;

namespace Esl.Core;

/// <summary>One "key" { ... } block of a Steam text file.</summary>
public sealed class VdfNode
{
    public Dictionary<string, string> Values { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, VdfNode> Children { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Parses a vdf or acf file. Damaged input ends the reading, it never throws.</summary>
    public static VdfNode Parse(string text)
    {
        VdfNode root = new();
        Stack<VdfNode> open = new();
        open.Push(root);
        string? key = null;
        int at = 0;
        while (Next(text, ref at) is (string token, bool quoted))
        {
            if (!quoted && token == "}")
            {
                if (open.Count == 1)
                    break;
                open.Pop();
                key = null;
            }
            else if (!quoted && token == "{")
            {
                if (key == null || open.Count > 32)
                    break;
                VdfNode child = new();
                open.Peek().Children[key] = child;
                open.Push(child);
                key = null;
            }
            else if (key == null)
            {
                key = token;
            }
            else
            {
                open.Peek().Values[key] = token;
                key = null;
            }
        }
        return root;
    }

    private static (string Token, bool Quoted)? Next(string text, ref int at)
    {
        while (at < text.Length && char.IsWhiteSpace(text[at]))
            ++at;
        if (at >= text.Length)
            return null;
        if (text[at] is '{' or '}')
            return (text[at++].ToString(), false);
        bool quoted = text[at] == '"';
        if (quoted)
            ++at;
        System.Text.StringBuilder token = new();
        while (at < text.Length && (quoted ? text[at] != '"' : !char.IsWhiteSpace(text[at]) && text[at] is not ('{' or '}' or '"')))
        {
            if (quoted && text[at] == '\\' && at + 1 < text.Length)
                ++at;
            token.Append(text[at++]);
        }
        if (quoted)
            ++at;
        return (token.ToString(), true);
    }
}

/// <summary>An installation that Steam knows. The owner id in the acf file is never read.</summary>
public sealed record SteamInstall(Side Side, string Folder, string Build, bool Ready);

public static class Steam
{
    public const string ClientAppId = "1203620";
    public const string ServerAppId = "2278520";
    public const string ClientStartUri = "steam://rungameid/" + ClientAppId;
    /// <summary>Opens Steam's own window for installing the "Enshrouded Dedicated Server".</summary>
    public const string ServerInstallUri = "steam://install/" + ServerAppId;

    public static string? InstalledPath =>
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;

    /// <summary>
    /// Looks into every library folder. The "apps" list of the vdf is not used: it does not name the
    /// dedicated server although it is installed.
    /// </summary>
    public static List<SteamInstall> Find(string? steamPath)
    {
        List<SteamInstall> found = new();
        if (string.IsNullOrEmpty(steamPath))
            return found;
        List<string> libraries = new() { Path.GetFullPath(steamPath) };
        VdfNode? folders = ReadVdf(Path.Combine(steamPath, "steamapps", "libraryfolders.vdf"))?.Children.GetValueOrDefault("libraryfolders");
        foreach (VdfNode folder in folders?.Children.Values ?? Enumerable.Empty<VdfNode>())
        {
            if (folder.Values.TryGetValue("path", out string? path) && Path.IsPathFullyQualified(path))
                libraries.Add(Path.GetFullPath(path));
        }
        foreach (string library in libraries.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            foreach (Side side in new[] { Side.Client, Side.Server })
            {
                if (ReadApp(Path.Combine(library, "steamapps"), side) is SteamInstall install)
                    found.Add(install);
            }
        }
        return found;
    }

    /// <summary>
    /// Build id of a folder, or "unknown". The core has the same rule in core/gamebuild.cpp; both are tested
    /// with tests/fixtures/game-build.json.
    /// </summary>
    public static string BuildOf(string folder, Side side)
    {
        string? steamApps = Path.GetDirectoryName(Path.GetDirectoryName(folder));
        if (steamApps != null && ReadApp(steamApps, side) is SteamInstall install && install.Build != Installation.UnknownBuild
            && install.Folder.Equals(folder, StringComparison.OrdinalIgnoreCase))
            return install.Build;
        // A server that steamcmd put into a folder of its own. There "installdir" is not the name of it.
        return BuildIn(ReadManifest(Path.Combine(folder, "steamapps"), side));
    }

    private static VdfNode? ReadManifest(string steamApps, Side side) =>
        ReadVdf(Path.Combine(steamApps, $"appmanifest_{(side == Side.Client ? ClientAppId : ServerAppId)}.acf"))?.Children.GetValueOrDefault("AppState");

    private static string BuildIn(VdfNode? app) =>
        app?.Values.GetValueOrDefault("buildid") is { Length: > 0 } build && build.All(char.IsAsciiDigit) ? build : Installation.UnknownBuild;

    private static SteamInstall? ReadApp(string steamApps, Side side)
    {
        VdfNode? app = ReadManifest(steamApps, side);
        if (app == null || !app.Values.TryGetValue("installdir", out string? name) || SafeNames.PathProblem(name) != null)
            return null;
        string folder = Path.Combine(steamApps, "common", name);
        if (!File.Exists(Path.Combine(folder, Installation.ExeNameOf(side))))
            return null;
        // StateFlags 4 alone means: complete, no update pending.
        return new SteamInstall(side, folder, BuildIn(app), app.Values.GetValueOrDefault("StateFlags") == "4");
    }

    private static VdfNode? ReadVdf(string path)
    {
        try
        {
            return File.Exists(path) ? VdfNode.Parse(System.Text.Encoding.UTF8.GetString(Files.ReadAll(path))) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
