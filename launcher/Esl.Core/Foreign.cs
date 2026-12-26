using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Esl.Core;

/// <summary>A foreign loader, mod or changed game data that was found by its files.</summary>
public sealed record ForeignHit(string Id, string Name, string Meaning, IReadOnlyList<string> Groups, string File, string Remedy, bool Active);

/// <summary>
/// The files that start a loader ("startFiles" in foreign.json). Live and Off surely belong to it by their content;
/// Off ones were renamed by us. Unclear: a file of that name that could also belong to somebody else. Chained: a file
/// that our dinput8.dll starts for it (dinput8-chain.ini). Missing: what else it needs and does not find.
/// </summary>
internal sealed record StartFiles(IReadOnlyList<string> Live, IReadOnlyList<string> Off, IReadOnlyList<string> Unclear, string? Chained, string? Missing)
{
    /// <summary>False if nothing of it starts any more: we renamed its files, or there are only leftovers.</summary>
    public bool MayStart => Missing == null && (Live.Count > 0 || Chained != null || (Off.Count == 0 && Unclear.Count > 0));

    /// <summary>Not one file that could start it, now or after a click.</summary>
    public bool IsLeftover => Live.Count + Off.Count + Unclear.Count == 0 && Chained == null;
}

/// <summary>What else is in the game folder. Nothing here is ever changed by looking at it.</summary>
public sealed record ForeignReport(IReadOnlyList<ForeignHit> Hits, IReadOnlySet<string> ShroudtopiaMods, IReadOnlyList<string> UnknownProxies)
{
    /// <summary>By the id of the loader, only for those whose files we know.</summary>
    internal IReadOnlyDictionary<string, StartFiles> StartFiles { get; init; } = new Dictionary<string, StartFiles>();

    /// <summary>File to the name of the loader that it surely belongs to.</summary>
    internal IReadOnlyDictionary<string, string> Owners { get; init; } = new Dictionary<string, string>();

    /// <summary>Names of everything that can still change the game while our mods are off.</summary>
    public List<string> StillActive() =>
        Hits.Where(h => h.Active).Select(h => h.Name).Concat(UnknownProxies.Select(p => $"unbekannte Datei {p}")).ToList();
}

public static class ForeignScanner
{
    public const string ShroudtopiaConfig = "shroudtopia.json";

    /// <summary>
    /// Behind the name of a file that we switched off. Nobody loads it then, and the rules of foreign.json do
    /// not find it, neither here nor in the core. Our own dinput8.dll has another ending.
    /// </summary>
    public const string OffSuffix = ".esl-aus";

    // Names that the game or Windows loads from the game folder and that loaders use for themselves.
    internal static readonly string[] ProxyNames =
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
        // The installed foreign.json may be older than this program. It decides what the core finds, so it is used
        // for that; which files start a loader only this program asks.
        List<JsonObject> known = BuiltInRules().Objects("entries").ToList();
        Dictionary<string, string> owners = Owners(root, known, ownProxy);
        Dictionary<string, StartFiles> startFiles = new();
        List<ForeignHit> hits = new();
        StartRules starts = new(root, rules.Objects("entries").ToList(), ownProxy);
        foreach (JsonObject entry in rules.Objects("entries"))
        {
            string id = entry.Text("id");
            JsonObject? marker = entry.Objects("anyOf").FirstOrDefault(m => Matches(root, m) && owners.GetValueOrDefault(m.Text("path"), id) == id);
            StartFiles? files = StartFilesOf(root, known.FirstOrDefault(e => e.Text("id") == id), owners, ownProxy);
            string file = marker?.Text("path") ?? files?.Live.Concat(files.Off).FirstOrDefault() ?? "";
            // A chained file proves it only by a text in it.
            if (file.Length == 0 && files?.Chained != null && known.First(e => e.Text("id") == id).Objects("startFiles").All(r => r["contains"] != null))
                file = files.Chained;
            // A folder or a settings file alone does nothing. It may be left over, or be part of a mod for another loader.
            if (file.Length == 0 || files?.IsLeftover == true)
                continue;
            if (files != null)
                startFiles[id] = files;
            hits.Add(new ForeignHit(id, entry.Text("name"), entry.Text("meaning"), entry.Texts("groups"), file, entry.Object("remedy")?.Text("de") ?? "",
                (marker == null || IsActive(root, marker)) && files?.MayStart != false && starts.IsLoaded(entry)));
        }
        List<string> unknown = ProxyNames
            .Where(name => File.Exists(Path.Combine(root, name)) && !(ownProxy && name == Installation.ProxyName) && !owners.ContainsKey(name))
            .Where(name => !hits.Any(h => h.File.Equals(name, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        return new ForeignReport(hits, ShroudtopiaMods(root), unknown)
        {
            StartFiles = startFiles, Owners = owners.ToDictionary(o => o.Key, o => known.First(e => e.Text("id") == o.Value).Text("name"), StringComparer.OrdinalIgnoreCase),
        };
    }

    // File to loader, for all files that surely belong to one. The first rule wins: ShroudForge brings EML along
    // in its own files. Rules without a text prove nothing.
    private static Dictionary<string, string> Owners(string root, List<JsonObject> known, bool ownProxy)
    {
        Dictionary<string, string> owners = new(StringComparer.OrdinalIgnoreCase);
        foreach (JsonObject entry in known)
        {
            foreach (JsonObject rule in entry.Objects("startFiles").Concat(entry.Objects("files")).Where(r => r.Text("contains").Length > 0))
            {
                foreach (string file in new[] { rule.Text("path"), rule.Text("path") + OffSuffix })
                {
                    if (!(ownProxy && file == Installation.ProxyName) && !owners.ContainsKey(file) && Contains(Files.Join(root, file), rule.Text("contains")))
                        owners[file] = entry.Text("id");
                }
            }
        }
        return owners;
    }

    private static StartFiles? StartFilesOf(string root, JsonObject? known, Dictionary<string, string> owners, bool ownProxy)
    {
        if (known?["startFiles"] == null)
            return null;
        string id = known.Text("id");
        List<string> names = known.Objects("startFiles").Select(r => r.Text("path")).ToList();
        StartRules starts = new(root, new List<JsonObject> { known }, ownProxy);
        return new StartFiles(
            names.Where(n => owners.GetValueOrDefault(n) == id).ToList(),
            names.Select(n => n + OffSuffix).Where(n => owners.GetValueOrDefault(n) == id).ToList(),
            names.Where(n => !owners.ContainsKey(n) && !(ownProxy && n == Installation.ProxyName) && File.Exists(Files.Join(root, n))).ToList(),
            known.Objects("startFiles").Select(starts.ChainedFile).FirstOrDefault(f => f != null), starts.MissingNeed(known));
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
        return StartRules.IsNotOff(Path.Combine(root, ShroudtopiaConfig), "active");
    }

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

    internal static bool Contains(string path, string text)
    {
        if (!File.Exists(path))
            return false;
        return Contains(Files.ReadAll(path, 256L * 1024 * 1024), text);
    }

    internal static bool Contains(ReadOnlySpan<byte> data, string text) =>
        data.IndexOf(Encoding.ASCII.GetBytes(text)) >= 0 || data.IndexOf(Encoding.Unicode.GetBytes(text)) >= 0;
}

/// <summary>
/// Which foreign loaders really start: a mod whose loader is switched off is no conflict. The core decides the same
/// way (StartCheck in core/foreign.cpp); both run the cases "loader-..." of tests/fixtures/resolve.
/// </summary>
internal sealed class StartRules
{
    private readonly string root;
    private readonly List<JsonObject> entries;
    private readonly bool ownProxy;
    private List<string>? chained;

    public StartRules(string root, List<JsonObject> entries, bool ownProxy)
    {
        this.root = root;
        this.entries = entries;
        this.ownProxy = ownProxy;
    }

    /// <summary>True if one of the loaders starts that can load this mod. A mod without such a list counts always.</summary>
    public bool IsLoaded(JsonObject entry) => MissingNeed(entry) == null && (entry["loadedBy"] == null
        // An id that the table does not know counts as running: better one mod too few than two that do the same.
        || entry.Texts("loadedBy").Any(id => entries.FirstOrDefault(e => e.Text("id") == id) is not JsonObject loader || Starts(loader)));

    /// <summary>A file that our dinput8.dll starts under a new name in place of this one.</summary>
    public string? ChainedFile(JsonObject rule) => rule.Text("path") != Installation.ProxyName ? null
        : (chained ??= Proxy.ChainedDlls(root)).FirstOrDefault(f => Fits(Files.Join(root, f), rule));

    /// <summary>The first file that it needs and that is missing or says "off".</summary>
    public string? MissingNeed(JsonObject entry) => entry.Objects("needs").FirstOrDefault(n =>
        n["notOff"] != null ? !IsNotOff(Files.Join(root, n.Text("path")), n.Text("notOff")) : !File.Exists(Files.Join(root, n.Text("path"))))?.Text("path");

    /// <summary>A switch that is missing, or in a file that is missing or damaged, is on.</summary>
    public static bool IsNotOff(string path, string flag) => Documents.Read(path, null).Root?.Flag(flag, fallback: true) ?? true;

    private bool Starts(JsonObject loader) => MissingNeed(loader) == null && (loader["startFiles"] == null
        || loader.Objects("startFiles").Any(r => Fits(Files.Join(root, r.Text("path")), r) || ChainedFile(r) != null));

    private bool Fits(string path, JsonObject rule)
    {
        if (!File.Exists(path))
            return false;
        bool isProxy = rule.Text("path") == Installation.ProxyName;
        try
        {
            return !(isProxy && ((ownProxy && Path.GetFileName(path) == Installation.ProxyName) || ForeignScanner.Contains(path, Proxy.ProductName)))
                && (rule["contains"] == null || ForeignScanner.Contains(path, rule.Text("contains")));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // It may belong to it.
            return true;
        }
    }
}
