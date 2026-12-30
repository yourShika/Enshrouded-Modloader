using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Esl.Core;

/// <summary>
/// A checked zip file. Everything is checked before anything is written, and no file from it is ever
/// loaded or run (loader.md 5). The zip stays open and locked against changes until Dispose.
/// </summary>
public sealed class Package : IDisposable
{
    public const int MaxEntries = 5000;
    public const long MaxBytes = 512L * 1024 * 1024;

    private const int LinkMode = 0xA000;
    private const string LoaderFolder = "esl/loader/";
    private const string ModsFolder = "esl/mods/";

    private static readonly uint[] CrcTable = Enumerable.Range(0, 256).Select(i =>
    {
        uint value = (uint)i;
        for (int bit = 0; bit < 8; ++bit)
            value = (value & 1) != 0 ? 0xEDB88320 ^ (value >> 1) : value >> 1;
        return value;
    }).ToArray();

    private readonly FileStream stream;
    private readonly ZipArchive zip;
    /// <summary>File path in the zip to entry, without folders.</summary>
    private readonly Dictionary<string, ZipArchiveEntry> entries = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Relative target path to entry: what will be installed.</summary>
    private readonly Dictionary<string, ZipArchiveEntry> content = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> hashes = new(StringComparer.OrdinalIgnoreCase);

    private Package(FileStream stream, ZipArchive zip)
    {
        this.stream = stream;
        this.zip = zip;
    }

    /// <summary>Null for the package of the loader itself.</summary>
    public Manifest? Manifest { get; private set; }

    public bool IsLoader => Manifest == null;

    /// <summary>Hash of the zip file itself.</summary>
    public string Sha256 { get; private set; } = "";

    /// <summary>Remarks for the user, for example about the unknown origin.</summary>
    public List<string> Notes { get; } = new();

    /// <summary>Relative path to SHA-256 of everything that will be installed, without the manifest.</summary>
    public IReadOnlyDictionary<string, string> Content => hashes;

    public static Package Open(string path)
    {
        if (Directory.Exists(path))
            throw new EslException(ExitCode.Usage, "Das ist ein Ordner. Bitte die Zip-Datei selbst angeben, nicht entpackt.");
        if (!File.Exists(path))
            throw new EslException(ExitCode.Usage, $"Die Datei „{Path.GetFileName(path)}“ wurde nicht gefunden.");
        FileStream? stream = null;
        Package? package = null;
        try
        {
            stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            // An empty file is a broken download, so it gets the text for damage.
            if (stream.Length > 0 && (stream.ReadByte() != 'P' || stream.ReadByte() != 'K'))
                throw Refuse("Das ist keine Zip-Datei. Bitte die Zip-Datei selbst angeben, nicht entpackt.");
            stream.Position = 0;
            package = new Package(stream, new ZipArchive(stream, ZipArchiveMode.Read));
            package.CheckEntries();
            package.Recognise();
            package.CheckSumFile(path);
            // Read through a second handle: the open one lets nobody write.
            package.Sha256 = Files.Sha256(path);
            return package;
        }
        catch (Exception e)
        {
            package?.Dispose();
            stream?.Dispose();
            if (e is InvalidDataException or JsonException or NotSupportedException or EndOfStreamException or ArgumentException)
                throw Refuse("Das Archiv ist beschädigt oder unvollständig.", e);
            throw;
        }
    }

    /// <summary>One file of the content.</summary>
    public byte[] Read(string file) => ReadEntry(content[file]);

    /// <summary>Writes the content into an empty folder and checks every hash again while writing.</summary>
    public void Extract(string directory)
    {
        Directory.CreateDirectory(directory);
        foreach ((string file, ZipArchiveEntry entry) in content)
        {
            byte[] data = ReadEntry(entry);
            if (Files.Sha256(data) != hashes[file])
                throw Refuse($"Die Prüfsumme von „{file}“ stimmt nicht.");
            string target = SafeNames.Resolve(directory, file);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using FileStream output = new(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            output.Write(data);
            output.Flush(flushToDisk: true);
        }
        if (Manifest != null)
            Files.WriteAtomic(Path.Combine(directory, Manifest.FileName), Documents.ToBytes(Manifest.Root));
    }

    public void Dispose()
    {
        zip.Dispose();
        stream.Dispose();
    }

    private static EslException Refuse(string reason, Exception? inner = null) => new(ExitCode.InvalidPackage, $"Paket abgelehnt: {reason}", inner);

    // Names, links, doubles and size, for every entry, also for those that will not be used.
    private void CheckEntries()
    {
        if (zip.Entries.Count > MaxEntries)
            throw Refuse($"Es enthält mehr als {MaxEntries} Dateien.");
        long total = 0;
        HashSet<string> folders = new(StringComparer.OrdinalIgnoreCase);
        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            // Some programs write backslashes. Every check runs on the changed name, and only that one is used.
            string path = entry.FullName.Replace('\\', '/');
            bool isFolder = path.EndsWith('/');
            string name = isFolder ? path[..^1] : path;
            if (SafeNames.PathProblem(name) is string problem)
                throw Refuse($"Unzulässiger Name „{Printable(entry.FullName)}“ ({problem}).");
            if (((entry.ExternalAttributes >> 16) & 0xF000) == LinkMode || (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0)
                throw Refuse($"„{name}“ ist eine Verknüpfung.");
            total += entry.Length;
            if (total > MaxBytes)
                throw Refuse($"Entpackt ist es größer als {MaxBytes / 1024 / 1024} MB.");
            if (isFolder)
                folders.Add(name);
            else if (!entries.TryAdd(name, entry))
                throw Refuse($"„{name}“ ist doppelt enthalten.");
            for (int slash = name.LastIndexOf('/'); slash > 0; slash = name.LastIndexOf('/', slash - 1))
                folders.Add(name[..slash]);
        }
        if (entries.Keys.FirstOrDefault(folders.Contains) is string both)
            throw Refuse($"„{both}“ ist zugleich Datei und Ordner.");
    }

    private void Recognise()
    {
        List<string> inPlace = entries.Keys.Where(k => k.StartsWith(ModsFolder, StringComparison.OrdinalIgnoreCase) && k.EndsWith("/" + Manifest.FileName, StringComparison.OrdinalIgnoreCase)
            && k.Count(c => c == '/') == 3).ToList();
        if (entries.ContainsKey(Manifest.FileName))
            ReadEslPackage(entries);
        else if (inPlace.Count > 0 && !entries.ContainsKey(Installation.ProxyName))
            ReadPackageInPlace(inPlace);
        else if (entries.ContainsKey(Installation.ProxyName) && entries.Keys.Any(k => k.StartsWith(LoaderFolder, StringComparison.OrdinalIgnoreCase)))
            ReadLoaderPackage();
        else if (OtherLoaderIn() is JsonObject other)
            throw new OtherLoaderPackageException(other.Text("name").Replace(" Loader", "", StringComparison.Ordinal), changesGameFiles: other.Text("id") is "eml" or "shroudforge");
        else
            ReadShroudtopiaPackage();
    }

    // The same marks as in the game folder. First the files that surely belong to one loader: the packages for the
    // Greeneye Loader also have a folder "kiln".
    private JsonObject? OtherLoaderIn()
    {
        List<JsonObject> known = ForeignScanner.BuiltInRules().Objects("entries").Where(e => e["startFiles"] != null).ToList();
        return known.FirstOrDefault(e => e.Objects("startFiles").Any(r => r["contains"] != null && Has(r)))
            // Its mods can also come without it.
            ?? (entries.Keys.Any(k => k.StartsWith("greeneye/", StringComparison.OrdinalIgnoreCase)) ? known.First(e => e.Text("id") == "greeneye") : null)
            ?? known.FirstOrDefault(e => e.Objects("anyOf").Any(Has));

        bool Has(JsonObject rule)
        {
            string path = rule.Text("path");
            if (!entries.TryGetValue(path, out ZipArchiveEntry? entry))
                return rule.Count == 1 && entries.Keys.Any(k => k.StartsWith(path + "/", StringComparison.OrdinalIgnoreCase));
            byte[] data = ReadEntry(entry);
            return (rule["contains"] == null || ForeignScanner.Contains(data, rule.Text("contains"))) && (rule["sha256"] == null || Files.Sha256(data) == rule.Text("sha256"));
        }
    }

    // Made to be extracted into the folder of the server or the game, too: the same files, below esl/mods/<id>/.
    private void ReadPackageInPlace(List<string> manifests)
    {
        if (manifests.Count > 1)
            throw Refuse($"Darin sind mehrere Mods: {string.Join(", ", manifests.Select(m => m.Split('/')[2]))}. ESL Loader braucht für jede Mod eine eigene Zip-Datei.");
        string prefix = manifests[0][..^Manifest.FileName.Length];
        if (entries.Keys.FirstOrDefault(k => !k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) is string other)
            throw Refuse($"„{other}“ gehört nicht zur Mod in „{prefix}“.");
        ReadEslPackage(entries.ToDictionary(e => e.Key[prefix.Length..], e => e.Value, StringComparer.OrdinalIgnoreCase));
        if (prefix != $"{ModsFolder}{Manifest!.Id}/")
            throw Refuse($"Der Ordner „{prefix}“ passt nicht zur Mod „{Manifest.Id}“.");
    }

    private void ReadEslPackage(Dictionary<string, ZipArchiveEntry> files)
    {
        Manifest manifest = Manifest.TryCreate(Documents.ParseObject(ReadEntry(files[Manifest.FileName])), out string problem) ?? throw Refuse(problem);
        if (manifest.Id == Installation.LoaderOwner)
            throw Refuse($"Die ID „{manifest.Id}“ ist vergeben.");
        foreach (string file in files.Keys.Where(k => k != Manifest.FileName))
        {
            if (!manifest.ModFiles.ContainsKey(file))
                throw Refuse($"„{file}“ steht nicht in der Dateiliste des Pakets.");
        }
        foreach ((string file, string hash) in manifest.ModFiles)
        {
            if (!files.TryGetValue(file, out ZipArchiveEntry? listed))
                throw Refuse($"„{file}“ fehlt im Archiv.");
            Add(file, listed, hash);
        }
        RequireEntry(manifest.EntryFile, manifest.EntryType == Manifest.TypeNative ? "EslModOpen" : "CreateModInstance");
        if (manifest.SettingsFile != null)
        {
            Document settings = Documents.Classify(Documents.ParseObject(ReadEntry(content[manifest.SettingsFile])), "esl.settings");
            if (!settings.IsValid)
                throw Refuse($"„{manifest.SettingsFile}“ ist ungültig. {settings.Problem}");
        }
        Manifest = manifest;
        if (manifest.IsExperimental)
            Notes.Add("Diese Mod ist als experimentell gekennzeichnet.");
        Notes.Add("Die Prüfsummen zeigen, dass das Paket vollständig ist. Sie beweisen nicht, von wem es stammt.");
    }

    // The classic layout: a folder with mod.json, with or without "mods/" in front. The manifest is written here (contracts 4.4).
    private void ReadShroudtopiaPackage()
    {
        List<string> folders = entries.Keys.Where(k => k.Contains('/'))
            .Select(k => k.Split('/', 3)).Select(p => p[0].Equals("mods", StringComparison.OrdinalIgnoreCase) && p.Length > 2 ? $"{p[0]}/{p[1]}" : p[0])
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        List<string> mods = folders.Where(f => entries.ContainsKey(f + "/mod.json")).ToList();
        if (mods.Count == 0)
            throw Refuse("Es ist weder ein Paket für ESL Loader noch eine Mod für Shroudtopia.");
        if (mods.Count > 1)
            throw Refuse($"Darin sind mehrere Mods: {string.Join(", ", mods.Select(m => m[(m.IndexOf('/') + 1)..]))}. ESL Loader braucht für jede Mod eine eigene Zip-Datei.");
        if (folders.Count > 1)
            throw Refuse($"Neben der Mod liegt noch der Ordner „{folders.First(f => f != mods[0])}“. ESL Loader braucht eine Zip-Datei, in der nur die Mod liegt.");
        string prefix = mods[0] + "/";
        Dictionary<string, ZipArchiveEntry> files = entries.Where(e => e.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .ToDictionary(e => e.Key[prefix.Length..], e => e.Value, StringComparer.OrdinalIgnoreCase);
        JsonObject mod = Documents.ParseObject(ReadEntry(files["mod.json"]));
        List<string> starters = files.Keys.Where(f => f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            .Where(f => PortableExecutable.TryRead(ReadEntry(files[f]))?.Exports.Contains("CreateModInstance") == true).ToList();
        if (starters.Count != 1)
            throw Refuse(starters.Count == 0 ? $"„{mod.Text("name", mod.Text("id"))}“ ist keine Mod für Shroudtopia. Vielleicht gehört sie zu EML oder ShroudForge, dann kommt ihr Ordner in den Ordner „mods“ beim Spiel."
                : $"Es sind mehrere Startdateien enthalten: {string.Join(", ", starters)}.");

        JsonObject root = ShroudtopiaManifest.Create(mod, starters[0]);
        List<string> userFiles = root.Texts("userFiles");
        JsonObject hashList = root.Child("files");
        foreach ((string file, ZipArchiveEntry entry) in files.OrderBy(f => f.Key, StringComparer.Ordinal))
        {
            string hash = Files.Sha256(ReadEntry(entry));
            Add(file, entry, hash);
            if (!userFiles.Any(u => file.Equals(u, StringComparison.OrdinalIgnoreCase) || file.StartsWith(u + "/", StringComparison.OrdinalIgnoreCase)))
                hashList[file] = hash;
        }
        Manifest = Manifest.TryCreate(root, out string problem) ?? throw Refuse(problem);
        if (Manifest.Id == Installation.LoaderOwner)
            throw Refuse($"Die ID „{Manifest.Id}“ ist vergeben.");
        if (ShroudtopiaManifest.HasOwnPackage(Manifest.Id, Manifest.Version))
            throw Refuse($"Diese Ausgabe von „{Manifest.Name}“ ist nur für Shroudtopia. Für ESL Loader gibt es die Zip mit „-esl.zip“ am Ende. Bitte nimm die.");
        Notes.Add("Herkunft nicht geprüft. Die Mod ist für Shroudtopia gebaut und läuft über den Adapter.");
        NoteIgnored(entries.Keys.Where(k => !k.Contains('/')));
    }

    // The hash of the whole zip lies next to it on the download page, in "<name>.sha256.txt".
    private void CheckSumFile(string path)
    {
        string sums = Path.ChangeExtension(path, ".sha256.txt");
        if (!File.Exists(sums) || !ReadSums(Files.ReadAll(sums)).TryGetValue(Path.GetFileName(path), out string? expected))
            return;
        if (Files.Sha256(path) != expected)
            throw Refuse($"Die Datei passt nicht zu „{Path.GetFileName(sums)}“. Bitte noch einmal herunterladen.");
        Notes.Add($"Die Prüfsumme aus „{Path.GetFileName(sums)}“ stimmt.");
    }

    // Lines like "<64 digits>  <file>".
    private static Dictionary<string, string> ReadSums(byte[] text)
    {
        Dictionary<string, string> sums = new(StringComparer.OrdinalIgnoreCase);
        foreach (string line in Encoding.UTF8.GetString(text).Split('\n'))
        {
            string[] parts = line.Trim().Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2 && parts[0].Length == 64)
                sums[parts[1].TrimStart('*').Replace('\\', '/')] = parts[0].ToLowerInvariant();
        }
        return sums;
    }

    // dinput8.dll and esl/loader/. It has no manifest, so a list of hashes is used if the zip has one.
    private void ReadLoaderPackage()
    {
        string? list = entries.Keys.FirstOrDefault(k => k.EndsWith(".sha256.txt", StringComparison.OrdinalIgnoreCase));
        Dictionary<string, string>? listed = list == null ? null : ReadSums(ReadEntry(entries[list]));
        foreach ((string file, ZipArchiveEntry entry) in entries)
        {
            bool isPayload = file.Equals(Installation.ProxyName, StringComparison.OrdinalIgnoreCase)
                || file.StartsWith(LoaderFolder, StringComparison.OrdinalIgnoreCase);
            if (!isPayload)
                continue;
            string hash = listed == null ? Files.Sha256(ReadEntry(entry))
                : listed.GetValueOrDefault(file) ?? throw Refuse($"„{file}“ steht nicht in „{list}“.");
            Add(file, entry, hash);
        }
        RequireEntry(Installation.ProxyName, "DirectInput8Create");
        if (!content.ContainsKey(LoaderFolder + "esl_core.dll"))
            throw Refuse("„esl_core.dll“ fehlt.");
        NoteIgnored(entries.Keys.Where(k => !content.ContainsKey(k)));
    }

    private void NoteIgnored(IEnumerable<string> files)
    {
        string list = string.Join(", ", files.Order(StringComparer.OrdinalIgnoreCase));
        if (list.Length > 0)
            Notes.Add($"Wird nicht installiert: {list}");
    }

    private void Add(string file, ZipArchiveEntry entry, string expectedHash)
    {
        byte[] data = ReadEntry(entry);
        if (Files.Sha256(data) != expectedHash)
            throw Refuse($"Die Prüfsumme von „{file}“ stimmt nicht.");
        if (file.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) && PortableExecutable.TryRead(data) is not { IsX64Dll: true })
            throw Refuse($"„{file}“ ist keine 64-Bit-DLL.");
        content[file] = entry;
        hashes[file] = expectedHash;
    }

    private void RequireEntry(string file, string export)
    {
        if (!content.TryGetValue(file, out ZipArchiveEntry? entry) || PortableExecutable.TryRead(ReadEntry(entry))?.Exports.Contains(export) != true)
            throw Refuse($"„{file}“ hat keinen Einstieg „{export}“.");
    }

    // The size in the zip is only a claim: never read more than it says. .NET does not compare the checksum
    // of the zip format, so a damaged file would go unnoticed without the last check.
    private byte[] ReadEntry(ZipArchiveEntry entry)
    {
        if (entry.Length > MaxBytes)
            throw Refuse("Eine Datei ist zu groß.");
        byte[] data = new byte[entry.Length];
        using Stream input = entry.Open();
        input.ReadExactly(data);
        if (input.ReadByte() >= 0)
            throw Refuse($"„{entry.FullName}“ ist größer als angegeben.");
        if (Crc32(data) != entry.Crc32)
            throw Refuse($"„{entry.FullName}“ ist beschädigt.");
        return data;
    }

    private static uint Crc32(byte[] data)
    {
        uint crc = uint.MaxValue;
        foreach (byte value in data)
            crc = CrcTable[(byte)(crc ^ value)] ^ (crc >> 8);
        return ~crc;
    }

    private static string Printable(string name) => string.Concat(name.Select(c => char.IsControl(c) ? string.Create(CultureInfo.InvariantCulture, $"<{(int)c:x2}>") : c.ToString()));
}
