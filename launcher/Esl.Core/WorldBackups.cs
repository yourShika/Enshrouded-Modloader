using System.Globalization;
using System.Text.Json.Nodes;

namespace Esl.Core;

public enum WorldBackupKind
{
    /// <summary>The user asked for it. It stays until he deletes it.</summary>
    Manual,
    /// <summary>Made by itself before a start. Only the newest ones are kept.</summary>
    BeforeStart,
    /// <summary>The state that a restore has replaced.</summary>
    BeforeRestore,
}

/// <summary>One saved state of the world. At: when it was saved. WorldAt: when the server last wrote the world. Both UTC.</summary>
public sealed record WorldBackup(string Id, WorldBackupKind Kind, DateTime At, DateTime WorldAt, long Bytes)
{
    public string KindText => Kind switch
    {
        WorldBackupKind.Manual => "Von dir gesichert",
        WorldBackupKind.BeforeStart => "Vor einem Start gesichert",
        _ => "Vor dem Zurückholen gesichert",
    };

    public string SizeText => Bytes < 1024 * 1024 ? $"{Math.Max(1, Bytes / 1024)} KB" : $"{Bytes / 1024.0 / 1024:0.0} MB".Replace('.', ',');
}

/// <summary>
/// Copies of the server's save folder in esl/backups/welten. The folder "backup" in it is left out: there the
/// server keeps the last versions itself. A save in place is only touched by Restore.
/// </summary>
public static class WorldBackups
{
    public const int KeptAutomatic = 10;

    private const string InfoFile = "backup.json";
    private const string DataFolder = "welt";
    private const string Unfinished = ".unfertig";
    private const string Incoming = ".esl-neu";
    private const long SpaceToLeave = 512L * 1024 * 1024;

    private sealed record SavedFile(string Path, long Size, string Hash);

    public static string DirectoryOf(Installation install) => Path.Combine(install.EslDirectory, "backups", "welten");

    /// <summary>All complete backups, newest first.</summary>
    public static List<WorldBackup> List(Installation install)
    {
        List<WorldBackup> backups = new();
        string directory = DirectoryOf(install);
        if (!Directory.Exists(directory))
            return backups;
        foreach (string folder in Directory.EnumerateDirectories(directory).Where(d => !d.EndsWith(Unfinished, StringComparison.Ordinal)))
        {
            if (ReadInfo(folder) is not JsonObject info || !Enum.TryParse(info.Text("kind"), out WorldBackupKind kind))
                continue;
            backups.Add(new WorldBackup(Path.GetFileName(folder), kind, Time(info, "at"), Time(info, "worldAt"), FilesOf(info).Sum(f => f.Size)));
        }
        return backups.OrderByDescending(b => b.Id, StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// Copies the present state. While the server runs this is what it saved last. Fails if there is no world yet,
    /// not enough space, or the server is writing all the time.
    /// </summary>
    public static WorldBackup Create(Installation install, WorldBackupKind kind)
    {
        using FileLock held = Lock(install);
        return Create(install, kind, Worlds(install) is { Count: > 0 } files ? files
            : throw new EslException(ExitCode.Usage, "Es gibt noch keinen Spielstand. Der Server legt ihn beim ersten Start an."));
    }

    /// <summary>
    /// The backup before a start: skipped if there is no world or if a backup already holds just this state.
    /// Returns a warning for the user, empty if all is well. It never stops the start.
    /// </summary>
    public static string BeforeStart(Installation install)
    {
        try
        {
            // Looking comes first: a server without a world gets no folder.
            if (Worlds(install) is not { Count: > 0 } files)
                return "";
            using FileLock held = Lock(install);
            string source = SaveFolder(install);
            Dictionary<string, string> hashes = new();
            if (List(install).Any(b => IsSame(FilesOf(ReadInfo(Path.Combine(DirectoryOf(install), b.Id))!), source, files, hashes)))
                return "";
            Create(install, WorldBackupKind.BeforeStart, files);
            return "";
        }
        catch (Exception e) when (e is EslException or IOException or UnauthorizedAccessException)
        {
            return $"Der Spielstand wurde vor dem Start nicht gesichert: {FileErrors.TextOf(e)}";
        }
    }

    /// <summary>
    /// Puts a backup in the place of the present world. Only while the server is off; the present state is saved
    /// first. Returns that new backup, or null if there was no world.
    /// </summary>
    public static WorldBackup? Restore(Installation install, string id)
    {
        using FileLock held = Lock(install);
        RequireStopped(install);
        WorldBackup chosen = List(install).FirstOrDefault(b => b.Id == id) ?? throw new EslException(ExitCode.Usage, "Diese Sicherung gibt es nicht mehr.");
        string source = Path.Combine(DirectoryOf(install), chosen.Id);
        List<SavedFile> saved = FilesOf(ReadInfo(source)!);
        if (saved.Count == 0 || saved.Any(f => SafeNames.Resolve(Path.Combine(source, DataFolder), f.Path) is string path && (!File.Exists(path) || Files.Sha256(path) != f.Hash)))
            throw new EslException(ExitCode.InternalError, "Diese Sicherung ist beschädigt. Es wurde nichts geändert.");

        List<string> present = Worlds(install);
        string target = SaveFolder(install);
        WorldBackup? before = present.Count > 0 ? Create(install, WorldBackupKind.BeforeRestore, present) : null;
        Directory.CreateDirectory(target);
        CheckSpace(target, chosen.Bytes);
        try
        {
            foreach (SavedFile file in saved)
                Bring(source, file.Path, target);
            using FileLock stopped = ServerControl.KeepStopped(install, FileLock.DefaultWait);
            RequireStopped(install);
            try
            {
                foreach (SavedFile file in saved)
                    File.Move(Files.Join(target, file.Path) + Incoming, Files.Join(target, file.Path), overwrite: true);
                // A world that came later would be loaded together with the old one. It is in the backup made just now.
                foreach (string file in present.Where(p => !saved.Any(s => IsPath(s.Path, p))))
                    File.Delete(Files.Join(target, file));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                throw new EslException(ExitCode.InternalError, TakeBack(install, before, saved, present, target)
                    ? $"Der Spielstand konnte nicht ersetzt werden, es gilt weiter der bisherige. {FileErrors.TextOf(e)}"
                    : $"Der Spielstand wurde nur zum Teil ersetzt. Bitte starte den Server so nicht.{(before == null ? "" : $" Der bisherige Stand liegt in der Sicherung {before.Id}.")} {FileErrors.TextOf(e)}", e);
            }
        }
        finally
        {
            foreach (string path in saved.Select(f => f.Path).Concat(present).Select(f => Files.Join(target, f) + Incoming).Where(File.Exists))
                File.Delete(path);
        }
        return before;
    }

    /// <summary>Puts the replaced files back, so that no mixture of two worlds stays. False if that fails, too.</summary>
    private static bool TakeBack(Installation install, WorldBackup? before, List<SavedFile> saved, List<string> present, string target)
    {
        try
        {
            foreach (string added in saved.Select(f => f.Path).Where(f => !present.Any(p => IsPath(p, f))).Select(f => Files.Join(target, f)).Where(File.Exists))
                File.Delete(added);
            if (before == null)
                return true;
            string source = Path.Combine(DirectoryOf(install), before.Id);
            foreach (SavedFile file in FilesOf(ReadInfo(source)!))
            {
                string path = Files.Join(target, file.Path);
                if (File.Exists(path) && Files.Sha256(path) == file.Hash)
                    continue;
                Bring(source, file.Path, target);
                File.Move(path + Incoming, path, overwrite: true);
            }
            return true;
        }
        catch (Exception e) when (e is EslException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Copies a saved file beside its place in the save folder.</summary>
    private static void Bring(string backup, string file, string target)
    {
        string incoming = Files.Join(target, file) + Incoming;
        if (File.Exists(incoming))
            File.Delete(incoming);
        Files.Copy(Files.Join(Path.Combine(backup, DataFolder), file), incoming);
    }

    private static bool IsPath(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);

    /// <summary>Deletes one backup for good.</summary>
    public static void Delete(Installation install, string id)
    {
        using FileLock held = Lock(install);
        if (List(install).All(b => b.Id != id))
            throw new EslException(ExitCode.Usage, "Diese Sicherung gibt es nicht mehr.");
        Files.Delete(Path.Combine(DirectoryOf(install), id));
    }

    private static WorldBackup Create(Installation install, WorldBackupKind kind, List<string> files)
    {
        string source = SaveFolder(install);
        string directory = DirectoryOf(install);
        foreach (string leftOver in Directory.EnumerateDirectories(directory, "*" + Unfinished).ToList())
            Files.Delete(leftOver);
        CheckSpace(directory, files.Sum(f => new FileInfo(Files.Join(source, f)).Length));

        // The names say the order, so a free one of the past is not used again.
        string id;
        while (Directory.Exists(Path.Combine(directory, id = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture))))
            Thread.Sleep(1);
        string folder = Path.Combine(directory, id + Unfinished), data = Path.Combine(folder, DataFolder);
        try
        {
            string before = StateOf(source, files);
            for (int attempt = 1; ; ++attempt)
            {
                foreach (string file in files)
                    Files.Copy(Files.Join(source, file), Files.Join(data, file));
                // Looks for the files again: the running server may have added one in the meantime.
                List<string> now = Worlds(install);
                string after = StateOf(source, now);
                if (after == before)
                    break;
                if (attempt == 3 || now.Count == 0)
                    throw new EslException(ExitCode.InternalError, "Der Server speichert gerade. Bitte versuche es gleich noch einmal.");
                (files, before) = (now, after);
                Files.Delete(data);
            }
            WorldBackup backup = new(id, kind, DateTime.UtcNow, files.Max(f => File.GetLastWriteTimeUtc(Files.Join(data, f))),
                files.Sum(f => new FileInfo(Files.Join(data, f)).Length));
            Files.WriteAtomic(Path.Combine(folder, InfoFile), Documents.ToBytes(new JsonObject
            {
                ["schema"] = 1,
                ["kind"] = kind.ToString(),
                ["at"] = Text(backup.At),
                ["worldAt"] = Text(backup.WorldAt),
                ["files"] = new JsonArray(files.Select(f => (JsonNode)new JsonObject
                {
                    ["path"] = f, ["size"] = new FileInfo(Files.Join(data, f)).Length, ["sha256"] = Files.Sha256(Files.Join(data, f)),
                }).ToArray()),
            }));
            Files.Move(folder, Path.Combine(directory, id));
            // Only now: a failed backup must not cost an old one.
            if (kind == WorldBackupKind.BeforeStart)
            {
                foreach (WorldBackup old in List(install).Where(b => b.Kind == WorldBackupKind.BeforeStart).Skip(KeptAutomatic))
                    Journal.TryDelete(Path.Combine(directory, old.Id));
            }
            return backup;
        }
        catch
        {
            Journal.TryDelete(folder);
            throw;
        }
    }

    /// <summary>The files of the save folder.</summary>
    private static List<string> Worlds(Installation install)
    {
        string folder = SaveFolder(install);
        if (!Directory.Exists(folder))
            return new List<string>();
        return Files.List(folder).Where(f => !f.StartsWith("backup/", StringComparison.OrdinalIgnoreCase) && !f.EndsWith(Incoming, StringComparison.Ordinal)).ToList();
    }

    /// <summary>
    /// Where the server saves. Refuses a guess if its settings cannot be read, and a folder that holds the server
    /// itself: gigabytes would be copied, and a restore would delete what is not in the backup.
    /// </summary>
    private static string SaveFolder(Installation install)
    {
        ServerSettings settings = ServerConfig.Read(install);
        if (settings.Problem.Length > 0)
            throw new EslException(ExitCode.InternalError, $"Es ist nicht klar, wo der Spielstand liegt. {settings.Problem}");
        if (!IsOwnFolder(install, settings.SaveDirectory))
            throw new EslException(ExitCode.Usage, "Die Spielstände liegen nicht in einem eigenen Ordner. So kann ESL Loader sie nicht sichern.");
        return settings.SaveDirectory;
    }

    /// <summary>False for a whole drive and for every folder above our backups. Only compares names.</summary>
    internal static bool IsOwnFolder(Installation install, string folder) => Path.GetPathRoot(folder) != folder
        && !(DirectoryOf(install) + Path.DirectorySeparatorChar).StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    // The sizes come first. hashes: those of the present files, so that each is read once at most.
    private static bool IsSame(List<SavedFile> saved, string source, List<string> files, Dictionary<string, string> hashes) =>
        saved.Count == files.Count && saved.All(f => files.Contains(f.Path) && f.Size == new FileInfo(Files.Join(source, f.Path)).Length)
        && saved.All(f => (hashes.TryGetValue(f.Path, out string? hash) ? hash : hashes[f.Path] = Files.Sha256(Files.Join(source, f.Path))) == f.Hash);

    private static string StateOf(string folder, IEnumerable<string> files) => string.Join("\n",
        files.Select(f => (Name: f, Info: new FileInfo(Files.Join(folder, f)))).Select(f => string.Create(CultureInfo.InvariantCulture, $"{f.Name} {(f.Info.Exists ? f.Info.Length : -1)} {f.Info.LastWriteTimeUtc.Ticks}")));

    private static void CheckSpace(string folder, long bytes)
    {
        long free;
        try
        {
            free = new DriveInfo(Path.GetPathRoot(folder)!).AvailableFreeSpace;
        }
        catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException)
        {
            // A network folder has no drive letter. Then the copying itself has to show it.
            return;
        }
        if (free < bytes + SpaceToLeave)
            throw new EslException(ExitCode.InternalError, $"Auf dem Laufwerk ist zu wenig Platz: Gebraucht werden {bytes / 1024 / 1024 + 1} MB, und {SpaceToLeave / 1024 / 1024} MB sollen frei bleiben.");
    }

    private static void RequireStopped(Installation install) =>
        Processes.RequireStopped(install.ExePath, "Bitte stoppe zuerst den Server. Er würde den Spielstand sonst wieder überschreiben.");

    private static FileLock Lock(Installation install)
    {
        if (install.Side != Side.Server)
            throw new EslException(ExitCode.Usage, "In diesem Ordner liegt kein Dedicated Server.");
        SafeNames.Resolve(install.Root, "esl/backups/welten");
        return FileLock.TryAcquire(Path.Combine(DirectoryOf(install), "welten.lock"), FileLock.DefaultWait)
            ?? throw new EslException(ExitCode.OtherOperationRunning, "Die Spielstände werden gerade schon gesichert oder zurückgeholt.");
    }

    private static JsonObject? ReadInfo(string folder) => Documents.Read(Path.Combine(folder, InfoFile), null).Root;

    private static List<SavedFile> FilesOf(JsonObject info) =>
        info.Objects("files").Select(f => new SavedFile(f.Text("path"), f.Number("size"), f.Text("sha256"))).ToList();

    private static string Text(DateTime time) => time.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    private static DateTime Time(JsonObject info, string key) =>
        DateTime.TryParse(info.Text(key), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out DateTime time) ? time : default;
}
