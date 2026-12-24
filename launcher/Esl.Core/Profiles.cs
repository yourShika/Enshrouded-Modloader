using System.Text;
using System.Text.Json.Nodes;

namespace Esl.Core;

public sealed record Profile(string Id, string Name, Side Side, IReadOnlyDictionary<string, bool> Mods, string Template)
{
    public bool IsEnabled(string mod) => Mods.GetValueOrDefault(mod);

    public IReadOnlySet<string> EnabledMods => Mods.Where(m => m.Value).Select(m => m.Key).ToHashSet();

    /// <summary>Mods that are on here, but not installed. The built-in profiles name both mods in any case.</summary>
    public List<string> MissingMods(IEnumerable<ModCandidate> installed) => EnabledMods.Except(installed.Select(m => m.Id)).Order().ToList();
}

/// <summary>
/// Profiles in esl/profiles. A profile holds the switches; the settings lie in esl/config/&lt;profile&gt;/&lt;mod&gt;.
/// Client and server are different folders, so their profiles never touch each other.
/// </summary>
public static class Profiles
{
    private const string SchemaName = "profile";

    /// <summary>The built-in templates: id, name, side, enabled mods.</summary>
    public static readonly IReadOnlyList<(string Id, string Name, Side Side, string[] Mods)> Templates = new[]
    {
        ("vanilla", "Vanilla", Side.Client, Array.Empty<string>()),
        ("nur-minimap", "Nur Minimap", Side.Client, new[] { "minimap_mod" }),
        ("nur-loot", "Nur Loot", Side.Client, new[] { "loot_mod" }),
        ("beide", "Beide", Side.Client, new[] { "minimap_mod", "loot_mod" }),
        ("dedicated-server", "Dedicated Server", Side.Server, new[] { "loot_mod_server" }),
    };

    /// <summary>All usable profiles of this side, by name.</summary>
    public static List<Profile> List(Installation install)
    {
        if (!Directory.Exists(install.ProfilesDirectory))
            return new List<Profile>();
        return Directory.EnumerateFiles(install.ProfilesDirectory, "*.json")
            .Select(f => TryRead(install, Path.GetFileNameWithoutExtension(f))).OfType<Profile>()
            .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static Profile Require(Installation install, string id)
    {
        if (!SafeNames.IsId(id) || !File.Exists(PathOf(install, id)))
            throw new EslException(ExitCode.Usage, $"Das Profil „{id}“ gibt es nicht.");
        return TryRead(install, id)
            ?? throw new EslException(ExitCode.Usage, $"Das Profil „{id}“ ist beschädigt oder gehört nicht zum {install.Side.Title()}.");
    }

    /// <summary>
    /// The profile that is on or was on last, else the one with the most mods of the templates. Null if
    /// this installation has no profile yet.
    /// </summary>
    public static Profile? Active(Installation install)
    {
        string id = ModeSwitch.Read(install).Profile;
        return (id.Length > 0 ? TryRead(install, id) : null) ?? List(install).MaxBy(p => p.EnabledMods.Count);
    }

    /// <summary>The named profile or the active one.</summary>
    public static Profile Select(Installation install, string? id)
    {
        if (id != null)
            return Require(install, id);
        return Active(install) ?? throw new EslException(ExitCode.Usage, "Es gibt noch kein Profil. Bitte zuerst den Modloader oder eine Mod installieren.");
    }

    /// <summary>Writes the built-in profiles if this installation has no profile yet.</summary>
    public static void EnsureTemplates(Installation install)
    {
        if (List(install).Count > 0)
            return;
        foreach ((string id, string name, Side side, string[] mods) in Templates.Where(t => t.Side == install.Side && !File.Exists(PathOf(install, t.Id))))
            Save(install, new Profile(id, name, side, mods.ToDictionary(m => m, _ => true), id));
    }

    /// <summary>New profile with the switches of a template (or none) and the settings of the active profile.</summary>
    public static Profile Create(Installation install, string name, string? template)
    {
        string[] mods = Array.Empty<string>();
        if (template != null)
            mods = TemplateMods(install, template) ?? throw new EslException(ExitCode.Usage, $"Die Vorlage „{template}“ gibt es für den {install.Side.Title()} nicht.");
        EnsureTemplates(install);
        Profile active = Select(install, null);
        Profile profile = new(NewId(install, name), CheckName(name), install.Side, mods.ToDictionary(m => m, _ => true), template ?? "");
        CopySettings(install, active.Id, profile.Id);
        Save(install, profile);
        return profile;
    }

    /// <summary>Copies switches and settings.</summary>
    public static Profile Copy(Installation install, string sourceId, string name)
    {
        Profile source = Require(install, sourceId);
        Profile copy = source with { Id = NewId(install, name), Name = CheckName(name) };
        CopySettings(install, source.Id, copy.Id);
        Save(install, copy);
        return copy;
    }

    /// <summary>Changes the shown name. The id stays, because the settings folder and mode.json hang on it.</summary>
    public static void Rename(Installation install, string id, string name) =>
        Change(install, id, root => root["name"] = CheckName(name));

    /// <summary>
    /// Back to the switches of the template (without one: everything off) and to the settings after the
    /// installation. The present settings are kept in a backup folder. Returns its name. Any error, for
    /// example an open file, leaves the profile as it was.
    /// </summary>
    public static string Reset(Installation install, string id)
    {
        using Operation operation = Operation.Begin(install, whileRunning: true);
        Profile profile = Require(install, id);
        string settings = Path.Combine(install.ConfigDirectory, id);
        string template = Path.Combine(install.ConfigDirectory, Installation.TemplateFolder);
        string staging = Path.Combine(install.StagingDirectory, "reset"), old = Path.Combine(staging, "old"), next = Path.Combine(staging, "new");
        string backup = Backups.NewName(install);
        try
        {
            string kept = Path.Combine(install.BackupDirectory, backup, "profil", id);
            Files.Copy(PathOf(install, id), Path.Combine(kept, id + ".json"));
            if (Directory.Exists(settings))
                Files.CopyDirectory(settings, Path.Combine(kept, "config"));
            if (Directory.Exists(template))
                Files.CopyDirectory(template, next);
            // A folder with an open file cannot be renamed, so it goes as a whole or not at all.
            if (Directory.Exists(settings))
                Files.Move(settings, old);
            if (Directory.Exists(next))
                Files.Move(next, settings);
            SwitchTo(TemplateMods(install, profile.Template) ?? Array.Empty<string>());
            return backup;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or EslException)
        {
            throw new EslException(ExitCode.RolledBack, $"Das Profil wurde nicht zurückgesetzt, {PutBack()}. Grund: {FileErrors.TextOf(e)}", e);
        }
        finally
        {
            Journal.TryDelete(install.StagingDirectory);
        }

        string PutBack()
        {
            try
            {
                if (Directory.Exists(old) && Directory.Exists(settings))
                    Files.Move(settings, next);
                if (Directory.Exists(old))
                    Files.Move(old, settings);
                return "es ist alles wie vorher";
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return $"seine alten Einstellungen liegen in der Sicherung {backup}";
            }
        }

        void SwitchTo(string[] mods) => Change(install, id, root =>
        {
            JsonObject switches = root.Child("mods");
            foreach (string mod in switches.Select(m => m.Key).ToList())
                switches[mod]!["enabled"] = mods.Contains(mod);
            foreach (string mod in mods)
                switches.Child(mod)["enabled"] = true;
        });
    }

    /// <summary>
    /// Switches a mod. Switching on is refused if the mod could not start because of another mod, so that a
    /// profile never promises what the loader will not do.
    /// </summary>
    public static void SetEnabled(Installation install, string profileId, string mod, bool enabled)
    {
        Profile profile = Require(install, profileId);
        if (enabled)
        {
            ModStore.Require(install, mod);
            ModDecision decision = Preview(install, profile.EnabledMods.Append(mod).ToHashSet()).Decisions[mod];
            if (decision.State is ModState.Conflict or ModState.MissingDep or ModState.Cycle or ModState.WrongSide or ModState.DuplicateId)
                throw new EslException(ExitCode.DependencyOrConflict, $"„{mod}“ wurde nicht eingeschaltet. {decision.Reason}");
        }
        Change(install, profileId, root => root.Child("mods").Child(mod)["enabled"] = enabled);
    }

    /// <summary>What the loader will do with these switches.</summary>
    public static Resolution Preview(Installation install, IReadOnlySet<string> enabled) => Preview(install, enabled, ModStore.Load(install));

    internal static Resolution Preview(Installation install, IReadOnlySet<string> enabled, IReadOnlyList<ModCandidate> candidates) =>
        Resolver.Resolve(new ResolveInput(install.Side, ModVersion.TryParse(Ledger.Read(install).VersionOf(Installation.LoaderOwner) ?? "", out ModVersion loader) ? loader : null,
            install.Build, enabled, candidates, ForeignScanner.Scan(install), Quarantine.Read(install)));

    /// <summary>Copies the template settings if the profile has none for this mod yet (the core does the same).</summary>
    internal static void EnsureSettings(Installation install, string profile, string mod)
    {
        string source = install.ConfigOf(Installation.TemplateFolder, mod);
        string target = install.ConfigOf(profile, mod);
        if (!Directory.Exists(target) && Directory.Exists(source))
            CopyFolder(source, target);
        Directory.CreateDirectory(target);
    }

    private static string PathOf(Installation install, string id) => Path.Combine(install.ProfilesDirectory, id + ".json");

    /// <summary>
    /// What the core switches on with this profile. The same rule as in the core (Core::ReadProfile): a file
    /// that it cannot use switches on nothing.
    /// </summary>
    internal static HashSet<string> EnabledAtStart(Installation install, string id)
    {
        JsonObject? root = Documents.Read(PathOf(install, id), null, Documents.MaxSharedBytes).Root;
        return root?.Number("schema") == 1 && root.Text("id") == id && root.Text("side") == install.Side.Id() && root.Object("mods") is JsonObject mods
            ? mods.Where(m => (m.Value as JsonObject)?.Flag("enabled") == true).Select(m => m.Key).ToHashSet()
            : new HashSet<string>();
    }

    private static Profile? TryRead(Installation install, string id)
    {
        Document document = Documents.Read(PathOf(install, id), SchemaName);
        if (document.Root is not JsonObject root || !SafeNames.IsId(id) || root.Text("id") != id || root.Text("side") != install.Side.Id())
            return null;
        Dictionary<string, bool> mods = root.Object("mods")!.ToDictionary(m => m.Key, m => (m.Value as JsonObject)?.Flag("enabled") ?? false);
        return new Profile(id, root.Text("name"), install.Side, mods, root.Text("template"));
    }

    private static void Save(Installation install, Profile profile)
    {
        JsonObject mods = new();
        foreach ((string mod, bool enabled) in profile.Mods)
            mods[mod] = new JsonObject { ["enabled"] = enabled };
        JsonObject root = new()
        {
            ["schema"] = 1, ["id"] = profile.Id, ["name"] = profile.Name, ["side"] = profile.Side.Id(), ["mods"] = mods,
        };
        if (profile.Template.Length > 0)
            root["template"] = profile.Template;
        Documents.Change(PathOf(install, profile.Id), SchemaName, _ => root);
    }

    private static void Change(Installation install, string id, Action<JsonObject> change)
    {
        Require(install, id);
        Documents.Change(PathOf(install, id), SchemaName, root =>
        {
            string before = root!.ToJsonString();
            change(root);
            return root.ToJsonString() == before ? null : root;
        });
    }

    private static string[]? TemplateMods(Installation install, string id) =>
        Templates.Where(t => t.Side == install.Side && t.Id == id).Select(t => t.Mods).FirstOrDefault();

    private static string CheckName(string name)
    {
        string trimmed = name.Trim();
        return trimmed.Length is > 0 and <= 60 ? trimmed
            : throw new EslException(ExitCode.Usage, "Ein Profilname hat 1 bis 60 Zeichen.");
    }

    // "Mein Profil Ü" becomes "mein-profil-ue"; a taken id gets a number.
    private static string NewId(Installation install, string name)
    {
        StringBuilder id = new();
        foreach (char c in CheckName(name).ToLowerInvariant().Replace("ä", "ae").Replace("ö", "oe").Replace("ü", "ue").Replace("ß", "ss"))
        {
            if (char.IsAsciiLetterOrDigit(c) || c == '_')
                id.Append(c);
            else if (id.Length > 0 && id[^1] != '-')
                id.Append('-');
        }
        string text = id.ToString().Trim('-');
        if (text.Length == 0 || !char.IsAsciiLetterLower(text[0]) || SafeNames.IsDevice(text))
            text = "profil-" + text;
        text = text[..Math.Min(text.Length, 34)].Trim('-');
        string result = text;
        for (int i = 2; File.Exists(PathOf(install, result)) || Directory.Exists(Path.Combine(install.ConfigDirectory, result)); ++i)
            result = $"{text}-{i}";
        return result;
    }

    // Per mod: the settings of the source profile, else the template.
    private static void CopySettings(Installation install, string source, string target)
    {
        foreach (string from in new[] { source, Installation.TemplateFolder })
        {
            string folder = Path.Combine(install.ConfigDirectory, from);
            if (!Directory.Exists(folder))
                continue;
            foreach (string mod in Directory.EnumerateDirectories(folder).Select(d => Path.GetFileName(d)!))
            {
                if (!Directory.Exists(install.ConfigOf(target, mod)))
                    CopyFolder(Path.Combine(folder, mod), install.ConfigOf(target, mod));
            }
        }
    }

    // Under a temporary name first: a half-copied folder would look like complete settings.
    private static void CopyFolder(string source, string target)
    {
        string temporary = target + ".tmp";
        if (Directory.Exists(temporary))
            Files.Delete(temporary);
        Files.CopyDirectory(source, temporary);
        Files.Move(temporary, target);
    }
}

/// <summary>esl/state/quarantine.json. The core writes it, the launcher only reads it.</summary>
public static class Quarantine
{
    public static IReadOnlySet<(string Id, string Sha256)> Read(Installation install) =>
        Documents.Read(install.State("quarantine.json"), "quarantine").Root?.Objects("mods").Select(m => (m.Text("id"), m.Text("sha256"))).ToHashSet()
        ?? new HashSet<(string, string)>();

    /// <summary>The core also locks a set of mods that broke twice, without knowing which of them it was.</summary>
    public static bool HasLockedSet(Installation install) => LockedSets(install).Count > 0;

    /// <summary>True if exactly the mods that would start with these switches are locked. Any other locked set changes nothing.</summary>
    public static bool IsSetLocked(Installation install, IReadOnlySet<string> enabled) => IsSetLocked(install, enabled, ModStore.Load(install));

    internal static bool IsSetLocked(Installation install, IReadOnlySet<string> enabled, IReadOnlyList<ModCandidate> candidates) =>
        LockedSets(install) is { Count: > 0 } locked && locked.Contains(SnapshotOf(Profiles.Preview(install, enabled, candidates), candidates));

    private static HashSet<string> LockedSets(Installation install) =>
        Documents.Read(install.State("quarantine.json"), "quarantine").Root?.Objects("snapshots").Select(s => s.Text("snapshot")).ToHashSet() ?? new HashSet<string>();

    /// <summary>The name of a set of mods as the core makes it (contracts 4.3, Snapshot in core/resolve.cpp).</summary>
    internal static string SnapshotOf(Resolution resolution, IReadOnlyList<ModCandidate> candidates)
    {
        IEnumerable<string> lines = candidates.Where(c => resolution.Order.Contains(c.Folder))
            .Select(c => $"{c.Id} {c.Manifest!.Version} {c.EntrySha256}\n").Order(StringComparer.Ordinal);
        return resolution.Order.Count == 0 ? "" : Files.Sha256(System.Text.Encoding.UTF8.GetBytes(string.Concat(lines)))[..16];
    }
}
