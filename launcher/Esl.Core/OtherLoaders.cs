using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Esl.Core;

/// <summary>
/// Another loader, or something else that was found in the game folder. IsOn: it starts and loads mods. Note: why it
/// does not start or cannot be switched.
/// </summary>
public sealed record OtherLoader(string Id, string Name, bool IsOn, bool CanSwitch, string Note, IReadOnlyList<OtherMod> Mods)
{
    /// <summary>What it is, in one sentence. Can be empty.</summary>
    public string About { get; init; } = "";

    /// <summary>What it does to the game files. The user has to know that before switching it on.</summary>
    public string Warning { get; init; } = "";

    /// <summary>Settings of the loader itself.</summary>
    public IReadOnlyList<OtherSetting> Settings { get; init; } = Array.Empty<OtherSetting>();

    /// <summary>False for traces of others: unknown files and game files that were changed.</summary>
    public bool IsProgram { get; init; } = true;
}

/// <summary>A mod of another loader. Id: the name of its folder. IsOn: its loader takes it along when the loader itself is on.</summary>
public sealed record OtherMod(string Id, string Name, string Version, string Description, bool IsOn, bool CanSwitch, string Note, IReadOnlyList<OtherSetting> Settings);

/// <summary>One value in a file of another loader or mod. File: relative to the game folder. A switch has the value "true" or "false".</summary>
public sealed record OtherSetting(string File, string Section, string Key, string Kind, string Value, string Help, IReadOnlyList<string> Choices)
{
    public const string KindBool = "bool", KindNumber = "number", KindText = "text", KindChoice = "choice";

    /// <summary>The name for the user. It is the key if nobody has given it a better one.</summary>
    public string Label { get; init; } = Key;

    /// <summary>The value as it stands in the file. A switch can be "on" or "1" there.</summary>
    public string Written { get; init; } = Value;

    /// <summary>What the user sees for each of the choices.</summary>
    public IReadOnlyList<string> ChoiceNames { get; init; } = Choices;

    public double? Min { get; init; }
    public double? Max { get; init; }
    public bool IsWhole { get; init; }
}

/// <summary>
/// Shows other loaders with their mods and settings, and changes them when the user asks for it. Every change
/// needs a stopped game, makes a backup and can be taken back.
/// </summary>
public static class OtherLoaders
{
    public const string Shroudtopia = "shroudtopia";
    public const string Greeneye = "greeneye";

    private const string ModFile = "mod.json";
    private const string AutolootCoop = "autolootcoop";

    private static readonly IReadOnlyList<string> NoChoices = Array.Empty<string>();

    public static IReadOnlyList<OtherLoader> Read(Installation install) => Read(install, ForeignScanner.Scan(install));

    /// <summary>For a caller that has the report already.</summary>
    public static IReadOnlyList<OtherLoader> Read(Installation install, ForeignReport report)
    {
        Dictionary<string, JsonObject> known = ForeignScanner.BuiltInRules().Objects("entries").ToDictionary(e => e.Text("id"));
        List<OtherLoader> loaders = new();
        foreach (ForeignHit hit in report.Hits.Where(h => h.Meaning == "loader" || report.StartFiles.ContainsKey(h.Id)))
        {
            string about = known.GetValueOrDefault(hit.Id)?.Object("about")?.Text("de") ?? "";
            loaders.Add(hit.Id == Shroudtopia ? ReadShroudtopia(install, report, about) : ReadOther(install, report, hit, about));
        }
        // ShroudForge brings EML along in its own files, so EML is none of its own there.
        if (loaders.Any(l => l.Id == "shroudforge"))
            loaders.RemoveAll(l => l is { Id: "eml", IsOn: false, CanSwitch: false });
        // Another loader has put its own winmm.dll in place of the one that started it, or it was deleted.
        if (loaders.All(l => l.Id != Shroudtopia) && File.Exists(Path.Combine(install.Root, "shroudtopia.dll")))
            loaders.Add(ReadShroudtopia(install, report, known[Shroudtopia].Object("about")!.Text("de")));
        // Its mods do nothing without the loader. They are shown, because the user has them.
        if (loaders.All(l => l.Id != Greeneye) && GreeneyeMods(install, report) is { Count: > 0 } left)
            loaders.Add(new OtherLoader(Greeneye, known[Greeneye].Text("name"), false, false, "Seine Startdatei „dbgcore.dll“ fehlt. Er startet also nicht.", left) { About = known[Greeneye].Object("about")!.Text("de") });

        HashSet<string> shown = loaders.SelectMany(l => l.Mods.Select(m => $"{FolderOf(l.Id)}/{m.Id}/{ModFile}")).ToHashSet(StringComparer.OrdinalIgnoreCase);
        loaders.AddRange(report.Hits.Where(h => h.Meaning != "loader" && loaders.All(l => l.Id != h.Id) && !shown.Contains(h.File))
            .Select(h => new OtherLoader(h.Id, h.Name, h.Active, false, h.Active || h.Meaning == "data" ? h.Remedy : "", NoMods) { IsProgram = h.Meaning != "data" }));
        // Not if a loader without a file of its own stands for it: then its note says so.
        loaders.AddRange(report.UnknownProxies.Where(p => !report.StartFiles.Values.Any(f => f is { Live.Count: 0, Off.Count: 0 } && f.Unclear.Contains(p)))
            .Select(p => new OtherLoader(p, $"Unbekannte Datei „{p}“", true, false, $"Sie startet mit {(install.Side == Side.Server ? "dem Server" : "dem Spiel")} und gehört einem Programm, das ESL Loader nicht kennt. ESL Loader ändert sie nicht.", NoMods) { IsProgram = false }));
        return loaders;
    }

    private static readonly IReadOnlyList<OtherMod> NoMods = Array.Empty<OtherMod>();

    public static void SwitchLoader(Installation install, string loader, bool on)
    {
        using Operation operation = Operation.Begin(install);
        OtherLoader present = Require(install, loader);
        if (present.IsOn == on)
            return;
        if (!present.CanSwitch)
            throw new EslException(ExitCode.Usage, $"„{present.Name}“ kann hier nicht umgeschaltet werden. {present.Note}");
        if (loader == Shroudtopia)
        {
            Apply(install, SwitchTitle(present.Name, on), ForeignEdits.ShroudtopiaActive(install, on));
            return;
        }
        StartFiles files = ForeignScanner.Scan(install).StartFiles[loader];
        Apply(install, SwitchTitle(present.Name, on), (on ? files.Off : files.Live).Select(f => Rename(f, on)).ToArray());
    }

    public static void SwitchMod(Installation install, string loader, string mod, bool on)
    {
        using Operation operation = Operation.Begin(install);
        OtherMod present = RequireMod(install, loader, mod);
        if (present.IsOn == on)
            return;
        if (!present.CanSwitch)
            throw new EslException(ExitCode.Usage, $"„{present.Name}“ kann hier nicht umgeschaltet werden. {present.Note}");
        string file = $"{FolderOf(loader)}/{present.Id}/{ModFile}";
        if (loader == Greeneye)
        {
            Apply(install, SwitchTitle(present.Name, on), ForeignEdits.JsonChange(install, file, new[] { "enabled" }, on ? "true" : "false"));
            return;
        }
        // Shroudtopia loads the DLL of every folder with a mod.json, whatever its own switch for the mod says. It
        // skips a folder without one (0x180003F6B to 0x180003F72 in the 0.1.1 DLL).
        List<ForeignChange> changes = new() { Rename(on ? file + ForeignScanner.OffSuffix : file, on) };
        string id = IdOf(ReadManifest(install, loader, present.Id), present.Id);
        if (on && ConfigOf(install).Root?.Object("mods")?.Object(id)?.Flag("active", fallback: true) == false)
            changes.Add(ForeignEdits.JsonChange(install, ForeignScanner.ShroudtopiaConfig, new[] { "mods", id, "active" }, "true"));
        Apply(install, SwitchTitle(present.Name, on), changes.ToArray());
    }

    /// <summary>
    /// Writes one value of a mod, or of the loader itself if mod is empty. setting names it; what counts is the file
    /// as it is now.
    /// </summary>
    public static void Set(Installation install, string loader, string mod, OtherSetting setting, string value)
    {
        using Operation operation = Operation.Begin(install);
        OtherLoader owner = Require(install, loader);
        OtherMod? part = mod.Length == 0 ? null : RequireMod(install, loader, mod);
        string name = part?.Name ?? owner.Name;
        OtherSetting present = (part?.Settings ?? owner.Settings).FirstOrDefault(s => s.File == setting.File && s.Section == setting.Section && s.Key == setting.Key)
            ?? throw new EslException(ExitCode.Usage, $"Die Einstellung „{setting.Key}“ gibt es bei „{name}“ nicht mehr.");
        string text = ToWritten(present, value);
        if (text == present.Written)
            return;
        string title = $"{name}: „{present.Label}“ geändert";
        if (!IsIni(present.File))
        {
            string[] key = part == null ? new[] { present.Key } : new[] { "mods", IdOf(ReadManifest(install, loader, part.Id), part.Id), present.Key };
            string raw = present.Kind is OtherSetting.KindText or OtherSetting.KindChoice ? JsonSerializer.Serialize(text, Documents.Format) : text;
            Apply(install, title, ForeignEdits.JsonChange(install, present.File, key, raw));
            return;
        }
        byte[] data = IniEdit.Set(Files.ReadAll(SafeNames.Resolve(install.Root, present.File)), present.Section, present.Key, text);
        Apply(install, title, new ForeignChange(present.File, "value") { Data = data, Key = new[] { present.Section, present.Key } });
    }

    /// <summary>True if a change of foreign files was made and not yet taken back.</summary>
    public static bool CanUndo(Installation install) => LastChange(install) != null;

    /// <summary>What was changed last, for example „Shroudtopia ausgeschaltet“; null if there is nothing to take back.</summary>
    public static string? LastChange(Installation install) => ForeignEdits.LastChange(install);

    /// <summary>Why the last change cannot be taken back now; empty if it can.</summary>
    public static string UndoProblem(Installation install) => ForeignEdits.UndoProblem(install);

    /// <summary>Takes the last change back, all of it or nothing, and returns the restored files.</summary>
    public static List<string> Undo(Installation install) => ForeignEdits.Undo(install);

    /// <summary>Keeps the files as they are and drops the last change from the list of those that can be taken back.</summary>
    public static void Forget(Installation install) => ForeignEdits.Forget(install);

    private static OtherLoader ReadShroudtopia(Installation install, ForeignReport report, string about)
    {
        Document config = ConfigOf(install);
        string? owner = report.Owners.GetValueOrDefault("winmm.dll");
        string problem = !File.Exists(Path.Combine(install.Root, "shroudtopia.dll")) ? "„shroudtopia.dll“ fehlt. Er startet also nicht."
            : !File.Exists(Path.Combine(install.Root, "winmm.dll")) ? "Seine Startdatei „winmm.dll“ fehlt. Er startet also nicht."
            : owner != "Shroudtopia" ? $"Seine Startdatei „winmm.dll“ gehört jetzt {(owner == null ? "einem anderen Programm" : $"zu {owner}")}. Er startet also nicht. Installiere Shroudtopia neu, wenn du es wieder benutzen willst."
            : config.State == DocumentState.Damaged ? "„shroudtopia.json“ ist beschädigt. ESL Loader ändert die Datei deshalb nicht." : "";
        return new OtherLoader(Shroudtopia, "Shroudtopia", ForeignScanner.IsShroudtopiaActive(install.Root), problem.Length == 0, problem,
            ReadMods(install, Shroudtopia, folder => ShroudtopiaMod(install, report, config.Root, folder)))
        {
            About = about, Settings = JsonSettings(config.Root, Shroudtopia),
        };
    }

    private static OtherLoader ReadOther(Installation install, ForeignReport report, ForeignHit hit, string about)
    {
        StartFiles files = report.StartFiles.GetValueOrDefault(hit.Id) ?? new StartFiles(Array.Empty<string>(), Array.Empty<string>(), new[] { hit.File }, null, null);
        bool isOn = files.MayStart;
        string? taken = isOn ? null : files.Off.Select(LiveName).FirstOrDefault(f => File.Exists(Files.Join(install.Root, f))
            // Ours may be renamed at the moment, but the name stays ours.
            || (f == Installation.ProxyName && Proxy.StateOf(install) == ProxyState.Off));
        string problem = files.Missing != null ? $"„{files.Missing}“ fehlt. Ohne diese Datei startet {hit.Name} nicht."
            : files.Chained != null && files.Live.Count == 0 ? $"ESL Loader startet „{files.Chained}“ mit, weil es so in „dinput8-chain.ini“ steht. Zum Ausschalten lösche dort die Zeile."
            : isOn && files.Live.Count == 0 ? "Seine Startdatei ist hier nicht sicher zu erkennen. ESL Loader kann ihn deshalb nicht umschalten."
            : taken == Installation.ProxyName && Proxy.StateOf(install) != ProxyState.Foreign ? $"„{taken}“ gehört jetzt dem ESL Loader. Beide zusammen gehen hier nicht: Entferne erst den ESL Loader unter „Hilfe“, wenn du {hit.Name} benutzen willst."
            : taken != null ? $"„{taken}“ gehört inzwischen einem anderen Programm. Deshalb lässt sich {hit.Name} nicht wieder einschalten." : "";
        return new OtherLoader(hit.Id, hit.Name, isOn, problem.Length == 0, Join(problem, hit.Id == AutolootCoop && isOn ? AutolootCoopProblem(install.Root) : ""),
            hit.Id == Greeneye ? GreeneyeMods(install, report) : NoMods)
        {
            About = about, Warning = GameFilesWarning(install, hit),
            Settings = hit.Id == AutolootCoop ? IniSettings(install, "", "AutolootCoop.ini", AutolootCoop) : Array.Empty<OtherSetting>(),
        };
    }

    // Measured with EML 0.2.0 on the server: both files are other ones after a start without any mod, and with the .bak
    // back in place the second stays changed. ShroudForge contains EML.
    private static string GameFilesWarning(Installation install, ForeignHit hit)
    {
        if (hit.Id is not ("eml" or "shroudforge"))
            return "";
        string data = Path.GetFileNameWithoutExtension(install.ExePath) + ".kfc";
        return $"{hit.Name} {(hit.Id == "eml" ? "ändert" : "kann")} beim Start die Dateien „{data}“ und „{data}_resources“{(hit.Id == "eml" ? ", auch ohne Mods" : " ändern")}. "
            + "Ausschalten macht das nicht rückgängig, und die „.bak“-Datei zurückzukopieren reicht nicht. Zurück zum Original soll die Dateiprüfung in Steam führen; getestet haben wir das nicht.";
    }

    /// <summary>It writes into its own log if it does not know the game version. The last start counts.</summary>
    private static string AutolootCoopProblem(string root)
    {
        string path = Path.Combine(root, "AutolootCoop.log");
        try
        {
            string log = File.Exists(path) ? Encoding.Latin1.GetString(Files.ReadAll(path)) : "";
            return log.LastIndexOf("game version does not match", StringComparison.Ordinal) <= log.LastIndexOf(" (plugin) ", StringComparison.Ordinal) ? ""
                : "Beim letzten Start hat AutolootCoop gemeldet, dass es nicht zu dieser Version des Spiels passt. Dann sammelt es nichts ein.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return "";
        }
    }

    // --- mods ---

    private static List<OtherMod> GreeneyeMods(Installation install, ForeignReport report) => ReadMods(install, Greeneye, folder =>
    {
        Document manifest = Documents.Read(Path.Combine(install.Root, Greeneye, folder, ModFile), null);
        if (manifest.State == DocumentState.Missing)
            return null;
        bool isOn = manifest.Root?.Flag("enabled", fallback: true) ?? true;
        string problem = manifest.State == DocumentState.Damaged ? "„mod.json“ ist nicht lesbar." : NameProblem($"{Greeneye}/{folder}/{ModFile}");
        return Describe(manifest.Root, folder) with
        {
            IsOn = isOn, CanSwitch = problem.Length == 0, Note = Join(problem, SameWork(report, $"{Greeneye}/{folder}/{ModFile}")), Settings = IniSettings(install, $"{Greeneye}/{folder}/", "*.ini", $"{Greeneye}/{folder}"),
        };
    });

    private static OtherMod? ShroudtopiaMod(Installation install, ForeignReport report, JsonObject? config, string folder)
    {
        string path = Path.Combine(install.Root, FolderOf(Shroudtopia), folder);
        bool isOn = File.Exists(Path.Combine(path, ModFile));
        // Other loaders keep their mods in the same folder. Shroudtopia only takes those with a DLL.
        if ((!isOn && !File.Exists(Path.Combine(path, ModFile + ForeignScanner.OffSuffix))) || !Directory.EnumerateFiles(path, "*.dll").Any())
            return null;
        JsonObject? manifest = ReadManifest(install, Shroudtopia, folder);
        string id = IdOf(manifest, folder);
        JsonObject? values = config?.Object("mods")?.Object(id);
        string file = $"{FolderOf(Shroudtopia)}/{folder}/{ModFile}";
        string problem = manifest == null ? "„mod.json“ ist nicht lesbar." : "";
        string unnamed = NameProblem(file);
        string idle = isOn && values?.Flag("active", fallback: true) == false
            ? "In „shroudtopia.json“ steht sie auf inaktiv und tut deshalb nichts. Schalte sie hier aus und wieder ein, dann ist sie aktiv." : "";
        return Describe(manifest, folder) with
        {
            IsOn = isOn, CanSwitch = unnamed.Length == 0,
            Note = Join(problem, unnamed, OwnCopy(install, id, isOn && ForeignScanner.IsShroudtopiaActive(install.Root)), idle, SameWork(report, file)),
            Settings = JsonSettings(values, $"{Shroudtopia}/{id}", OwnPage(install, id)),
        };
    }

    private static string OwnCopy(Installation install, string id, bool isLoadedThere)
    {
        bool isOurs = ModeSwitch.Read(install).On && Profiles.Active(install) is Profile profile
            && ModStore.Load(install).Any(c => c.Manifest is Manifest own && (own.Id == id || own.Replaces.Contains(id)) && profile.IsEnabled(own.Id));
        return !isOurs ? ""
            : isLoadedThere ? "Sie ist auch im ESL Loader eingeschaltet. Dort startet sie nicht, solange sie hier an ist. Schalte sie hier aus."
            : "Im ESL Loader ist sie schon eingeschaltet. Hier brauchst du sie nicht.";
    }

    // Said only if its loader starts: until then it takes nothing away from our mods.
    private static string SameWork(ForeignReport report, string file) =>
        report.Hits.FirstOrDefault(h => h.Active && h.File.Equals(file, StringComparison.OrdinalIgnoreCase))?.Remedy ?? "";

    /// <summary>The settings page of our own edition of this mod: it explains the same keys in German.</summary>
    private static List<SettingField> OwnPage(Installation install, string id)
    {
        try
        {
            return ModStore.Load(install).FirstOrDefault(c => c.Manifest?.SettingsFile != null && (c.Id == id || c.Manifest.Replaces.Contains(id))) is ModCandidate own
                ? Settings.Read(install, Installation.TemplateFolder, own.Id) : new List<SettingField>();
        }
        catch (EslException)
        {
            // It only helps to read the other one.
            return new List<SettingField>();
        }
    }

    private static List<OtherMod> ReadMods(Installation install, string loader, Func<string, OtherMod?> read)
    {
        string folder = Path.Combine(install.Root, FolderOf(loader));
        return !Directory.Exists(folder) ? new List<OtherMod>()
            : Directory.EnumerateDirectories(folder).Select(d => Path.GetFileName(d)!).Order(StringComparer.OrdinalIgnoreCase).Select(read).OfType<OtherMod>().ToList();
    }

    private static OtherMod Describe(JsonObject? manifest, string folder) =>
        new(folder, manifest?.Text("name") is { Length: > 0 } name ? name : folder, manifest?.Text("version") ?? "", manifest?.Text("description") ?? "", false, false, "", Array.Empty<OtherSetting>());

    /// <summary>The mod.json of a mod that is on or off, or null if it is missing or damaged.</summary>
    private static JsonObject? ReadManifest(Installation install, string loader, string folder)
    {
        string path = Path.Combine(install.Root, FolderOf(loader), folder, ModFile);
        return Documents.Read(File.Exists(path) ? path : path + ForeignScanner.OffSuffix, null).Root;
    }

    private static string IdOf(JsonObject? manifest, string folder) => manifest?.Text("id") is { Length: > 0 } id ? id : folder;

    private static string FolderOf(string loader) => loader == Shroudtopia ? "mods" : loader;

    private static string NameProblem(string file) => ForeignEdits.CanRecord(file) ? "" : "Der Name ihres Ordners hat Zeichen, mit denen ESL Loader hier nichts ändern kann.";

    // --- settings ---

    private static Document ConfigOf(Installation install) => Documents.Read(Path.Combine(install.Root, ForeignScanner.ShroudtopiaConfig), null);

    private static List<OtherSetting> JsonSettings(JsonObject? values, string owner, List<SettingField>? ownPage = null)
    {
        List<OtherSetting> settings = new();
        foreach ((string key, JsonNode? value) in values?.Where(v => v.Key != "active") ?? Array.Empty<KeyValuePair<string, JsonNode?>>())
        {
            string? kind = value?.GetValueKind() switch
            {
                JsonValueKind.True or JsonValueKind.False => OtherSetting.KindBool,
                JsonValueKind.Number => OtherSetting.KindNumber,
                JsonValueKind.String => OtherSetting.KindText,
                _ => null,
            };
            if (kind == null)
                continue;
            string text = Settings.ToText(value);
            // Shroudtopia writes a number that may have decimals always with a point.
            OtherSetting setting = new(ForeignScanner.ShroudtopiaConfig, "", key, kind, text, "", NoChoices) { IsWhole = kind == OtherSetting.KindNumber && text.All(c => char.IsAsciiDigit(c) || c == '-') };
            OtherSetting described = KnownSettings.Describe(owner, setting);
            settings.Add(described.Label == key && ownPage?.FirstOrDefault(f => f.Key == key) is SettingField page ? KnownSettings.Describe(setting, page) : described);
        }
        return settings;
    }

    // An INI file does not say if a value has to be a number: a key could be 5 today and T tomorrow. So without
    // a comment or a table that says so, a value is a text.
    private static List<OtherSetting> IniSettings(Installation install, string folder, string pattern, string owner)
    {
        List<OtherSetting> settings = new();
        foreach (string path in Directory.EnumerateFiles(Files.Join(install.Root, folder), pattern).Where(IsIni).Order(StringComparer.OrdinalIgnoreCase))
        {
            string file = folder + Path.GetFileName(path);
            if (!ForeignEdits.CanRecord(file))
                continue;
            try
            {
                settings.AddRange(IniEdit.Read(Files.ReadAll(path, Documents.MaxSharedBytes)).Select(l =>
                    KnownSettings.Describe(owner, new OtherSetting(file, l.Section, l.Key, OtherSetting.KindText, l.Value, l.Help, NoChoices))));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // The rest can still be shown.
            }
        }
        return settings;
    }

    /// <summary>Files that say what Read finds. Other programs change them, too.</summary>
    public static IEnumerable<string> FilesOf(Installation install)
    {
        string[] own = { ForeignScanner.ShroudtopiaConfig, "dinput8-chain.ini", "plugins/AutolootCoop.dll", "AutolootCoop.ini" };
        IEnumerable<string> mods = new[] { "mods", Greeneye }.Select(f => Path.Combine(install.Root, f)).Where(Directory.Exists)
            .SelectMany(f => Directory.EnumerateDirectories(f).Select(d => Path.Combine(d, ModFile)).Append(f));
        return own.Concat(ForeignScanner.ProxyNames).SelectMany(f => new[] { f, f + ForeignScanner.OffSuffix }).Select(f => Files.Join(install.Root, f)).Concat(mods);
    }

    /// <summary>Checks a value and returns it as it will stand in the file.</summary>
    public static string ToWritten(OtherSetting setting, string value)
    {
        string text = value.Trim();
        // Also one that breaks a rule: it is there already.
        if (value == setting.Value || value == setting.Written)
            return setting.Written;
        switch (setting.Kind)
        {
            case OtherSetting.KindBool:
                bool on = text.ToLowerInvariant() switch
                {
                    "true" or "an" or "ja" or "on" or "yes" or "1" => true,
                    "false" or "aus" or "nein" or "off" or "no" or "0" => false,
                    _ => throw Refuse("„an“ oder „aus“"),
                };
                return setting.Value == (on ? "true" : "false") ? setting.Written : KnownSettings.Written(setting, on);
            case OtherSetting.KindNumber:
                if (!decimal.TryParse(text.Replace(',', '.'), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal number))
                    throw Refuse(setting.IsWhole ? "eine ganze Zahl" : "eine Zahl");
                if (setting.IsWhole && number != decimal.Truncate(number))
                    throw Refuse("eine ganze Zahl");
                if ((double)number < setting.Min || (double)number > setting.Max)
                    throw Refuse(LimitsOf(setting));
                // Written anew: JSON knows neither "+5" nor ".5". A number with decimals stays recognisable as one.
                return number.ToString(!setting.IsWhole && !IsIni(setting.File) && number == decimal.Truncate(number) ? "0.0" : "0.############", CultureInfo.InvariantCulture);
            case OtherSetting.KindChoice:
                return setting.Choices.FirstOrDefault(c => c.Equals(text, StringComparison.OrdinalIgnoreCase)) ?? throw Refuse("eins von: " + string.Join(", ", setting.Choices));
            default:
                return text.Any(char.IsControl) ? throw Refuse("ein Text in einer Zeile") : text;
        }

        EslException Refuse(string expected) => new(ExitCode.Usage, $"„{setting.Label}“: „{value}“ geht nicht. Erwartet wird {expected}.");
    }

    /// <summary>For example „ein Wert von 1 bis 50“; empty if there are no limits.</summary>
    public static string LimitsOf(OtherSetting setting)
    {
        static string Text(double? number) => number?.ToString(CultureInfo.InvariantCulture).Replace('.', ',') ?? "";
        return setting is { Min: not null, Max: not null } ? $"ein Wert von {Text(setting.Min)} bis {Text(setting.Max)}"
            : setting.Min != null ? $"ein Wert ab {Text(setting.Min)}" : setting.Max != null ? $"ein Wert bis {Text(setting.Max)}" : "";
    }

    // --- changes ---

    private static OtherLoader Require(Installation install, string loader) => Read(install).FirstOrDefault(l => l.Id == loader)
        ?? throw new EslException(ExitCode.Usage, $"Den Loader „{loader}“ gibt es in diesem Ordner nicht.");

    private static OtherMod RequireMod(Installation install, string loader, string mod)
    {
        OtherLoader owner = Require(install, loader);
        return owner.Mods.FirstOrDefault(m => m.Id.Equals(mod, StringComparison.OrdinalIgnoreCase))
            ?? throw new EslException(ExitCode.Usage, $"Die Mod „{mod}“ gibt es bei „{owner.Name}“ nicht.");
    }

    private static void Apply(Installation install, string title, params ForeignChange[] changes) => ForeignEdits.Apply(install, Backups.NewName(install), changes, title);

    private static string SwitchTitle(string name, bool on) => $"{name} {(on ? "eingeschaltet" : "ausgeschaltet")}";

    private static ForeignChange Rename(string file, bool on) => new(file, on ? "switched on" : "switched off") { MovedTo = on ? LiveName(file) : file + ForeignScanner.OffSuffix };

    private static string LiveName(string off) => off[..^ForeignScanner.OffSuffix.Length];

    private static bool IsIni(string file) => file.EndsWith(".ini", StringComparison.OrdinalIgnoreCase);

    private static string Join(params string[] sentences) => string.Join(" ", sentences.Where(s => s.Length > 0));
}
