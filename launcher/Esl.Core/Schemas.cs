using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Esl.Core;

/// <summary>
/// Checks a document against the frozen JSON schemas. Only the keywords that these schemas use are
/// supported; an unknown keyword is an error in this program, not in the document.
/// </summary>
public static class Schemas
{
    private static readonly Dictionary<string, JsonElement> Cache = new();
    private static readonly Dictionary<string, Regex> Patterns = new();
    private static readonly HashSet<string> KnownKeywords = new()
    {
        "$schema", "title", "type", "enum", "pattern", "minLength", "maxLength", "minimum", "maximum", "required",
        "properties", "additionalProperties", "propertyNames", "items", "minItems", "maxItems",
    };

    /// <summary>Problems in German, empty if the document is valid. Name: file name without ".schema.json".</summary>
    public static List<string> Validate(string schemaName, JsonNode? document)
    {
        using JsonDocument parsed = JsonDocument.Parse(document?.ToJsonString() ?? "null");
        List<string> problems = new();
        Check(Get(schemaName), parsed.RootElement, "", problems);
        return problems;
    }

    private static JsonElement Get(string name)
    {
        lock (Cache)
        {
            if (!Cache.TryGetValue(name, out JsonElement schema))
            {
                using Stream stream = typeof(Schemas).Assembly.GetManifestResourceStream($"schema/{name}.schema.json")
                    ?? throw new InvalidOperationException($"unknown schema {name}");
                using JsonDocument document = JsonDocument.Parse(stream);
                Cache[name] = schema = document.RootElement.Clone();
            }
            return schema;
        }
    }

    private static void Check(JsonElement schema, JsonElement value, string path, List<string> problems)
    {
        string where = path.Length == 0 ? "Die Datei" : $"„{path}“";
        foreach (JsonProperty keyword in schema.EnumerateObject())
        {
            if (!KnownKeywords.Contains(keyword.Name))
                throw new InvalidOperationException($"unsupported schema keyword {keyword.Name}");
        }
        if (schema.TryGetProperty("type", out JsonElement type) && !HasType(value, type.GetString()!))
        {
            problems.Add($"{where} hat die falsche Art (erwartet: {TypeName(type.GetString()!)}).");
            return;
        }
        if (schema.TryGetProperty("enum", out JsonElement allowed)
            && !allowed.EnumerateArray().Any(a => value.ValueKind == JsonValueKind.String && a.GetString() == value.GetString()))
        {
            problems.Add($"{where} hat einen unbekannten Wert (erlaubt: {string.Join(", ", allowed.EnumerateArray().Select(a => $"„{a}“"))}).");
        }
        switch (value.ValueKind)
        {
            case JsonValueKind.String:
                CheckString(schema, value.GetString()!, where, problems);
                break;
            case JsonValueKind.Number:
                CheckRange(schema, value.GetDouble(), "minimum", "maximum", where, "der Wert", problems);
                break;
            case JsonValueKind.Array:
                CheckRange(schema, value.GetArrayLength(), "minItems", "maxItems", where, "die Anzahl", problems);
                if (schema.TryGetProperty("items", out JsonElement items))
                {
                    int index = 0;
                    foreach (JsonElement item in value.EnumerateArray())
                        Check(items, item, $"{path}[{index++}]", problems);
                }
                break;
            case JsonValueKind.Object:
                CheckObject(schema, value, path, where, problems);
                break;
        }
    }

    private static void CheckObject(JsonElement schema, JsonElement value, string path, string where, List<string> problems)
    {
        if (schema.TryGetProperty("required", out JsonElement required))
        {
            foreach (JsonElement name in required.EnumerateArray())
            {
                if (!value.TryGetProperty(name.GetString()!, out _))
                    problems.Add($"{where}: „{name.GetString()}“ fehlt.");
            }
        }
        bool hasProperties = schema.TryGetProperty("properties", out JsonElement properties);
        bool hasAdditional = schema.TryGetProperty("additionalProperties", out JsonElement additional);
        bool hasNames = schema.TryGetProperty("propertyNames", out JsonElement names);
        foreach (JsonProperty member in value.EnumerateObject())
        {
            string memberPath = path.Length == 0 ? member.Name : $"{path}.{member.Name}";
            if (hasNames)
            {
                List<string> nameProblems = new();
                CheckString(names, member.Name, "", nameProblems);
                if (nameProblems.Count > 0)
                    problems.Add($"{where}: Der Eintrag „{member.Name}“ hat keinen zulässigen Namen.");
            }
            if (hasProperties && properties.TryGetProperty(member.Name, out JsonElement memberSchema))
                Check(memberSchema, member.Value, memberPath, problems);
            else if (hasAdditional && additional.ValueKind == JsonValueKind.Object)
                Check(additional, member.Value, memberPath, problems);
        }
    }

    private static void CheckString(JsonElement schema, string text, string where, List<string> problems)
    {
        if (schema.TryGetProperty("pattern", out JsonElement pattern) && !GetPattern(pattern.GetString()!).IsMatch(text))
            problems.Add($"{where} hat keine zulässige Form: „{text}“.");
        CheckRange(schema, text.Length, "minLength", "maxLength", where, "die Länge", problems);
    }

    private static void CheckRange(JsonElement schema, double value, string minimum, string maximum, string where, string what, List<string> problems)
    {
        bool tooSmall = schema.TryGetProperty(minimum, out JsonElement low) && value < low.GetDouble();
        bool tooBig = schema.TryGetProperty(maximum, out JsonElement high) && value > high.GetDouble();
        if (tooSmall)
            problems.Add($"{where}: {what} ist zu klein (mindestens {low}).");
        if (tooBig)
            problems.Add($"{where}: {what} ist zu groß (höchstens {high}).");
    }

    // "$" also matches before a final line break in .NET. The schemas mean the real end.
    private static Regex GetPattern(string pattern)
    {
        lock (Patterns)
        {
            if (!Patterns.TryGetValue(pattern, out Regex? regex))
                Patterns[pattern] = regex = new Regex(pattern.Replace("$", @"\z"), RegexOptions.CultureInvariant);
            return regex;
        }
    }

    private static bool HasType(JsonElement value, string type) => type switch
    {
        "object" => value.ValueKind == JsonValueKind.Object,
        "array" => value.ValueKind == JsonValueKind.Array,
        "string" => value.ValueKind == JsonValueKind.String,
        "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
        "integer" => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _),
        "number" => value.ValueKind == JsonValueKind.Number,
        _ => throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"unsupported type {type}")),
    };

    private static string TypeName(string type) => type switch
    {
        "object" => "Objekt",
        "array" => "Liste",
        "string" => "Text",
        "boolean" => "true oder false",
        "integer" => "ganze Zahl",
        _ => "Zahl",
    };
}
