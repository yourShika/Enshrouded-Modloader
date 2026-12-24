using System.Text.Json.Nodes;

namespace Esl.Core;

/// <summary>What happened to one import. Result: copied, missing, kept_existing or unreadable.</summary>
public sealed record ImportResult(string From, string To, string Result)
{
    public string Text => Result switch
    {
        "copied" => $"{From} wurde übernommen.",
        "kept_existing" => $"{From}: Es gibt schon eigene Daten, sie bleiben.",
        "missing" => $"{From}: nichts zum Übernehmen gefunden.",
        _ => $"{From} ist nicht lesbar und wurde nicht übernommen.",
    };
}

/// <summary>
/// Takes over settings and user data of the old installation (contracts 5.2). Sources are only read, an
/// existing target is never overwritten. The new files are prepared in the staging folder, so that putting
/// them in place is only a rename.
/// </summary>
internal sealed class Importer
{
    private readonly Installation install;
    private readonly string mod;
    private readonly List<(string Prepared, string Target)> moves = new();
    private readonly List<ImportResult> results = new();

    private Importer(Installation install, string mod)
    {
        this.install = install;
        this.mod = mod;
    }

    public IReadOnlyList<ImportResult> Results => results;

    /// <summary>What Apply will add. staging: the folder that Prepare got.</summary>
    public List<AddedTarget> Created(string staging) =>
        moves.Select(m => new AddedTarget(m.Target, SafeNames.Relative(staging, m.Prepared), Files.HashOfTree(m.Prepared))).ToList();

    /// <summary>
    /// previous: the version in our own store. If it was made for Shroudtopia, its user files lie in its own
    /// package folder and are newer than those in "mods". again: also repeat imports that were done before.
    /// </summary>
    public static Importer Prepare(Installation install, Manifest manifest, Manifest? previous, string staging, bool again)
    {
        Importer importer = new(install, manifest.Id);
        Ledger ledger = Ledger.Read(install);
        foreach (ModImport import in manifest.Imports)
        {
            string to = TargetOf(manifest.Id, import.To);
            bool done = ledger.ImportOf(manifest.Id, import.From, to)?.Text("result") is "copied" or "kept_existing";
            if (!done || again)
                importer.results.Add(new ImportResult(import.From, to, importer.PrepareOne(import, "esl/" + to, SourceOf(install, previous, import), staging)));
        }
        return importer;
    }

    public void Apply()
    {
        foreach ((string prepared, string target) in moves)
        {
            string full = SafeNames.Resolve(install.Root, target);
            if (Directory.Exists(full) && Directory.Exists(prepared))
                Directory.Delete(full);
            Files.Move(prepared, full);
        }
    }

    /// <summary>Records the results. A repeated import that changed nothing leaves the ledger as it is.</summary>
    public bool Record(Ledger ledger)
    {
        bool changed = false;
        foreach (ImportResult result in results)
        {
            JsonObject? entry = ledger.ImportOf(mod, result.From, result.To);
            bool wasDone = entry?.Text("result") is "copied" or "kept_existing";
            if (entry?.Text("result") == result.Result || (wasDone && result.Result != "copied"))
                continue;
            if (entry != null)
                ledger.Root.List("imports").Remove(entry);
            ledger.Root.List("imports").Add(new JsonObject
            {
                ["mod"] = mod, ["from"] = result.From, ["to"] = result.To, ["at"] = Documents.Now(), ["result"] = result.Result,
            });
            changed = true;
        }
        return changed;
    }

    private static string TargetOf(string mod, string to) => to.StartsWith("config/", StringComparison.Ordinal)
        ? $"config/{Installation.TemplateFolder}/{mod}/{to["config/".Length..]}"
        : $"data/{mod}/{to["data/".Length..]}";

    private static string SourceOf(Installation install, Manifest? previous, ModImport import)
    {
        string prefix = $"mods/{previous?.Id}/";
        if (previous?.EntryType == Manifest.TypeShroudtopia && import.From.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            && previous.IsUserFile(import.From[prefix.Length..]) && Files.Exists(Files.Join(install.EslDirectory, import.From)))
            return "esl/" + import.From;
        return import.From;
    }

    private string PrepareOne(ModImport import, string target, string source, string staging)
    {
        try
        {
            if (IsTaken(target))
                return "kept_existing";
            string from = SafeNames.Resolve(install.Root, source);
            string prepared = Path.Combine(staging, "import", moves.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (import.Kind == "dir")
            {
                if (!Directory.Exists(from))
                    return "missing";
                Files.CopyDirectory(from, prepared);
            }
            else if (!File.Exists(from))
            {
                return "missing";
            }
            else if (import.Kind == "file")
            {
                Files.Copy(from, prepared);
            }
            else
            {
                Document document = Documents.Read(from, null);
                if (!document.IsValid)
                    return "unreadable";
                if (FollowPointer(document.Root!, import.Pointer) is not JsonObject block)
                    return "missing";
                Files.WriteAtomic(prepared, Documents.ToBytes(block));
            }
            moves.Add((prepared, target));
            AddProfileCopies(target, prepared, staging);
            return "copied";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or EslException)
        {
            return "unreadable";
        }
    }

    private bool IsTaken(string target)
    {
        string full = SafeNames.Resolve(install.Root, target);
        return File.Exists(full) || (Directory.Exists(full) && Directory.EnumerateFileSystemEntries(full).Any());
    }

    // The template is copied into a profile only when the profile has no folder for the mod yet. A profile
    // that has one (from an older version of the mod) would never see the new file.
    private void AddProfileCopies(string target, string prepared, string staging)
    {
        string prefix = $"esl/config/{Installation.TemplateFolder}/{mod}/";
        if (!target.StartsWith(prefix, StringComparison.Ordinal))
            return;
        foreach (string profile in Directory.Exists(install.ConfigDirectory) ? Directory.EnumerateDirectories(install.ConfigDirectory).Select(d => Path.GetFileName(d)!) : Enumerable.Empty<string>())
        {
            string copyTarget = $"esl/config/{profile}/{mod}/{target[prefix.Length..]}";
            if (profile == Installation.TemplateFolder || !Directory.Exists(install.ConfigOf(profile, mod)) || IsTaken(copyTarget))
                continue;
            string copy = Path.Combine(staging, "import", $"{moves.Count}");
            if (Directory.Exists(prepared))
                Files.CopyDirectory(prepared, copy);
            else
                Files.Copy(prepared, copy);
            moves.Add((copy, copyTarget));
        }
    }

    private static JsonNode? FollowPointer(JsonObject root, string pointer)
    {
        JsonNode? node = root;
        foreach (string raw in pointer.Split('/').Skip(1))
            node = (node as JsonObject)?[raw.Replace("~1", "/").Replace("~0", "~")];
        return node;
    }
}
