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

    /// <summary>Remarks for the user, for example about the unknown origin.</summary>
    public List<string> Notes { get; } = new();

    /// <summary>Relative path to SHA-256 of everything that will be installed, without the manifest.</summary>
    public IReadOnlyDictionary<string, string> Content => hashes;

    public static Package Open(string path)
    {
        if (!File.Exists(path))
            throw new EslException(ExitCode.Usage, $"Die Datei „{Path.GetFileName(path)}“ wurde nicht gefunden.");
        FileStream? stream = null;
        Package? package = null;
        try
        {
            stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            package = new Package(stream, new ZipArchive(stream, ZipArchiveMode.Read));
            package.CheckEntries();
            package.Recognise();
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
            bool isFolder = entry.FullName.EndsWith('/');
            string name = isFolder ? entry.FullName[..^1] : entry.FullName;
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
        if (entries.TryGetValue(Manifest.FileName, out ZipArchiveEntry? manifest))
            ReadEslPackage(manifest);
        else if (entries.ContainsKey(Installation.ProxyName) && entries.Keys.Any(k => k.StartsWith(LoaderFolder, StringComparison.OrdinalIgnoreCase)))
            ReadLoaderPackage();
        else if (entries.Keys.Any(k => k.StartsWith("mods/", StringComparison.OrdinalIgnoreCase)))
            ReadShroudtopiaPackage();
        else
            throw Refuse($"Es enthält weder „{Manifest.FileName}“ noch genau eine Mod im Ordner „mods“.");
    }

    private void ReadEslPackage(ZipArchiveEntry entry)
    {
        Manifest manifest = Manifest.TryCreate(Documents.ParseObject(ReadEntry(entry)), out string problem) ?? throw Refuse(problem);
        if (manifest.Id == Installation.LoaderOwner)
            throw Refuse($"Die ID „{manifest.Id}“ ist vergeben.");
        foreach (string file in entries.Keys.Where(k => k != Manifest.FileName))
        {
            if (!manifest.ModFiles.ContainsKey(file))
                throw Refuse($"„{file}“ steht nicht in der Dateiliste des Pakets.");
        }
        foreach ((string file, string hash) in manifest.ModFiles)
        {
            if (!entries.TryGetValue(file, out ZipArchiveEntry? listed))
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

    // The classic layout mods/<id>/ with mod.json. The manifest is written here (contracts 4.4).
    private void ReadShroudtopiaPackage()
    {
        List<string> folders = entries.Keys.Where(k => k.Contains('/')).Select(k => k.Split('/')).Select(p => $"{p[0].ToLowerInvariant()}/{p[1]}")
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (folders.Count != 1 || !folders[0].StartsWith("mods/", StringComparison.Ordinal))
            throw Refuse("Es muss genau ein Ordner „mods/<Name>“ enthalten sein.");
        string prefix = folders[0] + "/";
        Dictionary<string, ZipArchiveEntry> files = entries.Where(e => e.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .ToDictionary(e => e.Key[prefix.Length..], e => e.Value, StringComparer.OrdinalIgnoreCase);
        if (!files.TryGetValue("mod.json", out ZipArchiveEntry? classic))
            throw Refuse("„mod.json“ fehlt.");
        JsonObject mod = Documents.ParseObject(ReadEntry(classic));
        List<string> starters = files.Keys.Where(f => f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            .Where(f => PortableExecutable.TryRead(ReadEntry(files[f]))?.Exports.Contains("CreateModInstance") == true).ToList();
        if (starters.Count != 1)
            throw Refuse("Es muss genau eine DLL mit dem Einstieg „CreateModInstance“ enthalten sein.");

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
        Notes.Add("Herkunft nicht geprüft. Die Mod ist für Shroudtopia gebaut und läuft über den Adapter.");
        NoteIgnored(entries.Keys.Where(k => !k.Contains('/')));
    }

    // dinput8.dll and esl/loader/. Hashes come from the .sha256.txt in the zip.
    private void ReadLoaderPackage()
    {
        Dictionary<string, string> listed = new(StringComparer.OrdinalIgnoreCase);
        foreach (string list in entries.Keys.Where(k => k.EndsWith(".sha256.txt", StringComparison.OrdinalIgnoreCase)))
        {
            foreach (string line in Encoding.UTF8.GetString(ReadEntry(entries[list])).Split('\n'))
            {
                string[] parts = line.Trim().Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 2 && parts[0].Length == 64)
                    listed[parts[1].TrimStart('*').Replace('\\', '/')] = parts[0].ToLowerInvariant();
            }
        }
        foreach ((string file, ZipArchiveEntry entry) in entries)
        {
            bool isPayload = file.Equals(Installation.ProxyName, StringComparison.OrdinalIgnoreCase)
                || file.StartsWith(LoaderFolder, StringComparison.OrdinalIgnoreCase);
            if (!isPayload)
                continue;
            if (!listed.TryGetValue(file, out string? hash))
                throw Refuse($"Für „{file}“ fehlt die Prüfsumme (Datei mit der Endung „.sha256.txt“).");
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

    // The size in the zip is only a claim: never read more than it says.
    private byte[] ReadEntry(ZipArchiveEntry entry)
    {
        if (entry.Length > MaxBytes)
            throw Refuse("Eine Datei ist zu groß.");
        byte[] data = new byte[entry.Length];
        using Stream input = entry.Open();
        input.ReadExactly(data);
        if (input.ReadByte() >= 0)
            throw Refuse($"„{entry.FullName}“ ist größer als angegeben.");
        return data;
    }

    private static string Printable(string name) => string.Concat(name.Select(c => char.IsControl(c) ? string.Create(CultureInfo.InvariantCulture, $"<{(int)c:x2}>") : c.ToString()));
}
