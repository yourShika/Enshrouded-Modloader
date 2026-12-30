using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Esl.Core;

namespace Esl.Tests;

/// <summary>One entry of a test zip. Unix mode 0xA1FF makes a link.</summary>
internal sealed record ZipItem(string Name, byte[] Data, int UnixMode = 0, bool Stored = false);

/// <summary>Builds packages: good ones and, by changing the list, hostile ones.</summary>
internal static class Packages
{
    public static byte[] Text(string text) => Encoding.UTF8.GetBytes(text);

    public static string Zip(IEnumerable<ZipItem> items)
    {
        string path = Path.Combine(TestFolder.New("zip"), "paket.zip");
        using ZipArchive zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (ZipItem item in items)
        {
            ZipArchiveEntry entry = zip.CreateEntry(item.Name, item.Stored ? CompressionLevel.NoCompression : CompressionLevel.Fastest);
            entry.ExternalAttributes = item.UnixMode << 16;
            using Stream stream = entry.Open();
            stream.Write(item.Data);
        }
        return path;
    }

    /// <summary>A valid native mod. change edits the manifest before it is packed.</summary>
    public static List<ZipItem> Mod(string id, string version, Action<JsonObject>? change = null, params ZipItem[] more)
    {
        List<ZipItem> files = new() { new ZipItem($"{id}.dll", FakeDll.Build(new[] { "CreateModInstance", "EslModOpen" }, id + version)) };
        files.AddRange(more);
        JsonObject manifest = ManifestOf(id, version, $"{id}.dll");
        foreach (ZipItem file in files)
            manifest["files"]![file.Name] = Core.Files.Sha256(file.Data);
        change?.Invoke(manifest);
        files.Add(new ZipItem(Manifest.FileName, Documents.ToBytes(manifest)));
        return files;
    }

    public static JsonObject ManifestOf(string id, string version, string entry, string type = Manifest.TypeNative) => new()
    {
        ["schema"] = 1, ["id"] = id, ["name"] = "Test " + id, ["version"] = version,
        ["sides"] = new JsonArray("client", "server"), ["entry"] = new JsonObject { ["type"] = type, ["file"] = entry },
        ["abi"] = 1, ["loader"] = ">=0.9.0 <2.0.0", ["game"] = new JsonObject { ["tested"] = new JsonArray("27410447"), ["policy"] = "warn" },
        ["requires"] = new JsonArray(), ["conflicts"] = new JsonArray(),
        ["counterpart"] = new JsonObject { ["required"] = false, ["note"] = new JsonObject { ["de"] = "Mitspieler brauchen nichts." } },
        ["files"] = new JsonObject(),
    };

    /// <summary>The 2.0.0 packages with the manifests of the contract examples and invented files.</summary>
    public static List<ZipItem> FromExample(string example)
    {
        JsonObject manifest = Documents.ParseObject(File.ReadAllBytes(Path.Combine(Sources.Contracts, "examples", example)));
        List<ZipItem> files = new();
        foreach (string name in manifest.Object("files")!.Select(f => f.Key).ToList())
        {
            byte[] data = name == "esl.settings.json" ? File.ReadAllBytes(Path.Combine(Sources.Contracts, "examples", "esl.settings.json"))
                : name.EndsWith(".dll", StringComparison.Ordinal) ? FakeDll.Build(new[] { "EslModOpen", "CreateModInstance" }, name + "2.0.0") : Text("{}");
            manifest["files"]![name] = Core.Files.Sha256(data);
            files.Add(new ZipItem(name, data));
        }
        files.Add(new ZipItem(Manifest.FileName, Documents.ToBytes(manifest)));
        return files;
    }

    /// <summary>The same package with another settings page.</summary>
    public static List<ZipItem> WithSettings(List<ZipItem> package, byte[] settings)
    {
        JsonObject manifest = Documents.ParseObject(package.First(f => f.Name == Manifest.FileName).Data);
        manifest["files"]!["esl.settings.json"] = Core.Files.Sha256(settings);
        return package.Where(f => f.Name != "esl.settings.json" && f.Name != Manifest.FileName)
            .Append(new ZipItem("esl.settings.json", settings)).Append(new ZipItem(Manifest.FileName, Documents.ToBytes(manifest))).ToList();
    }

    /// <summary>The server part with its own settings page. Before 2.1.0 it did not know "everyone".</summary>
    public static List<ZipItem> ServerMod(string version = "2.1.0")
    {
        List<ZipItem> files = WithSettings(FromExample("esl.mod.server.json"), Text("""
            {"schema": 1, "fields": [
              {"file": "loot_server_settings.json", "key": "enabled", "type": "bool", "label": {"de": "Automatisches Sammeln auf diesem Server"},
               "help": {"de": "Gilt nur für Spieler, die du unter „Für wen?“ eingeschaltet hast."}, "default": false, "live": true},
              {"file": "loot_server_settings.json", "key": "observe_only", "type": "bool", "label": {"de": "Nur prüfen, nichts einsammeln"}, "default": false, "live": true}]}
            """));
        JsonObject manifest = Documents.ParseObject(files[^1].Data);
        manifest["version"] = version;
        files[^1] = new ZipItem(Manifest.FileName, Documents.ToBytes(manifest));
        return files;
    }

    /// <summary>The same files as they lie in a server folder, to be extracted there.</summary>
    public static List<ZipItem> InPlace(List<ZipItem> package, string id) => package.Select(f => f with { Name = $"esl/mods/{id}/{f.Name}" }).ToList();

    /// <summary>A loader from 0.11.0 on: only the one for the game has the overlay.</summary>
    public static List<ZipItem> NewLoader(Side side, ushort minor = 11)
    {
        List<ZipItem> files = Loader(0).Where(f => !f.Name.EndsWith(".sha256.txt", StringComparison.Ordinal) && f.Name != "dinput8.dll").ToList();
        files.Add(new ZipItem("dinput8.dll", FakeDll.Build(new[] { "DirectInput8Create" }, "", true, Proxy.ProductName, (0, minor, 0))));
        if (side == Side.Client)
            files.Add(new ZipItem("esl/loader/overlay/esl_overlay.dll", FakeDll.Build(new[] { "EslOverlaySet1" }, "overlay")));
        return files;
    }

    public static List<ZipItem> Loader(ushort patch = 0, string product = Proxy.ProductName)
    {
        List<ZipItem> files = new()
        {
            new ZipItem("dinput8.dll", FakeDll.Build(new[] { "DirectInput8Create" }, "", true, product, (0, 9, patch))),
            new ZipItem("esl/loader/esl_core.dll", FakeDll.Build(new[] { "EslCoreStart" }, "core" + patch)),
            new ZipItem("esl/loader/foreign.json", File.ReadAllBytes(Path.Combine(Sources.Repository, "loader", "foreign.json"))),
        };
        string sums = string.Concat(files.Select(f => $"{Core.Files.Sha256(f.Data)}  {f.Name}\n"));
        files.Add(new ZipItem("Enshrouded-Modloader.sha256.txt", Text(sums)));
        files.Add(new ZipItem("INSTALL.txt", Text("Anleitung")));
        return files;
    }

    /// <summary>Classic package of an installed 1.0.0-type mod from the user's saved files, without user files.</summary>
    public static string FromBaseline(string id, string userFile)
    {
        string folder = Sources.Baseline("mods/" + id);
        return Zip(Core.Files.List(folder).Where(f => f != userFile && !f.StartsWith(userFile + "/", StringComparison.Ordinal))
            .Select(f => new ZipItem($"mods/{id}/{f}", File.ReadAllBytes(Core.Files.Join(folder, f)))));
    }
}

/// <summary>The profiles that versions up to 0.9 wrote with the first installation.</summary>
internal static class OldProfiles
{
    /// <summary>Both mods of the client as 0.9 left them: four ready-made profiles and no mode.json.</summary>
    public static TestInstall Install()
    {
        TestInstall test = new TestInstall().WithLoader();
        test.Add(Packages.FromExample("esl.mod.json"));
        test.Add(Packages.FromExample("esl.mod.minimap.json"));
        File.Delete(test.PathOf("esl/profiles/standard.json"));
        File.Delete(test.PathOf("esl/state/mode.json"));
        Write(test, "vanilla", "Vanilla");
        Write(test, "nur-minimap", "Nur Minimap", "minimap_mod");
        Write(test, "nur-loot", "Nur Loot", "loot_mod");
        Write(test, "beide", "Beide", "minimap_mod", "loot_mod");
        return test;
    }

    /// <summary>The same beside other loaders: Shroudtopia is set to inactive, and the only mod of Greeneye Loader is off.</summary>
    public static TestInstall WithOtherLoaders()
    {
        TestInstall test = Install();
        test.Write("shroudtopia.dll", "x");
        test.Write("winmm.dll", Packages.Text("shroudtopia.dll"));
        test.Write("shroudtopia.json", """{"active": false, "mods": {"minimap_mod": {"active": true}}}""");
        test.Write("mods/minimap_mod/minimap_mod.dll", "x");
        test.Write("mods/minimap_mod/mod.json", """{"id": "minimap_mod", "name": "Embervale Minimap", "version": "0.4.46"}""");
        test.Write("dbgcore.dll", System.Text.Encoding.Unicode.GetBytes("MZ Greeneye Loader"));
        test.Write("greeneye/town-portal/mod.json", """{"id": "town-portal", "name": "Town Portals", "version": "2.0.10", "description": "Portals between two places.", "enabled": false}""");
        return test;
    }

    public static void Write(TestInstall test, string id, string name, params string[] mods) => test.Write($"esl/profiles/{id}.json", Documents.ToBytes(new JsonObject
    {
        ["schema"] = 1, ["id"] = id, ["name"] = name, ["side"] = test.Install.Side.Id(),
        ["mods"] = new JsonObject(mods.Select(m => KeyValuePair.Create(m, (JsonNode?)new JsonObject { ["enabled"] = true }))), ["template"] = id,
    }));
}

/// <summary>A temporary game folder. The program in it is only a text file, unless a test needs a process.</summary>
internal sealed class TestInstall
{
    public TestInstall(Side side = Side.Client, string build = "27410447", string? parent = null)
    {
        string steam = parent ?? TestFolder.New("steam");
        string app = side == Side.Client ? Steam.ClientAppId : Steam.ServerAppId;
        string name = side == Side.Client ? "Enshrouded" : "EnshroudedServer";
        Folder = Path.Combine(steam, "steamapps", "common", name);
        DataRoot = Path.Combine(steam, "appdata");
        Directory.CreateDirectory(Folder);
        Write(Installation.ExeNameOf(side), "not a program");
        File.WriteAllText(Path.Combine(steam, "steamapps", $"appmanifest_{app}.acf"),
            $"\"AppState\"\n{{\n\t\"appid\"\t\t\"{app}\"\n\t\"StateFlags\"\t\t\"4\"\n\t\"installdir\"\t\t\"{name}\"\n\t\"buildid\"\t\t\"{build}\"\n\t\"LastOwner\"\t\t\"76561190000000001\"\n}}\n");
        Install = Installation.Open(Folder, DataRoot);
    }

    public string Folder { get; }
    public string DataRoot { get; }
    public Installation Install { get; }

    public string PathOf(string relative) => Core.Files.Join(Folder, relative);

    public void Write(string relative, string text) => Write(relative, Packages.Text(text));

    public void Write(string relative, byte[] data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PathOf(relative))!);
        File.WriteAllBytes(PathOf(relative), data);
    }

    public string Read(string relative, bool shared = false)
    {
        using FileStream stream = new(PathOf(relative), FileMode.Open, FileAccess.Read, shared ? FileShare.ReadWrite | FileShare.Delete : FileShare.Read);
        using StreamReader reader = new(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    public OperationReport Add(IEnumerable<ZipItem> package) => Installer.Install(Install, Packages.Zip(package));

    /// <summary>Writes the entry that the core makes after exactly these mods broke twice. The name of the set is contracts 4.3.</summary>
    public void LockSet(params string[] mods)
    {
        string lines = string.Concat(mods.Order(StringComparer.Ordinal).Select(mod =>
        {
            JsonObject manifest = Documents.ParseObject(File.ReadAllBytes(PathOf($"esl/mods/{mod}/{Manifest.FileName}")));
            return $"{mod} {manifest.Text("version")} {manifest.Object("files")!.Text(manifest.Object("entry")!.Text("file"))}\n";
        }));
        string snapshot = Core.Files.Sha256(Packages.Text(lines))[..16];
        Write("esl/state/quarantine.json", $$"""{"schema": 1, "mods": [], "snapshots": [{"snapshot": "{{snapshot}}", "failures": 2, "since": "2026-12-24T12:00:00Z"}]}""");
    }

    /// <summary>State of everything that counts: without locks, empty folders and the staging area.</summary>
    public string Snapshot() => TestFolder.Snapshot(Folder, f => !f.StartsWith("esl/staging/", StringComparison.Ordinal));

    public TestInstall WithLoader()
    {
        Add(Packages.Loader());
        return this;
    }

    /// <summary>Puts a real program under the name of the game, so that it can run.</summary>
    public TestInstall WithRealProgram(int startTime, int saveTime, int queryPort = 0)
    {
        string source = Path.Combine(Sources.Repository, "launcher", "tests", "FakeServer", "bin", Output.Configuration, "net10.0");
        foreach (string file in Core.Files.List(source))
            Write(file, File.ReadAllBytes(Core.Files.Join(source, file)));
        if (Install.Side == Side.Client)
            Write("enshrouded.exe", File.ReadAllBytes(Path.Combine(source, "enshrouded_server.exe")));
        Write("fake-server.txt", $"{startTime} {saveTime}" + (queryPort > 0 ? $" {queryPort}" : ""));
        return this;
    }
}

internal static class Output
{
#if DEBUG
    public const string Configuration = "Debug";
#else
    public const string Configuration = "Release";
#endif

    /// <summary>Runs esl.exe with its own data folder. Returns the JSON output.</summary>
    public static (int Code, JsonObject Json) Esl(TestInstall install, params string[] args)
    {
        (int code, string text, _) = Run(install.DataRoot, args.Concat(new[] { "--json", "--install", install.Folder }).ToArray());
        JsonObject json = Documents.ParseObject(Packages.Text(text));
        Check.Equal(code, (int)json.Number("exitCode"));
        return (code, json);
    }

    /// <summary>The same with a text as its input. Returns everything that it printed.</summary>
    public static (int Code, string Text) EslWithInput(TestInstall install, string input, params string[] args)
    {
        (int code, string text, string error) = Run(install.DataRoot, args.Concat(new[] { "--install", install.Folder }).ToArray(), input);
        return (code, text + error);
    }

    public static (int Code, string Out, string Error) Run(string dataRoot, params string[] args) => Run(dataRoot, args, null);

    private static (int Code, string Out, string Error) Run(string dataRoot, string[] args, string? input)
    {
        string exe = Path.Combine(Sources.Repository, "launcher", "Esl.Cli", "bin", Configuration, "net10.0", "esl.exe");
        ProcessStartInfo start = new(exe)
        {
            CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
            RedirectStandardInput = input != null, StandardInputEncoding = input != null ? new UTF8Encoding(false) : null,
        };
        start.Environment["ESL_LAUNCHER_DATA"] = dataRoot;
        foreach (string arg in args)
            start.ArgumentList.Add(arg);
        using Process process = Process.Start(start)!;
        if (input != null)
        {
            process.StandardInput.Write(input);
            process.StandardInput.Close();
        }
        Task<string> error = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output, error.Result);
    }
}
