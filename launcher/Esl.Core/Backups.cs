using System.Globalization;
using System.Text.Json.Nodes;

namespace Esl.Core;

/// <summary>One saved state. Files holds the ledger entries of the owner at that time.</summary>
public sealed record BackupInfo(string Name, string Operation, string Mod, string At, IReadOnlyList<(string Path, bool Had)> Targets, JsonArray Files)
{
    /// <summary>What is saved below this backup folder for a target.</summary>
    public string PathOf(Installation install, string target) => Esl.Core.Files.Join(Path.Combine(install.BackupDirectory, Name), target);
}

/// <summary>Backups lie outside the game folder: %LOCALAPPDATA%\EnshroudedModloader\...\backup\yyyyMMdd-HHmmss.</summary>
public static class Backups
{
    private const string InfoFile = "backup.json";

    /// <summary>Copies the present state of the targets. A target that does not exist is noted as such.</summary>
    public static string Create(Installation install, string operation, string mod, IReadOnlyList<string> targets)
    {
        string name = NewName(install);
        string folder = Path.Combine(install.BackupDirectory, name);
        JsonArray list = new();
        foreach (string target in targets)
        {
            string live = Files.Join(install.Root, target);
            if (Directory.Exists(live))
                Files.CopyDirectory(live, Files.Join(folder, target));
            else if (File.Exists(live))
                Files.Copy(live, Files.Join(folder, target));
            list.Add(new JsonObject { ["path"] = target, ["had"] = Files.Exists(live) });
        }
        JsonObject info = new()
        {
            ["schema"] = 1,
            ["operation"] = operation,
            ["mod"] = mod,
            ["at"] = Documents.Now(),
            ["targets"] = list,
            ["files"] = new JsonArray(Ledger.Read(install).Entries(mod).Select(e => e.DeepClone()).ToArray()),
        };
        Files.WriteAtomic(Path.Combine(folder, InfoFile), Documents.ToBytes(info));
        return name;
    }

    /// <summary>All complete backups of operations, newest first.</summary>
    public static List<BackupInfo> List(Installation install)
    {
        List<BackupInfo> backups = new();
        if (!Directory.Exists(install.BackupDirectory))
            return backups;
        foreach (string folder in Directory.EnumerateDirectories(install.BackupDirectory).OrderByDescending(d => d, StringComparer.Ordinal))
        {
            if (Documents.Read(Path.Combine(folder, InfoFile), null).Root is not JsonObject info)
                continue;
            List<(string, bool)> targets = info.Objects("targets").Select(t => (t.Text("path"), t.Flag("had"))).ToList();
            backups.Add(new BackupInfo(Path.GetFileName(folder), info.Text("operation"), info.Text("mod"), info.Text("at"), targets, info.List("files")));
        }
        return backups;
    }

    /// <summary>Folder name for a backup that starts now. Two in one second get a number.</summary>
    public static string NewName(Installation install)
    {
        string stamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        string name = stamp;
        for (int i = 2; Directory.Exists(Path.Combine(install.BackupDirectory, name)); ++i)
            name = string.Create(CultureInfo.InvariantCulture, $"{stamp}-{i:00}");
        return name;
    }
}
