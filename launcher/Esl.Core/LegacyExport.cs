using System.Buffers.Binary;
using System.Text.Json.Nodes;

namespace Esl.Core;

/// <summary>One trail file. The old mod cannot read version 2.</summary>
public sealed record TrailCopy(string File, bool OldModCanRead);

/// <summary>Gives newer cave trails back to the old minimap in mods\minimap_mod (contracts 5.2).</summary>
public static class LegacyExport
{
    public const string ModId = "minimap_mod";
    private const string TargetFolder = "mods/" + ModId + "/cave_trails";

    /// <summary>Files that are newer here than there. Changes nothing.</summary>
    public static List<TrailCopy> Plan(Installation install)
    {
        string source = Path.Combine(install.DataOf(ModId), "cave_trails");
        List<TrailCopy> copies = new();
        // Only the files of the folder itself: its subfolder "v1" is unknown to the old mod.
        foreach (string file in Files.List(source).Where(f => !f.Contains('/') && f.EndsWith(".bin", StringComparison.OrdinalIgnoreCase)))
        {
            string from = Path.Combine(source, file);
            string to = SafeNames.Resolve(install.Root, $"{TargetFolder}/{file}");
            bool isNewer = !File.Exists(to) || (File.GetLastWriteTimeUtc(from) > File.GetLastWriteTimeUtc(to) && Files.Sha256(from) != Files.Sha256(to));
            if (isNewer)
                copies.Add(new TrailCopy(file, VersionOf(from) <= 1));
        }
        return copies;
    }

    /// <summary>Copies after a backup. Returns what was copied.</summary>
    public static List<TrailCopy> Run(Installation install)
    {
        using Operation operation = Operation.Begin(install);
        if (!Directory.Exists(Path.Combine(install.Root, "mods", ModId)))
            throw new EslException(ExitCode.Usage, "Die alte Minimap ist in „mods\\minimap_mod“ nicht vorhanden.");
        List<TrailCopy> copies = Plan(install);
        if (copies.Count == 0)
            return copies;
        string backup = Backups.NewName(install);
        Ledger ledger = Ledger.Read(install);
        foreach (TrailCopy copy in copies)
        {
            string path = $"{TargetFolder}/{copy.File}";
            string from = Path.Combine(install.DataOf(ModId), "cave_trails", copy.File);
            string to = Files.Join(install.Root, path);
            byte[] data = Files.ReadAll(from);
            if (File.Exists(to))
            {
                Files.Copy(to, Files.Join(Path.Combine(install.BackupDirectory, backup), path));
                ledger.Root.List("foreignEdits").Add(new JsonObject
                {
                    ["path"] = path, ["before"] = Files.Sha256(to), ["after"] = Files.Sha256(data),
                    ["backup"] = $"{backup}/{path}", ["what"] = "export-legacy", ["at"] = Documents.Now(),
                });
            }
            Files.WriteAtomic(to, data);
            File.SetLastWriteTimeUtc(to, File.GetLastWriteTimeUtc(from));
        }
        ledger.Save();
        return copies;
    }

    // Header: "EMCAVE01", then the version as a little-endian number.
    private static uint VersionOf(string path)
    {
        byte[] data = Files.ReadAll(path);
        return data.Length >= 12 && data.AsSpan(0, 8).SequenceEqual("EMCAVE01"u8) ? BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(8)) : 0;
    }
}
