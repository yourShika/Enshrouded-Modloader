using System.IO.Compression;
using System.Text;

namespace Esl.Core;

/// <summary>
/// Diagnosis export: a fixed list of our own files, cleaned from personal data. Never in it: the settings
/// of the server program, player permissions, seen players, savegames and logs of the game.
/// </summary>
public static class Diagnosis
{
    private const int MaxLogBytes = 2 * 1024 * 1024;

    private static readonly string[] StateFiles =
    {
        "mode.json", "session.json", "status.json", "last_good.json", "quarantine.json", "ledger.json", "journal.json",
    };

    /// <summary>Writes the zip. Returns the names of the files in it.</summary>
    public static List<string> Export(Installation install, string target, string? steamPath)
    {
        Redactor redactor = Redactor.For(install, steamPath);
        SortedDictionary<string, string> parts = new(StringComparer.Ordinal) { ["uebersicht.txt"] = Overview(install) };
        foreach (string file in StateFiles)
            Add($"state/{file}", install.State(file));
        foreach (Profile profile in Profiles.List(install))
            Add($"profiles/{profile.Id}.json", Path.Combine(install.ProfilesDirectory, profile.Id + ".json"));
        foreach (ModCandidate mod in ModStore.Load(install))
            Add($"mods/{mod.Folder}.json", Path.Combine(install.ModsDirectory, mod.Folder, Manifest.FileName));
        if (Directory.Exists(install.LogsDirectory))
        {
            foreach (string log in Directory.EnumerateFiles(install.LogsDirectory, "esl-*.log*").Order(StringComparer.Ordinal).Take(3))
                Add($"logs/{Path.GetFileName(log)}", log);
        }

        using MemoryStream buffer = new();
        using (ZipArchive zip = new(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string name, string text) in parts)
            {
                using StreamWriter writer = new(zip.CreateEntry(redactor.Clean(name)).Open(), new UTF8Encoding(false));
                writer.Write(redactor.Clean(text));
            }
        }
        Files.WriteAtomic(Path.GetFullPath(target), buffer.ToArray());
        return parts.Keys.Select(redactor.Clean).ToList();

        void Add(string name, string path)
        {
            if (!File.Exists(path))
                return;
            using FileStream stream = Files.OpenShared(path);
            stream.Seek(Math.Max(0, stream.Length - MaxLogBytes), SeekOrigin.Begin);
            bool isCut = stream.Position > 0;
            using StreamReader reader = new(stream, Encoding.UTF8);
            // The rest of a cut line could be the end of a name that is no longer recognised as one.
            if (isCut)
                reader.ReadLine();
            parts[name] = reader.ReadToEnd();
        }
    }

    private static string Overview(Installation install)
    {
        StringBuilder text = new();
        text.AppendLine($"Modloader: {typeof(Diagnosis).Assembly.GetName().Version?.ToString(3)}");
        text.AppendLine($"Windows: {Environment.OSVersion.Version}");
        text.AppendLine($"Ziel: {install.Side.Title()}, Build {install.BuildText}");
        text.AppendLine($"Programm: {install.ExeName}, {new FileInfo(install.ExePath).Length} Bytes");
        text.AppendLine($"dinput8.dll: {Proxy.StateOf(install)}");
        LoadMode mode = ModeSwitch.Read(install);
        text.AppendLine($"Modus: {(mode.On ? "an" : "aus")}, Profil {mode.Profile}");
        InstallStatus status = StatusReader.Read(install);
        text.AppendLine($"Läuft: {(status.Running ? $"ja, Modus {status.Mode} {status.FallbackReason}" : "nein")}");
        foreach (ModStatus mod in status.Mods)
            text.AppendLine($"Mod {mod.Id} {mod.Version}: {mod.Text}{(mod.IsUntested ? ", nicht geprüft" : "")}. {mod.Detail}");
        ForeignReport foreign = ForeignScanner.Scan(install);
        foreach (ForeignHit hit in foreign.Hits)
            text.AppendLine($"Fremd: {hit.Name} ({hit.File}), {(!hit.Active ? "inaktiv" : ForeignScanner.IsIdleShroudtopia(install.Root, hit) ? "lädt keine Mods" : "aktiv")}");
        foreach (string proxy in foreign.UnknownProxies)
            text.AppendLine($"Fremd: unbekannte Datei {proxy}");
        foreach (VerifyFinding finding in Verifier.Run(install))
            text.AppendLine($"Datei {finding.Path}: {finding.Problem}");
        return text.ToString();
    }
}
