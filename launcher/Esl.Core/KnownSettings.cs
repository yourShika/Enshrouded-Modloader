using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Esl.Core;

/// <summary>
/// Makes settings of other mods readable: a name, a kind and the allowed values. They come from
/// known-settings.json (taken from the guides of these mods), from the settings page of our own edition of the
/// mod, or from the comment in the file. Without any of them a setting keeps its key as its name.
/// </summary>
internal static class KnownSettings
{
    // A range in a comment is only meant as one after a comma, a colon or a bracket: "in meters, 1-50 (vanilla 1.75)".
    private static readonly Regex Range = new(@"[,:(]\s*(\d+(?:\.\d+)?)\s*-\s*(\d+(?:\.\d+)?)(?![\w.]*\d)", RegexOptions.CultureInvariant);
    // "1 = split the loot", "0 off, 1 on"
    private static readonly Regex ZeroOrOne = new(@"(?<![\d.])([01] =|0 off\b|1 on\b)", RegexOptions.CultureInvariant);

    private static readonly string[][] SwitchWords = { new[] { "true", "false" }, new[] { "on", "off" }, new[] { "yes", "no" } };

    private static readonly Lazy<JsonObject> Table = new(() =>
    {
        using Stream stream = typeof(KnownSettings).Assembly.GetManifestResourceStream("known-settings.json")!;
        return (JsonObject)JsonNode.Parse(stream)!;
    });

    /// <summary>owner: "shroudtopia/basics" for a mod, "shroudtopia" for the loader itself.</summary>
    public static OtherSetting Describe(string owner, OtherSetting setting)
    {
        JsonObject? known = Table.Value.Object(owner)?.Object(setting.Key);
        setting = setting with { Label = known?.Text("label") is { Length: > 0 } label ? label : setting.Key, Help = known?["help"] != null ? known.Text("help") : setting.Help };
        bool isIni = setting.File.EndsWith(".ini", StringComparison.OrdinalIgnoreCase);
        // JSON says itself what is a switch.
        if (isIni && WordsFor(setting, known?.Flag("switch") ?? ZeroOrOne.IsMatch(setting.Help)) is string[] words)
            return setting with { Kind = OtherSetting.KindBool, Value = setting.Value.Equals(words[0], StringComparison.OrdinalIgnoreCase) ? "true" : "false", Written = setting.Value };
        if (known?.Object("choices") is JsonObject choices)
            return WithChoices(setting, choices.Select(c => c.Key).ToList()) with { ChoiceNames = choices.Select(c => choices.Text(c.Key)).ToList() };
        Match range = Range.Match(setting.Help);
        if (!isIni && setting.Kind != OtherSetting.KindNumber)
            return setting;
        return known != null ? WithLimits(setting, NumberOf(known, "min"), NumberOf(known, "max"))
            : range.Success ? WithLimits(setting, ParseNumber(range.Groups[1].Value), ParseNumber(range.Groups[2].Value)) : setting;
    }

    /// <summary>The same mod in our edition: its page names the settings in German.</summary>
    public static OtherSetting Describe(OtherSetting setting, SettingField page)
    {
        OtherSetting named = setting with { Label = page.Label, Help = page.Help };
        return page.Type switch
        {
            "enum" => WithChoices(named, page.Values),
            "key" => WithChoices(named, Settings.KeyNames),
            "int" or "float" => WithLimits(named, page.Min, page.Max),
            _ => named,
        };
    }

    /// <summary>How a switch has to stand in the file, in the words that it has there now.</summary>
    public static string Written(OtherSetting setting, bool on) => WordsFor(setting with { Value = setting.Written }, isZeroOrOne: true) is string[] words ? words[on ? 0 : 1] : on ? "true" : "false";

    private static string[]? WordsFor(OtherSetting setting, bool isZeroOrOne) =>
        SwitchWords.FirstOrDefault(p => p.Contains(setting.Value, StringComparer.OrdinalIgnoreCase)) ?? (isZeroOrOne && setting.Value is "0" or "1" ? new[] { "1", "0" } : null);

    // Limits that the present value does not keep are not those of this setting, or of another version of the mod.
    private static OtherSetting WithLimits(OtherSetting setting, double? min, double? max) =>
        ParseNumber(setting.Value) is double value && !(value < min) && !(value > max) ? setting with { Kind = OtherSetting.KindNumber, Min = min, Max = max } : setting;

    private static OtherSetting WithChoices(OtherSetting setting, IReadOnlyList<string> choices) =>
        choices.Contains(setting.Value, StringComparer.OrdinalIgnoreCase) ? setting with { Kind = OtherSetting.KindChoice, Choices = choices } : setting;

    private static double? NumberOf(JsonObject known, string key) => known[key] is JsonValue value && value.TryGetValue(out double number) ? number : null;

    private static double? ParseNumber(string text) =>
        double.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double number) ? number : null;
}
