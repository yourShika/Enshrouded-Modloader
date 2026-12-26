using System.Globalization;
using System.Text.Json.Nodes;

namespace Esl.Core;

/// <summary>A player of the server part. The key can be traced back to a Steam account: personal data.</summary>
public sealed record PlayerPermission(string Key, string Label, bool Enabled, bool Confirmed, IReadOnlyList<string> Categories,
    IReadOnlyDictionary<string, double> Radii, IReadOnlyList<string> Exclude)
{
    /// <summary>True only if the mod may really act for this player.</summary>
    public bool IsActive => Enabled && Confirmed;
}

public sealed record SeenPlayer(string Key, int Slot, int Rights, string First, string Last, bool Online)
{
    /// <summary>The game rights that corpses, chests and plants need (contracts 11 rule 9).</summary>
    public bool MayOpenInventories => (Rights & 0x0E) == 0x0E;
}

public sealed record ServerLimits(bool Enabled, bool ObserveOnly, IReadOnlyList<string> Categories, double MaxRadius);

/// <summary>
/// loot_server_settings.json: for whom the server collects. A player is off until the administrator
/// confirms that the player asked for it. Invalid content is never saved.
/// </summary>
public sealed class ServerPermissions
{
    public const string ModId = "loot_mod_server";
    public const string OnlyHere = "Verwaltung nur auf dem Server möglich.";

    /// <summary>When a change counts. True for a running server, a stopped one, one with another profile and one without the mod.</summary>
    public const string AppliesWhen = "Läuft der Server mit diesem Profil und dieser Mod, gilt das innerhalb von 2 Sekunden, sonst ab dem nächsten Start mit dem Profil.";

    /// <summary>What a damaged file means and the way out.</summary>
    public const string DamagedHelp = "Ein laufender Server sammelt so lange für die Spieler, die zuletzt eingeschaltet waren. Berichtige die Datei oder lösche sie: Dann ist niemand mehr eingeschaltet.";

    /// <summary>The same if only entries of players are wrong: the server leaves out just them (contracts 11 rule 2).</summary>
    public const string PlayerHelp = "Der Server lässt nur die genannten Spieler aus, alles andere in der Datei gilt. Bitte berichtige die Datei.";

    /// <summary>May be stored, but the server part of this version does not collect it (contracts 11 rule 7).</summary>
    public const string WithoutEffect = "mined_drops";

    private const string ObserveOnlyName = "Nur prüfen, nichts einsammeln";

    internal const string FileName = SchemaName + ".json";

    private const string SchemaName = "loot_server_settings";
    private static readonly string[] AllCategories = { "ground_pickables", "mined_drops", "enemy_corpses", "world_chests" };

    private readonly Installation install;
    private readonly string profile;

    public ServerPermissions(Installation install, string profile)
    {
        if (install.Side != Side.Server)
            throw new EslException(ExitCode.Usage, OnlyHere);
        this.install = install;
        this.profile = Profiles.Require(install, profile).Id;
    }

    private string FilePath => Path.Combine(install.ConfigOf(profile, ModId), FileName);

    /// <summary>Problems in German; empty if the file is valid or does not exist (then everybody is off).</summary>
    public List<string> Validate() => Examine().Problems;

    /// <summary>The problems and what the server does meanwhile. Help is empty for a newer file: the server uses it.</summary>
    public (List<string> Problems, string Help) Examine() => Examine(ReadFile());

    public ServerLimits Limits()
    {
        JsonObject root = ReadOrDefault();
        JsonObject limits = root.Object("limits")!;
        return new ServerLimits(root.Flag("enabled"), root.Flag("observe_only"), limits.Texts("categories"), limits["max_radius_m"]!.GetValue<double>());
    }

    public List<PlayerPermission> Players() => ReadOrDefault().Object("players")!.Select(p => ToPlayer(p.Key, (JsonObject)p.Value!)).ToList();

    /// <summary>Players that the server has seen, written by the server part of the mod.</summary>
    public List<SeenPlayer> Seen() =>
        (Documents.Read(Path.Combine(install.DataOf(ModId), "seen_players.json"), "seen_players").Root?.Objects("players") ?? Enumerable.Empty<JsonObject>())
        .Select(p => new SeenPlayer(p.Text("key"), (int)p.Number("slot"), (int)p.Number("rights"), p.Text("first"), p.Text("last"), p.Flag("online"))).ToList();

    /// <summary>
    /// Switches a player on. confirmed: the administrator says that the player asked for it. Without
    /// categories a new player gets those that the server allows.
    /// </summary>
    public void Enable(string key, bool confirmed, IReadOnlyList<string>? categories)
    {
        if (!confirmed)
            throw new EslException(ExitCode.Usage, "Ein Spieler wird nur eingeschaltet, wenn er zugestimmt hat. Bitte das bestätigen.");
        Change(root =>
        {
            JsonObject players = root.Child("players");
            // The first release is meant to work; later the main switch is left alone. A player who only got a name was no release.
            if (!players.Any(p => (p.Value as JsonObject)?.Object("consent")?.Flag("confirmed_by_player") == true))
                root["enabled"] = true;
            JsonObject player = players.Child(RequireKey(key));
            player["enabled"] = true;
            player["consent"] = new JsonObject { ["confirmed_by_player"] = true, ["at"] = Documents.Now() };
            if (categories != null || player["categories"] == null)
                player["categories"] = JsonAccess.ToArray(categories != null ? CheckCategories(categories) : root.Object("limits")!.Texts("categories"));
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
        "enabled" => field with { Label = "Für eingeschaltete Spieler sammeln", Help = "Aus heißt: Der Server sammelt für niemanden, auch nicht für Spieler, die du unter „Für wen?“ eingeschaltet hast." },
        "observe_only" => field with { Label = ObserveOnlyName, Help = "Zum Testen nach einem Update des Servers. Im Protokoll steht dann, ob die Mod noch passt.", Advanced = true },
        _ => field,
    };

    public void Disable(string key) => ChangePlayer(key, player => player["enabled"] = false);

    /// <summary>Changes only what is given. A radius of null removes the personal value.</summary>
    public void Set(string key, IReadOnlyList<string>? categories, IReadOnlyDictionary<string, double?> radii, string? label) => ChangePlayer(key, player =>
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
        if (label != null)
            player["label"] = label;
    });

    /// <summary>A name for telling players apart. One that is not in the file yet comes into it switched off and without consent.</summary>
    public void SetLabel(string key, string label) => Change(root =>
    {
        JsonObject players = root.Child("players");
        if (players[RequireKey(key)] is not JsonObject player)
            players[RequireKey(key)] = player = new JsonObject { ["enabled"] = false, ["consent"] = new JsonObject { ["confirmed_by_player"] = false, ["at"] = Documents.Now() } };
        player["label"] = label;
    });

    /// <summary>Switches one category of a player and leaves the others as the file has them now.</summary>
    public void SetCategory(string key, string category, bool on) => ChangePlayer(key, player => Switch(player, category, on));

    /// <summary>Switches one category of the whole server and leaves the others as the file has them now.</summary>
    public void SetLimitCategory(string category, bool on) => Change(root => Switch(root.Child("limits"), category, on));

    public void Exclude(string key, string itemId, bool add) => ChangePlayer(key, player =>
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

    /// <summary>One value of the settings page. A missing file is created whole, with everybody off.</summary>
    internal void SetValue(string key, JsonNode value) => Change(root => root[key] = value);

    public static string RequireKey(string key) => key.Length == 18 && key.StartsWith("0x", StringComparison.Ordinal)
        && ulong.TryParse(key.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ulong number) && number != 0
        ? key.ToLowerInvariant()
        : throw new EslException(ExitCode.Usage, "Der Schlüssel eines Spielers hat die Form 0x und 16 Zeichen, zum Beispiel 0x0123456789abcdef.");

    private static JsonObject NewFile() => new()
    {
        ["schema"] = 1,
        ["revision"] = 0,
        ["enabled"] = false,
        ["observe_only"] = false,
        ["limits"] = new JsonObject
        {
            ["categories"] = JsonAccess.ToArray(new[] { "ground_pickables", "enemy_corpses", "world_chests" }),
            ["max_radius_m"] = 8.0,
            ["events_per_player_pass"] = 2,
            ["events_per_tick"] = 4,
        },
        ["players"] = new JsonObject(),
    };

    private JsonObject ReadOrDefault()
    {
        Document document = ReadFile();
        if (document.State == DocumentState.Missing)
            return NewFile();
        (List<string> problems, string help) = Examine(document);
        return problems.Count == 0 || IsNewer(document.Root) ? document.Root!
            : throw new EslException(ExitCode.InternalError, $"„{FileName}“ ist ungültig. {string.Join(" ", problems)} {help}");
    }

    // Only the JSON form is checked here.
    private Document ReadFile() => Documents.Read(FilePath, null, Documents.MaxSharedBytes);

    private static bool IsNewer(JsonObject? root) => root?.Number("schema") > 1;

    private static (List<string> Problems, string Help) Examine(Document document)
    {
        if (document.State == DocumentState.Missing)
            return (new List<string>(), "");
        if (document.Root is not JsonObject root)
            return (new List<string> { document.Problem }, DamagedHelp);
        if (IsNewer(root))
            return (new List<string> { "Die Datei stammt von einer neueren Version." }, "");
        List<string> problems = Schemas.Validate(SchemaName, root);
        return (problems, problems.Count == 0 ? "" : IsValidWithoutPlayers(root) ? PlayerHelp : DamagedHelp);
    }

    private static bool IsValidWithoutPlayers(JsonObject root)
    {
        if (root.Object("players") == null)
            return false;
        JsonObject others = (JsonObject)root.DeepClone();
        others["players"] = new JsonObject();
        return Schemas.Validate(SchemaName, others).Count == 0;
    }

    private static PlayerPermission ToPlayer(string key, JsonObject player) => new(key, player.Text("label"), player.Flag("enabled"),
        player.Object("consent")?.Flag("confirmed_by_player") ?? false, player.Texts("categories"),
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

    private void ChangePlayer(string key, Action<JsonObject> change) => Change(root =>
    {
        if (root.Object("players")?[RequireKey(key)] is not JsonObject player)
            throw new EslException(ExitCode.Usage, "Dieser Spieler ist noch nicht eingeschaltet.");
        change(player);
    });

    // A file that is wrong only inside one player may be repaired, so the check comes after the change.
    private void Change(Action<JsonObject> change)
    {
        Profiles.EnsureSettings(install, profile, ModId);
        using FileLock fileLock = FileLock.ForFile(FilePath);
        Document current = ReadFile();
        if (current.State == DocumentState.Damaged)
        {
            Documents.KeepDamaged(FilePath);
            throw new EslException(ExitCode.InternalError, $"„{FileName}“ ist beschädigt und wird nicht geändert. {current.Problem} {DamagedHelp}");
        }
        JsonObject root = current.Root ?? NewFile();
        if (IsNewer(root))
            throw new EslException(ExitCode.InternalError, $"„{FileName}“ stammt von einer neueren Version und wird nicht geändert.");
        change(root);
        Documents.WriteRevision(FilePath, SchemaName, root);
    }
}
