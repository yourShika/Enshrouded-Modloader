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
    private const string MenuFile = "loot_menu.json";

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
            {
                Document document = Documents.Read(ReadPath(install, profile, mod, file), null, Documents.MaxSharedBytes);
                files[file] = values = document.State == DocumentState.Missing && file == MenuFile && LegacyMenuKey(install) is string key
                    ? new JsonObject { ["menu_key"] = key }
                    : document.State == DocumentState.Missing && mod == ServerPermissions.ModId && file == ServerPermissions.FileName ? ServerPermissions.Defaults(install) : document.Root;
            }
            SettingField read = new(file, field.Text("key"), field.Text("type"), field.Object("label")!.Text("de"), field.Object("help")?.Text("de") ?? "",
                field["default"], ValueOf(mod, field, values), NumberOf(field, "min"), NumberOf(field, "max"), field.Texts("values"),
                field.Flag("live"), field.Flag("advanced"));
            fields.Add(mod == ServerPermissions.ModId ? ServerPermissions.InPlainWords(read) : read);
        }
        return fields;
    }

    /// <summary>
    /// Names the other fields for a key of the enabled mods that have the same key as this one, or is empty.
    /// Two mods may share a key, but both react to it then.
    /// </summary>
    public static string SameKeyNote(Installation install, string profile, string mod, SettingField field)
    {
        IReadOnlySet<string> enabled = Profiles.Require(install, profile).EnabledMods;
        if (field.Type != "key" || !enabled.Contains(mod))
            return "";
        List<string> others = new();
        foreach (ModCandidate other in ModStore.Load(install).Where(m => m.Id != mod && m.Manifest?.SettingsFile != null && enabled.Contains(m.Id)))
        {
            try
            {
                others.AddRange(SameKey(Read(install, profile, other.Id), field.ValueText).Select(f => $"„{f.Label}“ ({other.Manifest!.Name})"));
            }
            catch (EslException)
            {
                // The page of another mod is damaged: that is shown there and says nothing about this value.
            }
        }
        return others.Count == 0 ? "" : $"{field.ValueText} ist auch die Taste für {string.Join(" und ", others)}. Ein Druck löst beides aus.";
    }

    /// <summary>Checks and saves one value. All other keys of the file stay. Returns the field with the new value.</summary>
    public static SettingField Set(Installation install, string profile, string mod, string key, string text)
    {
        Profiles.Require(install, profile);
        List<SettingField> fields = Read(install, profile, mod);
        SettingField field = fields.FirstOrDefault(f => f.Key == key)
            ?? throw new EslException(ExitCode.Usage, $"Die Einstellung „{key}“ gibt es bei „{mod}“ nicht.");
        JsonNode value = Parse(field, text);
        // The mod would quietly take another key for one of them.
        if (field.Type == "key" && SameKey(fields.Where(f => f.Key != key), ToText(value)).FirstOrDefault() is SettingField taken)
            throw new EslException(ExitCode.Usage, $"„{field.Label}“: {ToText(value)} ist schon die Taste für „{taken.Label}“. Bitte eine andere wählen.");
        if (mod == ServerPermissions.ModId && field.File == ServerPermissions.FileName)
        {
            new ServerPermissions(install, profile).SetValue(key, value.DeepClone());
            return field with { Value = value };
        }
        Profiles.EnsureSettings(install, profile, mod);
        string path = SafeNames.Resolve(install.ConfigOf(profile, mod), field.File);
        using FileLock fileLock = FileLock.ForFile(path);
        Document current = Documents.Read(path, null, Documents.MaxSharedBytes);
        if (current.State == DocumentState.Damaged)
            Documents.KeepDamaged(path);
        if (current.Root?.Number("schema") > 1)
            throw new EslException(ExitCode.InternalError, $"„{field.File}“ stammt von einer neueren Version und wird nicht geändert.");
        JsonObject root = current.Root ?? NewFile(field.File, Read(install, profile, mod));
        root[key] = value;
        // These files are shared with the running mod: it counts changes by the revision, if there is one.
        if (root["revision"] != null)
            root["revision"] = root.Number("revision") + 1;
        Documents.CheckSize(path, root);
        Documents.Write(path, field.File == MenuFile ? "loot_menu" : null, root);
        return field with { Value = value.DeepClone() };
    }

    /// <summary>
    /// The key of the loot menu in Minimap Plus 1.0.0, or null for the default. Loot Magnet takes it over when
    /// it creates the file (LegacyKey in its menu_config.cpp), so a file from here must have it as well.
    /// </summary>
    private static string? LegacyMenuKey(Installation install)
    {
        JsonObject? minimap = Documents.Read(Path.Combine(install.Root, ForeignScanner.ShroudtopiaConfig), null, Documents.MaxSharedBytes).Root?.Object("mods")?.Object("minimap_mod");
        string? loot = KeyOf(minimap?.Text("loot_menu_key")), toggle = KeyOf(minimap?.Text("toggle_key"));
        // F9 was the minimap's own key then.
        return loot != null && loot != toggle ? loot : toggle == "F9" ? "F8" : null;
    }

    /// <summary>The name as we write it, for the spellings that the mods accept; null for any other key.</summary>
    private static string? KeyOf(string? name)
    {
        string plain = string.Concat((name ?? "").Where(char.IsAsciiLetterOrDigit)).ToLowerInvariant();
        plain = plain switch { "ins" => "insert", "del" => "delete", "pgup" => "pageup", "pgdn" => "pagedown", _ => plain };
        return Keys.FirstOrDefault(k => k.Equals(plain, StringComparison.OrdinalIgnoreCase));
    }

    private static IEnumerable<SettingField> SameKey(IEnumerable<SettingField> fields, string key) =>
        fields.Where(f => f.Type == "key" && KeyOf(f.ValueText) == key);

    // The value that counts in the mod. Loot Magnet 1.0.0 had only corpse_delay_s; without the new key a value
    // above 1 is the extra delay (ExtraDelayFrom in its loot_settings.h, and nothing above the maximum).
    private static JsonNode? ValueOf(string mod, JsonObject field, JsonObject? values)
    {
        JsonNode? value = values?[field.Text("key")];
        if (mod == "loot_mod" && field.Text("key") == "extra_corpse_delay_s" && values != null && NumberOf(values, "extra_corpse_delay_s") == null
            && NumberOf(values, "corpse_delay_s") is double old && old > 1)
            return old > NumberOf(field, "max") ? field["max"] : values["corpse_delay_s"];
        return value;
    }

    // This file has a schema with needed keys, so a new one gets the values that are shown.
    private static JsonObject NewFile(string file, List<SettingField> fields)
    {
        JsonObject root = new();
        if (file != MenuFile)
            return root;
        root["schema"] = 1;
        foreach (SettingField field in fields.Where(f => f.File == file))
            root[field.Key] = (field.Value ?? field.Default)?.DeepClone();
        return root;
    }

    private static string ReadPath(Installation install, string profile, string mod, string file)
    {
        string own = install.ConfigOf(profile, mod);
        return SafeNames.Resolve(Directory.Exists(own) ? own : install.ConfigOf(Installation.TemplateFolder, mod), file);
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
