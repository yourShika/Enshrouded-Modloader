using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Esl.Core;

/// <summary>
/// enshrouded_server.json, the settings of the server program itself. The fields are those of its own
/// enshrouded_server_readme.txt (1.0.2.0); what it refuses was tried out with that version. Keys that this
/// program does not know stay in the file. The running server writes the file, too, so it is only changed while
/// the server is off.
/// </summary>
public static class ServerConfig
{
    public const string FileName = "enshrouded_server.json";
    public const string AnyAddress = "0.0.0.0";
    public const string OwnPreset = "Custom";
    public const int MaxSlots = 16;
    /// <summary>The server ends with "To many user groups max is 10".</summary>
    public const int MaxRoles = 10;
    /// <summary>Steam cuts a longer name off. Counted in UTF-8, so an umlaut counts twice.</summary>
    public const int MaxNameBytes = 63;

    private const int DefaultPort = 15637;
    private const int KeptCopies = 20;
    private const double NanosecondsPerMinute = 60e9;
    /// <summary>Without 0 O o 1 l I, because passwords are read out and typed in.</summary>
    private const string PasswordLetters = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789";

    public static readonly IReadOnlyList<SettingChoice> Presets = Choices(
        "Default=Standard", "Relaxed=Entspannt", "Hard=Schwer", "Survival=Überleben", OwnPreset + "=Eigene");

    public static readonly IReadOnlyList<SettingChoice> VoiceChatModes = Choices("Proximity=In der Nähe", "Global=Alle auf dem Server");

    public static readonly IReadOnlyList<SettingChoice> Tags = Choices(
        "LookingForPlayers=Sucht Mitspieler", "BaseBuilding=Basenbau", "Exploration=Erkunden", "Roleplay=Rollenspiel",
        "German=Deutsch", "English=Englisch", "French=Französisch", "Italian=Italienisch", "Japanese=Japanisch", "Korean=Koreanisch",
        "Polish=Polnisch", "Portuguese=Portugiesisch", "Russian=Russisch", "Spanish=Spanisch", "Thai=Thailändisch", "Turkish=Türkisch",
        "Ukrainian=Ukrainisch", "Chinese=Chinesisch", "Taiwanese=Taiwanisch");

    /// <summary>The groups of the game settings in the order of the page.</summary>
    public static readonly IReadOnlyList<string> Groups = new[] { "Spieler", "Überleben", "Welt", "Handwerk und Beute", "Erfahrung", "Gegner", "Zeit" };

    // In the order of the server's own file. Value and FileValue are filled in when a file is read.
    private static readonly GameSetting[] Catalog =
    {
        Factor("playerHealthFactor", "Lebenspunkte", "Wie viel Leben ein Spieler höchstens hat.", 0, 25, 400),
        Factor("playerManaFactor", "Mana", "Wie viel Mana ein Spieler höchstens hat.", 0, 25, 400),
        Factor("playerStaminaFactor", "Ausdauer", "Wie viel Ausdauer ein Spieler höchstens hat.", 0, 25, 400),
        Factor("playerBodyHeatFactor", "Körperwärme", "Mehr heißt: länger in sehr kalten Gebieten aushalten.", 0, 50, 200),
        Factor("playerDivingTimeFactor", "Tauchzeit", "Wie lange die Luft unter Wasser reicht.", 0, 50, 200),
        Switch("enableDurability", "Waffen nutzen sich ab", "Aus heißt: Waffen gehen nicht mehr kaputt.", 1, true),
        Switch("enableStarvingDebuff", "Verhungern", "An heißt: Wer nichts isst und trinkt, verliert nach und nach Leben, bis zum Tod.", 1, false),
        Factor("foodBuffDurationFactor", "Wirkung von Essen", "Wie lange die Vorteile von Essen anhalten.", 1, 50, 200),
        Minutes("fromHungerToStarving", "Zeit bis zum Verhungern", "Wie lange der Hunger dauert, bevor er schadet. Zählt nur, wenn „Verhungern“ an ist.", 1, 10, 5, 20),
        Factor("shroudTimeFactor", "Zeit im Nebel", "Wie lange ein Spieler im Nebel bleiben kann.", 1, 50, 200),
        Choice("tombstoneMode", "Beim Tod verloren", "Was aus dem Rucksack in den Grabstein kommt. Dort kann man es wieder abholen.", 1, "AddBackpackMaterials",
            "AddBackpackMaterials=Nur Materialien", "Everything=Alles", "NoTombstone=Nichts"),
        Switch("enableGliderTurbulences", "Turbulenzen beim Gleiten", "An heißt: Luftströmungen bewegen den Gleiter.", 2, true),
        Choice("weatherFrequency", "Wetterwechsel", "Wie oft neues Wetter aufzieht.", 2, "Normal",
            "Disabled=Nie", "Rare=Selten", "Normal=Normal", "Often=Oft"),
        Factor("miningDamageFactor", "Abbau", "Mehr heißt: Jeder Schlag trägt mehr ab und bringt mehr Rohstoffe.", 3, 50, 200),
        Factor("plantGrowthSpeedFactor", "Pflanzenwachstum", "Wie schnell Pflanzen wachsen.", 2, 25, 200),
        Factor("resourceDropStackAmountFactor", "Menge der Beute", "Wie viel Material in Truhen, bei Gegnern und anderswo liegt.", 3, 25, 200),
        Factor("factoryProductionSpeedFactor", "Werkstätten", "Verändert, wie lange Werkstätten zum Herstellen brauchen.", 3, 25, 200),
        Factor("perkUpgradeRecyclingFactor", "Runen beim Zerlegen", "Wie viele Runen beim Zerlegen aufgewerteter Waffen zurückkommen.", 3, 0, 100, 50),
        Factor("perkCostFactor", "Kosten für Aufwertungen", "Wie viele Runen das Aufwerten von Waffen kostet.", 3, 25, 200),
        Factor("experienceCombatFactor", "Erfahrung durch Kämpfe", "Wie viel Erfahrung Kämpfe bringen.", 4, 25, 200),
        Factor("experienceMiningFactor", "Erfahrung durch Abbauen", "Wie viel Erfahrung das Abbauen von Rohstoffen bringt.", 4, 0, 200),
        Factor("experienceExplorationQuestsFactor", "Erfahrung durch Erkunden", "Wie viel Erfahrung Erkunden und Aufgaben bringen.", 4, 25, 200),
        Choice("randomSpawnerAmount", "Anzahl der Gegner", "Wie viele Gegner in der Welt unterwegs sind.", 5, "Automatic",
            "Few=Wenige", "Normal=Normal", "Automatic=Automatisch", "Many=Viele", "Extreme=Extrem viele"),
        Choice("aggroPoolAmount", "Gleichzeitige Angreifer", "Wie viele Gegner zugleich angreifen dürfen.", 5, "Normal",
            "Few=Wenige", "Normal=Normal", "Many=Viele", "Extreme=Extrem viele"),
        Factor("enemyDamageFactor", "Schaden der Gegner", "Gilt nicht für Bosse.", 5, 25, 500),
        Factor("enemyHealthFactor", "Leben der Gegner", "Gilt nicht für Bosse.", 5, 25, 400),
        Factor("enemyStaminaFactor", "Ausdauer der Gegner", "Mehr heißt: Es dauert länger, sie zu betäuben. Gilt nicht für Bosse.", 5, 50, 200),
        Factor("enemyPerceptionRangeFactor", "Aufmerksamkeit der Gegner", "Wie weit Gegner sehen und hören. Gilt nicht für Bosse.", 5, 50, 200),
        Factor("bossDamageFactor", "Schaden der Bosse", "Wie stark die Angriffe der Bosse sind.", 5, 20, 500),
        Factor("bossHealthFactor", "Leben der Bosse", "Wie viel Leben Bosse haben.", 5, 20, 500),
        Factor("threatBonus", "Häufigkeit der Angriffe", "Wie oft Gegner angreifen. Gilt nicht für Bosse.", 5, 25, 400),
        Switch("pacifyAllEnemies", "Friedliche Gegner", "An heißt: Gegner greifen erst an, wenn man sie angreift. Gilt nicht für Bosse.", 5, false),
        Choice("tamingStartleRepercussion", "Erschrecken beim Zähmen", "Was passiert, wenn man ein Tier beim Zähmen erschreckt.", 2, "LoseSomeProgress",
            "KeepProgress=Fortschritt bleibt", "LoseSomeProgress=Ein Teil geht verloren", "LoseAllProgress=Alles geht verloren"),
        Minutes("dayTimeDuration", "Länge des Tages", "Dauer in echten Minuten.", 6, 30, 2, 60),
        Minutes("nightTimeDuration", "Länge der Nacht", "Dauer in echten Minuten.", 6, 12, 2, 60),
        Choice("curseModifier", "Fluch des Nebels", "Wie leicht Gegner den Fluch übertragen. „Oft“ verdoppelt die Gefahr.", 1, "Normal",
            "Easy=Aus", "Normal=Normal", "Hard=Oft"),
        new("flameLevelFogRemoval", "Flammenaltäre im Nebel", "Ab dieser Stufe der Flamme lassen sich Flammenaltäre im Nebel aufstellen.", SettingKind.Integer,
            Groups[2], 11, 11, 0, 20, 1, Array.Empty<SettingChoice>(), ""),
    };

    /// <summary>Files that this program has already copied since it runs.</summary>
    private static readonly HashSet<string> Saved = new(StringComparer.OrdinalIgnoreCase);

    public static string PathOf(Installation install) => Path.Combine(install.Root, FileName);

    /// <summary>Where the copies of the old settings lie. They hold passwords, so they stay out of the server folder.</summary>
    public static string CopyDirectory(Installation install) => Path.Combine(install.PrivateDirectory, "server-einstellungen");

    /// <summary>Reads the file. Never throws for its content: see Exists, Problem and Problems.</summary>
    public static ServerSettings Read(Installation install)
    {
        Document document = ReadFile(PathOf(install));
        JsonObject root = document.Root ?? new JsonObject();
        JsonObject game = root.Object("gameSettings") ?? new JsonObject();
        return new ServerSettings
        {
            Exists = document.State != DocumentState.Missing,
            Problem = document.State != DocumentState.Damaged ? "" : $"„{FileName}“ kann nicht gelesen werden. {document.Problem} Bitte berichtige die Datei.",
            Name = root.Text("name", "Enshrouded Server"),
            SlotCount = (int)Math.Clamp(root.Number("slotCount", MaxSlots), 0, 9999),
            Ip = root.Text("ip", AnyAddress),
            QueryPort = (int)Math.Clamp(root.Number("queryPort", DefaultPort), 0, 99999),
            Tags = root.Texts("tags"),
            VoiceChatMode = root.Text("voiceChatMode", VoiceChatModes[0].Value),
            EnableVoiceChat = root.Flag("enableVoiceChat"),
            EnableTextChat = root.Flag("enableTextChat"),
            Preset = root.Text("gameSettingsPreset", Presets[0].Value),
            GameSettings = Catalog.Select(s => ReadSetting(s, game[s.Key])).ToList(),
            Roles = root.Objects("userGroups").Select(ToRole).ToList(),
            Banned = Bans(root).Select(b => ToBanned(b.Id, b.Entry)).ToList(),
            SaveDirectory = FolderOf(install, root.Text("saveDirectory"), "savegame"),
            LogDirectory = FolderOf(install, root.Text("logDirectory"), "logs"),
            Problems = document.IsValid ? Check(root) : Array.Empty<string>(),
        };
    }

    /// <summary>Version of the server program as its own readme names it, for example "1.0.2.0"; empty if it is not there.</summary>
    public static string GameVersion(Installation install)
    {
        const string start = "Version: ";
        string path = Path.Combine(install.Root, "enshrouded_server_readme.txt");
        try
        {
            string? line = File.Exists(path) ? File.ReadLines(path).Take(60).FirstOrDefault(l => l.StartsWith(start, StringComparison.Ordinal)) : null;
            return Version.TryParse(line?[start.Length..].Trim(), out Version? version) ? version.ToString() : "";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return "";
        }
    }

    /// <summary>
    /// Changes the file: refused while the server runs and if the result would have a problem that was not there
    /// before. The first change of this program keeps a copy of the old file.
    /// </summary>
    public static void Change(Installation install, Action<JsonObject> change)
    {
        RequireServer(install);
        string path = PathOf(install);
        using FileLock fileLock = FileLock.ForFile(path);
        using FileLock stopped = ServerControl.KeepStopped(install, FileLock.DefaultWait);
        RequireStopped(install);
        Document document = ReadFile(path);
        if (document.State == DocumentState.Missing)
            throw new EslException(ExitCode.Usage, "Der Server hat noch keine Einstellungen. Bitte richte ihn zuerst ein.");
        if (document.Root is not JsonObject before)
            throw new EslException(ExitCode.InternalError, $"„{FileName}“ ist beschädigt und wird nicht geändert. {document.Problem}");
        JsonObject changed = (JsonObject)before.DeepClone();
        change(changed);
        // Read again, so that the checks see numbers as a file has them.
        byte[] data = ToBytes(changed);
        JsonObject after = Documents.ParseObject(data);
        if (JsonNode.DeepEquals(before, after))
            return;
        List<string> added = Check(after).Except(Check(before)).ToList();
        if (added.Count > 0)
            throw new EslException(ExitCode.Usage, $"Nicht gespeichert. {string.Join(" ", added)}");
        KeepCopy(install, path);
        Files.WriteAtomic(path, data);
    }

    /// <summary>key: name, ip, voiceChatMode or gameSettingsPreset.</summary>
    public static void SetText(Installation install, string key, string value)
    {
        value = value.Trim();
        switch (key)
        {
            case "name":
                CheckName(value);
                break;
            case "ip":
                if (!IsIpv4(value))
                    throw new EslException(ExitCode.Usage, $"„{value}“ ist keine IP-Adresse. Üblich ist {AnyAddress}, dann gilt jede Adresse dieses PCs.");
                break;
            case "voiceChatMode" or "gameSettingsPreset":
                IReadOnlyList<SettingChoice> choices = key == "voiceChatMode" ? VoiceChatModes : Presets;
                value = FindChoice(choices, value)?.Value ?? throw new EslException(ExitCode.Usage, $"„{value}“ gibt es hier nicht. Möglich sind: {NamesOf(choices)}.");
                break;
            default:
                throw UnknownKey(key);
        }
        Change(install, root => root[key] = value);
    }

    /// <summary>key: slotCount or queryPort.</summary>
    public static void SetNumber(Installation install, string key, int value)
    {
        (int most, string text) = key switch
        {
            "slotCount" => (MaxSlots, "Ein Server hat 1 bis 16 Plätze."),
            "queryPort" => (65535, "Ein Port ist eine Zahl von 1 bis 65535."),
            _ => throw UnknownKey(key),
        };
        if (value < 1 || value > most)
            throw new EslException(ExitCode.Usage, text);
        Change(install, root => root[key] = value);
    }

    /// <summary>key: enableVoiceChat or enableTextChat.</summary>
    public static void SetFlag(Installation install, string key, bool value)
    {
        if (key is not ("enableVoiceChat" or "enableTextChat"))
            throw UnknownKey(key);
        Change(install, root => root[key] = value);
    }

    /// <summary>The whole new list. Values of Tags or their German names.</summary>
    public static void SetTags(Installation install, IReadOnlyList<string> tags) => Change(install, root =>
    {
        List<string> present = root.Texts("tags");
        root["tags"] = JsonAccess.ToArray(tags.Select(t => present.Contains(t) ? t : FindChoice(Tags, t)?.Value
            ?? throw new EslException(ExitCode.Usage, $"„{t}“ gibt es hier nicht. Möglich sind: {NamesOf(Tags)}.")).Distinct());
    });

    /// <summary>
    /// One value of the difficulty, in the unit of GameSetting. The server only looks at it with the preset
    /// OwnPreset; choosing that is an own step.
    /// </summary>
    public static void SetGameSetting(Installation install, string key, double value)
    {
        GameSetting setting = Catalog.FirstOrDefault(s => s.Key == key) ?? throw UnknownKey(key);
        if (!(value >= setting.Min && value <= setting.Max))
            throw new EslException(ExitCode.Usage, $"„{setting.Label}“ geht von {setting.TextOf(setting.Min)} bis {setting.TextOf(setting.Max)}.");
        Change(install, root => root.Child("gameSettings")[key] = ToFile(setting, value));
    }

    /// <summary>All values of the difficulty back to the defaults of the server.</summary>
    public static void ResetGameSettings(Installation install) => Change(install, root =>
    {
        foreach (GameSetting setting in Catalog)
            root.Child("gameSettings")[setting.Key] = ToFile(setting, setting.Default);
    });

    /// <summary>
    /// Replaces the role that has this name now. Fields that this program does not know stay. Refused if several
    /// roles have the name.
    /// </summary>
    public static void SaveRole(Installation install, string name, Role role) => Change(install, root => Write(Find(root, name), role));

    /// <summary>Changes a role as the file has it now: another program may have changed something else of it. Returns it before and after.</summary>
    public static (Role Before, Role After) ChangeRole(Installation install, RoleEntry entry, Func<Role, Role> change)
    {
        Role before = entry.Role, after = entry.Role;
        Change(install, root =>
        {
            JsonObject group = Find(root, entry);
            before = ToRole(group);
            Write(group, change(before));
            after = ToRole(group);
        });
        return (before, after);
    }

    /// <summary>Adds a role with a random password and a free name. Returns it as it was saved.</summary>
    public static Role AddRole(Installation install, RoleTemplate template)
    {
        Role role = NewRole(template);
        Change(install, root =>
        {
            HashSet<string> names = root.Objects("userGroups").Select(g => g.Text("name")).ToHashSet(StringComparer.OrdinalIgnoreCase);
            string first = role.Name;
            for (int i = 2; names.Contains(role.Name); ++i)
                role = role with { Name = $"{first} {i}" };
            JsonObject group = new();
            Write(group, role);
            root.List("userGroups").Add(group);
        });
        return role;
    }

    /// <summary>Not for the last one: the server would then make a role "Default" of its own.</summary>
    public static void RemoveRole(Installation install, string name) => RemoveRole(install, root => Find(root, name));

    public static void RemoveRole(Installation install, RoleEntry entry) => RemoveRole(install, root => Find(root, entry));

    private static void RemoveRole(Installation install, Func<JsonObject, JsonObject> find) => Change(install, root =>
    {
        JsonObject role = find(root);
        if (root.Objects("userGroups").Count() == 1)
            throw new EslException(ExitCode.Usage, "Der Server braucht mindestens eine Rolle.");
        root.List("userGroups").Remove(role);
    });

    /// <summary>Moves a role up (negative) or down in the list. At the end of the list it stays there.</summary>
    public static void MoveRole(Installation install, string name, int by) => Change(install, root =>
    {
        JsonArray roles = root.List("userGroups");
        JsonObject role = Find(root, name);
        int place = Math.Clamp(roles.IndexOf(role) + by, 0, roles.Count - 1);
        roles.Remove(role);
        roles.Insert(place, role);
    });

    /// <summary>id: BannedPlayer.Id.</summary>
    public static void Unban(Installation install, string id) => Change(install, root =>
    {
        JsonObject entry = Bans(root).FirstOrDefault(b => b.Id == id).Entry ?? throw new EslException(ExitCode.Usage, "Dieser Spieler steht nicht mehr in der Liste der gebannten Spieler.");
        root.List("bannedAccounts").Remove(entry);
    });

    /// <summary>12 random letters and digits that are easy to tell apart.</summary>
    public static string NewPassword() => RandomNumberGenerator.GetString(PasswordLetters, 12);

    /// <summary>
    /// Writes the file that the server itself writes at its first start: four roles, each with an own random
    /// password. Refused if there is a file already.
    /// </summary>
    public static void CreateDefault(Installation install, string name)
    {
        RequireServer(install);
        name = name.Trim();
        CheckName(name);
        string path = PathOf(install);
        using FileLock fileLock = FileLock.ForFile(path);
        using FileLock stopped = ServerControl.KeepStopped(install, FileLock.DefaultWait);
        RequireStopped(install);
        if (File.Exists(path))
            throw new EslException(ExitCode.Usage, "Der Server hat schon Einstellungen. Sie bleiben, wie sie sind.");
        JsonArray roles = new();
        foreach (RoleTemplate template in new[] { RoleTemplate.Admin, RoleTemplate.Friend, RoleTemplate.Guest, RoleTemplate.Visitor })
        {
            JsonObject group = new();
            Write(group, NewRole(template));
            roles.Add(group);
        }
        Files.WriteAtomic(path, ToBytes(new JsonObject
        {
            ["name"] = name,
            ["saveDirectory"] = "./savegame",
            ["logDirectory"] = "./logs",
            ["ip"] = AnyAddress,
            ["queryPort"] = DefaultPort,
            ["slotCount"] = MaxSlots,
            ["tags"] = new JsonArray(),
            ["voiceChatMode"] = VoiceChatModes[0].Value,
            ["enableVoiceChat"] = false,
            ["enableTextChat"] = false,
            ["gameSettingsPreset"] = Presets[0].Value,
            ["gameSettings"] = new JsonObject(Catalog.Select(s => KeyValuePair.Create(s.Key, (JsonNode?)ToFile(s, s.Default)))),
            ["userGroups"] = roles,
            ["bannedAccounts"] = new JsonArray(),
        }));
    }

    /// <summary>The choice with this value or this German name.</summary>
    public static SettingChoice? FindChoice(IReadOnlyList<SettingChoice> choices, string text) =>
        choices.FirstOrDefault(c => c.Value.Equals(text, StringComparison.OrdinalIgnoreCase) || c.Label.Equals(text, StringComparison.OrdinalIgnoreCase));

    internal static string NamesOf(IEnumerable<SettingChoice> choices) => string.Join(", ", choices.Select(c => c.Label));

    /// <summary>
    /// Like Documents.Read. In addition it understands what the server makes of an escaped emoji: two halves of
    /// three bytes each, which is not valid UTF-8.
    /// </summary>
    internal static Document ReadFile(string path)
    {
        Document document = Documents.Read(path, null);
        if (document.State != DocumentState.Damaged)
            return document;
        try
        {
            return new Document(DocumentState.Valid, Documents.ParseObject(JoinHalves(Files.ReadAll(path))), "");
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return document;
        }
    }

    private static byte[] JoinHalves(byte[] data)
    {
        using MemoryStream joined = new();
        for (int i = 0; i < data.Length;)
        {
            if (i + 5 < data.Length && data[i] == 0xED && data[i + 1] is >= 0xA0 and <= 0xAF && data[i + 3] == 0xED && data[i + 4] is >= 0xB0 and <= 0xBF)
            {
                joined.Write(Encoding.UTF8.GetBytes(new[] { Half(i), Half(i + 3) }));
                i += 6;
            }
            else
            {
                joined.WriteByte(data[i++]);
            }
        }
        return joined.ToArray();

        char Half(int at) => (char)(0xD000 | (data[at + 1] & 0x3F) << 6 | data[at + 2] & 0x3F);
    }

    /// <summary>Like Documents.ToBytes, but an emoji is written as it is: the server spoils an escaped one.</summary>
    private static byte[] ToBytes(JsonObject root) => Encoding.UTF8.GetBytes(Regex.Replace(Encoding.UTF8.GetString(Documents.ToBytes(root)),
        @"\\(?:u(D[89AB][0-9A-F]{2})\\u(D[C-F][0-9A-F]{2})|.)", m => !m.Groups[1].Success ? m.Value
            : new string(new[] { (char)Convert.ToInt32(m.Groups[1].Value, 16), (char)Convert.ToInt32(m.Groups[2].Value, 16) }), RegexOptions.CultureInvariant));

    private static EslException UnknownKey(string key) => new(ExitCode.Usage, $"Die Einstellung „{key}“ gibt es nicht.");

    private static void RequireServer(Installation install)
    {
        if (install.Side != Side.Server)
            throw new EslException(ExitCode.Usage, "In diesem Ordner liegt kein Dedicated Server.");
    }

    private static void RequireStopped(Installation install) =>
        Processes.RequireStopped(install.ExePath, "Bitte stoppe zuerst den Server. Er würde deine Änderung sonst überschreiben.");

    private static void CheckName(string name)
    {
        if (name.Length == 0 || name.Any(char.IsControl))
            throw new EslException(ExitCode.Usage, "Bitte gib dem Server einen Namen.");
        if (Encoding.UTF8.GetByteCount(name) > MaxNameBytes)
            throw new EslException(ExitCode.Usage, $"Der Name ist zu lang. In der Serverliste ist nur Platz für {MaxNameBytes} Zeichen, Umlaute zählen doppelt.");
    }

    private static bool IsIpv4(string text) =>
        IPAddress.TryParse(text, out IPAddress? address) && address.AddressFamily == AddressFamily.InterNetwork && address.ToString() == text;

    /// <summary>What the server does not accept, as it is named in the program and was seen in a trial.</summary>
    private static List<string> Check(JsonObject root)
    {
        List<string> problems = new();
        if (root.Text("name", "-").Trim().Length == 0)
            problems.Add("Der Server braucht einen Namen.");
        long slots = root.Number("slotCount", MaxSlots);
        if (slots is < 1 or > MaxSlots)
            problems.Add("Ein Server hat 1 bis 16 Plätze.");
        if (root.Number("queryPort", DefaultPort) is < 1 or > 65535)
            problems.Add("Ein Port ist eine Zahl von 1 bis 65535.");
        if (!IsIpv4(root.Text("ip", AnyAddress)))
            problems.Add($"Die IP-Adresse ist ungültig. Üblich ist {AnyAddress}.");
        CheckChoice("Sprachchat", VoiceChatModes, root["voiceChatMode"]);
        CheckChoice("Schwierigkeit", Presets, root["gameSettingsPreset"]);
        foreach (JsonNode? tag in root["tags"] as JsonArray ?? new JsonArray())
            CheckChoice("Schlagwörter", Tags, tag);
        foreach (GameSetting setting in Catalog.Where(s => s.Kind == SettingKind.Choice))
            CheckChoice(setting.Label, setting.Choices, root.Object("gameSettings")?[setting.Key]);

        List<Role> roles = root.Objects("userGroups").Select(ToRole).ToList();
        if (roles.Count > MaxRoles)
            problems.Add($"Ein Server kann höchstens {MaxRoles} Rollen haben.");
        if (roles.Any(r => r.Name.Trim().Length == 0))
            problems.Add("Jede Rolle braucht einen Namen.");
        problems.AddRange(Twice(roles.Select(r => r.Name)).Where(n => n.Length > 0).Select(n => $"Zwei Rollen heißen „{n}“."));
        // One sentence for each pair: then a change that puts one role right adds no new sentence.
        foreach ((Role first, Role second) in roles.SelectMany((a, i) => roles.Skip(i + 1).Where(b => b.Password == a.Password).Select(b => (a, b))))
            problems.Add(first.Password.Length == 0 ? $"Nur eine Rolle darf ohne Passwort sein, hier sind es „{first.Name}“ und „{second.Name}“."
                : $"Die Rollen „{first.Name}“ und „{second.Name}“ haben dasselbe Passwort. Der Server könnte sie nicht unterscheiden.");
        problems.AddRange(roles.Where(r => r.CanEditBase && !r.CanEditWorld)
            .Select(r => $"Rolle „{r.Name}“: Wer Basen umbauen darf, muss auch die Welt verändern dürfen."));
        // It counts the rights and does not look at which ones they are.
        foreach (Role open in roles.Where(r => r.Password.Length == 0))
        {
            if (roles.Any(r => r.Password.Length > 0 && r.RightCount < open.RightCount))
                problems.Add($"Rolle „{open.Name}“ hat kein Passwort, aber mehr Rechte als eine Rolle mit Passwort. Das nimmt der Server nicht an.");
        }
        if (roles.Any(r => r.ReservedSlots < 0))
            problems.Add("Die Zahl der reservierten Plätze kann nicht unter 0 liegen.");
        else if (roles.Sum(r => (long)r.ReservedSlots) > slots)
            problems.Add("Es sind mehr Plätze reserviert, als der Server hat.");
        return problems;

        void CheckChoice(string label, IReadOnlyList<SettingChoice> choices, JsonNode? node)
        {
            string? text = node is JsonValue value && value.TryGetValue(out string? t) ? t : null;
            if (node != null && choices.All(c => c.Value != text))
                problems.Add($"„{text}“ ist bei „{label}“ kein bekannter Wert.");
        }
    }

    private static IEnumerable<string> Twice(IEnumerable<string> names) =>
        names.GroupBy(n => n, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key);

    // The server runs in its own folder, so "./savegame" starts there.
    private static string FolderOf(Installation install, string folder, string fallback)
    {
        try
        {
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.Combine(install.Root, folder.Length > 0 ? folder : fallback)));
        }
        catch (ArgumentException)
        {
            return Path.Combine(install.Root, fallback);
        }
    }

    private static void KeepCopy(Installation install, string path)
    {
        lock (Saved)
        {
            if (Saved.Contains(path))
                return;
            string folder = CopyDirectory(install);
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
            string target = Path.Combine(folder, $"enshrouded_server-{stamp}.json");
            if (!File.Exists(target))
                Files.Copy(path, target);
            foreach (string old in Directory.EnumerateFiles(folder, "enshrouded_server-*.json").OrderDescending(StringComparer.Ordinal).Skip(KeptCopies).ToList())
            {
                try
                {
                    File.Delete(old);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    // One copy too many is no reason to refuse the change.
                }
            }
            Saved.Add(path);
        }
    }

    // --- Roles and bans ---

    private static Role NewRole(RoleTemplate template)
    {
        (string name, int rights) = template switch
        {
            RoleTemplate.Admin => ("Admin", 5),
            RoleTemplate.Friend => ("Freund", 3),
            RoleTemplate.Guest => ("Gast", 1),
            RoleTemplate.Visitor => ("Besucher", 0),
            _ => ("Neue Rolle", 1),
        };
        return new Role(name, NewPassword(), CanKickBan: rights == 5, CanAccessInventories: rights >= 3, CanEditWorld: rights >= 1,
            CanEditBase: rights >= 3, CanExtendBase: rights == 5, ReservedSlots: 0);
    }

    private static List<JsonObject> RolesNamed(JsonObject root, string name) => root.Objects("userGroups").Where(g => g.Text("name") == name).ToList();

    private static JsonObject Find(JsonObject root, string name)
    {
        List<JsonObject> found = RolesNamed(root, name);
        if (found.Count > 1)
            throw new EslException(ExitCode.Usage, $"Mehrere Rollen heißen „{name}“. Es ist nicht klar, welche du meinst. Gib ihnen zuerst verschiedene Namen, im Fenster auf der Seite „Rollen“.");
        return found.FirstOrDefault() ?? throw new EslException(ExitCode.Usage, $"Eine Rolle „{name}“ gibt es nicht.");
    }

    // With several roles of one name only the content says which one is meant: the places move when one of them goes.
    private static JsonObject Find(JsonObject root, RoleEntry entry)
    {
        List<JsonObject> found = RolesNamed(root, entry.Role.Name);
        if (found.Count == 0)
            throw new EslException(ExitCode.Usage, "Diese Rolle gibt es nicht mehr.");
        if (found.Count == 1 && !entry.HasTwin)
            return found[0];
        List<JsonObject> same = found.Where(g => ToRole(g) == entry.Role).ToList();
        return same.Find(g => found.IndexOf(g) == entry.Number - 1) ?? same.FirstOrDefault()
            ?? throw new EslException(ExitCode.Usage, "Diese Rolle hat sich gerade geändert. Bitte noch einmal versuchen.");
    }

    private static Role ToRole(JsonObject group) => new(group.Text("name"), group.Text("password"), group.Flag("canKickBan"), group.Flag("canAccessInventories"),
        group.Flag("canEditWorld"), group.Flag("canEditBase"), group.Flag("canExtendBase"), (int)Math.Clamp(group.Number("reservedSlots"), -1, 9999));

    private static void Write(JsonObject group, Role role)
    {
        if (role.Password.Any(char.IsControl))
            throw new EslException(ExitCode.Usage, "Im Passwort ist ein Zeichen, das man nicht eintippen kann.");
        group["name"] = role.Name.Trim();
        group["password"] = role.Password;
        group["canKickBan"] = role.CanKickBan;
        group["canAccessInventories"] = role.CanAccessInventories;
        group["canEditWorld"] = role.CanEditWorld;
        group["canEditBase"] = role.CanEditBase;
        group["canExtendBase"] = role.CanExtendBase;
        group["reservedSlots"] = role.ReservedSlots;
    }

    // Server 1.0.2.0 writes "accountId", its readme says "accountIDHash". A repeated or missing number still gets an own id.
    private static IEnumerable<(string Id, JsonObject Entry)> Bans(JsonObject root)
    {
        Dictionary<string, int> seen = new();
        foreach (JsonObject entry in root.Objects("bannedAccounts"))
        {
            string id = entry.FirstOrDefault(p => p.Key.StartsWith("accountId", StringComparison.OrdinalIgnoreCase)).Value?.ToJsonString().Trim('"') ?? "";
            int number = seen[id] = seen.GetValueOrDefault(id) + 1;
            yield return (number == 1 && id.Length > 0 ? id : $"{id}#{number}", entry);
        }
    }

    private static BannedPlayer ToBanned(string id, JsonObject entry)
    {
        long seconds = entry.Object("banDate")?.Number("value") ?? entry.Number("banDate");
        bool isDate = seconds > 0 && seconds < DateTimeOffset.MaxValue.ToUnixTimeSeconds();
        return new BannedPlayer(id, entry.Text("displayName"), entry.Text("characterName"), isDate ? DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime : null);
    }

    // --- Game settings ---

    private static IReadOnlyList<SettingChoice> Choices(params string[] pairs) => pairs.Select(p => p.Split('=')).Select(p => new SettingChoice(p[0], p[1])).ToList();

    private static GameSetting Factor(string key, string label, string help, int group, double min, double max, double standard = 100) =>
        new(key, label, help, SettingKind.Factor, Groups[group], standard, standard, min, max, 5, Array.Empty<SettingChoice>(), "");

    private static GameSetting Switch(string key, string label, string help, int group, bool standard) =>
        new(key, label, help, SettingKind.Bool, Groups[group], standard ? 1 : 0, standard ? 1 : 0, 0, 1, 1, Array.Empty<SettingChoice>(), "");

    private static GameSetting Minutes(string key, string label, string help, int group, double standard, double min, double max) =>
        new(key, label, help, SettingKind.Minutes, Groups[group], standard, standard, min, max, 1, Array.Empty<SettingChoice>(), "");

    private static GameSetting Choice(string key, string label, string help, int group, string standard, params string[] choices)
    {
        IReadOnlyList<SettingChoice> list = Choices(choices);
        int place = list.TakeWhile(c => c.Value != standard).Count();
        return new GameSetting(key, label, help, SettingKind.Choice, Groups[group], place, place, 0, list.Count - 1, 1, list, "");
    }

    private static GameSetting ReadSetting(GameSetting setting, JsonNode? node)
    {
        if (node is not JsonValue value)
            return setting;
        double number;
        switch (setting.Kind)
        {
            case SettingKind.Bool when value.TryGetValue(out bool flag):
                number = flag ? 1 : 0;
                break;
            case SettingKind.Choice when value.TryGetValue(out string? text):
                number = setting.Choices.ToList().FindIndex(c => c.Value == text);
                break;
            case SettingKind.Factor or SettingKind.Minutes or SettingKind.Integer when value.TryGetValue(out double raw):
                number = Math.Round(setting.Kind switch { SettingKind.Factor => raw * 100, SettingKind.Minutes => raw / NanosecondsPerMinute, _ => raw }, 2);
                break;
            default:
                return setting;
        }
        return setting with { Value = number, FileValue = value.ToString() };
    }

    private static JsonNode ToFile(GameSetting setting, double value) => setting.Kind switch
    {
        SettingKind.Factor => JsonValue.Create(Math.Round(value / 100, 4)),
        SettingKind.Minutes => JsonValue.Create((long)Math.Round(value * NanosecondsPerMinute)),
        SettingKind.Bool => JsonValue.Create(value != 0),
        SettingKind.Choice => JsonValue.Create(setting.Choices[(int)value].Value)!,
        _ => JsonValue.Create((long)Math.Round(value)),
    };
}
