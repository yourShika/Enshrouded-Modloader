using System.Globalization;
using Esl.Core;

namespace Esl.ViewModels;

/// <summary>How a state is marked. The words next to it always say the same, colour is never alone.</summary>
public enum Tone
{
    Neutral,
    Good,
    Attention,
    Problem,
}

/// <summary>An entry of a selection list.</summary>
public sealed record Choice(string Id, string Name)
{
    public override string ToString() => Name;
}

internal static class Texts
{
    /// <summary>The rows of Loot Magnet with the names of its menu in the game.</summary>
    public static readonly IReadOnlyList<Choice> Categories = new Choice[]
    {
        new("ground_pickables", "Alles vom Boden"),
        new("enemy_corpses", "Gegner plündern"),
        new("world_chests", "Truhen und Behälter leeren"),
        new("mined_drops", "Nur selbst Abgebautes"),
    };

    /// <summary>"2026-12-24T12:00:00Z" as local time; other texts stay as they are.</summary>
    public static string Time(string utc) =>
        DateTime.TryParse(utc, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTime time)
            ? time.ToString("dd.MM.yyyy, HH:mm", CultureInfo.InvariantCulture) + " Uhr" : utc;

    /// <summary>For pages that cannot be changed while the program runs.</summary>
    public static string StopFirst(TargetState state) => (state.Install.Side, state.IsElsewhere) switch
    {
        (Side.Server, false) => "Der Server läuft. Zum Ändern bitte zuerst stoppen.",
        (Side.Server, true) => "Der Server läuft als Windows-Dienst oder unter einem anderen Konto. Zum Ändern beende ihn bitte zuerst dort.",
        (_, false) => "Das Spiel läuft. Zum Ändern bitte zuerst beenden.",
        _ => "Das Spiel läuft unter einem anderen Windows-Konto. Zum Ändern beende es bitte zuerst dort.",
    };

    /// <summary>"1 Mod", "2 Mods" or "keine Mods".</summary>
    public static string Mods(int count) => count switch { 0 => "keine Mods", 1 => "1 Mod", _ => $"{count} Mods" };

    /// <summary>"seit 12 Minuten", "seit 2 Stunden", "seit 3 Tagen".</summary>
    public static string Since(DateTime? start, DateTime now)
    {
        TimeSpan time = now - (start ?? now);
        return time.TotalMinutes < 1 ? "seit eben"
            : time.TotalMinutes < 2 ? "seit 1 Minute"
            : time.TotalHours < 1 ? $"seit {(int)time.TotalMinutes} Minuten"
            : time.TotalHours < 2 ? "seit 1 Stunde"
            : time.TotalDays < 2 ? $"seit {(int)time.TotalHours} Stunden" : $"seit {(int)time.TotalDays} Tagen";
    }

    public static string Number(double value) => value.ToString("0.##", CultureInfo.InvariantCulture).Replace('.', ',');

    public static double? ParseNumber(string text) =>
        double.TryParse(text.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double value) ? value : null;
}
