using System.Globalization;
using System.Text.Json.Nodes;

namespace Esl.Core;

/// <summary>One line of a settings page (esl.settings.json) with its present value.</summary>
public sealed record SettingField(string File, string Key, string Type, string Label, string Help, JsonNode? Default, JsonNode? Value,
    double? Min, double? Max, IReadOnlyList<string> Values, bool Live, bool Advanced)
{
    public string ValueText => Settings.ToText(Value ?? Default);
}

/// <summary>Reads and changes the settings of a mod in a profile, so that nobody has to edit JSON.</summary>
public static class Settings
{
    // The names that the mods understand (ParseKeyName) without those they refuse for a menu key.
    private static readonly string[] Keys = Enumerable.Range(2, 23).Where(n => n != 12).Select(n => $"F{n}")
        .Concat(new[] { "Insert", "Delete", "Home", "End", "PageUp", "PageDown", "Backspace" }).ToArray();

    public static IReadOnlyList<string> KeyNames => Keys;

    public static string ToText(JsonNode? value) => value is JsonValue text && text.TryGetValue(out string? s) ? s : value?.ToJsonString() ?? "";

    public static List<SettingField> Read(Installation install, string profile, string mod)
    {
        Manifest manifest = ModStore.Require(install, mod);
        if (manifest.SettingsFile == null)
            return new List<SettingField>();
        JsonObject page = Documents.Require(SafeNames.Resolve(Path.Combine(install.ModsDirectory, mod), manifest.SettingsFile), "esl.settings");
        Dictionary<string, JsonObject?> files = new(StringComparer.OrdinalIgnoreCase);
        List<SettingField> fields = new();
        foreach (JsonObject field in page.Objects("fields"))
        {
            string file = field.Text("file");
            if (!files.TryGetValue(file, out JsonObject? values))
                files[file] = values = Documents.Read(ReadPath(install, profile, mod, file), null).Root;
            fields.Add(new SettingField(file, field.Text("key"), field.Text("type"), field.Object("label")!.Text("de"), field.Object("help")?.Text("de") ?? "",
                field["default"], values?[field.Text("key")], NumberOf(field, "min"), NumberOf(field, "max"), field.Texts("values"),
                field.Flag("live"), field.Flag("advanced")));
        }
        return fields;
    }

    /// <summary>Checks and saves one value. All other keys of the file stay. Returns the field with the new value.</summary>
    public static SettingField Set(Installation install, string profile, string mod, string key, string text)
    {
        Profiles.Require(install, profile);
        SettingField field = Read(install, profile, mod).FirstOrDefault(f => f.Key == key)
            ?? throw new EslException(ExitCode.Usage, $"Die Einstellung „{key}“ gibt es bei „{mod}“ nicht.");
        JsonNode value = Parse(field, text);
        Profiles.EnsureSettings(install, profile, mod);
        string path = SafeNames.Resolve(install.ConfigOf(profile, mod), field.File);
        using FileLock fileLock = FileLock.ForFile(path);
        Document current = Documents.Read(path, null);
        if (current.State == DocumentState.Damaged)
            Documents.KeepDamaged(path);
        if (current.Root?.Number("schema") > 1)
            throw new EslException(ExitCode.InternalError, $"„{field.File}“ stammt von einer neueren Version und wird nicht geändert.");
        JsonObject root = current.Root ?? NewFile(field.File, Read(install, profile, mod));
        root[key] = value;
        // These files are shared with the running mod: it counts changes by the revision, if there is one.
        if (root["revision"] != null)
            root["revision"] = root.Number("revision") + 1;
        CheckKnownFile(field.File, root);
        Files.WriteAtomic(path, Documents.ToBytes(root));
        return field with { Value = value.DeepClone() };
    }

    // loot_menu.json has a schema with needed keys, so a new one gets all defaults.
    private static JsonObject NewFile(string file, List<SettingField> fields)
    {
        JsonObject root = new();
        if (file != "loot_menu.json")
            return root;
        root["schema"] = 1;
        foreach (SettingField field in fields.Where(f => f.File == file))
            root[field.Key] = field.Default?.DeepClone();
        return root;
    }

    private static string ReadPath(Installation install, string profile, string mod, string file)
    {
        string own = install.ConfigOf(profile, mod);
        return SafeNames.Resolve(Directory.Exists(own) ? own : install.ConfigOf(Installation.TemplateFolder, mod), file);
    }

    // Some files have a schema of their own; a value that breaks it would switch the mod off.
    private static void CheckKnownFile(string file, JsonObject root)
    {
        string name = Path.GetFileNameWithoutExtension(file);
        if (name is not ("loot_menu" or "loot_server_settings"))
            return;
        List<string> problems = Schemas.Validate(name, root);
        if (problems.Count > 0)
            throw new EslException(ExitCode.Usage, $"Nicht gespeichert, die Angaben sind ungültig. {string.Join(" ", problems)}");
    }

    private static double? NumberOf(JsonObject field, string key) =>
        field[key] is JsonValue value && value.TryGetValue(out double number) ? number : null;

    private static JsonNode Parse(SettingField field, string text)
    {
        string trimmed = text.Trim();
        switch (field.Type)
        {
            case "bool":
                return trimmed.ToLowerInvariant() switch
                {
                    "true" or "an" or "ja" or "1" => JsonValue.Create(true),
                    "false" or "aus" or "nein" or "0" => JsonValue.Create(false),
                    _ => throw Refuse("„an“ oder „aus“"),
                };
            case "int":
                if (!long.TryParse(trimmed, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long whole))
                    throw Refuse("eine ganze Zahl");
                CheckRange(whole);
                return JsonValue.Create(whole);
            case "float":
                if (!double.TryParse(trimmed.Replace(',', '.'), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double number) || !double.IsFinite(number))
                    throw Refuse("eine Zahl");
                CheckRange(number);
                // "6.0" stays recognisable as a decimal number.
                return JsonNode.Parse(number == Math.Floor(number) ? number.ToString("0.0", CultureInfo.InvariantCulture) : number.ToString("R", CultureInfo.InvariantCulture))!;
            case "enum":
                return JsonValue.Create(field.Values.FirstOrDefault(v => v.Equals(trimmed, StringComparison.OrdinalIgnoreCase))
                    ?? throw Refuse("eins von: " + string.Join(", ", field.Values)));
            case "key":
                return JsonValue.Create(Keys.FirstOrDefault(k => k.Equals(trimmed, StringComparison.OrdinalIgnoreCase))
                    ?? throw Refuse("eine Taste: " + string.Join(", ", Keys)));
            default:
                return JsonValue.Create(text);
        }

        void CheckRange(double number)
        {
            if (number < field.Min || number > field.Max)
                throw Refuse(string.Create(CultureInfo.InvariantCulture, $"ein Wert von {field.Min} bis {field.Max}"));
        }

        EslException Refuse(string expected) => new(ExitCode.Usage, $"„{field.Label}“: „{text}“ geht nicht. Erwartet wird {expected}.");
    }
}
