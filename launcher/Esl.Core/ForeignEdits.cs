using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Esl.Core;

/// <summary>
/// The only change of a foreign settings file that we offer: Shroudtopia's main switch. The user sees it
/// first, a backup is made and it can be taken back (contracts 14).
/// </summary>
public static class ForeignEdits
{
    private const string What = "root active=false";
    /// <summary>Stands for a settings file that did not exist. The ledger wants a hash, so such an edit has this one and no backup.</summary>
    private static readonly byte[] NoFile = "{}"u8.ToArray();

    /// <summary>What will change, for the question to the user. Null if there is nothing to switch off.</summary>
    public static string? DescribeSwitchOff(Installation install)
    {
        if (!ForeignScanner.IsShroudtopiaActive(install.Root))
            return null;
        IReadOnlySet<string> mods = ForeignScanner.Scan(install).ShroudtopiaMods;
        return $"In „{ForeignScanner.ShroudtopiaConfig}“ wird „active“ auf false gesetzt. Damit lädt Shroudtopia keine Mods mehr{(mods.Count == 0 ? "" : ", auch nicht: " + string.Join(", ", mods.Order()))}. Vorher wird eine Sicherung angelegt.";
    }

    public static void SwitchShroudtopiaOff(Installation install)
    {
        using Operation operation = Operation.Begin(install);
        if (!ForeignScanner.IsShroudtopiaActive(install.Root))
            throw new EslException(ExitCode.Usage, "Shroudtopia ist hier nicht aktiv.");
        string path = Path.Combine(install.Root, ForeignScanner.ShroudtopiaConfig);
        byte[] before = File.Exists(path) ? Files.ReadAll(path) : NoFile;
        byte[] after;
        try
        {
            after = SetRootActive(before, false);
        }
        catch (JsonException e)
        {
            throw new EslException(ExitCode.InternalError, "„shroudtopia.json“ ist beschädigt und wird nicht geändert.", e);
        }
        Write(install, Backups.NewName(install), new[] { (ForeignScanner.ShroudtopiaConfig, after) }, What);
    }

    /// <summary>
    /// Writes foreign files so that Undo can take all of them back together: backups, then the note, then the
    /// files. A cut in between leaves notes that Undo recognises as not done.
    /// </summary>
    internal static void Write(Installation install, string stamp, IReadOnlyList<(string Path, byte[] Data)> files, string what)
    {
        Ledger ledger = Ledger.Read(install);
        ledger.MakeWritable();
        // Also without any old file: the folder keeps its name from being used twice.
        Directory.CreateDirectory(Path.Combine(install.BackupDirectory, stamp));
        foreach ((string path, byte[] data) in files)
        {
            string live = Files.Join(install.Root, path);
            bool isNew = !File.Exists(live);
            if (!isNew)
                Files.Copy(live, Files.Join(Path.Combine(install.BackupDirectory, stamp), path));
            ledger.Root.List("foreignEdits").Add(new JsonObject
            {
                ["path"] = path, ["before"] = isNew ? Files.Sha256(NoFile) : Files.Sha256(live), ["after"] = Files.Sha256(data),
                ["backup"] = $"{stamp}/{path}", ["what"] = what, ["at"] = Documents.Now(),
            });
        }
        ledger.Save();
        foreach ((string path, byte[] data) in files)
            Files.WriteAtomic(Files.Join(install.Root, path), data);
    }

    /// <summary>The files that Undo would restore now. Changes nothing.</summary>
    public static List<string> PlanUndo(Installation install) =>
        LastEdits(Ledger.Read(install)).Where(e => Restored(install, e) != null).Select(e => e.Text("path")).ToList();

    /// <summary>
    /// Takes the last change of foreign files back. If a file is still as we left it, the backup returns
    /// byte by byte. If Shroudtopia has rewritten its settings since, only the switch is set back; another
    /// file that was changed since is left alone. Returns the restored paths.
    /// </summary>
    public static List<string> Undo(Installation install)
    {
        using Operation operation = Operation.Begin(install);
        Ledger ledger = Ledger.Read(install);
        ledger.MakeWritable();
        List<string> restored = new();
        foreach (JsonObject edit in LastEdits(ledger))
        {
            if (Restored(install, edit) is (string path, var data))
            {
                if (data == null)
                    File.Delete(path);
                else
                    Files.WriteAtomic(path, data);
                restored.Add(edit.Text("path"));
            }
            ledger.Root.List("foreignEdits").Remove(edit);
        }
        ledger.Save();
        return restored;
    }

    /// <summary>All edits that were made together with the last one.</summary>
    private static List<JsonObject> LastEdits(Ledger ledger)
    {
        string stamp = ledger.Root.Objects("foreignEdits").LastOrDefault() is JsonObject last ? StampOf(last)
            : throw new EslException(ExitCode.Usage, "Es gibt keine Änderung an fremden Dateien, die zurückgenommen werden kann.");
        return ledger.Root.Objects("foreignEdits").Where(e => StampOf(e) == stamp).ToList();
    }

    private static string StampOf(JsonObject edit) => edit.Text("backup").Split('/')[0];

    /// <summary>The file and its content after the undo (null: the file goes away). Null if it is left alone.</summary>
    private static (string Path, byte[]? Data)? Restored(Installation install, JsonObject edit)
    {
        string path = SafeNames.Resolve(install.Root, edit.Text("path"));
        string backup = SafeNames.Resolve(install.BackupDirectory, edit.Text("backup"));
        string present = File.Exists(path) ? Files.Sha256(path) : "";
        if (present == edit.Text("after") && edit.Text("before") == Files.Sha256(NoFile) && !File.Exists(backup))
            return (path, null);
        if (present == edit.Text("after") && File.Exists(backup))
            return (path, Files.ReadAll(backup));
        if (edit.Text("what") == What && present.Length > 0 && present != edit.Text("before"))
            return (path, SetRootActive(Files.ReadAll(path), true));
        return null;
    }

    /// <summary>Changes only the bytes of the value, so that the rest of the file stays exactly as it is.</summary>
    internal static byte[] SetRootActive(byte[] json, bool active)
    {
        Documents.ParseObject(json);
        int start = json.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.Preamble.Length : 0;
        Utf8JsonReader reader = new(json.AsSpan(start));
        while (reader.Read())
        {
            if (reader.CurrentDepth != 1 || reader.TokenType != JsonTokenType.PropertyName || !reader.ValueTextEquals("active"))
                continue;
            reader.Read();
            int from = start + (int)reader.TokenStartIndex;
            reader.Skip();
            return Splice(json, from, start + (int)reader.BytesConsumed, active ? "true" : "false");
        }
        int brace = Array.IndexOf(json, (byte)'{') + 1;
        bool isEmpty = json.AsSpan(brace).TrimStart(" \t\r\n"u8)[0] == '}';
        return Splice(json, brace, brace, $"\n    \"active\": {(active ? "true" : "false")}{(isEmpty ? "\n" : ",")}");
    }

    private static byte[] Splice(byte[] data, int from, int to, string text) =>
        data[..from].Concat(Encoding.UTF8.GetBytes(text)).Concat(data[to..]).ToArray();
}
