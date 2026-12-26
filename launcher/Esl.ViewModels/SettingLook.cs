using System.Globalization;
using System.Text.RegularExpressions;
using Esl.Core;

namespace Esl.ViewModels;

/// <summary>
/// How one field of an esl.settings.json is shown. The file only has a label, a help text and the raw values, so
/// the unit, the names of the choices and the step of the slider are taken out of these texts.
/// </summary>
internal sealed partial class SettingLook
{
    // More positions than this cannot be hit with a slider.
    private const int MaxSteps = 400;

    private static readonly double[] WholeSteps = { 100, 50, 10, 5, 2, 1 }, Steps = { 100, 50, 10, 5, 0.5, 0.1, 0.05, 0.01 };

    private static readonly Dictionary<string, string> Units = new()
    {
        ["Meter"] = "m", ["Prozent"] = "%", ["Sekunden"] = "s", ["Millisekunden"] = "ms",
    };

    // Values that our mods do not explain, or not in a few words.
    private static readonly Dictionary<string, string> Names = new()
    {
        ["top-left"] = "Links oben", ["top-right"] = "Rechts oben", ["middle-left"] = "Links Mitte", ["middle-right"] = "Rechts Mitte",
        ["bottom-left"] = "Links unten", ["bottom-right"] = "Rechts unten", ["classic"] = "Klassisch", ["world-map"] = "Wie auf der Weltkarte",
    };

    private readonly Dictionary<string, string> meanings = new();

    public SettingLook(SettingField field)
    {
        Label = field.Label;
        Help = field.Help;
        if (UnitPattern().Match(Label) is { Success: true } unit && field.Type is "int" or "float" && Units.TryGetValue(unit.Groups[1].Value, out string? sign))
        {
            Label = Label[..unit.Index];
            Unit = sign;
        }
        if (field.Type == "enum")
        {
            TakeMeanings(field.Values);
            Choices = field.Values.Select(v => new Choice(v, NameOf(v))).ToList();
            // An old file can hold a value that is not offered any more; it must not look empty.
            if (!field.Values.Contains(field.ValueText))
                Choices = Choices.Prepend(new Choice(field.ValueText, field.ValueText)).ToList();
        }
        if (field.Type is "int" or "float" && field is { Min: double min, Max: double max } && max > min)
            Step = StepOf(min, max, NumberOf(Settings.ToText(field.Default)) ?? min, field.Type == "int");
    }

    /// <summary>Without the unit in brackets.</summary>
    public string Label { get; }
    public string Unit { get; } = "";
    /// <summary>Without what the choices and the slider say themselves.</summary>
    public string Help { get; private set; }
    public IReadOnlyList<Choice> Choices { get; } = Array.Empty<Choice>();
    /// <summary>0: no slider.</summary>
    public double Step { get; }

    public string NameOf(string value) => Names.GetValueOrDefault(value) ?? Capital((meanings.GetValueOrDefault(value) ?? value).Split(',')[0]);

    /// <summary>What a value does, if its name does not say it.</summary>
    public string MeaningOf(string value) => meanings.TryGetValue(value, out string? meaning) && !meaning.Equals(NameOf(value), StringComparison.OrdinalIgnoreCase) ? $"{Capital(meaning)}." : "";

    public static double? NumberOf(string text) => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) ? number : null;

    public static string TextOf(double number) => Math.Round(number, 4).ToString(CultureInfo.InvariantCulture);

    /// <summary>Reads "near = nur um deine Wege, off = nur deine Wege." All values or none.</summary>
    private void TakeMeanings(IReadOnlyList<string> values)
    {
        List<(string Value, Match Place)> places = values.Select(v => (v, Regex.Match(Help, $@"(?<![\w-]){Regex.Escape(v)} = "))).OrderBy(p => p.Item2.Index).ToList();
        if (places.Count == 0 || places.Any(p => !p.Place.Success))
            return;
        string rest = Help[..places[0].Place.Index];
        for (int i = 0; i < places.Count; ++i)
        {
            int start = places[i].Place.Index + places[i].Place.Length;
            string text = i + 1 < places.Count ? Help[start..places[i + 1].Place.Index] : Help[start..];
            if (i + 1 == places.Count && text.IndexOf(". ", StringComparison.Ordinal) is > 0 and int end)
            {
                rest += text[(end + 2)..];
                text = text[..end];
            }
            meanings[places[i].Value] = text.Trim(' ', ',', ';', '.');
        }
        Help = rest.Trim();
    }

    // The default has to be one of the positions, else nobody could drag the slider back to it.
    private double StepOf(double min, double max, double normal, bool isWhole)
    {
        if (AllowedPattern().Match(Help) is { Success: true } allowed)
        {
            List<double> numbers = NumberPattern().Matches(allowed.Value).Select(m => double.Parse(m.Value, CultureInfo.InvariantCulture)).ToList();
            if (numbers.Count > 1 && numbers.Append(max).All(n => Fits(n - min, numbers[0])))
            {
                Help = Help.Remove(allowed.Index, allowed.Length).Trim();
                return numbers[0];
            }
        }
        double step = (isWhole ? WholeSteps : Steps).FirstOrDefault(s => s <= (max - min) / 10 && Fits(max - min, s) && Fits(normal - min, s));
        if (step == 0 && isWhole)
            step = 1;
        return step > 0 && (max - min) / step <= MaxSteps ? step : 0;
    }

    private static bool Fits(double length, double step) => Math.Abs(length / step - Math.Round(length / step)) < 1e-6;

    private static string Capital(string text) => text.Length > 0 ? char.ToUpper(text[0], CultureInfo.InvariantCulture) + text[1..] : text;

    [GeneratedRegex(@" \((\w+)\)$")]
    private static partial Regex UnitPattern();

    [GeneratedRegex(@"Erlaubt sind [\d, ]+ und \d+\.")]
    private static partial Regex AllowedPattern();

    [GeneratedRegex(@"\d+")]
    private static partial Regex NumberPattern();
}

/// <summary>The keys as they stand on a German keyboard.</summary>
internal static class KeyTexts
{
    private static readonly Dictionary<string, string> Names = new()
    {
        ["Insert"] = "Einfg", ["Delete"] = "Entf", ["Home"] = "Pos1", ["End"] = "Ende", ["PageUp"] = "Bild auf", ["PageDown"] = "Bild ab", ["Backspace"] = "Rücktaste",
    };

    public static string NameOf(string key) => Names.GetValueOrDefault(key, key);

    /// <summary>For a key that the mods do not take.</summary>
    public static string WhyNot(string key) =>
        $"{(key is "F1" or "F12" ? key : "Diese Taste")} geht hier nicht. Nimm F2 bis F11, Einfg, Entf, Pos1, Ende, Bild auf, Bild ab oder die Rücktaste.";
}
