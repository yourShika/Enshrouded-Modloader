using System.Text.Json.Nodes;

namespace Esl.Core;

/// <summary>
/// esl/state/ledger.json: every file that we placed, the imports and the allowed foreign edits. A copy of the
/// last good one lies outside the game folder, so that a damaged file does not block everything.
/// </summary>
public sealed class Ledger
{
    public const string SchemaName = "ledger";

    private readonly Installation install;
    private readonly bool isNewer;

    private Ledger(Installation install, JsonObject root, string problem = "", bool isNewer = false)
    {
        this.install = install;
        this.isNewer = isNewer;
        Root = root;
        Problem = problem;
    }

    public JsonObject Root { get; }

    /// <summary>German text for the user if the file itself cannot be used, else empty.</summary>
    public string Problem { get; }

    public static string PathOf(Installation install) => install.State("ledger.json");

    private static string CopyOf(Installation install) => Path.Combine(install.PrivateDirectory, "ledger.json");

    /// <summary>Never fails because of the content: a damaged file is replaced by the copy, without one it counts as empty.</summary>
    public static Ledger Read(Installation install)
    {
        Document document = Documents.Read(PathOf(install), SchemaName);
        switch (document.State)
        {
            case DocumentState.Valid:
                return new Ledger(install, document.Root!);
            case DocumentState.Newer:
                return new Ledger(install, document.Root!, "Die Liste der installierten Dateien stammt von einem neueren ESL Loader. Bitte aktualisiere dieses Programm. Bis dahin kannst du hier nichts installieren oder entfernen.", isNewer: true);
            case DocumentState.Missing:
                return new Ledger(install, NewRoot());
        }
        return Documents.Read(CopyOf(install), SchemaName) is { IsValid: true } copy
            ? new Ledger(install, copy.Root!, "Die Liste der installierten Dateien ist beschädigt. ESL Loader nimmt die letzte gute Fassung und repariert die Datei beim nächsten Installieren.")
            : new Ledger(install, NewRoot(), "Die Liste der installierten Dateien ist beschädigt. Bitte richte ESL Loader neu ein und installiere deine Mods noch einmal. Deine Einstellungen bleiben erhalten.");
    }

    private static JsonObject NewRoot() => new() { ["schema"] = 1, ["files"] = new JsonArray(), ["imports"] = new JsonArray(), ["foreignEdits"] = new JsonArray() };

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

    /// <summary>
    /// Called before files are changed: refuses if the result could not be recorded, and puts a usable file
    /// in place of a damaged one.
    /// </summary>
    public void MakeWritable()
    {
        if (isNewer)
            throw new EslException(ExitCode.InternalError, $"Es wurde nichts geändert. {Problem}");
        if (Problem.Length > 0)
            Save();
    }

    public void Save()
    {
        string path = PathOf(install);
        if (Problem.Length > 0)
            Documents.KeepDamaged(path);
        Documents.Write(path, SchemaName, Root);
        Documents.Write(CopyOf(install), SchemaName, Root);
    }

    /// <summary>Back to the bytes from before an operation; null if there was no file.</summary>
    internal static void Restore(Installation install, byte[]? before)
    {
        foreach (string path in new[] { PathOf(install), CopyOf(install) })
        {
            if (before != null)
                Files.WriteAtomic(path, before);
            else
                File.Delete(path);
        }
    }
}
