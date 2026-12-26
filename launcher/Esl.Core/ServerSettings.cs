namespace Esl.Core;

public enum SettingKind { Factor, Bool, Minutes, Choice, Integer }

/// <summary>A value as the file has it and its German name.</summary>
public sealed record SettingChoice(string Value, string Label);

/// <summary>
/// One value of the difficulty. All numbers are in the unit that is shown: percent for a factor, minutes,
/// 0 or 1 for a switch, the place in Choices for a choice (-1: a value that this version does not know).
/// </summary>
public sealed record GameSetting(string Key, string Label, string Help, SettingKind Kind, string Group, double Value, double Default,
    double Min, double Max, double Step, IReadOnlyList<SettingChoice> Choices, string FileValue)
{
    public bool IsDefault => Value == Default;

    /// <summary>The value as the user reads it, for example "150 %", "30 Minuten", "an" or "Viele".</summary>
    public string ValueText => TextOf(Value);

    public string DefaultText => TextOf(Default);

    /// <summary>Any value in words, for a slider that is being moved.</summary>
    public string TextOf(double value) => Kind switch
    {
        SettingKind.Factor => $"{Number(value)} %",
        SettingKind.Minutes => value == 1 ? "1 Minute" : $"{Number(value)} Minuten",
        SettingKind.Bool => value != 0 ? "an" : "aus",
        SettingKind.Choice => value >= 0 && value < Choices.Count ? Choices[(int)value].Label : FileValue,
        _ => $"{value:0}",
    };

    // The programs run without the cultures of Windows, so the comma has to be put in.
    private static string Number(double value) => $"{value:0.##}".Replace('.', ',');
}

/// <summary>A role ("userGroup"): who joins with its password gets its rights. ToString never shows the password.</summary>
public sealed record Role(string Name, string Password, bool CanKickBan, bool CanAccessInventories, bool CanEditWorld, bool CanEditBase,
    bool CanExtendBase, int ReservedSlots)
{
    public const string NoPasswordText = "Ohne Passwort kann jeder mit den Rechten der Rolle beitreten.";

    /// <summary>Empty if there is nothing to say.</summary>
    public string Warning => Password.Length == 0 ? NoPasswordText : "";

    internal int RightCount => new[] { CanKickBan, CanAccessInventories, CanEditWorld, CanEditBase, CanExtendBase }.Count(r => r);

    public override string ToString() => Name;
}

/// <summary>
/// Which role of the file is meant: as it was read last. Number: which one with this name, from 1 on. HasTwin:
/// another one had the same name then. A file that was written by hand can have that.
/// </summary>
public sealed record RoleEntry(Role Role, int Number = 1, bool HasTwin = false);

/// <summary>What a new role may do at first.</summary>
public enum RoleTemplate { Admin, Friend, Guest, Visitor, Own }

/// <summary>A banned player. Id is his place in the file for Unban. Personal data: not for reports.</summary>
public sealed record BannedPlayer(string Id, string Name, string Character, DateTime? BannedAt);

/// <summary>The settings of the server program at one moment. Without a readable file it holds the defaults.</summary>
public sealed record ServerSettings
{
    public bool Exists { get; init; }
    /// <summary>German text if the file cannot be read; then nothing can be changed.</summary>
    public string Problem { get; init; } = "";
    public string Name { get; init; } = "";
    public int SlotCount { get; init; }
    public string Ip { get; init; } = "";
    public int QueryPort { get; init; }
    public IReadOnlyList<string> Tags { get; init; } = Array.Empty<string>();
    public string VoiceChatMode { get; init; } = "";
    public bool EnableVoiceChat { get; init; }
    public bool EnableTextChat { get; init; }
    public string Preset { get; init; } = "";
    public IReadOnlyList<GameSetting> GameSettings { get; init; } = Array.Empty<GameSetting>();
    public IReadOnlyList<Role> Roles { get; init; } = Array.Empty<Role>();
    public IReadOnlyList<BannedPlayer> Banned { get; init; } = Array.Empty<BannedPlayer>();
    /// <summary>Full path.</summary>
    public string SaveDirectory { get; init; } = "";
    /// <summary>Full path.</summary>
    public string LogDirectory { get; init; } = "";
    /// <summary>What the server would not accept: with most of these it ends right after the start.</summary>
    public IReadOnlyList<string> Problems { get; init; } = Array.Empty<string>();

    /// <summary>The server only looks at GameSettings with this preset.</summary>
    public bool UsesOwnSettings => Preset == ServerConfig.OwnPreset;

    /// <summary>All remarks for the user: Problem, Problems and roles without a password.</summary>
    public IReadOnlyList<string> Warnings() => new[] { Problem }.Where(p => p.Length > 0).Concat(Problems)
        .Concat(Roles.Where(r => r.Warning.Length > 0).Select(r => $"Rolle „{r.Name}“: {r.Warning}")).ToList();
}
