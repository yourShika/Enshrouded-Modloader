namespace Esl.Core;

/// <summary>The installed packages in esl/mods. Folder name = id.</summary>
public static class ModStore
{
    public static List<ModCandidate> Load(Installation install) => LoadFolders(install.ModsDirectory);

    /// <summary>Folders without a manifest are not ours and are left out.</summary>
    public static List<ModCandidate> LoadFolders(string modsDirectory) => !Directory.Exists(modsDirectory)
        ? new List<ModCandidate>()
        : Directory.EnumerateDirectories(modsDirectory)
            .Where(d => File.Exists(Path.Combine(d, Manifest.FileName)))
            .OrderBy(d => d, StringComparer.OrdinalIgnoreCase)
            .Select(LoadFolder)
            .ToList();

    public static Manifest? Find(Installation install, string id) =>
        Load(install).FirstOrDefault(c => c.Folder == id)?.Manifest;

    /// <summary>The name of a mod or of the loader. A mod that was removed still has it in the backup of its files.</summary>
    public static string NameOf(Installation install, string id) => id == Installation.LoaderOwner ? Proxy.DisplayName
        : Find(install, id)?.Name ?? Backups.List(install).Where(b => b.Mod == id)
            .Select(b => Documents.Read(Path.Combine(b.PathOf(install, $"esl/mods/{id}"), Manifest.FileName), null).Root?.Text("name") ?? "").FirstOrDefault(n => n.Length > 0) ?? id;

    /// <summary>Like Find, but an unknown mod is an error for the user.</summary>
    public static Manifest Require(Installation install, string id) => Find(install, id)
        ?? throw new EslException(ExitCode.Usage, $"Die Mod „{id}“ ist nicht installiert.");

    private static ModCandidate LoadFolder(string folder)
    {
        string name = Path.GetFileName(folder);
        Document document = Documents.Read(Path.Combine(folder, Manifest.FileName), null);
        string problem = document.Problem;
        Manifest? manifest = document.Root == null ? null : Manifest.TryCreate(document.Root, out problem);
        if (manifest == null)
            return new ModCandidate(name, null, problem, "", "");
        return new ModCandidate(name, manifest, "", FileProblem(folder, manifest), manifest.ModFiles[manifest.EntryFile]);
    }

    // Only DLLs are hashed here, like in the core. "esl verify" checks every file.
    private static string FileProblem(string folder, Manifest manifest)
    {
        foreach ((string file, string hash) in manifest.ModFiles.OrderBy(f => f.Key, StringComparer.Ordinal))
        {
            string path;
            try
            {
                path = SafeNames.Resolve(folder, file);
            }
            catch (EslException e)
            {
                // A link. It makes this mod unusable, not the whole list.
                return $"{e.Message} Bitte entferne sie und installiere die Mod neu.";
            }
            if (!File.Exists(path))
                return $"Die Datei „{file}“ fehlt. Bitte die Mod neu installieren.";
            if (!file.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                continue;
            byte[] data = Files.ReadAll(path, 256L * 1024 * 1024);
            if (Files.Sha256(data) != hash)
                return $"Die Datei „{file}“ wurde verändert. Bitte die Mod neu installieren.";
            if (PortableExecutable.TryRead(data) is not { IsX64Dll: true })
                return $"„{file}“ ist keine 64-Bit-DLL.";
        }
        return "";
    }
}
