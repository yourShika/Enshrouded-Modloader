using System.Text.Json.Nodes;

namespace Esl.Core;

/// <summary>esl/state/ledger.json: every file that we placed, the imports and the allowed foreign edits.</summary>
public sealed class Ledger
{
    public const string SchemaName = "ledger";

    private readonly string path;

    private Ledger(string path, JsonObject root)
    {
        this.path = path;
        Root = root;
    }

    public JsonObject Root { get; }

    public static string PathOf(Installation install) => install.State("ledger.json");

    public static Ledger Read(Installation install)
    {
        string path = PathOf(install);
        Document document = Documents.Read(path, SchemaName);
        if (document.State == DocumentState.Missing)
            return new Ledger(path, new JsonObject { ["schema"] = 1, ["files"] = new JsonArray(), ["imports"] = new JsonArray(), ["foreignEdits"] = new JsonArray() });
        return new Ledger(path, document.IsValid ? document.Root! : throw new EslException(ExitCode.InternalError,
            $"Die Liste der installierten Dateien (ledger.json) kann nicht verwendet werden. {document.Problem}"));
    }

    public string? HashOf(string relative) =>
        Entries().FirstOrDefault(f => f.Text("path").Equals(relative, StringComparison.OrdinalIgnoreCase))?.Text("sha256");

    public IEnumerable<JsonObject> Entries(string? owner = null) => Root.Objects("files").Where(f => owner == null || f.Text("owner") == owner);

    public string? VersionOf(string owner) => Entries(owner).FirstOrDefault()?.Text("version");

    /// <summary>Replaces all file entries of an owner.</summary>
    public void SetFiles(string owner, string version, IEnumerable<(string Path, string Sha256)> files)
    {
        RemoveFiles(owner);
        string now = Documents.Now();
        foreach ((string file, string hash) in files)
        {
            Root.List("files").Add(new JsonObject
            {
                ["path"] = file, ["sha256"] = hash, ["owner"] = owner, ["version"] = version, ["installedAt"] = now,
            });
        }
    }

    public void RemoveFiles(string owner)
    {
        foreach (JsonObject entry in Entries(owner).ToList())
            Root.List("files").Remove(entry);
    }

    public JsonObject? ImportOf(string mod, string from, string to) => Root.Objects("imports")
        .FirstOrDefault(i => i.Text("mod") == mod && i.Text("from") == from && i.Text("to") == to);

    public void Save() => Documents.Write(path, SchemaName, Root);
}
