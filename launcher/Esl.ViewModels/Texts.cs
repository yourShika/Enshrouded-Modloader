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

    public static string Build(string build) => build == Installation.UnknownBuild ? "unbekannt" : build;

    public static string Number(double value) => value.ToString("0.##", CultureInfo.InvariantCulture).Replace('.', ',');

    public static double? ParseNumber(string text) =>
        double.TryParse(text.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double value) ? value : null;
}
