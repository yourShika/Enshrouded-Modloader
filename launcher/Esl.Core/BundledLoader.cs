namespace Esl.Core;

/// <summary>
/// The packages of the loader that come with this program, in the folder "pakete" next to it. They are
/// installed like any other package, so nobody has to download a second file.
/// </summary>
public static class BundledLoader
{
    private const string Prefix = "ESL-Loader-v";

    /// <summary>The tests put their own folder in.</summary>
    internal static string Folder { get; set; } = Path.Combine(AppContext.BaseDirectory, "pakete");

    /// <summary>The newest package for this side, null if the program came without one.</summary>
    public static string? Find(Side side) => !Directory.Exists(Folder) ? null
        : Directory.EnumerateFiles(Folder, $"{Prefix}*{SuffixOf(side)}").Select(f => (File: f, Version: VersionOf(f, side)))
            .Where(f => f.Version != null).OrderByDescending(f => f.Version!.Value).Select(f => f.File).FirstOrDefault();

    /// <summary>The version in the name of a package of ours, null for any other file.</summary>
    public static ModVersion? VersionOf(string package, Side side)
    {
        string name = Path.GetFileName(package), suffix = SuffixOf(side);
        return name.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) && name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
            && name.Length > Prefix.Length + suffix.Length && ModVersion.TryParse(name[Prefix.Length..^suffix.Length], out ModVersion version) ? version : null;
    }

    /// <summary>True if our loader is installed and the package is newer. Without a loader there is nothing to update.</summary>
    public static bool IsNewer(Installation install)
    {
        string? proxy = Proxy.StateOf(install) switch
        {
            ProxyState.Ours => install.ProxyPath,
            ProxyState.Off => install.ProxyOffPath,
            _ => null,
        };
        if (proxy == null || Find(install.Side) is not string package)
            return false;
        return VersionOf(package, install.Side)!.Value.CompareTo(Proxy.VersionOf(proxy)) > 0;
    }

    private static string SuffixOf(Side side) => $"-{side.Id()}.zip";
}
