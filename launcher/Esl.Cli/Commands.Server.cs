using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Esl.Core;

namespace Esl.Cli;

/// <summary>"esl server": the dedicated server itself. Passwords are only printed with --show-passwords.</summary>
internal sealed partial class Commands
{
    private static readonly Dictionary<string, RoleTemplate> RoleTemplates = new()
    {
        ["admin"] = RoleTemplate.Admin, ["friend"] = RoleTemplate.Friend, ["guest"] = RoleTemplate.Guest, ["visitor"] = RoleTemplate.Visitor, ["own"] = RoleTemplate.Own,
    };

    private void Server(string topic)
    {
        if (Target.Side != Side.Server)
            throw new EslException(ExitCode.Usage, "In diesem Ordner liegt kein Dedicated Server.");
        switch (topic)
        {
            case "info": ServerInfo(); break;
            case "config": ServerConfigCommand(arguments.Word("list, set oder create")); break;
            case "role": RoleCommand(arguments.Word("list, add, set, move oder remove")); break;
            case "ban": BanCommand(arguments.Word("list oder remove")); break;
            case "backup": BackupCommand(arguments.Word("list, create oder restore")); break;
            default: throw Unknown("server " + topic);
        }
    }

    private static string At(DateTime utc) => utc.ToLocalTime().ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture);

    private static string JsonTime(DateTime? utc) => utc?.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture) ?? "";

    private void ServerInfo()
    {
        arguments.End();
        ServerControl control = new(Target);
        ServerSettings settings = ServerConfig.Read(Target);
        ServerPhase phase = control.Phase();
        DateTime? started = control.StartedAt();
        ServerAnswer? answer = ServerQuery.Ask(Target);
        JoinInfo join = JoinInfo.Of(Target);
        string version = ServerConfig.GameVersion(Target);
        bool isOnline = control.IsOnline();
        output.Data["server"] = phase.ToString().ToLowerInvariant();
        output.Data["online"] = isOnline;
        output.Data["startedAt"] = JsonTime(started);
        output.Data["name"] = settings.Name;
        output.Data["players"] = answer?.Players;
        output.Data["maxPlayers"] = answer?.MaxPlayers ?? settings.SlotCount;
        output.Data["port"] = settings.QueryPort;
        output.Data["gameVersion"] = version;
        output.Data["preset"] = settings.Preset;
        output.Data["hasConfig"] = settings.Exists;
        output.Data["lanAddresses"] = Array(join.LanAddresses);
        output.Data["warnings"] = Array(settings.Warnings());

        output.Line("Server: " + phase switch
        {
            ServerPhase.Stopped => "läuft nicht",
            ServerPhase.Starting => "startet noch",
            ServerPhase.Running => "läuft",
            ServerPhase.Stopping => "wird beendet",
            _ => "läuft, wurde aber nicht mit diesem Programm gestartet",
        });
        if (started is DateTime time)
            output.Line($"Gestartet: {At(time)}{(isOnline ? ", bei Steam angemeldet" : "")}");
        if (answer != null)
            output.Line($"Spieler: {answer.Players} von {answer.MaxPlayers}");
        if (version.Length > 0)
            output.Line($"Spielversion: {version}");
        if (!settings.Exists)
        {
            output.Line("Der Server ist noch nicht eingerichtet. Das geht mit „esl server config create <Name>“.");
            return;
        }
        output.Line($"Name: {settings.Name}");
        output.Line($"Plätze: {settings.SlotCount}, Port: {settings.QueryPort}, Schwierigkeit: {ServerConfig.FindChoice(ServerConfig.Presets, settings.Preset)?.Label ?? settings.Preset}");
        output.Lines(settings.Warnings().Select(w => "Achtung: " + w));
        output.Line("So kommen Freunde auf den Server:");
        output.Lines(join.Steps.Select((s, i) => $"  {i + 1}. {s}"));
        if (join.LanAddresses.Count > 0)
            output.Line($"Adresse in deinem Heimnetz: {string.Join(", ", join.LanAddresses.Select(a => $"{a}:{join.Port}"))}");
        output.Line(join.Problem.Length > 0 ? join.Problem : join.Outside);
    }

    private void ServerConfigCommand(string action)
    {
        switch (action)
        {
            case "list":
                arguments.End();
                ListServerConfig(ServerConfig.Read(Target));
                break;
            case "set":
            {
                string key = arguments.Word("der Schlüssel");
                string value = arguments.Word("der Wert");
                arguments.End();
                SetServerValue(key, value);
                output.Line("Gespeichert. Es gilt ab dem nächsten Start des Servers.");
                ServerSettings settings = ServerConfig.Read(Target);
                if (settings.GameSettings.Any(s => s.Key == key) && !settings.UsesOwnSettings)
                    output.Line("Der Server benutzt diesen Wert nur mit der Schwierigkeit „Eigene“: esl server config set gameSettingsPreset Eigene");
                break;
            }
            case "create":
            {
                string name = arguments.Word("der Name des Servers");
                arguments.End();
                ServerConfig.CreateDefault(Target, name);
                output.Line("Der Server ist eingerichtet: mit vier Rollen und zufälligen Passwörtern. „esl server role list --show-passwords“ zeigt sie.");
                break;
            }
            default:
                throw Unknown("server config " + action);
        }
    }

    private void SetServerValue(string key, string value)
    {
        switch (key)
        {
            case "slotCount" or "queryPort":
                ServerConfig.SetNumber(Target, key, WholeNumber(value));
                break;
            case "enableVoiceChat" or "enableTextChat":
                ServerConfig.SetFlag(Target, key, IsOn(value));
                break;
            case "tags":
                ServerConfig.SetTags(Target, value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
                break;
            default:
                if (ServerConfig.Read(Target).GameSettings.FirstOrDefault(s => s.Key == key) is GameSetting setting)
                    ServerConfig.SetGameSetting(Target, key, ValueOf(setting, value));
                else
                    ServerConfig.SetText(Target, key, value);
                break;
        }
    }

    // "150" and "150 %" for a factor, "30" for minutes, "an" for a switch, a name for a choice.
    private static double ValueOf(GameSetting setting, string text)
    {
        if (setting.Kind == SettingKind.Bool)
            return IsOn(text) ? 1 : 0;
        if (setting.Kind != SettingKind.Choice)
            return Arguments.ParseNumber(text.TrimEnd('%', ' '));
        return ServerConfig.FindChoice(setting.Choices, text) is SettingChoice choice ? setting.Choices.ToList().IndexOf(choice)
            : throw new EslException(ExitCode.Usage, $"„{text}“ gibt es hier nicht. Möglich sind: {string.Join(", ", setting.Choices.Select(c => c.Label))}.");
    }

    private static bool IsOn(string text) => text switch
    {
        "on" or "an" or "true" => true,
        "off" or "aus" or "false" => false,
        _ => throw new EslException(ExitCode.Usage, "Hier geht nur on oder off."),
    };

    private static int WholeNumber(string text) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number
        : throw new EslException(ExitCode.Usage, $"„{text}“ ist keine ganze Zahl.");

    private void ListServerConfig(ServerSettings settings)
    {
        output.Data["name"] = settings.Name;
        output.Data["slotCount"] = settings.SlotCount;
        output.Data["ip"] = settings.Ip;
        output.Data["queryPort"] = settings.QueryPort;
        output.Data["tags"] = Array(settings.Tags);
        output.Data["voiceChatMode"] = settings.VoiceChatMode;
        output.Data["enableVoiceChat"] = settings.EnableVoiceChat;
        output.Data["enableTextChat"] = settings.EnableTextChat;
        output.Data["gameSettingsPreset"] = settings.Preset;
        output.Data["gameSettings"] = Array(settings.GameSettings.Select(s => new JsonObject
        {
            ["key"] = s.Key, ["label"] = s.Label, ["group"] = s.Group, ["value"] = s.Value, ["text"] = s.ValueText, ["default"] = s.Default, ["min"] = s.Min, ["max"] = s.Max,
        }));
        output.Data["warnings"] = Array(settings.Warnings());
        output.Lines(settings.Warnings().Select(w => "Achtung: " + w));
        if (!settings.Exists)
            output.Line("Der Server ist noch nicht eingerichtet. Das sind die Vorgaben:");
        output.Line($"name = {settings.Name}");
        output.Line($"slotCount = {settings.SlotCount}  (Plätze)");
        output.Line($"queryPort = {settings.QueryPort}  (Port)");
        output.Line($"ip = {settings.Ip}");
        output.Line($"tags = {string.Join(", ", settings.Tags.Select(t => Name(ServerConfig.Tags, t)))}  (Schlagwörter)");
        output.Line($"enableVoiceChat = {(settings.EnableVoiceChat ? "an" : "aus")}  (Sprachchat)");
        output.Line($"voiceChatMode = {Name(ServerConfig.VoiceChatModes, settings.VoiceChatMode)}  (wer den Sprachchat hört)");
        output.Line($"enableTextChat = {(settings.EnableTextChat ? "an" : "aus")}  (Textchat)");
        output.Line($"gameSettingsPreset = {Name(ServerConfig.Presets, settings.Preset)}  (Schwierigkeit)");
        if (!settings.UsesOwnSettings)
            output.Line("Die folgenden Werte benutzt der Server nur mit der Schwierigkeit „Eigene“.");
        foreach (string group in ServerConfig.Groups)
        {
            output.Line(group + ":");
            output.Lines(settings.GameSettings.Where(s => s.Group == group).Select(s => $"  {s.Key} = {s.ValueText}  ({s.Label}{(s.IsDefault ? "" : $", Vorgabe {s.DefaultText}")})"));
        }

        static string Name(IReadOnlyList<SettingChoice> choices, string value) => ServerConfig.FindChoice(choices, value)?.Label ?? value;
    }

    private void RoleCommand(string action)
    {
        switch (action)
        {
            case "list":
            {
                bool isShown = arguments.Flag("--show-passwords");
                arguments.End();
                ServerSettings settings = ServerConfig.Read(Target);
                output.Data["roles"] = Array(settings.Roles.Select(r =>
                {
                    JsonObject role = new()
                    {
                        ["name"] = r.Name, ["hasPassword"] = r.Password.Length > 0, ["canKickBan"] = r.CanKickBan, ["canAccessInventories"] = r.CanAccessInventories,
                        ["canEditWorld"] = r.CanEditWorld, ["canEditBase"] = r.CanEditBase, ["canExtendBase"] = r.CanExtendBase, ["reservedSlots"] = r.ReservedSlots,
                    };
                    if (isShown)
                        role["password"] = r.Password;
                    return role;
                }));
                output.Lines(settings.Roles.Select(r => $"{r.Name}: {RightsOf(r)}{(r.ReservedSlots > 0 ? $"; reservierte Plätze: {r.ReservedSlots}" : "")}; Passwort: "
                    + (r.Password.Length == 0 ? "keins" : isShown ? r.Password : "gesetzt")));
                output.Lines(settings.Warnings().Select(w => "Achtung: " + w));
                break;
            }
            case "add":
            {
                string text = arguments.Word("admin, friend, guest, visitor oder own");
                arguments.End();
                if (!RoleTemplates.TryGetValue(text, out RoleTemplate template))
                    throw new EslException(ExitCode.Usage, $"„{text}“ gibt es nicht. Möglich sind: {string.Join(", ", RoleTemplates.Keys)}.");
                Role role = ServerConfig.AddRole(Target, template);
                output.Data["name"] = role.Name;
                output.Line($"Rolle „{role.Name}“ hinzugefügt, mit einem zufälligen Passwort. „esl server role list --show-passwords“ zeigt es.");
                break;
            }
            case "set":
                ChangeRole(arguments.Word("der Name der Rolle"));
                break;
            case "move":
            {
                string name = arguments.Word("der Name der Rolle");
                string way = arguments.Word("up oder down");
                arguments.End();
                ServerConfig.MoveRole(Target, name, way switch { "up" => -1, "down" => 1, _ => throw Unknown("server role move " + way) });
                output.Line("Gespeichert.");
                break;
            }
            case "remove":
            {
                string name = arguments.Word("der Name der Rolle");
                arguments.End();
                ServerConfig.RemoveRole(Target, name);
                output.Line($"Rolle „{name}“ entfernt. Wer ihr Passwort benutzt, kann nicht mehr beitreten.");
                break;
            }
            default:
                throw Unknown("server role " + action);
        }
    }

    private void ChangeRole(string name)
    {
        string? newName = arguments.Option("--name");
        bool fromInput = arguments.Flag("--password-stdin"), isNew = arguments.Flag("--new-password");
        bool? kickBan = arguments.OnOff("--kick-ban"), inventories = arguments.OnOff("--inventories"), world = arguments.OnOff("--world"),
            @base = arguments.OnOff("--base"), altars = arguments.OnOff("--altars");
        int? reserved = arguments.Option("--reserved") is string text ? WholeNumber(text) : null;
        arguments.End();
        if (fromInput && isNew)
            throw new EslException(ExitCode.Usage, "--password-stdin und --new-password schließen sich aus.");
        Role role = ServerConfig.Read(Target).Roles.FirstOrDefault(r => r.Name == name) ?? throw new EslException(ExitCode.Usage, $"Eine Rolle „{name}“ gibt es nicht.");
        role = role with
        {
            Name = newName ?? role.Name,
            Password = isNew ? ServerConfig.NewPassword() : fromInput ? ReadPassword() : role.Password,
            CanKickBan = kickBan ?? role.CanKickBan,
            CanAccessInventories = inventories ?? role.CanAccessInventories,
            CanEditWorld = world ?? role.CanEditWorld,
            CanEditBase = @base ?? role.CanEditBase,
            CanExtendBase = altars ?? role.CanExtendBase,
            ReservedSlots = reserved ?? role.ReservedSlots,
        };
        ServerConfig.SaveRole(Target, name, role);
        output.Line($"Gespeichert. Es gilt ab dem nächsten Start des Servers. Die Rolle „{role.Name}“ darf: {RightsOf(role)}.");
        if (role.Warning.Length > 0)
            output.Line("Achtung: " + role.Warning);
    }

    /// <summary>The first line of the input. An option would leave the password in the history of the console.</summary>
    private static string ReadPassword()
    {
        if (!Console.IsInputRedirected)
            throw new EslException(ExitCode.Usage, "Das Passwort kommt über die Eingabe, zum Beispiel aus einer Datei: esl server role set Admin --password-stdin < passwort.txt");
        using StreamReader reader = new(Console.OpenStandardInput(), new UTF8Encoding(false));
        // An empty line is a role without a password. No line at all is a wrong or empty file.
        return reader.ReadLine() ?? throw new EslException(ExitCode.Usage, "Es kam kein Passwort über die Eingabe. Es wurde nichts geändert.");
    }

    private static string RightsOf(Role role)
    {
        string rights = string.Join(", ", new[]
        {
            (role.CanKickBan, "Spieler kicken und bannen"), (role.CanAccessInventories, "Truhen und Werkstätten benutzen"),
            (role.CanEditWorld, "Welt außerhalb der Basen verändern"), (role.CanEditBase, "Basen bauen und umbauen"),
            (role.CanExtendBase, "Flammenaltäre setzen und aufwerten"),
        }.Where(r => r.Item1).Select(r => r.Item2));
        return rights.Length > 0 ? rights : "nur mitspielen und nichts verändern";
    }

    private void BanCommand(string action)
    {
        switch (action)
        {
            case "list":
            {
                arguments.End();
                IReadOnlyList<BannedPlayer> banned = ServerConfig.Read(Target).Banned;
                output.Data["banned"] = Array(banned.Select(b => new JsonObject { ["id"] = b.Id, ["name"] = b.Name, ["character"] = b.Character, ["at"] = JsonTime(b.BannedAt) }));
                output.Lines(banned.Select(b => $"{b.Id}: {b.Name}, Figur {b.Character}{(b.BannedAt is DateTime at ? $", seit {At(at)}" : "")}"));
                if (banned.Count == 0)
                    output.Line("Niemand ist gebannt.");
                break;
            }
            case "remove":
            {
                string id = arguments.Word("die Nummer aus „ban list“");
                arguments.End();
                ServerConfig.Unban(Target, id);
                output.Line("Der Bann ist aufgehoben. Es gilt ab dem nächsten Start des Servers.");
                break;
            }
            default:
                throw Unknown("server ban " + action);
        }
    }

    private void BackupCommand(string action)
    {
        switch (action)
        {
            case "list":
            {
                arguments.End();
                List<WorldBackup> backups = WorldBackups.List(Target);
                output.Data["backups"] = Array(backups.Select(ToJson));
                output.Lines(backups.Select(b => $"{b.Id}: {b.KindText} am {At(b.At)}, Spielstand vom {At(b.WorldAt)}, {b.SizeText}"));
                if (backups.Count == 0)
                    output.Line("Es gibt noch keine Sicherung.");
                break;
            }
            case "create":
            {
                arguments.End();
                WorldBackup backup = WorldBackups.Create(Target, WorldBackupKind.Manual);
                output.Data["backup"] = ToJson(backup);
                output.Line($"Gesichert als {backup.Id}: Spielstand vom {At(backup.WorldAt)}.");
                if (Processes.IsRunning(Target.ExePath))
                    output.Line("Der Server läuft. Was seit seinem letzten Speichern passiert ist, fehlt in der Sicherung.");
                break;
            }
            case "restore":
            {
                string id = arguments.Word("die ID der Sicherung");
                bool isConfirmed = arguments.Flag("--confirm");
                arguments.End();
                if (!isConfirmed)
                    throw new EslException(ExitCode.Usage, "Das ersetzt den jetzigen Spielstand. Er wird vorher gesichert. Zum Bestätigen --confirm anhängen.");
                WorldBackup? before = WorldBackups.Restore(Target, id);
                output.Line($"Zurückgeholt: {id}.{(before != null ? $" Der bisherige Spielstand liegt in der Sicherung {before.Id}." : "")}");
                break;
            }
            default:
                throw Unknown("server backup " + action);
        }

        static JsonObject ToJson(WorldBackup b) => new()
        {
            ["id"] = b.Id, ["kind"] = b.Kind.ToString(), ["at"] = JsonTime(b.At), ["worldAt"] = JsonTime(b.WorldAt), ["bytes"] = b.Bytes,
        };
    }
}
