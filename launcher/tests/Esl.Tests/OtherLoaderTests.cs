using System.Text;
using System.Text.Json.Nodes;
using Esl.Core;

namespace Esl.Tests;

/// <summary>
/// Other loaders: switches, settings and undo. The layouts are those of Shroudtopia 0.1.1, Greeneye Loader 1.2.5,
/// AutolootCoop 1.6.0 and ShroudForge 1.7.5 with invented mods. The texts in the DLLs stand in the real ones.
/// </summary>
public static class OtherLoaderTests
{
    private const string Config = "{\r\n    \"active\": true,\r\n    \"bootDelay\": 0,\r\n    \"mods\": {\r\n        \"sun\": {\r\n            \"active\": true,\r\n"
        + "            \"size\": 1.50,\r\n            \"position\": \"bottom-right\",\r\n            \"glow\": false,\r\n            \"list\": [1, 2]\r\n        },\r\n"
        + "        \"other\": { \"size\": 7 }\r\n    },\r\n    \"size\": 3\r\n}";

    private const string Ini = "\uFEFF; Door settings.\r\n;\r\n; [Doors] are for everyone.\r\n[Doors]\r\n; Allow it in the rain: true or false.\r\nAllowInRain=true\r\n"
        + "; KeepOpen: stays open. KeepWarm: stays warm.\r\nKeepOpen = True \r\nKeepWarm=false\r\nSpeed=5\r\n\r\n; [Controls] are your own.\r\n[Controls]\r\n"
        + "; The key; also ; or ].\r\nOpenKey=T, Pad:LB+Y\r\nEmpty=\r\nSpeed=ü";

    private static TestInstall Shroudtopia(string config = Config)
    {
        TestInstall test = new TestInstall().WithLoader();
        test.Write("winmm.dll", "MZ shroudtopia.dll");
        test.Write("shroudtopia.dll", "MZ");
        test.Write("shroudtopia.json", config);
        test.Write("mods/sun/mod.json", """{"id": "sun", "name": "Sun", "version": "1.2", "description": "More sun."}""");
        test.Write("mods/sun/sun.dll", "MZ");
        return test;
    }

    private static TestInstall Greeneye(string manifest = "{\n  \"id\": \"doors\",\n  \"name\": \"Doors\",\n  \"version\": \"2.0.1\",\n  \"enabled\": false\n}\n")
    {
        TestInstall test = new TestInstall().WithLoader();
        test.Write("dbgcore.dll", Encoding.Unicode.GetBytes("MZ Greeneye Loader"));
        test.Write("greeneye/loader.log", "x");
        test.Write("greeneye/linux/LINUX.txt", "x");
        test.Write("greeneye/doors/mod.json", manifest);
        test.Write("greeneye/doors/doors.ini", Ini);
        return test;
    }

    private static OtherLoader Loader(TestInstall test, string id) => OtherLoaders.Read(test.Install).Single(l => l.Id == id);

    private static OtherSetting Setting(TestInstall test, string loader, string mod, string key, string section = "") =>
        Loader(test, loader).Mods.Single(m => m.Id == mod).Settings.Single(s => s.Key == key && s.Section == section);

    /// <summary>The last change cannot be taken back: nothing changes, the note stays and the reason names what is in the way.</summary>
    private static void Refused(TestInstall test, string named)
    {
        string before = Others(test), change = OtherLoaders.LastChange(test.Install)!;
        Check.Fails(ExitCode.ForeignFileInTheWay, () => ForeignEdits.PlanUndo(test.Install));
        try
        {
            OtherLoaders.Undo(test.Install);
        }
        catch (EslException e)
        {
            Check.That(e.Message.Contains(named) && e.Message.StartsWith("Es wurde nichts zurückgenommen.", StringComparison.Ordinal), e.Message);
        }
        Check.Equal(before, Others(test));
        Check.Equal(change, OtherLoaders.LastChange(test.Install));
    }

    /// <summary>Without the folder of our own loader.</summary>
    private static string Others(TestInstall test) => TestFolder.Snapshot(test.Folder, f => !f.StartsWith("esl/", StringComparison.Ordinal));

    [Test(3)]
    public static void NothingFound()
    {
        TestInstall test = new TestInstall().WithLoader();
        Check.Equal(0, OtherLoaders.Read(test.Install).Count);
        Check.That(!OtherLoaders.CanUndo(test.Install));
        Check.Fails(ExitCode.Usage, () => OtherLoaders.SwitchLoader(test.Install, "kiln", false));
        Check.Fails(ExitCode.Usage, () => OtherLoaders.Undo(test.Install));
    }

    [Test(3)]
    public static void ShroudtopiaInBothDirections()
    {
        TestInstall test = Shroudtopia();
        string before = Others(test);
        Check.That(Loader(test, "shroudtopia") is { Name: "Shroudtopia", IsOn: true, CanSwitch: true, Mods.Count: 1 });
        OtherLoaders.SwitchLoader(test.Install, "shroudtopia", true);
        Check.That(!OtherLoaders.CanUndo(test.Install), "it was on already");
        OtherLoaders.SwitchLoader(test.Install, "shroudtopia", false);
        Check.Equal(Config.Replace("{\r\n    \"active\": true", "{\r\n    \"active\": false"), test.Read("shroudtopia.json"));
        Check.That(Loader(test, "shroudtopia") is { IsOn: false, CanSwitch: true } && ForeignScanner.Scan(test.Install).ShroudtopiaMods.Count == 0);
        OtherLoaders.SwitchLoader(test.Install, "shroudtopia", true);
        Check.Equal(before, Others(test));
        // Each change is taken back for itself.
        OtherLoaders.Undo(test.Install);
        Check.That(!Loader(test, "shroudtopia").IsOn);
        OtherLoaders.Undo(test.Install);
        Check.Equal(before, Others(test));
        Check.That(!OtherLoaders.CanUndo(test.Install));
    }

    [Test(3)]
    public static void ShroudtopiaThatCannotBeSwitched()
    {
        TestInstall test = Shroudtopia("{ damaged");
        Check.That(Loader(test, "shroudtopia") is { CanSwitch: false } damaged && damaged.Note.Contains("beschädigt"));
        Check.Fails(ExitCode.Usage, () => OtherLoaders.SwitchLoader(test.Install, "shroudtopia", false));
        Check.Equal("{ damaged", test.Read("shroudtopia.json"));
        File.Delete(test.PathOf("shroudtopia.json"));
        File.Delete(test.PathOf("shroudtopia.dll"));
        Check.That(Loader(test, "shroudtopia") is { IsOn: false, CanSwitch: false } gone && gone.Note.Contains("shroudtopia.dll"));
    }

    [Test(3)]
    public static void ShroudtopiaModIsRenamed()
    {
        TestInstall test = Shroudtopia();
        test.Write("mods/lua-only/mod.json", """{"id": "lua-only"}""");
        test.Write("mods/no manifest/x.dll", "MZ");
        string before = Others(test);
        OtherMod mod = Loader(test, "shroudtopia").Mods.Single();
        Check.That(mod is { Id: "sun", Name: "Sun", Version: "1.2", Description: "More sun.", IsOn: true, CanSwitch: true, Note: "" }, mod.ToString());

        OtherLoaders.SwitchMod(test.Install, "shroudtopia", "sun", false);
        Check.That(!File.Exists(test.PathOf("mods/sun/mod.json")) && File.Exists(test.PathOf("mods/sun/mod.json.esl-aus")) && test.Read("shroudtopia.json") == Config);
        Check.That(Loader(test, "shroudtopia").Mods.Single() is { Id: "sun", Name: "Sun", IsOn: false, CanSwitch: true, Settings.Count: 3 }, "still listed");
        Check.That(!ForeignScanner.Scan(test.Install).ShroudtopiaMods.Contains("sun"), "our core may load its own copy");
        OtherLoaders.SwitchMod(test.Install, "shroudtopia", "sun", true);
        Check.Equal(before, Others(test));
        OtherLoaders.Undo(test.Install);
        Check.That(!Loader(test, "shroudtopia").Mods.Single().IsOn);
        OtherLoaders.Undo(test.Install);
        Check.Equal(before, Others(test));
    }

    [Test(3)]
    public static void InactiveShroudtopiaModBecomesActive()
    {
        string config = Config.Replace("\"sun\": {\r\n            \"active\": true", "\"sun\": {\r\n            \"active\": false");
        TestInstall test = Shroudtopia(config);
        Check.That(Loader(test, "shroudtopia").Mods.Single() is { IsOn: true } mod && mod.Note.Contains("inaktiv"), "its DLL is loaded");
        OtherLoaders.SwitchMod(test.Install, "shroudtopia", "sun", false);
        string off = Others(test);
        OtherLoaders.SwitchMod(test.Install, "shroudtopia", "sun", true);
        Check.Equal(Config, test.Read("shroudtopia.json"));
        Check.Equal("", Loader(test, "shroudtopia").Mods.Single().Note);
        Check.Equal(2, OtherLoaders.Undo(test.Install).Count);
        Check.Equal(off, Others(test));
    }

    [Test(3)]
    public static void AnUpdateWhileSwitchedOffWins()
    {
        TestInstall test = Shroudtopia();
        OtherLoaders.SwitchMod(test.Install, "shroudtopia", "sun", false);
        test.Write("mods/sun/mod.json", """{"id": "sun", "version": "1.3"}""");
        Check.That(Loader(test, "shroudtopia").Mods.Single() is { IsOn: true, Version: "1.3" });
        OtherLoaders.SwitchMod(test.Install, "shroudtopia", "sun", false);
        Check.That(Loader(test, "shroudtopia").Mods.Single() is { IsOn: false, Version: "1.3" });
        Check.That(Files.List(test.Install.BackupDirectory).Count(f => f.EndsWith("mod.json.esl-aus", StringComparison.Ordinal)) == 1, "the old one is in the backup");
        OtherLoaders.Undo(test.Install);
        Check.That(Loader(test, "shroudtopia").Mods.Single() is { IsOn: true, Version: "1.3" });
        // The older change can no longer be taken back: somebody put a new file there.
        Refused(test, "mods/sun/mod.json");
        Check.That(Loader(test, "shroudtopia").Mods.Single() is { IsOn: true, Version: "1.3" });
    }

    [Test(3)]
    public static void OwnCopyIsNamed()
    {
        TestInstall test = Shroudtopia();
        test.Add(Packages.Mod("new_sun", "2.0.0", m => m["replaces"] = new JsonArray(new JsonObject { ["loader"] = "shroudtopia", ["id"] = "sun" })));
        Profile profile = Profiles.List(test.Install)[0];
        Profiles.SetEnabled(test.Install, profile.Id, "new_sun", true);
        ModeSwitch.UseProfile(test.Install, profile.Id, "cli");
        Check.That(Note().Contains("Dort startet sie nicht"), Note());
        OtherLoaders.SwitchMod(test.Install, "shroudtopia", "sun", false);
        Check.Equal("Im ESL Loader ist sie schon eingeschaltet. Hier brauchst du sie nicht.", Note());
        ModeSwitch.SwitchOff(test.Install, "cli");
        Check.Equal("", Note());

        string Note() => Loader(test, "shroudtopia").Mods.Single().Note;
    }

    [Test(3)]
    public static void ShroudtopiaSettingsKeepEveryOtherByte()
    {
        TestInstall test = Shroudtopia();
        Check.Equal("size=1.50:number position=bottom-right:text glow=false:bool",
            string.Join(" ", Loader(test, "shroudtopia").Mods.Single().Settings.Select(s => $"{s.Key}={s.Value}:{s.Kind}")));
        Set("size", "2,25");
        Check.Equal(Config.Replace("1.50", "2.25"), test.Read("shroudtopia.json"));
        Set("position", "oben \"links\" ü");
        Set("glow", "true");
        Check.Equal(Config.Replace("1.50", "2.25").Replace("\"bottom-right\"", "\"oben \\\"links\\\" ü\"").Replace("\"glow\": false", "\"glow\": true"), test.Read("shroudtopia.json"));
        Set("glow", "true");
        Check.Equal(3, Ledger.Read(test.Install).Root.Objects("foreignEdits").Count(), "the same value changes nothing");
        string now = test.Read("shroudtopia.json");
        foreach ((string key, string value) in new[] { ("size", "groß"), ("size", ""), ("size", "NaN"), ("glow", "vielleicht"), ("position", "a\nb") })
            Check.Fails(ExitCode.Usage, () => Set(key, value));
        OtherSetting size = Setting(test, "shroudtopia", "sun", "size");
        Check.Fails(ExitCode.Usage, () => OtherLoaders.Set(test.Install, "shroudtopia", "sun", size with { File = "../x.json" }, "1"));
        Check.Fails(ExitCode.Usage, () => OtherLoaders.Set(test.Install, "shroudtopia", "sun", size with { Key = "active" }, "1"));
        Check.Equal(now, test.Read("shroudtopia.json"));

        // Shroudtopia writes its file anew at a start: then only our value goes back.
        test.Write("shroudtopia.json", """{"active":true,"mods":{"sun":{"glow":true,"size":9.0}}}""");
        Check.Equal("shroudtopia.json", OtherLoaders.Undo(test.Install).Single());
        Check.Equal("""{"active":true,"mods":{"sun":{"glow":false,"size":9.0}}}""", test.Read("shroudtopia.json"));
        // The same number may be written in another way.
        Set("size", "0,50");
        test.Write("shroudtopia.json", """{"active":true,"mods":{"sun":{"size":0.5,"glow":false}}}""");
        Check.Equal(1, OtherLoaders.Undo(test.Install).Count);
        Check.Equal("""{"active":true,"mods":{"sun":{"size":9.0,"glow":false}}}""", test.Read("shroudtopia.json"));
        test.Write("shroudtopia.json", """{"active":true,"mods":{"sun":{"glow":false,"size":9.0}}}""");
        // A value that is gone or that somebody else has changed stays, and so does the note.
        Refused(test, "position");
        OtherLoaders.Forget(test.Install);
        Refused(test, "size");
        Check.Equal("""{"active":true,"mods":{"sun":{"glow":false,"size":9.0}}}""", test.Read("shroudtopia.json"));
        // One that is back already needs nothing.
        test.Write("shroudtopia.json", """{"active":true,"mods":{"sun":{"glow":false,"size":1.5}}}""");
        Check.Equal(0, OtherLoaders.Undo(test.Install).Count);
        Check.That(!OtherLoaders.CanUndo(test.Install));

        void Set(string key, string value) => OtherLoaders.Set(test.Install, "shroudtopia", "sun", Setting(test, "shroudtopia", "sun", key), value);
    }

    [Test(3)]
    public static void GreeneyeModsAndLoader()
    {
        TestInstall test = Greeneye();
        string before = Others(test), manifest = test.Read("greeneye/doors/mod.json");
        OtherLoader loader = Loader(test, "greeneye");
        Check.That(loader is { IsOn: true, CanSwitch: true } && loader.Mods.Single() is { Id: "doors", Name: "Doors", Version: "2.0.1", IsOn: false, CanSwitch: true });
        OtherLoaders.SwitchMod(test.Install, "greeneye", "doors", true);
        Check.Equal(manifest.Replace("false", "true"), test.Read("greeneye/doors/mod.json"));
        OtherLoaders.Undo(test.Install);
        Check.Equal(before, Others(test));

        OtherLoaders.SwitchLoader(test.Install, "greeneye", false);
        Check.That(!File.Exists(test.PathOf("dbgcore.dll")) && File.Exists(test.PathOf("dbgcore.dll.esl-aus")));
        Check.That(Loader(test, "greeneye") is { IsOn: false, CanSwitch: true, Mods.Count: 1 }, "still listed");
        ForeignReport report = ForeignScanner.Scan(test.Install);
        Check.That(report.Hits.Single() is { Id: "greeneye", Active: false } && report.StillActive().Count == 0 && report.UnknownProxies.Count == 0);
        OtherLoaders.SwitchLoader(test.Install, "greeneye", true);
        Check.Equal(before, Others(test));
        OtherLoaders.Undo(test.Install);
        Check.That(!Loader(test, "greeneye").IsOn);
        // Its name was taken in the meantime.
        test.Write("dbgcore.dll", "MZ something else");
        Check.That(Loader(test, "greeneye") is { IsOn: false, CanSwitch: false } taken && taken.Note.Contains("dbgcore.dll"), Loader(test, "greeneye").Note);
        Check.Fails(ExitCode.Usage, () => OtherLoaders.SwitchLoader(test.Install, "greeneye", true));
        Check.Equal("MZ something else", test.Read("dbgcore.dll"));
    }

    [Test(3)]
    public static void GreeneyeModWithoutTheSwitchIsOn()
    {
        TestInstall test = Greeneye("{\n  \"id\": \"doors\"\n}");
        Check.That(Loader(test, "greeneye").Mods.Single().IsOn);
        OtherLoaders.SwitchMod(test.Install, "greeneye", "doors", false);
        Check.Equal("{\n  \"enabled\": false,\n  \"id\": \"doors\"\n}", test.Read("greeneye/doors/mod.json"));
        test.Write("greeneye/doors/mod.json", "{\"enabled\": false, \"version\": \"3\"}");
        OtherLoaders.Undo(test.Install);
        Check.Equal("{\"enabled\": true, \"version\": \"3\"}", test.Read("greeneye/doors/mod.json"));
        test.Write("greeneye/doors/mod.json", "{ damaged");
        Check.That(Loader(test, "greeneye").Mods.Single() is { CanSwitch: false, Name: "doors" });
        Check.Fails(ExitCode.Usage, () => OtherLoaders.SwitchMod(test.Install, "greeneye", "doors", false));
    }

    [Test(3)]
    public static void IniSettingsKeepEveryOtherByte()
    {
        TestInstall test = Greeneye();
        Check.Equal("Doors/AllowInRain=true:bool Doors/KeepOpen=true:bool Doors/KeepWarm=false:bool Doors/Speed=5:text Controls/OpenKey=T, Pad:LB+Y:text Controls/Empty=:text Controls/Speed=ü:text",
            string.Join(" ", Loader(test, "greeneye").Mods.Single().Settings.Select(s => $"{s.Section}/{s.Key}={s.Value}:{s.Kind}")));
        Check.Equal("Allow it in the rain: true or false.", Get("AllowInRain", "Doors").Help);
        Check.Equal("KeepOpen: stays open. KeepWarm: stays warm.", Get("KeepWarm", "Doors").Help);
        Check.Equal("", Get("Speed", "Doors").Help);
        Check.Equal("The key; also ; or ].", Get("OpenKey", "Controls").Help);

        Set("KeepOpen", "Doors", "aus");
        Set("OpenKey", "Controls", "F5");
        Set("Empty", "Controls", "ein Wert");
        Set("Speed", "Controls", "");
        byte[] expected = Encoding.UTF8.GetBytes(Ini.Replace("KeepOpen = True ", "KeepOpen = false ").Replace("T, Pad:LB+Y", "F5").Replace("Empty=", "Empty=ein Wert").Replace("Speed=ü", "Speed="));
        Check.Equal(Convert.ToHexString(expected), Convert.ToHexString(File.ReadAllBytes(test.PathOf("greeneye/doors/doors.ini"))));
        Check.Fails(ExitCode.Usage, () => Set("OpenKey", "Controls", "a\r\nNoFun=1"));

        // The mod adds a line: our value goes back, the line stays.
        test.Write("greeneye/doors/doors.ini", Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(expected) + "\r\nNew=1"));
        OtherLoaders.Undo(test.Install);
        Check.That(File.ReadAllText(test.PathOf("greeneye/doors/doors.ini")).EndsWith("Speed=ü\r\nNew=1", StringComparison.Ordinal));

        OtherSetting Get(string key, string section) => Setting(test, "greeneye", "doors", key, section);
        void Set(string key, string section, string value) => OtherLoaders.Set(test.Install, "greeneye", "doors", Get(key, section), value);
    }

    [Test(3)]
    public static void IniInAnotherEncoding()
    {
        TestInstall test = Greeneye();
        byte[] ansi = Encoding.Latin1.GetBytes("; für alle\nName=schön\nOther=1\n");
        test.Write("greeneye/doors/doors.ini", ansi);
        OtherSetting name = Setting(test, "greeneye", "doors", "Name");
        Check.That(name is { Value: "schön", Help: "für alle" });
        Check.Fails(ExitCode.Usage, () => OtherLoaders.Set(test.Install, "greeneye", "doors", name, "Ł"));
        OtherLoaders.Set(test.Install, "greeneye", "doors", name, "größer");
        Check.Equal(Convert.ToHexString(Encoding.Latin1.GetBytes("; für alle\nName=größer\nOther=1\n")), Convert.ToHexString(File.ReadAllBytes(test.PathOf("greeneye/doors/doors.ini"))));
        byte[] wide = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes("[A]\r\nName=Ł\r\n")).ToArray();
        test.Write("greeneye/doors/doors.ini", wide);
        OtherLoaders.Set(test.Install, "greeneye", "doors", Setting(test, "greeneye", "doors", "Name", "A"), "Ü");
        Check.Equal("[A]\r\nName=Ü\r\n", File.ReadAllText(test.PathOf("greeneye/doors/doors.ini"), Encoding.Unicode));
    }

    [Test(3)]
    public static void AutolootIsExplained()
    {
        TestInstall test = Greeneye();
        test.Write("greeneye/auto-loot/mod.json", """{"id": "auto-loot", "enabled": true}""");
        Check.That(Mod().Note.Contains("wie Loot Magnet"), Mod().Note);
        OtherLoaders.SwitchLoader(test.Install, "greeneye", false);
        Check.Equal("", Mod().Note, "it is not loaded, so it takes nothing away");
        Check.That(!ForeignScanner.Scan(test.Install).StillActive().Any());
        File.Delete(test.PathOf("dbgcore.dll.esl-aus"));
        Check.That(Loader(test, "greeneye") is { IsOn: false, CanSwitch: false, Mods.Count: 2 }, "only its mods are left");
        OtherLoaders.SwitchMod(test.Install, "greeneye", "auto-loot", false);
        Check.That(Mod() is { IsOn: false, Note: "" } && !ForeignScanner.Scan(test.Install).Hits.Any(h => h.Active));

        OtherMod Mod() => Loader(test, "greeneye").Mods.Single(m => m.Id == "auto-loot");
    }

    [Test(3)]
    public static void AutolootCoopIsSwitchedByItsPlugin()
    {
        TestInstall test = new TestInstall().WithLoader();
        test.Write("powrprof.dll", "MZ PluginLoader.log");
        test.Write("plugins/AutolootCoop.dll", Encoding.Unicode.GetBytes("MZ AutolootCoop"));
        string before = Others(test);
        Check.That(Loader(test, "autolootcoop") is { IsOn: true, CanSwitch: true });
        Check.Equal(1, OtherLoaders.Read(test.Install).Count, "the file that loads it is known");
        OtherLoaders.SwitchLoader(test.Install, "autolootcoop", false);
        Check.That(Loader(test, "autolootcoop") is { IsOn: false, CanSwitch: true });
        Check.That(File.Exists(test.PathOf("powrprof.dll")) && !ForeignScanner.Scan(test.Install).Hits.Any(h => h.Active && h.Groups.Contains("autoloot")));
        OtherLoaders.Undo(test.Install);
        Check.Equal(before, Others(test));

        const string start = "2026-12-25 11:01:32 Autoloot & Coop Loot Sharing 1.6.0 (plugin) (AutolootCoop.ini) in enshrouded.exe\r\n";
        test.Write("AutolootCoop.log", start + "2026-12-25 11:02:32 corpse/plant auto-loot off (game version does not match?)\r\n");
        Check.That(Loader(test, "autolootcoop").Note.Contains("passt"), "its log says that it does nothing");
        test.Write("AutolootCoop.log", test.Read("AutolootCoop.log") + start);
        Check.Equal("", Loader(test, "autolootcoop").Note, "only the last start counts");
        File.Move(test.PathOf("powrprof.dll"), test.PathOf("powrprof.dll.away"));
        Check.That(Loader(test, "autolootcoop") is { IsOn: false, CanSwitch: false } alone && alone.Note.Contains("powrprof.dll"));
        test.Write("powrprof.dll", "MZ who knows");
        Check.That(Loader(test, "powrprof.dll") is { IsOn: true, IsProgram: false }, "another file of that name is not");
    }

    [Test(3)]
    public static void ShroudForgeWithAllItsFiles()
    {
        TestInstall test = new();
        test.Write("winmm.dll", "MZ ShroudForge shroudforge/config/x.json");
        test.Write("dbghelp.dll", "MZ EML_CONSOLE shroudforge/config/x.json");
        test.Write("dinput8.dll", "MZ EML_CONSOLE shroudforge/config/x.json");
        test.Write("shroudforge/config/x.json", "{}");
        test.Write("eml.json", "{}");
        string before = Others(test);
        OtherLoader only = OtherLoaders.Read(test.Install).Single();
        Check.That(only is { Id: "shroudforge", IsOn: true, CanSwitch: true, Mods.Count: 0, Note: "" } && only.Warning.Contains("„enshrouded.kfc“ und „enshrouded.kfc_resources“"), only.Warning);
        OtherLoaders.SwitchLoader(test.Install, "shroudforge", false);
        Check.Equal("dbghelp.dll.esl-aus dinput8.dll.esl-aus winmm.dll.esl-aus", string.Join(" ", Files.List(test.Folder).Where(f => f.Contains(".dll"))));
        Check.That(OtherLoaders.Read(test.Install).Single() is { Id: "shroudforge", IsOn: false, CanSwitch: true });
        Check.Equal(0, ForeignScanner.Scan(test.Install).StillActive().Count);

        // Now the name is free for our loader, and then it is no longer free for the other one.
        string off = Others(test);
        test.WithLoader();
        Check.That(OtherLoaders.Read(test.Install).Single() is { IsOn: false, CanSwitch: false } taken && taken.Note.Contains("dinput8.dll"));
        ModeSwitch.SwitchOff(test.Install, "cli");
        Check.That(!File.Exists(test.PathOf("dinput8.dll")) && !Loader(test, "shroudforge").CanSwitch, "also while ours is renamed");
        Refused(test, "dinput8.dll");
        ModeSwitch.UseProfile(test.Install, Profiles.List(test.Install)[0].Id, "cli");
        // All or nothing: the other two files do not come back alone.
        Refused(test, "Entferne zuerst den ESL Loader");
        Installer.Uninstall(test.Install, Installation.LoaderOwner);
        Check.Equal(off, Others(test));
        Check.Equal(3, OtherLoaders.Undo(test.Install).Count);
        Check.Equal(before, Others(test));
    }

    [Test(3)]
    public static void EmlAlone()
    {
        TestInstall test = new TestInstall().WithLoader();
        test.Write("eml.json", "{}");
        Check.Equal(0, OtherLoaders.Read(test.Install).Count, "only leftovers");
        Check.Equal(0, ForeignScanner.Scan(test.Install).Hits.Count);
        test.Write("dbghelp.dll", "MZ something");
        Check.That(OtherLoaders.Read(test.Install).Single() is { Id: "eml", IsOn: true, CanSwitch: false } unclear && unclear.Note.Contains("nicht sicher"));
        test.Write("dbghelp.dll", "MZ EML_CONSOLE");
        OtherLoaders.SwitchLoader(test.Install, "eml", false);
        Check.That(File.Exists(test.PathOf("dbghelp.dll.esl-aus")) && Loader(test, "eml") is { IsOn: false, CanSwitch: true } off && off.Warning.Contains("auch ohne Mods") && off.Warning.Contains(".bak"));
    }

    [Test(3)]
    public static void UnprovenAndUnknownFilesAreOnlyShown()
    {
        TestInstall test = new();
        test.Write("kiln/x.txt", "x");
        test.Write("dinput8.dll", "MZ Kiln");
        test.Write("winmm.dll", "MZ who knows");
        test.Write("enshrouded_server.kfc.bak", "x");
        test.Write("mods/auto-loot-plus/mod.json", """{"id": "auto-loot-plus"}""");
        IReadOnlyList<OtherLoader> all = OtherLoaders.Read(test.Install);
        Check.Equal("kiln auto-loot-plus kfc-backup winmm.dll", string.Join(" ", all.Select(l => l.Id)));
        Check.That(all.All(l => l is { IsOn: true, CanSwitch: false, Note.Length: > 0 }));
        foreach (OtherLoader loader in all)
            Check.Fails(ExitCode.Usage, () => OtherLoaders.SwitchLoader(test.Install, loader.Id, false));
        Check.Equal("MZ Kiln", test.Read("dinput8.dll"));
        Check.Equal("kfc-backup winmm.dll", string.Join(" ", all.Where(l => !l.IsProgram).Select(l => l.Id)));

        // A mod of Greeneye brings a folder of that name along. Nothing in it starts.
        test = Greeneye();
        test.Write("kiln/mods/doors/x.txt", "x");
        Check.Equal("greeneye", string.Join(" ", OtherLoaders.Read(test.Install).Select(l => l.Id)));
    }

    [Test(3)]
    public static void OlderRulesInTheFolderDoNoHarm()
    {
        TestInstall test = Greeneye();
        JsonObject old = ForeignScanner.BuiltInRules();
        foreach (JsonObject entry in old.Objects("entries"))
        {
            entry.Remove("about");
            entry.Remove("startFiles");
        }
        old.List("entries").Add(new JsonObject
        {
            ["id"] = "later", ["name"] = "Later", ["groups"] = new JsonArray(), ["meaning"] = "loader", ["remedy"] = new JsonObject { ["de"] = "x" },
            ["anyOf"] = new JsonArray(new JsonObject { ["path"] = "later" }),
        });
        test.Write("esl/loader/foreign.json", Documents.ToBytes(old));
        test.Write("later/x", "x");
        OtherLoaders.SwitchLoader(test.Install, "greeneye", false);
        Check.That(Loader(test, "greeneye") is { IsOn: false, CanSwitch: true } && Loader(test, "later") is { IsOn: true, CanSwitch: false });
    }

    [Test(3)]
    public static void AFailedChangeIsTakenBack()
    {
        TestInstall test = new();
        test.Write("winmm.dll", "MZ shroudforge/x");
        test.Write("dinput8.dll", "MZ shroudforge/x");
        string before = Others(test);
        // Readable, but another program holds it, so that it cannot be renamed.
        using (new FileStream(test.PathOf("dinput8.dll"), FileMode.Open, FileAccess.Read, FileShare.Read))
            Check.Fails(ExitCode.RolledBack, () => OtherLoaders.SwitchLoader(test.Install, "shroudforge", false));
        Check.Equal(before, Others(test));
        Check.That(!OtherLoaders.CanUndo(test.Install) && Loader(test, "shroudforge").IsOn);
    }

    [Test(3)]
    public static void NamesThatCannotBeNoted()
    {
        TestInstall test = Greeneye();
        test.Write("greeneye/türen/mod.json", """{"id": "tueren", "enabled": true}""");
        test.Write("greeneye/türen/a.ini", "A=1");
        string before = Others(test);
        Check.That(Loader(test, "greeneye").Mods.Single(m => m.Id == "türen") is { IsOn: true, CanSwitch: false, Settings.Count: 0, Note.Length: > 0 });
        Check.Fails(ExitCode.Usage, () => OtherLoaders.SwitchMod(test.Install, "greeneye", "türen", false));
        Check.Equal(before, Others(test));
    }

    [Test(3)]
    public static void NothingChangesWhileTheGameRuns()
    {
        TestInstall test = Greeneye().WithRealProgram(0, 0);
        OtherSetting setting = Setting(test, "greeneye", "doors", "Speed", "Doors");
        OtherLoaders.SwitchMod(test.Install, "greeneye", "doors", true);
        string before = Others(test);
        System.Diagnostics.ProcessStartInfo start = new(test.Install.ExePath) { CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = test.Folder };
        using System.Diagnostics.Process game = System.Diagnostics.Process.Start(start)!;
        try
        {
            Check.Fails(ExitCode.GameRunning, () => OtherLoaders.SwitchLoader(test.Install, "greeneye", false));
            Check.Fails(ExitCode.GameRunning, () => OtherLoaders.SwitchMod(test.Install, "greeneye", "doors", false));
            Check.Fails(ExitCode.GameRunning, () => OtherLoaders.Set(test.Install, "greeneye", "doors", setting, "6"));
            Check.Fails(ExitCode.GameRunning, () => OtherLoaders.Undo(test.Install));
        }
        finally
        {
            game.Kill();
            game.WaitForExit();
        }
        Check.That(test.Read("greeneye/doors/doors.ini").Contains("Speed=5") && File.Exists(test.PathOf("dbgcore.dll")) && before.Length > 0);
    }

    [Test(3)]
    public static void CommandLine()
    {
        TestInstall test = Greeneye();
        string before = Others(test);
        Check.Equal(2, Run("off", "greeneye").Code);
        Check.Equal(2, Run("mod-on", "greeneye", "doors").Code);
        Check.Equal(2, Run("set", "greeneye", "doors", "OpenKey", "F5").Code);
        Check.Equal(before, Others(test), "only shown");
        Check.Equal(0, Run("mod-on", "greeneye", "doors", "--allow-foreign-edit").Code);
        Check.Equal(0, Run("mod-on", "greeneye", "doors").Code, "already so");
        Check.Equal(0, Run("set", "greeneye", "doors", "OpenKey", "F5", "--allow-foreign-edit").Code);
        Check.Equal(2, Run("set", "greeneye", "doors", "Speed", "6", "--allow-foreign-edit").Code, "twice in the file");
        Check.Equal(0, Run("set", "greeneye", "doors", "Speed", "6", "--section", "Doors", "--allow-foreign-edit").Code);
        (int code, JsonObject json) = Run("set", "greeneye", "doors", "AllowInRain", "aus");
        Check.That(code == 2 && json.Texts("messages")[0].Contains("von „true“ auf „false“"), "as it will stand in the file");
        Check.That(Run("set", "greeneye", "doors", "AllowInRain", "Quatsch").Json.ToJsonString().Contains("geht nicht"), "checked before the question");
        Check.Equal(0, Run("off", "greeneye", "--allow-foreign-edit").Code);
        JsonObject loader = Run("list").Json.Object("data")!.Objects("loaders").Single();
        Check.That(!loader.Flag("on", true) && loader.Objects("mods").Single() is JsonObject mod && mod.Flag("on") && mod.Objects("settings").First(s => s.Text("key") == "Speed").Text("value") == "6");
        for (int i = 0; i < 4; ++i)
            Check.Equal(0, Run("undo", "--allow-foreign-edit").Code);
        Check.Equal(before, Others(test));
        Check.Equal(2, Run("off", "nothing").Code);
        Check.Equal(0, Run("mod-on", "greeneye", "doors", "--allow-foreign-edit").Code);
        Check.Equal(0, Run("undo", "--forget").Code);
        Check.That(!OtherLoaders.CanUndo(test.Install) && Loader(test, "greeneye").Mods.Single().IsOn);
        Check.Equal(2, Run("mod-off", "greeneye", "nothing").Code);

        (int Code, JsonObject Json) Run(params string[] args) => Output.Esl(test, args.Prepend("foreign").ToArray());
    }

    [Test(3)]
    public static void AFileUnderTheNewNameIsNotLost()
    {
        TestInstall test = Shroudtopia();
        test.Write("mods/sun/mod.json.esl-aus", "older");
        string before = Others(test);
        using (new FileStream(test.PathOf("mods/sun/mod.json"), FileMode.Open, FileAccess.Read, FileShare.Read))
            Check.Fails(ExitCode.RolledBack, () => OtherLoaders.SwitchMod(test.Install, "shroudtopia", "sun", false));
        Check.Equal(before, Others(test));
        OtherLoaders.SwitchMod(test.Install, "shroudtopia", "sun", false);
        Check.Equal("mods/sun/mod.json", OtherLoaders.Undo(test.Install).Single());
        Check.Equal(before, Others(test));
    }

    [Test(3)]
    public static void UndoLeavesAFileOfSomebodyElse()
    {
        TestInstall test = new();
        test.Write("dinput8.dll", "MZ shroudforge/x");
        OtherLoaders.SwitchLoader(test.Install, "shroudforge", false);
        OtherLoaders.SwitchLoader(test.Install, "shroudforge", true);
        // The user deletes it and installs ours: undoing "switched on" must not rename that.
        File.Delete(test.PathOf("dinput8.dll"));
        test.WithLoader();
        Refused(test, "gehört jetzt dem ESL Loader");
        OtherLoaders.Forget(test.Install);
        Refused(test, "dinput8.dll");
    }

    [Test(3)]
    public static void NoValuesInTheReport()
    {
        TestInstall test = Greeneye();
        OtherLoaders.Set(test.Install, "greeneye", "doors", Setting(test, "greeneye", "doors", "OpenKey", "Controls"), "geheim-4711");
        string zip = Path.Combine(TestFolder.New("diag"), "bericht.zip");
        Diagnosis.Export(test.Install, zip, null);
        using System.IO.Compression.ZipArchive report = System.IO.Compression.ZipFile.OpenRead(zip);
        foreach (System.IO.Compression.ZipArchiveEntry entry in report.Entries)
        {
            using StreamReader reader = new(entry.Open());
            Check.That(!reader.ReadToEnd().Contains("geheim-4711"), entry.FullName);
        }
        Check.That(report.GetEntry("state/ledger.json") != null);
    }

    [Test(3)]
    public static void UnknownFilesNextToAKnownLoaderAreShown()
    {
        TestInstall test = Greeneye();
        test.Write("umpdc.dll", "MZ who knows");
        Check.That(Loader(test, "umpdc.dll") is { IsOn: true, CanSwitch: false });
        OtherLoaders.SwitchLoader(test.Install, "greeneye", false);
        Check.That(Loader(test, "umpdc.dll").IsOn && !Loader(test, "greeneye").IsOn);

        // Leftovers of ShroudForge: the winmm.dll there is surely that of Shroudtopia.
        TestInstall left = Shroudtopia();
        left.Write("shroudforge/logs/x.log", "x");
        Check.That(OtherLoaders.Read(left.Install).Single() is { Id: "shroudtopia", IsOn: true, CanSwitch: true });
        // And its own winmm.dll in the place of that of Shroudtopia: the mods there are not lost from sight.
        left.Write("winmm.dll", "MZ ShroudForge shroudforge/x");
        Check.That(Loader(left, "shroudtopia") is { IsOn: false, CanSwitch: false, Mods.Count: 1 } gone && gone.Note.Contains("gehört jetzt zu ShroudForge"), Loader(left, "shroudtopia").Note);
        File.Delete(left.PathOf("winmm.dll"));
        Check.That(Loader(left, "shroudtopia").Note.Contains("„winmm.dll“ fehlt"));
    }

    [Test(3)]
    public static void ALinkedFolderIsNotChanged()
    {
        TestInstall test = Greeneye();
        string outside = TestFolder.New("outside");
        Directory.Move(test.PathOf("greeneye/doors"), Path.Combine(outside, "doors"));
        System.Diagnostics.ProcessStartInfo link = new("cmd.exe", $"/d /c mklink /J \"{test.PathOf("greeneye/doors")}\" \"{Path.Combine(outside, "doors")}\"") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true };
        System.Diagnostics.Process.Start(link)!.WaitForExit();
        string before = TestFolder.Snapshot(outside);
        Check.Fails(ExitCode.ForeignFileInTheWay, () => OtherLoaders.SwitchMod(test.Install, "greeneye", "doors", true));
        Check.Fails(ExitCode.ForeignFileInTheWay, () => OtherLoaders.Set(test.Install, "greeneye", "doors", Setting(test, "greeneye", "doors", "OpenKey", "Controls"), "F5"));
        Check.Equal(before, TestFolder.Snapshot(outside));
        Check.That(!OtherLoaders.CanUndo(test.Install));
        Directory.Delete(test.PathOf("greeneye/doors"));
    }

    [Test(3)]
    public static void AnUndoThatFailsHalfwayIsTakenBack()
    {
        TestInstall test = new();
        foreach (string file in new[] { "winmm.dll", "dbghelp.dll", "dinput8.dll" })
            test.Write(file, "MZ shroudforge/ " + file);
        OtherLoaders.SwitchLoader(test.Install, "shroudforge", false);
        string off = Others(test);
        // Readable, but another program holds it, so that it cannot be renamed.
        using (new FileStream(test.PathOf("dinput8.dll.esl-aus"), FileMode.Open, FileAccess.Read, FileShare.Read))
            Check.Fails(ExitCode.RolledBack, () => OtherLoaders.Undo(test.Install));
        Check.Equal(off, Others(test));
        Check.Equal(3, OtherLoaders.Undo(test.Install).Count);
        File.Delete(test.PathOf("winmm.dll"));
        OtherLoaders.SwitchLoader(test.Install, "shroudforge", false);
        File.Delete(test.PathOf("dbghelp.dll.esl-aus"));
        Refused(test, "„dbghelp.dll.esl-aus“ fehlt");
    }

    [Test(3)]
    public static void LoadersHaveSettingsOfTheirOwn()
    {
        TestInstall test = Shroudtopia();
        OtherSetting delay = Loader(test, "shroudtopia").Settings.Single(s => s.Key == "bootDelay");
        Check.That(delay is { Kind: "number", IsWhole: true, Min: 0 } && delay.Label.StartsWith("Wartezeit", StringComparison.Ordinal));
        Check.That(Loader(test, "shroudtopia").Settings.All(s => s.Key != "active"), "that is the switch");
        OtherLoaders.Set(test.Install, "shroudtopia", "", delay, "250");
        Check.Equal(Config.Replace("\"bootDelay\": 0", "\"bootDelay\": 250"), test.Read("shroudtopia.json"));
        Check.Equal($"Shroudtopia: „{delay.Label}“ geändert", OtherLoaders.LastChange(test.Install));
        OtherLoaders.Undo(test.Install);
        Check.Equal(Config, test.Read("shroudtopia.json"));

        test = new();
        test.Write("powrprof.dll", "MZ PluginLoader.log");
        test.Write("plugins/AutolootCoop.dll", "MZ AutolootCoop");
        const string ini = "Enabled=1\n# Passive radius in meters, 1-50 (vanilla 1.75)\nRadius=15\n# 1 = new thing, 0 = not\nNewThing=0\n# Two of 1-9 players\nOther=3\nBlacklistItems=\n";
        test.Write("AutolootCoop.ini", ini);
        Check.Equal("Enabled:bool Radius:number NewThing:bool Other:text BlacklistItems:text", string.Join(" ", Loader(test, "autolootcoop").Settings.Select(s => $"{s.Key}:{s.Kind}")));
        Set("Enabled", "aus");
        Set("Radius", "2,5");
        Set("NewThing", "true");
        Check.Equal(ini.Replace("Enabled=1", "Enabled=0").Replace("Radius=15", "Radius=2.5").Replace("NewThing=0", "NewThing=1"), test.Read("AutolootCoop.ini"));
        Check.Fails(ExitCode.Usage, () => Set("Radius", "51"));
        Check.Fails(ExitCode.Usage, () => Set("Enabled", "2"));

        void Set(string key, string value) => OtherLoaders.Set(test.Install, "autolootcoop", "", Loader(test, "autolootcoop").Settings.Single(s => s.Key == key), value);
    }

    [Test(3)]
    public static void OnlyAllowedValuesAreWritten()
    {
        TestInstall test = Greeneye();
        test.Write("greeneye/auto-loot/mod.json", """{"id": "auto-loot"}""");
        const string ini = "[Loot]\nchests = off\nradius = 5\nsmashing=Yes\n; between, 2-8\nunknown=3\n; between, 2-8\nbroken=30\n";
        test.Write("greeneye/auto-loot/autoloot.ini", ini);
        Set("chests", "an");
        Set("smashing", "aus");
        Set("radius", "7,5");
        Set("broken", "99");
        Check.Equal("[Loot]\nchests = on\nradius = 7.5\nsmashing=no\n; between, 2-8\nunknown=3\n; between, 2-8\nbroken=99\n", test.Read("greeneye/auto-loot/autoloot.ini"));
        foreach ((string key, string value) in new[] { ("chests", "Quatsch"), ("smashing", "3"), ("radius", "0"), ("radius", "51"), ("radius", "weit"), ("unknown", "9") })
            Check.Fails(ExitCode.Usage, () => Set(key, value));

        test = Shroudtopia("""{"active": true, "mods": {"minimap_mod": {"active": true, "max_icons": 64, "position": "bottom-right", "toggle_key": "F10", "map_style": "own"}}}""");
        test.Write("mods/minimap_mod/mod.json", """{"id": "minimap_mod"}""");
        test.Write("mods/minimap_mod/x.dll", "MZ");
        foreach ((string key, string value) in new[] { ("max_icons", "-3,5"), ("max_icons", "3,5"), ("max_icons", "-3"), ("position", "links-oben") })
            Check.Fails(ExitCode.Usage, () => OtherLoaders.Set(test.Install, "shroudtopia", "minimap_mod", Setting(test, "shroudtopia", "minimap_mod", key), value));
        OtherLoaders.Set(test.Install, "shroudtopia", "minimap_mod", Setting(test, "shroudtopia", "minimap_mod", "position"), "TOP-RIGHT");
        Check.That(test.Read("shroudtopia.json").Contains("\"position\": \"top-right\""));
        // Our own edition of the same mod knows its settings better.
        Check.That(Setting(test, "shroudtopia", "minimap_mod", "toggle_key") is { Kind: "text" });
        test.Add(Packages.FromExample("esl.mod.minimap.json"));
        SettingField own = Settings.Read(test.Install, Installation.TemplateFolder, "minimap_mod").First(f => f.Type == "key" && f.Key != "toggle_key");
        test.Write("shroudtopia.json", "{\"mods\": {\"minimap_mod\": {\"" + own.Key + "\": \"F7\"}}}");
        Check.That(Setting(test, "shroudtopia", "minimap_mod", own.Key) is { Kind: "choice" } key2 && key2.Label == own.Label && key2.Choices.Contains("F8"));

        void Set(string key, string value) => OtherLoaders.Set(test.Install, "greeneye", "auto-loot", Setting(test, "greeneye", "auto-loot", key, "Loot"), value);
    }

    [Test(3)]
    public static void AChainedLoaderIsShownButNotSwitched()
    {
        TestInstall test = Greeneye();
        File.Move(test.PathOf("dbgcore.dll"), test.PathOf("green.dll"));
        Check.That(Loader(test, "greeneye") is { IsOn: false, CanSwitch: false } alone && alone.Note.Contains("dbgcore.dll"));
        test.Write("dinput8-chain.ini", "[Chain]\r\ngreen.dll\r\n");
        Check.That(Loader(test, "greeneye") is { IsOn: true, CanSwitch: false } chained && chained.Note.Contains("dinput8-chain.ini") && chained.Note.Contains("green.dll"), Loader(test, "greeneye").Note);
    }

    [Test(3)]
    public static void OurLoaderSaysWhereToSwitchAKnownOneOff()
    {
        TestInstall test = new();
        test.Write("dinput8.dll", "MZ shroudforge/x");
        try
        {
            test.WithLoader();
            Check.That(false, "their file was overwritten");
        }
        catch (EslException e)
        {
            Check.That(e.Code == ExitCode.ForeignFileInTheWay && e.Message.Contains("Schalte ShroudForge zuerst unter „Andere Loader“ aus"), e.Message);
        }
        Check.Equal("MZ shroudforge/x", test.Read("dinput8.dll"));
        OtherLoaders.SwitchLoader(test.Install, "shroudforge", false);
        test.WithLoader();
        Check.Equal(ProxyState.Ours, Proxy.StateOf(test.Install));
    }

    /// <summary>The user's own files, only read and only copied into a temporary folder.</summary>
    [Test(3)]
    public static void RealFiles()
    {
        TestInstall test = new TestInstall().WithLoader();
        foreach (string file in new[] { "shroudtopia.json", "shroudtopia.dll", "winmm.dll", "dbgcore.dll", "mods/loot_mod/mod.json", "mods/loot_mod/loot_mod.dll", "mods/minimap_mod/mod.json",
            "mods/minimap_mod/minimap_mod.dll", "greeneye/town-portal/mod.json", "greeneye/town-portal/town-portal.ini" })
            test.Write(file, File.ReadAllBytes(Sources.Baseline(file)));
        string before = Others(test);
        IReadOnlyList<OtherLoader> all = OtherLoaders.Read(test.Install);
        Check.Equal("shroudtopia greeneye", string.Join(" ", all.Select(l => l.Id)));
        Check.That(all.All(l => l.CanSwitch && l.Mods.Count > 0 && l.Mods.All(m => m.CanSwitch)));
        Check.That(all[1].Mods.Single().Settings.Count > 10 && all[1].Mods.Single().Settings.All(s => s.Label != s.Key), string.Join(", ", all[1].Mods.Single().Settings.Where(s => s.Label == s.Key).Select(s => s.Key)));
        int changes = 0;
        foreach (OtherLoader loader in all)
        {
            foreach (OtherMod mod in loader.Mods)
            {
                foreach (OtherSetting setting in mod.Settings)
                {
                    OtherLoaders.Set(test.Install, loader.Id, mod.Id, setting, setting.Kind switch { "bool" => setting.Value == "true" ? "false" : "true", "number" => (setting.Value == "1" ? "2" : "1"), "choice" => setting.Choices.First(c => c != setting.Value), _ => "xyz" });
                    ++changes;
                }
                OtherLoaders.SwitchMod(test.Install, loader.Id, mod.Id, !mod.IsOn);
                ++changes;
            }
            OtherLoaders.SwitchLoader(test.Install, loader.Id, !loader.IsOn);
            ++changes;
        }
        for (; changes > 0; --changes)
            Check.Equal(1, OtherLoaders.Undo(test.Install).Count);
        Check.Equal(before, Others(test));
    }
}
