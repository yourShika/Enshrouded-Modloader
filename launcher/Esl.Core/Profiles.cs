using System.Text;
using System.Text.Json.Nodes;

namespace Esl.Core;

public sealed record Profile(string Id, string Name, Side Side, IReadOnlyDictionary<string, bool> Mods)
{
    public bool IsEnabled(string mod) => Mods.GetValueOrDefault(mod);

    public IReadOnlySet<string> EnabledMods => Mods.Where(m => m.Value).Select(m => m.Key).ToHashSet();

    /// <summary>Mods that are on here, but not installed, for example after a removal.</summary>
    public List<string> MissingMods(IEnumerable<ModCandidate> installed) => EnabledMods.Except(installed.Select(m => m.Id)).Order().ToList();
}

/// <summary>
/// Profiles in esl/profiles. A profile holds the switches; the settings lie in esl/config/&lt;profile&gt;/&lt;mod&gt;.
/// Client and server are different folders, so their profiles never touch each other.
/// </summary>
public static class Profiles
{
    private const string SchemaName = "profile";
    internal const string DefaultId = "standard";
    private const string DefaultName = "Standard";

    /// <summary>All usable profiles of this side, by name.</summary>
    public static List<Profile> List(Installation install)
    {
        IEnumerable<string> ids = !Directory.Exists(install.ProfilesDirectory) ? Array.Empty<string>()
            : Directory.EnumerateFiles(install.ProfilesDirectory, "*.json").Select(f => Path.GetFileNameWithoutExtension(f));
        if (ModeSwitch.IsWithoutFiles(install))
            ids = ids.Union(new[] { DefaultId });
        return ids.Select(id => TryRead(install, id)).OfType<Profile>()
            .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static Profile Require(Installation install, string id)
    {
        if (!SafeNames.IsId(id) || !File.Exists(PathOf(install, id)) && !(id == DefaultId && ModeSwitch.IsWithoutFiles(install)))
            throw new EslException(ExitCode.Usage, $"Das Profil „{id}“ gibt es nicht.");
        return TryRead(install, id)
            ?? throw new EslException(ExitCode.Usage, $"Das Profil „{id}“ ist beschädigt oder ist nicht für {install.Side.Object()}.");
    }

    /// <summary>
    /// The profile that is on or was on last, else the one with the most mods. Null if this installation has
    /// no profile yet.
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
        return Active(install) ?? throw new EslException(ExitCode.Usage, "Es gibt noch kein Profil. Bitte zuerst den ESL Loader oder eine Mod installieren.");
    }

    /// <summary>Writes the profile "Standard" with all installed mods of this side if there is no profile yet.</summary>
    public static void EnsureDefault(Installation install) => EnsureDefault(install, null);

    /// <summary>except: a mod that was just installed. It is switched on afterwards, with the usual checks.</summary>
    internal static void EnsureDefault(Installation install, string? except)
    {
        if (List(install).Count > 0)
            return;
        IEnumerable<string> mods = ModsOfThisSide(install).Where(m => m != except);
        // A damaged file of this name stays for whoever wants to repair it. Settings that are still there are used again.
        string id = File.Exists(PathOf(install, DefaultId)) ? NewId(install, DefaultName) : DefaultId;
        Save(install, new Profile(id, DefaultName, install.Side, mods.ToDictionary(m => m, _ => true)));
    }

    private static IEnumerable<string> ModsOfThisSide(Installation install) =>
        ModStore.Load(install).Where(m => m.Manifest?.Sides.Contains(install.Side) == true).Select(m => m.Id).Distinct();

    /// <summary>For a server without files (ModeSwitch.IsWithoutFiles): writes down what runs there now.</summary>
    internal static void SaveDefault(Installation install)
    {
        Profile present = Require(install, DefaultId);
        Documents.Change(PathOf(install, DefaultId), SchemaName, root =>
        {
            // One of the other side: the loader ignores it, and with it in mode.json no mod would start.
            if (root != null && (root.Text("id") != DefaultId || root.Text("side") != install.Side.Id()))
            {
                Documents.KeepDamaged(PathOf(install, DefaultId));
                root = null;
            }
            root ??= ToJson(present);
            foreach (string mod in present.EnabledMods)
                root.Child("mods").Child(mod)["enabled"] = true;
            return root;
        });
    }

    /// <summary>New profile with exactly these mods on. settingsFrom: the profile whose settings are copied, null for the defaults.</summary>
    public static Profile Create(Installation install, string name, IReadOnlyCollection<string> mods, string? settingsFrom)
    {
        ModeSwitch.WriteDown(install);
        Profile profile = new(NewId(install, name), CheckName(name), install.Side, mods.Distinct().ToDictionary(m => m, _ => true));
        if (settingsFrom != null)
            Require(install, settingsFrom);
        RefuseWhatCannotStart(install, mods.ToHashSet(), mods, "Nicht angelegt: ");
        CopySettings(install, settingsFrom, profile.Id);
        Save(install, profile);
        return profile;
    }

    /// <summary>A name that is still free, for the field "Name" of a new profile: "Profil 2" and so on.</summary>
    public static string SuggestName(Installation install) => FreeName(install, "Profil 2", n => $"Profil {n}");

    /// <summary>Copies switches and settings.</summary>
    public static Profile Copy(Installation install, string sourceId, string name)
    {
        ModeSwitch.WriteDown(install);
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
    /// Settings back to the state after the installation, for one mod or for all; the switches stay. The
    /// present settings are kept in a backup folder. Returns its name. Any error, for example an open file,
    /// leaves the profile as it was.
    /// </summary>
    public static string Reset(Installation install, string id, string? mod = null)
    {
        using Operation operation = Operation.Begin(install, whileRunning: true);
        ModeSwitch.WriteDown(install);
        Require(install, id);
        if (mod != null)
            ModStore.Require(install, mod);
        string settings = Path.Combine(install.ConfigDirectory, id, mod ?? "");
        string template = Path.Combine(install.ConfigDirectory, Installation.TemplateFolder, mod ?? "");
        string staging = Path.Combine(install.StagingDirectory, "reset"), old = Path.Combine(staging, "old"), next = Path.Combine(staging, "new");
        string backup = Backups.NewName(install);
        try
        {
            KeepCopy(install, id, backup);
            if (Directory.Exists(template))
                Files.CopyDirectory(template, next);
            // A folder with an open file cannot be renamed, so it goes as a whole or not at all.
            if (Directory.Exists(settings))
                Files.Move(settings, old);
            if (Directory.Exists(next))
                Files.Move(next, settings);
            return backup;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or EslException)
        {
            throw new EslException(ExitCode.RolledBack, $"Die Einstellungen wurden nicht zurückgesetzt, {PutBack()}. Grund: {FileErrors.TextOf(e)}", e);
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
    }

    /// <summary>
    /// Removes a profile with its settings. Both go into a backup folder; its name is returned. The last
    /// profile stays. If it was the active one, another one takes its place. Refused while the program runs,
    /// because its mods may use these settings.
    /// </summary>
    public static string Delete(Installation install, string id, string changedBy = "launcher")
    {
        using Operation operation = Operation.Begin(install);
        ModeSwitch.WriteDown(install, changedBy);
        Profile profile = Require(install, id);
        Profile next = List(install).Where(p => p.Id != id).MaxBy(p => p.EnabledMods.Count)
            ?? throw new EslException(ExitCode.Usage, $"„{profile.Name}“ ist dein einziges Profil und bleibt deshalb.");
        bool isChosen = ModeSwitch.Read(install).Profile == id;
        string backup = Backups.NewName(install);
        if (isChosen)
            ModeSwitch.ChooseProfile(install, next.Id, changedBy);
        try
        {
            PutAway(install, id, backup);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or EslException)
        {
            if (isChosen)
                ModeSwitch.ChooseProfile(install, id, changedBy);
            throw new EslException(ExitCode.RolledBack, $"„{profile.Name}“ wurde nicht gelöscht. Grund: {FileErrors.TextOf(e)}", e);
        }
        return backup;
    }

    private static readonly Dictionary<string, (string Name, string[] Mods)> OldTemplates = new()
    {
        ["vanilla"] = ("Vanilla", Array.Empty<string>()),
        ["nur-minimap"] = ("Nur Minimap", new[] { "minimap_mod" }),
        ["nur-loot"] = ("Nur Loot", new[] { "loot_mod" }),
        ["beide"] = ("Beide", new[] { "minimap_mod", "loot_mod" }),
        ["dedicated-server"] = ("Dedicated Server", new[] { "loot_mod_server" }),
    };

    /// <summary>
    /// Up to version 0.9 every installation got ready-made profiles. This removes those that the user never
    /// changed (into a backup folder) and makes the others his own; the active one stays in any case. It also
    /// switches the mods on if nothing says yet whether they are on. Returns what the user should know, else
    /// an empty text. Cheap if there is nothing to do; while the program runs it waits for the next call.
    /// </summary>
    public static string RemoveTemplates(Installation install, string changedBy = "launcher")
    {
        if (OfTemplates().Count == 0 || Processes.IsRunning(install.ExePath))
            return "";
        using Operation operation = Operation.Begin(install);
        // First of all the choice is written down: without it the names decide which profile is the active one.
        ModeSwitch.EnsureOn(install, changedBy);
        string active = Active(install)?.Id ?? "", backup = Backups.NewName(install);
        if (active.Length > 0 && ModeSwitch.Read(install).Profile != active)
            ModeSwitch.ChooseProfile(install, active, changedBy);
        List<string> told = new(), removed = new();
        // Before the first change: a profile that goes away takes its traces along.
        HashSet<string> known = KnownMods(install);
        foreach ((Profile profile, string template) in OfTemplates())
        {
            try
            {
                TakeOver(profile, template);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or EslException)
            {
                // Somebody has a file open. The next call tries it again.
            }
        }
        if (removed.Count == 1)
            told.Add($"Das mitgelieferte Profil {removed[0]} hast du nie geändert. Es ist entfernt und liegt in der Sicherung {backup}.");
        else if (removed.Count > 1)
            told.Add($"Die mitgelieferten Profile {string.Join(", ", removed)} hast du nie geändert. Sie sind entfernt und liegen in der Sicherung {backup}.");
        return string.Join(" ", told);

        void TakeOver(Profile profile, string template)
        {
            (string oldName, string[] mods) = OldTemplates.GetValueOrDefault(template, ("", Array.Empty<string>()));
            // Another name means that the user made or renamed it: old versions also noted the template in his own profiles.
            bool hasOldName = profile.Name == oldName;
            if (profile.Id != active && hasOldName && profile.EnabledMods.SetEquals(mods) && HasOnlyDefaults(install, profile.Id))
            {
                PutAway(install, profile.Id, backup);
                removed.Add($"„{profile.Name}“");
                return;
            }
            string name = profile.Id == active && hasOldName ? FreeName(install, DefaultName, n => $"{DefaultName} {n}") : profile.Name;
            Change(install, profile.Id, root =>
            {
                root.Remove("template");
                root["name"] = name;
                // The templates named mods that the user perhaps never had.
                foreach (string mod in mods.Except(known))
                    root.Child("mods").Remove(mod);
            });
            if (name != profile.Name)
                told.Add($"Dein Profil „{profile.Name}“ heißt jetzt „{name}“, Mods und Einstellungen sind gleich geblieben.");
        }

        // A file of a newer version is never written, so it is left out.
        List<(Profile Profile, string Template)> OfTemplates() => List(install).Select(p => (Profile: p, File: Documents.Read(PathOf(install, p.Id), SchemaName)))
            .Where(p => p.File.IsValid && p.File.Root!.Text("template").Length > 0).Select(p => (p.Profile, p.File.Root!.Text("template"))).ToList();
    }

    // Installed now or once: a mod that was removed comes back with its switch as it was.
    private static HashSet<string> KnownMods(Installation install) => ModStore.Load(install).Select(m => m.Id)
        .Concat(FoldersIn(install.ConfigDirectory).SelectMany(FoldersIn).Concat(FoldersIn(install.DataDirectory)).Select(f => Path.GetFileName(f)!))
        .Concat(Backups.List(install).Select(b => b.Mod)).ToHashSet();

    private static IEnumerable<string> FoldersIn(string folder) => Directory.Exists(folder) ? Directory.EnumerateDirectories(folder) : Enumerable.Empty<string>();

    // Per mod, because the loader copies the defaults of a mod only when it starts for the first time.
    private static bool HasOnlyDefaults(Installation install, string id)
    {
        string settings = Path.Combine(install.ConfigDirectory, id), defaults = Path.Combine(install.ConfigDirectory, Installation.TemplateFolder);
        // A link is the work of the user and is never followed.
        return !Directory.Exists(settings) || !HasLink(settings) && !Directory.EnumerateFiles(settings).Any()
            && Directory.EnumerateDirectories(settings).All(d => Files.List(d).Count == 0 || IsSame(d, Path.Combine(defaults, Path.GetFileName(d))));

        static bool IsSame(string folder, string other) => Directory.Exists(other) && Files.HashOfTree(folder) == Files.HashOfTree(other);

        static bool HasLink(string folder) => new DirectoryInfo(folder).EnumerateFileSystemInfos("*", SearchOption.AllDirectories).Any(e => (e.Attributes & FileAttributes.ReparsePoint) != 0);
    }

    private static void KeepCopy(Installation install, string id, string backup)
    {
        string kept = Path.Combine(install.BackupDirectory, backup, "profil", id), settings = Path.Combine(install.ConfigDirectory, id);
        Files.Copy(PathOf(install, id), Path.Combine(kept, id + ".json"));
        if (Directory.Exists(settings))
            Files.CopyDirectory(settings, Path.Combine(kept, "config"));
    }

    // The caller holds the operation. A folder with an open file cannot be renamed, so it goes as a whole or not at all.
    private static void PutAway(Installation install, string id, string backup)
    {
        KeepCopy(install, id, backup);
        string settings = Path.Combine(install.ConfigDirectory, id), old = Path.Combine(install.StagingDirectory, "profil", id);
        bool hasSettings = Directory.Exists(settings);
        if (hasSettings)
            Files.Move(settings, old);
        try
        {
            using (FileLock.ForFile(PathOf(install, id)))
                File.Delete(PathOf(install, id));
        }
        catch
        {
            if (hasSettings)
                Files.Move(old, settings);
            throw;
        }
        Journal.TryDelete(install.StagingDirectory);
    }

    /// <summary>Switches exactly these mods on and all others off.</summary>
    public static void SetMods(Installation install, string id, IReadOnlyCollection<string> mods)
    {
        IReadOnlySet<string> before = Require(install, id).EnabledMods;
        RefuseWhatCannotStart(install, mods.ToHashSet(), mods.Except(before), "Nicht gespeichert: ");
        Change(install, id, root =>
        {
            JsonObject switches = root.Child("mods");
            foreach (string mod in switches.Select(m => m.Key).Union(mods).ToList())
                switches.Child(mod)["enabled"] = mods.Contains(mod);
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
            RefuseWhatCannotStart(install, profile.EnabledMods.Append(mod).ToHashSet(), new[] { mod }, "");
        Change(install, profileId, root => root.Child("mods").Child(mod)["enabled"] = enabled);
    }

    private static void RefuseWhatCannotStart(Installation install, IReadOnlySet<string> enabled, IEnumerable<string> added, string prefix)
    {
        List<(string Id, string Name)> mods = added.Select(m => (m, ModStore.Require(install, m).Name)).ToList();
        if (mods.Count == 0)
            return;
        Resolution preview = Preview(install, enabled);
        foreach ((string id, string name) in mods)
        {
            ModDecision decision = preview.Decisions[id];
            if (decision.State is ModState.Conflict or ModState.MissingDep or ModState.Cycle or ModState.WrongSide or ModState.DuplicateId)
                throw new EslException(ExitCode.DependencyOrConflict, $"{prefix}„{name}“ wurde nicht eingeschaltet. {decision.Reason}");
        }
        // A conflict may stand only in the manifest of the other mod. Then that one would silently stop starting.
        Resolution before = Preview(install, enabled.Except(mods.Select(m => m.Id)).ToHashSet());
        if (before.Order.Select(m => preview.Decisions[m]).FirstOrDefault(d => d.State == ModState.Conflict) is ModDecision lost)
            throw new EslException(ExitCode.DependencyOrConflict, $"{prefix}{string.Join(", ", mods.Select(m => $"„{m.Name}“"))} {(mods.Count == 1 ? "wurde" : "wurden")} nicht eingeschaltet, weil „{ModStore.Require(install, lost.Folder).Name}“ dann nicht mehr startet. {lost.Reason}");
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
        if (id == DefaultId && ModeSwitch.IsWithoutFiles(install))
            return ModsOfThisSide(install).ToHashSet();
        JsonObject? root = Documents.Read(PathOf(install, id), null, Documents.MaxSharedBytes).Root;
        return root?.Number("schema") == 1 && root.Text("id") == id && root.Text("side") == install.Side.Id() && root.Object("mods") is JsonObject mods
            ? mods.Where(m => (m.Value as JsonObject)?.Flag("enabled") == true).Select(m => m.Key).ToHashSet()
            : new HashSet<string>();
    }

    private static Profile? TryRead(Installation install, string id)
    {
        if (id == DefaultId && ModeSwitch.IsWithoutFiles(install))
        {
            string name = Documents.Read(PathOf(install, id), SchemaName).Root?.Text("name") ?? DefaultName;
            return new Profile(id, name, install.Side, ModsOfThisSide(install).ToDictionary(m => m, _ => true));
        }
        Document document = Documents.Read(PathOf(install, id), SchemaName);
        if (document.Root is not JsonObject root || !SafeNames.IsId(id) || root.Text("id") != id || root.Text("side") != install.Side.Id())
            return null;
        Dictionary<string, bool> mods = root.Object("mods")!.ToDictionary(m => m.Key, m => (m.Value as JsonObject)?.Flag("enabled") ?? false);
        return new Profile(id, root.Text("name"), install.Side, mods);
    }

    private static void Save(Installation install, Profile profile)
    {
        JsonObject root = ToJson(profile);
        Documents.Change(PathOf(install, profile.Id), SchemaName, _ => root);
    }

    private static JsonObject ToJson(Profile profile)
    {
        JsonObject mods = new();
        foreach ((string mod, bool enabled) in profile.Mods)
            mods[mod] = new JsonObject { ["enabled"] = enabled };
        return new JsonObject
        {
            ["schema"] = 1, ["id"] = profile.Id, ["name"] = profile.Name, ["side"] = profile.Side.Id(), ["mods"] = mods,
        };
    }

    private static void Change(Installation install, string id, Action<JsonObject> change)
    {
        ModeSwitch.WriteDown(install);
        Require(install, id);
        Documents.Change(PathOf(install, id), SchemaName, root =>
        {
            string before = root!.ToJsonString();
            change(root);
            return root.ToJsonString() == before ? null : root;
        });
    }

    private static string CheckName(string name)
    {
        string trimmed = name.Trim();
        return trimmed.Length is > 0 and <= 60 ? trimmed
            : throw new EslException(ExitCode.Usage, "Ein Profilname hat 1 bis 60 Zeichen.");
    }

    // Two profiles with one name could not be told apart in the list.
    private static string FreeName(Installation install, string first, Func<int, string> numbered)
    {
        HashSet<string> taken = List(install).Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string name = first;
        for (int n = 2; taken.Contains(name); ++n)
            name = numbered(n);
        return name;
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

    // Per mod: the settings of the source profile, else those after the installation.
    private static void CopySettings(Installation install, string? source, string target)
    {
        foreach (string from in new[] { source, Installation.TemplateFolder }.OfType<string>())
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
