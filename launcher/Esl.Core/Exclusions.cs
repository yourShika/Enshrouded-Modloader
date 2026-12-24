using System.Text.Json.Nodes;

namespace Esl.Core;

public enum ExclusionState
{
    /// <summary>Neither the file nor its copy exists: nothing is excluded.</summary>
    Empty,
    Valid,
    /// <summary>The file is damaged or gone, the copy (.bak) is used.</summary>
    FromBackup,
    /// <summary>Nothing readable: Loot Magnet collects nothing by itself until the list is reset.</summary>
    Paused,
    /// <summary>From a newer version: shown, but not changed.</summary>
    ReadOnly,
}

public sealed record Exclusion(string Id, string Memo);

public sealed record ExclusionList(ExclusionState State, IReadOnlyList<Exclusion> Items);

/// <summary>
/// The exclusion list of Loot Magnet, one per profile (contracts 9). The mod and the launcher change it at
/// the same time, so every change is an operation that is applied to the newest content.
/// </summary>
public sealed class Exclusions
{
    public const int MaxItems = 1024;

    private const string SchemaName = "loot_exclusions";
    private readonly Installation install;
    private readonly string profile;

    public Exclusions(Installation install, string profile)
    {
        if (install.Side != Side.Client)
            throw new EslException(ExitCode.Usage, "Diese Liste gehört zum Spielclient. Auf dem Server hat jeder Spieler eine eigene: esl players exclude <Schlüssel> add|remove <Nummer>.");
        this.install = install;
        this.profile = Profiles.Require(install, profile).Id;
    }

    // The template until the profile has settings of its own, like Settings.ReadPath. Every change makes them first.
    private string FilePath
    {
        get
        {
            string own = install.ConfigOf(profile, "loot_mod");
            return Path.Combine(Directory.Exists(own) ? own : install.ConfigOf(Installation.TemplateFolder, "loot_mod"), "loot_exclusions.json");
        }
    }

    public ExclusionList Read()
    {
        (ExclusionState state, JsonObject? root) = Load();
        return new ExclusionList(state, root?.Objects("items").Select(i => new Exclusion(i.Text("id"), i.Text("name"))).ToList() ?? new List<Exclusion>());
    }

    /// <summary>Adds items; ids that are already in the list are left as they are.</summary>
    public void Add(IReadOnlyList<Exclusion> items) => Change(root =>
    {
        HashSet<string> present = root.Objects("items").Select(i => i.Text("id")).ToHashSet();
        List<Exclusion> added = items.Where(i => present.Add(ItemCatalog.RequireId(i.Id))).ToList();
        if (present.Count > MaxItems)
            throw new EslException(ExitCode.Usage, $"Die Liste kann höchstens {MaxItems} Gegenstände enthalten. Es wurde nichts geändert.");
        foreach (Exclusion item in added)
            root.List("items").Add(new JsonObject { ["id"] = ItemCatalog.RequireId(item.Id), ["name"] = item.Memo, ["added"] = Documents.Now() });
        return added.Count > 0;
    });

    public void Remove(string id) => Change(root =>
    {
        List<JsonObject> found = root.Objects("items").Where(i => i.Text("id") == ItemCatalog.RequireId(id)).ToList();
        found.ForEach(i => root.List("items").Remove(i));
        return found.Count > 0;
    });

    /// <summary>Empty list. Also the way out if the file and its copy are damaged.</summary>
    public void Reset()
    {
        Profiles.EnsureSettings(install, profile, "loot_mod");
        using FileLock fileLock = FileLock.ForFile(FilePath);
        (ExclusionState state, JsonObject? root) = Load();
        RefuseNewer(state);
        KeepIfDamaged(state);
        root ??= NewList();
        root["items"] = new JsonArray();
        Save(root);
    }

    private static JsonObject NewList() => new() { ["schema"] = 1, ["revision"] = 0, ["items"] = new JsonArray() };

    private void Change(Func<JsonObject, bool> change)
    {
        Profiles.EnsureSettings(install, profile, "loot_mod");
        using FileLock fileLock = FileLock.ForFile(FilePath);
        (ExclusionState state, JsonObject? root) = Load();
        RefuseNewer(state);
        if (state == ExclusionState.Paused)
            throw new EslException(ExitCode.InternalError, "Die Ausschlussliste ist beschädigt. Loot Magnet sammelt deshalb nichts von selbst. Bitte die Liste zurücksetzen.");
        root ??= NewList();
        if (!change(root))
            return;
        KeepIfDamaged(state);
        Save(root);
    }

    private (ExclusionState State, JsonObject? Root) Load()
    {
        Document main = Documents.Read(FilePath, SchemaName, Documents.MaxSharedBytes);
        if (main.State == DocumentState.Valid)
            return (ExclusionState.Valid, main.Root);
        if (main.State == DocumentState.Newer)
            return (ExclusionState.ReadOnly, main.Root);
        Document copy = Documents.Read(FilePath + ".bak", SchemaName, Documents.MaxSharedBytes);
        if (copy.IsValid)
            return (ExclusionState.FromBackup, copy.Root);
        return (main.State == DocumentState.Missing && copy.State == DocumentState.Missing ? ExclusionState.Empty : ExclusionState.Paused, null);
    }

    private static void RefuseNewer(ExclusionState state)
    {
        if (state == ExclusionState.ReadOnly)
            throw new EslException(ExitCode.InternalError, "Die Ausschlussliste stammt von einer neueren Version und wird nicht geändert.");
    }

    private void KeepIfDamaged(ExclusionState state)
    {
        if (state is ExclusionState.FromBackup or ExclusionState.Paused)
            Documents.KeepDamaged(FilePath);
    }

    private void Save(JsonObject root)
    {
        Documents.WriteRevision(FilePath, SchemaName, root);
        Files.WriteAtomic(FilePath + ".bak", Documents.ToBytes(root));
    }
}
