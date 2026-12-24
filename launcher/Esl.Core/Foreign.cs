using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Esl.Core;

/// <summary>A foreign loader, mod or changed game data that was found by its files.</summary>
public sealed record ForeignHit(string Id, string Name, string Meaning, IReadOnlyList<string> Groups, string File, string Remedy, bool Active);

/// <summary>What else is in the game folder. Nothing here is ever changed by looking at it.</summary>
public sealed record ForeignReport(IReadOnlyList<ForeignHit> Hits, IReadOnlySet<string> ShroudtopiaMods, IReadOnlyList<string> UnknownProxies)
{
    /// <summary>Names of everything that can still change the game while our mods are off.</summary>
    public List<string> StillActive() => Hits.Where(h => h.Active).Select(h => h.Name).Concat(UnknownProxies.Select(p => $"unbekannte Datei {p}")).ToList();
}

public static class ForeignScanner
{
    public const string ShroudtopiaConfig = "shroudtopia.json";

    // Names that the game or Windows loads from the game folder and that loaders use for themselves.
    private static readonly string[] ProxyNames =
    {
        "winmm.dll", "dbgcore.dll", "dbghelp.dll", "dinput8.dll", "powrprof.dll", "iphlpapi.dll", "umpdc.dll", "cfgmgr32.dll", "vulkan-1.dll",
    };

    /// <summary>Scans with the rules of the installed foreign.json, else with the built-in copy.</summary>
    public static ForeignReport Scan(Installation install)
    {
        Document installed = Documents.Read(Path.Combine(install.LoaderDirectory, "foreign.json"), "foreign");
        return Scan(install.Root, installed.IsValid ? installed.Root! : BuiltInRules(), Proxy.StateOf(install) == ProxyState.Ours);
    }

    public static ForeignReport Scan(string root, JsonObject rules, bool ownProxy)
    {
        List<ForeignHit> hits = new();
        foreach (JsonObject entry in rules.Objects("entries"))
        {
            foreach (JsonObject marker in entry.Objects("anyOf"))
            {
                if (!Matches(root, marker))
                    continue;
                hits.Add(new ForeignHit(entry.Text("id"), entry.Text("name"), entry.Text("meaning"), entry.Texts("groups"), marker.Text("path"),
                    entry.Object("remedy")?.Text("de") ?? "", IsActive(root, marker)));
                break;
            }
        }
        List<string> unknown = ProxyNames
            .Where(name => File.Exists(Path.Combine(root, name)) && !(ownProxy && name == Installation.ProxyName))
            .Where(name => !hits.Any(h => h.File.Equals(name, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        return new ForeignReport(hits, ShroudtopiaMods(root), unknown);
    }

    public static JsonObject BuiltInRules()
    {
        using Stream stream = typeof(ForeignScanner).Assembly.GetManifestResourceStream("foreign.json")!;
        return (JsonObject)JsonNode.Parse(stream)!;
    }

    /// <summary>True if Shroudtopia will scan its "mods" folder at the next start.</summary>
    public static bool IsShroudtopiaActive(string root)
    {
        if (!File.Exists(Path.Combine(root, "shroudtopia.dll")) || !Contains(Path.Combine(root, "winmm.dll"), "shroudtopia.dll"))
            return false;
        Document config = Documents.Read(Path.Combine(root, ShroudtopiaConfig), null);
        return config.Root?.Flag("active", fallback: true) ?? true;
    }

    public const string IdleShroudtopia = "Shroudtopia startet mit dem Spiel, lädt aber keine Mods.";

    /// <summary>Its DLLs still start with the game, but its main switch is off.</summary>
    public static bool IsIdleShroudtopia(string root, ForeignHit hit) => hit is { Id: "shroudtopia", Active: true } && !IsShroudtopiaActive(root);

    // Ids of the mods that Shroudtopia loads by itself. Its switch per mod does not help, the DLL is
    // loaded anyway.
    private static HashSet<string> ShroudtopiaMods(string root)
    {
        HashSet<string> ids = new();
        string mods = Path.Combine(root, "mods");
        if (!Directory.Exists(mods) || !IsShroudtopiaActive(root))
            return ids;
        foreach (string folder in Directory.EnumerateDirectories(mods))
        {
            if (Documents.Read(Path.Combine(folder, "mod.json"), null).Root is JsonObject mod && mod.Text("id").Length > 0)
                ids.Add(mod.Text("id"));
        }
        return ids;
    }

    private static bool Matches(string root, JsonObject marker)
    {
        string path = Files.Join(root, marker.Text("path"));
        if (Directory.Exists(path))
            return marker.Count == 1;
        if (!File.Exists(path))
            return false;
        return (marker["size"] == null || new FileInfo(path).Length == marker.Number("size"))
            && (marker["sha256"] == null || Files.Sha256(path) == marker.Text("sha256"))
            && (marker["contains"] == null || Contains(path, marker.Text("contains")));
    }

    private static bool IsActive(string root, JsonObject marker) =>
        marker["jsonFlag"] == null
        || (Documents.Read(Files.Join(root, marker.Text("path")), null).Root?.Flag(marker.Text("jsonFlag"), fallback: true) ?? true);

    private static bool Contains(string path, string text)
    {
        if (!File.Exists(path))
            return false;
        ReadOnlySpan<byte> data = Files.ReadAll(path, 256L * 1024 * 1024);
        return data.IndexOf(Encoding.ASCII.GetBytes(text)) >= 0 || data.IndexOf(Encoding.Unicode.GetBytes(text)) >= 0;
    }
}
