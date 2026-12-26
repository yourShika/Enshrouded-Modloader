using System.Text.Json.Nodes;

namespace Esl.Core;

public enum Side
{
    Client,
    Server,
}

public static class SideNames
{
    public static string Id(this Side side) => side == Side.Client ? "client" : "server";

    public static string Title(this Side side) => side == Side.Client ? "Spiel" : "Server";

    /// <summary>The program at the beginning of a sentence.</summary>
    public static string Subject(this Side side) => side == Side.Client ? "Das Spiel" : "Der Server";

    /// <summary>The program after "für" or "auf".</summary>
    public static string Object(this Side side) => side == Side.Client ? "das Spiel" : "den Server";

    public static string FolderTitle(this Side side) => side == Side.Client ? "Spielordner" : "Serverordner";

    public static Side Other(this Side side) => side == Side.Client ? Side.Server : Side.Client;
}

public sealed record ModReference(string Id, VersionRange? Range, string Reason)
{
    public bool Matches(string id, ModVersion version) => id == Id && (Range == null || Range.Contains(version));
}

public sealed record ModImport(string Kind, string From, string Pointer, string To);

/// <summary>A checked esl.mod.json.</summary>
public sealed class Manifest
{
    public const string FileName = "esl.mod.json";
    public const string SchemaName = "esl.mod";
    public const string TypeNative = "esl-c";
    public const string TypeShroudtopia = "shroudtopia";

    private Manifest(JsonObject root)
    {
        Root = root;
        Id = root.Text("id");
        Name = root.Text("name");
        Authors = root.Texts("authors");
        Version = ModVersion.Parse(root.Text("version"));
        Sides = root.Texts("sides").Select(s => s == "client" ? Side.Client : Side.Server).ToHashSet();
        JsonObject entry = root.Object("entry")!;
        EntryType = entry.Text("type");
        EntryFile = entry.Text("file");
        LoaderRange = VersionRange.Parse(root.Text("loader"));
        JsonObject game = root.Object("game")!;
        TestedBuilds = game.Texts("tested");
        BlocksUntestedBuilds = game.Text("policy") == "block";
        Requires = References("requires");
        Optional = References("optional");
        Conflicts = References("conflicts");
        Groups = root.Texts("groups");
        Replaces = root.Objects("replaces").Select(r => r.Text("id")).ToList();
        Imports = root.Objects("imports").Select(i => new ModImport(i.Text("kind"), i.Text("from"), i.Text("pointer"), i.Text("to"))).ToList();
        Panels = root.Texts("panels");
        UserFiles = root.Texts("userFiles");
        SettingsFile = root["settings"] == null ? null : root.Text("settings");
        ModFiles = root.Object("files")!.ToDictionary(f => f.Key, f => f.Value!.GetValue<string>(), StringComparer.OrdinalIgnoreCase);
        JsonObject counterpart = root.Object("counterpart")!;
        CounterpartRequired = counterpart.Flag("required");
        CounterpartNote = counterpart.Object("note")?.Text("de") ?? "";
        Description = root.Object("description")?.Text("de") ?? "";
        IsExperimental = root.Text("stability") == "experimental";
    }

    public JsonObject Root { get; }
    public string Id { get; }
    public string Name { get; }
    /// <summary>Can be empty.</summary>
    public IReadOnlyList<string> Authors { get; }
    public ModVersion Version { get; }
    public IReadOnlySet<Side> Sides { get; }
    public string EntryType { get; }
    public string EntryFile { get; }
    public VersionRange LoaderRange { get; }
    public IReadOnlyList<string> TestedBuilds { get; }
    public bool BlocksUntestedBuilds { get; }
    public IReadOnlyList<ModReference> Requires { get; }
    public IReadOnlyList<ModReference> Optional { get; }
    public IReadOnlyList<ModReference> Conflicts { get; }
    public IReadOnlyList<string> Groups { get; }
    /// <summary>Ids of Shroudtopia mods that are the same mod.</summary>
    public IReadOnlyList<string> Replaces { get; }
    public IReadOnlyList<ModImport> Imports { get; }
    public IReadOnlyList<string> Panels { get; }
    public IReadOnlyList<string> UserFiles { get; }
    public string? SettingsFile { get; }
    /// <summary>Relative path to SHA-256, every package file except the manifest itself.</summary>
    public IReadOnlyDictionary<string, string> ModFiles { get; }
    public bool CounterpartRequired { get; }
    public string CounterpartNote { get; }
    public string Description { get; }
    public bool IsExperimental { get; }

    /// <summary>Reads a manifest or reports in German what is wrong with it.</summary>
    public static Manifest? TryCreate(JsonObject root, out string problem)
    {
        Document document = Documents.Classify(root, SchemaName);
        problem = document.State == DocumentState.Newer
            ? "Die Paketbeschreibung ist für eine neuere Version von ESL Loader."
            : document.Problem;
        if (!document.IsValid)
            return null;
        problem = RuleProblem(root) ?? "";
        return problem.Length == 0 ? new Manifest(root) : null;
    }

    /// <summary>True if the relative path is a user file of this package or lies in a user folder.</summary>
    public bool IsUserFile(string relative) => UserFiles.Any(u =>
        relative.Equals(u, StringComparison.OrdinalIgnoreCase) || relative.StartsWith(u + "/", StringComparison.OrdinalIgnoreCase));

    private List<ModReference> References(string key) => Root.Objects(key)
        .Select(r => new ModReference(r.Text("id"), r["version"] == null ? null : VersionRange.Parse(r.Text("version")), r.Text("reason")))
        .ToList();

    // Rules that a schema cannot say (contracts 6).
    private static string? RuleProblem(JsonObject root)
    {
        if (!SafeNames.IsId(root.Text("id")))
            return "Die ID ist ein reservierter Gerätename.";
        HashSet<string> files = new(StringComparer.OrdinalIgnoreCase);
        foreach (string file in root.Object("files")!.Select(f => f.Key))
        {
            if (!files.Add(file))
                return $"Die Datei „{file}“ ist doppelt aufgeführt (Groß- und Kleinschreibung zählt nicht).";
            if (file.Equals(FileName, StringComparison.OrdinalIgnoreCase))
                return $"„{FileName}“ darf nicht in der eigenen Dateiliste stehen.";
        }
        IEnumerable<string> paths = files.Concat(root.Texts("userFiles")).Concat(root.Objects("imports").SelectMany(i => new[] { i.Text("from"), i.Text("to") }));
        foreach (string path in paths)
        {
            if (SafeNames.PathProblem(path) is string problem)
                return $"Unzulässiger Pfad „{path}“: {problem}.";
        }
        JsonObject entry = root.Object("entry")!;
        if (!root.Object("files")!.ContainsKey(entry.Text("file")))
            return $"Die Startdatei „{entry.Text("file")}“ fehlt in der Dateiliste.";
        if (root["settings"] != null && !root.Object("files")!.ContainsKey(root.Text("settings")))
            return $"Die Einstellungsbeschreibung „{root.Text("settings")}“ fehlt in der Dateiliste.";
        if (entry.Text("type") == TypeNative && root["abi"] == null)
            return "Die Angabe „abi“ fehlt.";
        return null;
    }
}
