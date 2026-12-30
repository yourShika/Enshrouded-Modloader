using System.Globalization;
using System.Text.Json.Nodes;

namespace Esl.Core;

/// <summary>
/// What the server collects for one player, or with the key ServerPermissions.Everyone for all who have nothing of
/// their own. The key of a player can be traced back to a Steam account: personal data. It is in small letters here,
/// however the file has it. IsListedTwice: the file has him more than once, spelled differently.
/// </summary>
public sealed record PlayerPermission(string Key, string Label, bool Enabled, bool Confirmed, IReadOnlyList<string> Categories,
    IReadOnlyDictionary<string, double> Radii, IReadOnlyList<string> Exclude, bool IsListedTwice = false)
{
    /// <summary>True only if the mod may really act for this player. Of two entries it takes none.</summary>
    public bool IsActive => Enabled && Confirmed && !IsListedTwice;

    /// <summary>At least one of his categories is allowed and has an effect.</summary>
    public bool HasChoice(ServerLimits limits) => Categories.Any(c => c != ServerPermissions.WithoutEffect && limits.Categories.Contains(c));
}

public sealed record SeenPlayer(string Key, int Slot, int Rights, string First, string Last, bool Online)
{
    /// <summary>The game rights that corpses, chests and plants need (contracts 11 rule 9).</summary>
    public bool MayOpenInventories => (Rights & 0x0E) == 0x0E;
}

public sealed record ServerLimits(bool Enabled, bool ObserveOnly, IReadOnlyList<string> Categories, double MaxRadius);

/// <summary>
/// loot_server_settings.json: for whom the server collects. "everyone" counts for all players without an entry of
/// their own; an entry wins completely. Before 2.1.0 the mod knows only the entries, and each one needs a
/// consent. Invalid content is never saved.
/// </summary>
public sealed class ServerPermissions
{
    public const string ModId = "loot_mod_server";
    public const string OnlyHere = "Verwaltung nur auf dem Server möglich.";

    /// <summary>When a change counts. True for a running server, a stopped one, one with another profile and one without the mod.</summary>
    public const string AppliesWhen = "Läuft der Server mit diesem Profil und dieser Mod, gilt das innerhalb von 2 Sekunden, sonst ab dem nächsten Start mit dem Profil.";

    /// <summary>Stands for all players without an entry of their own, wherever a key is expected.</summary>
    public const string Everyone = "everyone";

    /// <summary>What a damaged file means and the way out.</summary>
    public const string DamagedHelp = "Ein laufender Server nimmt so lange die letzten gültigen Einstellungen, nach einem Neustart sammelt er für niemanden. Berichtige die Datei oder lösche sie: Dann legt der Server sie neu an und sammelt wieder für alle Spieler.";

    /// <summary>The same for a mod that does not know "everyone".</summary>
    public const string DamagedHelpBeforeEveryone = "Ein laufender Server sammelt so lange für die Spieler, die zuletzt eingeschaltet waren. Berichtige die Datei oder lösche sie: Dann ist niemand mehr eingeschaltet.";

    /// <summary>The same if only entries are wrong: the server leaves out just them (contracts 11 rule 2).</summary>
    public const string EntryHelp = "Der Server lässt nur die genannten Einträge aus, alles andere in der Datei gilt. Bitte berichtige die Datei.";

    /// <summary>Why a player with more than one entry is off. In front of it: who.</summary>
    public const string TwiceReason = "steht mehrfach in der Datei, nur verschieden geschrieben. Deshalb sammelt der Server nichts für ihn.";

    /// <summary>May be stored, but the server part of this version does not collect it (contracts 11 rule 7).</summary>
    public const string WithoutEffect = "mined_drops";

    private const string ObserveOnlyName = "Nur prüfen, nichts einsammeln";

    internal const string FileName = "loot_server_settings.json";

    /// <summary>Names of players without an entry. The mod does not look at it; an entry would end "everyone" for the player.</summary>
    private const string NamesKey = "names";
    private static readonly string[] AllCategories = { "ground_pickables", "mined_drops", "enemy_corpses", "world_chests" };
    /// <summary>Without chests: there is one of each for all players.</summary>
    private static readonly string[] FirstCategories = { "ground_pickables", "enemy_corpses" };
    private static readonly ModVersion FirstWithEveryone = ModVersion.Parse("2.1.0");

    private readonly Installation install;
    private readonly string profile;

    public ServerPermissions(Installation install, string profile)
    {
        if (install.Side != Side.Server)
            throw new EslException(ExitCode.Usage, OnlyHere);
        this.install = install;
        this.profile = Profiles.Require(install, profile).Id;
        KnowsEveryone = HasEveryone(install);
    }

    /// <summary>False for a mod before 2.1.0: it collects only for players with an entry.</summary>
    public bool KnowsEveryone { get; }

    /// <summary>Also for a mod before 2.1.0: an entry without a consent, which a newer one wrote, is only off there.</summary>
    private const string SchemaName = "loot_server_settings_2";

    /// <summary>True also if the mod is not there: the next one will be a new one.</summary>
    public static bool HasEveryone(Installation install) => !ModVersion.TryParse(VersionOf(install), out ModVersion version) || version.CompareTo(FirstWithEveryone) >= 0;

    // Only this one text: a look at all mods would read every DLL.
    private static string VersionOf(Installation install) =>
        Documents.Read(Path.Combine(install.ModsDirectory, ModId, Manifest.FileName), null).Root?.Text("version") ?? "";

    private string FilePath => Path.Combine(install.ConfigOf(profile, ModId), FileName);

    /// <summary>Problems in German; empty if the file is valid or does not exist (then the defaults count).</summary>
    public List<string> Validate()
    {
        List<string> problems = Examine().Problems;
        return problems.Count > 0 ? problems
            : Players().Where(p => p.IsListedTwice).Select(p => $"Der Spieler „{p.Key}“ {TwiceReason} „esl players reset {p.Key}“ entfernt alle seine Einträge.").ToList();
    }

    /// <summary>The problems and what the server does meanwhile. Help is empty for a newer file: the server uses it.</summary>
    public (List<string> Problems, string Help) Examine() => Examine(ReadFile());

    public ServerLimits Limits()
    {
        JsonObject root = ReadOrDefault();
        JsonObject limits = root.Object("limits")!;
        return new ServerLimits(root.Flag("enabled"), root.Flag("observe_only"), limits.Texts("categories"), limits["max_radius_m"]!.GetValue<double>());
    }

    /// <summary>The players with an entry of their own.</summary>
    public List<PlayerPermission> Players()
    {
        JsonObject root = ReadOrDefault();
        return root.Object("players")!.GroupBy(p => p.Key.ToLowerInvariant()).Select(g => ToPlayer(g.Key, (JsonObject)g.First().Value!, root) with { IsListedTwice = g.Count() > 1 }).ToList();
    }

    /// <summary>What counts for all others.</summary>
    public PlayerPermission ForEveryone()
    {
        JsonObject root = ReadOrDefault();
        return ToPlayer(Everyone, (KnowsEveryone ? root.Object(Everyone) : null) ?? new JsonObject(), root);
    }

    /// <summary>The name that the administrator gave a player, also one without an entry.</summary>
    public IReadOnlyDictionary<string, string> Names()
    {
        Dictionary<string, string> names = NamesIn(ReadOrDefault()).ToDictionary(n => n.Key, n => n.Value);
        foreach (PlayerPermission player in Players())
            names[player.Key] = player.Label;
        return names;
    }

    /// <summary>Names in the file, whoever wrote it.</summary>
    internal static IEnumerable<KeyValuePair<string, string>> NamesIn(JsonObject root) =>
        root.Object(NamesKey)?.Select(n => KeyValuePair.Create(n.Key, root.Object(NamesKey)!.Text(n.Key))) ?? Enumerable.Empty<KeyValuePair<string, string>>();

    /// <summary>False if nothing at all is collected with these settings, whatever the reason.</summary>
    public bool CollectsForSomebody()
    {
        ServerLimits limits = Limits();
        return limits is { Enabled: true, ObserveOnly: false } && Players().Append(ForEveryone()).Any(p => p.IsActive && p.HasChoice(limits));
    }

    /// <summary>Players that the server has seen, written by the server part of the mod.</summary>
    public List<SeenPlayer> Seen() =>
        (Documents.Read(Path.Combine(install.DataOf(ModId), "seen_players.json"), "seen_players").Root?.Objects("players") ?? Enumerable.Empty<JsonObject>())
        .Select(p => new SeenPlayer(p.Text("key"), (int)p.Number("slot"), (int)p.Number("rights"), p.Text("first"), p.Text("last"), p.Flag("online"))).ToList();

    /// <summary>
    /// Switches a player or Everyone on. Without categories a new player gets what counts for everyone. Before
    /// 2.1.0 he gets what the server allows, and the consent that the mod needs.
    /// </summary>
    public void Enable(string key, IReadOnlyList<string>? categories = null)
    {
        RequireEntry(key);
        Change(root =>
        {
            // The first one is meant to work; later the main switch is left alone. An entry with only a name was none.
            if (!root.Child("players").Select(p => p.Value as JsonObject).Append(root.Object(Everyone)).Any(e => e?["categories"] != null))
                root["enabled"] = true;
            JsonObject entry = EntryOf(root, key) ?? NewEntry(root, key);
            entry["enabled"] = true;
            entry.Remove("consent");
            if (!KnowsEveryone)
                entry["consent"] = new JsonObject { ["confirmed_by_player"] = true, ["at"] = Documents.Now() };
            if (categories != null || entry.Texts("categories").Count == 0)
                entry["categories"] = JsonAccess.ToArray(categories != null ? CheckCategories(categories) : KnowsEveryone ? FirstCategories : root.Object("limits")!.Texts("categories"));
        });
    }

    /// <summary>Why the server collects for nobody although a player is released; empty if it does. target: as in ObserveOnlyNote.</summary>
    public string WhyNothingIsCollected(string target) => Limits() switch
    {
        { Enabled: false } => "Gesammelt wird noch nicht: Der Server-Teil ist aus.",
        { ObserveOnly: true } => $"Gesammelt wird noch nicht: {ObserveOnlyNote(target)}",
        _ => "",
    };

    /// <summary>
    /// For the command line: that the check-only switch is on, and the command that switches it off. target: the
    /// options that lead to this server, else the command could change another one.
    /// </summary>
    public string ObserveOnlyNote(string target) =>
        $"„{ObserveOnlyName}“ ist an. „esl players limits --observe-only off {target}{(Profiles.Active(install)?.Id == profile ? "" : $" --profile {profile}")}“ schaltet es aus.";

    /// <summary>
    /// These two belong to the page "Für wen?" of the window, and older packages explain them with the names of
    /// its old pages.
    /// </summary>
    internal static SettingField InPlainWords(SettingField field) => field.Key switch
    {
        "enabled" => field with { Label = "Auf diesem Server sammeln", Help = "Aus heißt: Der Server sammelt für niemanden, egal was unter „Für wen?“ eingeschaltet ist." },
        "observe_only" => field with { Label = ObserveOnlyName, Help = "Zum Testen nach einem Update des Servers. Im Protokoll steht dann, ob die Mod noch passt.", Advanced = true },
        _ => field,
    };

    /// <summary>For a player without an entry this makes one, so that Everyone no longer counts for him.</summary>
    public void Disable(string key) => ChangeEntry(key, entry => entry["enabled"] = false);

    /// <summary>Removes all entries of a player: from then on Everyone counts for him, too. His name stays.</summary>
    public void Remove(string key) => Change(root =>
    {
        List<string> spellings = SpellingsOf(root, RequireKey(key));
        if (spellings.Count == 0)
            throw new EslException(ExitCode.Usage, "Dieser Spieler hat keine eigenen Einstellungen.");
        JsonObject players = root.Object("players")!;
        if (spellings.Select(s => players.Object(s)?.Text("label")).FirstOrDefault(l => l?.Length > 0) is string label)
            root.Child(NamesKey)[RequireKey(key)] = label;
        spellings.ForEach(s => players.Remove(s));
    });

    /// <summary>Changes only what is given. A radius of null removes the personal value.</summary>
    public void Set(string key, IReadOnlyList<string>? categories, IReadOnlyDictionary<string, double?> radii, string? label)
    {
        if (label != null)
            SetLabel(key, label);
        if (categories != null || radii.Count > 0)
            ChangeEntry(key, entry => Apply(entry, categories, radii));
    }

    private static void Apply(JsonObject player, IReadOnlyList<string>? categories, IReadOnlyDictionary<string, double?> radii)
    {
        if (categories != null)
            player["categories"] = JsonAccess.ToArray(CheckCategories(categories));
        foreach ((string category, double? radius) in radii)
        {
            CheckCategories(new[] { category });
            if (radius == null)
                player.Child("radius_m").Remove(category);
            else
                player.Child("radius_m")[category] = radius;
        }
    }

    /// <summary>A name for telling players apart. It changes nothing about what is collected.</summary>
    public void SetLabel(string key, string label) => Change(root =>
    {
        if (EntryOf(root, RequireKey(key)) is JsonObject player)
            player["label"] = label;
        else
            root.Child(NamesKey)[RequireKey(key)] = label;
    });

    /// <summary>Switches one category of a player and leaves the others as the file has them now.</summary>
    public void SetCategory(string key, string category, bool on) => ChangeEntry(key, player => Switch(player, category, on));

    /// <summary>Switches one category of the whole server and leaves the others as the file has them now.</summary>
    public void SetLimitCategory(string category, bool on) => Change(root => Switch(root.Child("limits"), category, on));

    public void Exclude(string key, string itemId, bool add) => ChangeEntry(key, player =>
    {
        string id = ItemCatalog.RequireId(itemId);
        List<string> items = player.Texts("exclude").Where(i => i != id).ToList();
        if (add)
            items.Add(id);
        player["exclude"] = JsonAccess.ToArray(items);
    });

    public void SetLimits(bool? enabled, bool? observeOnly, IReadOnlyList<string>? categories, double? maxRadius) => Change(root =>
    {
        if (enabled != null)
            root["enabled"] = enabled;
        if (observeOnly != null)
            root["observe_only"] = observeOnly;
        if (categories != null)
            root.Child("limits")["categories"] = JsonAccess.ToArray(CheckCategories(categories));
        if (maxRadius != null)
            root.Child("limits")["max_radius_m"] = maxRadius;
    });

    /// <summary>One value of the settings page. A missing file is created whole, with the defaults.</summary>
    internal void SetValue(string key, JsonNode value) => Change(root => root[key] = value);

    /// <summary>The key in small letters.</summary>
    public static string RequireKey(string key) => key.Length == 18 && key.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
        && ulong.TryParse(key.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ulong number) && number != 0
        ? key.ToLowerInvariant()
        : throw new EslException(ExitCode.Usage, "Der Schlüssel eines Spielers hat die Form 0x und 16 Zeichen, zum Beispiel 0x0123456789abcdef.");

    /// <summary>What counts without a file. The mod writes the same at its first start; before 2.1.0 everybody is off.</summary>
    internal static JsonObject Defaults(Installation install)
    {
        bool isForEveryone = HasEveryone(install);
        JsonObject root = new()
        {
            ["schema"] = 1,
            ["revision"] = 0,
            ["enabled"] = isForEveryone,
            ["observe_only"] = false,
            ["limits"] = new JsonObject
            {
                ["categories"] = JsonAccess.ToArray(new[] { "ground_pickables", "enemy_corpses", "world_chests" }),
                ["max_radius_m"] = 8.0,
                ["events_per_player_pass"] = 2,
                ["events_per_tick"] = 4,
            },
        };
        if (isForEveryone)
            root[Everyone] = new JsonObject { ["enabled"] = true, ["categories"] = JsonAccess.ToArray(FirstCategories) };
        root["players"] = new JsonObject();
        return root;
    }

    private JsonObject ReadOrDefault()
    {
        Document document = ReadFile();
        if (document.State == DocumentState.Missing)
            return Defaults(install);
        (List<string> problems, string help) = Examine(document);
        return problems.Count == 0 || IsNewer(document.Root) ? document.Root!
            : throw new EslException(ExitCode.InternalError, $"„{FileName}“ ist ungültig. {string.Join(" ", problems)} {help}");
    }

    // Only the JSON form is checked here.
    private Document ReadFile() => Documents.Read(FilePath, null, Documents.MaxSharedBytes);

    private static bool IsNewer(JsonObject? root) => root?.Number("schema") > 1;

    private string HelpForDamage => KnowsEveryone ? DamagedHelp : DamagedHelpBeforeEveryone;

    private (List<string> Problems, string Help) Examine(Document document)
    {
        if (document.State == DocumentState.Missing)
            return (new List<string>(), "");
        if (document.Root is not JsonObject root)
            return (new List<string> { document.Problem }, HelpForDamage);
        if (IsNewer(root))
            return (new List<string> { "Die Datei stammt von einer neueren Version." }, "");
        List<string> problems = Check(root);
        return (problems, problems.Count == 0 ? "" : IsValidWithoutEntries(root) ? EntryHelp : HelpForDamage);
    }

    // The schema takes a key in any spelling, like the mod. Before 2.1.0 the mod only reads small letters.
    private List<string> Check(JsonObject root) => Schemas.Validate(SchemaName, root)
        .Concat((KnowsEveryone ? null : root.Object("players"))?.Where(p => p.Key != p.Key.ToLowerInvariant()).Select(p => $"„players“: Der Eintrag „{p.Key}“ hat keinen zulässigen Namen.") ?? Enumerable.Empty<string>())
        .Distinct().ToList();

    private bool IsValidWithoutEntries(JsonObject root)
    {
        if (root.Object("players") == null)
            return false;
        JsonObject others = (JsonObject)root.DeepClone();
        others["players"] = new JsonObject();
        others.Remove(Everyone);
        return Schemas.Validate(SchemaName, others).Count == 0;
    }

    private PlayerPermission ToPlayer(string key, JsonObject player, JsonObject root) => new(key,
        player["label"] != null ? player.Text("label") : root.Object(NamesKey)?.Text(key) ?? "", player.Flag("enabled"),
        player.Object("consent")?.Flag("confirmed_by_player") ?? KnowsEveryone, player.Texts("categories"),
        player.Object("radius_m")?.ToDictionary(r => r.Key, r => r.Value!.GetValue<double>()) ?? new Dictionary<string, double>(), player.Texts("exclude"));

    private static IReadOnlyList<string> CheckCategories(IReadOnlyList<string> categories) =>
        categories.FirstOrDefault(c => !AllCategories.Contains(c)) is string unknown
            ? throw new EslException(ExitCode.Usage, $"„{unknown}“ gibt es hier nicht. Möglich sind: {string.Join(", ", AllCategories)}.")
            : categories.Distinct().ToList();

    private static void Switch(JsonObject owner, string category, bool on)
    {
        CheckCategories(new[] { category });
        List<string> present = owner.Texts("categories");
        owner["categories"] = JsonAccess.ToArray(AllCategories.Where(c => c == category ? on : present.Contains(c)));
    }

    // A player for whom Everyone counts gets an entry of his own with the same content.
    private void ChangeEntry(string key, Action<JsonObject> change)
    {
        RequireEntry(key);
        Change(root => change(EntryOf(root, key) ?? (key == Everyone || root.Object(Everyone)?.Flag("enabled") == true && KnowsEveryone ? NewEntry(root, key)
            : throw new EslException(ExitCode.Usage, "Dieser Spieler ist noch nicht eingeschaltet."))));
    }

    private void RequireEntry(string key)
    {
        if (key != Everyone)
            RequireKey(key);
        else if (!KnowsEveryone)
            throw new EslException(ExitCode.Usage, $"Für alle Spieler auf einmal sammelt erst Loot Magnet Server {FirstWithEveryone}. Hier ist {VersionOf(install)} installiert.");
    }

    private JsonObject? EntryOf(JsonObject root, string key)
    {
        if (key == Everyone)
            return root.Object(Everyone);
        List<string> spellings = SpellingsOf(root, RequireKey(key));
        return spellings.Count > 1 ? throw new EslException(ExitCode.Usage, $"Dieser Spieler {TwiceReason} Setze ihn zuerst zurück: im Fenster mit „Wieder einstellen wie alle“, sonst mit „esl players reset“.")
            : spellings.Count == 0 ? null : root.Object("players")!.Object(spellings[0]);
    }

    // The names of his entries as the file has them.
    private List<string> SpellingsOf(JsonObject root, string key) => root.Object("players")?.Select(p => p.Key)
        .Where(k => k.Equals(key, KnowsEveryone ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)).ToList() ?? new List<string>();

    private JsonObject NewEntry(JsonObject root, string key)
    {
        JsonObject entry = key != Everyone && KnowsEveryone && root.Object(Everyone) is JsonObject all ? (JsonObject)all.DeepClone() : new JsonObject { ["enabled"] = false };
        // An entry that is no object at all is replaced.
        (key == Everyone ? root : root.Child("players"))[key == Everyone ? key : SpellingsOf(root, RequireKey(key)).FirstOrDefault(RequireKey(key))] = entry;
        return entry;
    }

    // A file that is wrong only inside one player may be repaired, so the check comes after the change.
    private void Change(Action<JsonObject> change)
    {
        Profiles.EnsureSettings(install, profile, ModId);
        using FileLock fileLock = FileLock.ForFile(FilePath);
        Document current = ReadFile();
        if (current.State == DocumentState.Damaged)
        {
            Documents.KeepDamaged(FilePath);
            throw new EslException(ExitCode.InternalError, $"„{FileName}“ ist beschädigt und wird nicht geändert. {current.Problem} {HelpForDamage}");
        }
        JsonObject root = current.Root ?? Defaults(install);
        if (IsNewer(root))
            throw new EslException(ExitCode.InternalError, $"„{FileName}“ stammt von einer neueren Version und wird nicht geändert.");
        change(root);
        Documents.RequireNone(Check(root));
        Documents.WriteRevision(FilePath, SchemaName, root);
    }
}
