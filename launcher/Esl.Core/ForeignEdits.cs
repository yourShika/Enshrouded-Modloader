using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Esl.Core;

/// <summary>
/// One change of a file of another program: new content (Data) or a new name (MovedTo). Key says which single
/// value is new in it, so that it can be taken back alone if the file is rewritten later.
/// </summary>
internal sealed record ForeignChange(string Path, string What)
{
    public byte[]? Data { get; init; }
    public string? MovedTo { get; init; }
    /// <summary>The way to the value in a JSON file; section and key in an INI file.</summary>
    public IReadOnlyList<string>? Key { get; init; }
}

/// <summary>
/// Changes files of other loaders and mods, only when the user asks for it: with a backup and a note in the
/// ledger, so that it can be taken back (contracts 14).
/// </summary>
public static class ForeignEdits
{
    // Versions before 0.10.0 noted only this, without a key.
    private const string What = "root active=false";
    /// <summary>Stands for a settings file that did not exist. The ledger wants a hash, so such an edit has this one and no backup.</summary>
    internal static readonly byte[] NoFile = "{}"u8.ToArray();
    // The changed file as we wrote it, next to its backup. The ledger gets no values: it is part of the
    // diagnosis report, and a setting of another mod can be a password.
    private const string WrittenSuffix = ".neu";

    /// <summary>The change of Shroudtopia's main switch. A missing file means "on" for it.</summary>
    internal static ForeignChange ShroudtopiaActive(Installation install, bool on) =>
        JsonChange(install, ForeignScanner.ShroudtopiaConfig, new[] { "active" }, on ? "true" : "false");

    internal static ForeignChange JsonChange(Installation install, string file, IReadOnlyList<string> key, string raw)
    {
        string path = SafeNames.Resolve(install.Root, file);
        try
        {
            return new ForeignChange(file, "value") { Data = JsonEdit.Set(File.Exists(path) ? Files.ReadAll(path) : NoFile, key, raw), Key = key };
        }
        catch (JsonException e)
        {
            throw new EslException(ExitCode.InternalError, $"„{Path.GetFileName(path)}“ ist beschädigt und wird nicht geändert.", e);
        }
    }

    /// <summary>True if the ledger can hold this path. It allows only simple characters.</summary>
    internal static bool CanRecord(string path) => Schemas.Validate(Ledger.SchemaName, new JsonObject
    {
        ["schema"] = 1, ["files"] = new JsonArray(), ["imports"] = new JsonArray(),
        ["foreignEdits"] = new JsonArray(Note(new ForeignChange(path, ""), Files.Sha256(NoFile), Files.Sha256(NoFile), "x")),
    }).Count == 0;

    internal static void Write(Installation install, string stamp, IReadOnlyList<(string Path, byte[] Data)> files, string what, string title) =>
        Apply(install, stamp, files.Select(f => new ForeignChange(f.Path, what) { Data = f.Data }).ToList(), title);

    /// <summary>
    /// Changes foreign files so that Undo can take all of them back together: backups, then the note, then the
    /// files. A cut in between leaves notes that Undo recognises as not done; an error takes everything back.
    /// title: what was done, in words for the user and without any value.
    /// </summary>
    internal static void Apply(Installation install, string stamp, IReadOnlyList<ForeignChange> changes, string title)
    {
        if (changes.FirstOrDefault(c => !CanRecord(c.Path)) is ForeignChange unnamed)
            throw new EslException(ExitCode.Usage, $"„{unnamed.Path}“ hat Zeichen im Namen, mit denen ESL Loader die Änderung nicht vermerken kann. Es wurde nichts geändert.");
        Ledger ledger = Ledger.Read(install);
        ledger.MakeWritable();
        // Also without any old file: the folder keeps its name from being used twice.
        string backup = Path.Combine(install.BackupDirectory, stamp);
        Directory.CreateDirectory(backup);
        foreach (ForeignChange change in changes)
        {
            string live = SafeNames.Resolve(install.Root, change.Path);
            string before = File.Exists(live) ? Files.Sha256(live) : Files.Sha256(NoFile);
            // What lies under the new name is older: the loader was updated while the old one was switched off.
            foreach (string path in new[] { change.Path, change.MovedTo }.OfType<string>().Where(p => File.Exists(Files.Join(install.Root, p))))
                Files.Copy(SafeNames.Resolve(install.Root, path), Files.Join(backup, path));
            if (change.Key != null)
                Files.WriteAtomic(Files.Join(backup, change.Path + WrittenSuffix), change.Data!);
            JsonObject note = Note(change, before, change.Data == null ? before : Files.Sha256(change.Data), $"{stamp}/{change.Path}");
            note["title"] = title;
            ledger.Root.List("foreignEdits").Add(note);
        }
        ledger.Save();
        try
        {
            foreach (ForeignChange change in changes)
            {
                string live = Files.Join(install.Root, change.Path);
                if (change.MovedTo != null)
                {
                    File.Delete(Files.Join(install.Root, change.MovedTo));
                    Files.Move(live, Files.Join(install.Root, change.MovedTo));
                }
                else
                {
                    Files.WriteAtomic(live, change.Data!);
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            try
            {
                TakeLastBack(install, ledger);
            }
            catch (Exception again) when (again is IOException or UnauthorizedAccessException or EslException)
            {
                throw new EslException(ExitCode.InternalError, $"Die Änderung wurde nicht fertig: {FileErrors.TextOf(e)} Nimm sie mit „Letzte Änderung zurücknehmen“ zurück, sobald kein anderes Programm die Datei mehr benutzt.", again);
            }
            throw new EslException(ExitCode.RolledBack, $"Nichts wurde geändert. Grund: {FileErrors.TextOf(e)}", e);
        }
    }

    private static JsonObject Note(ForeignChange change, string before, string after, string backup)
    {
        JsonObject note = new()
        {
            ["path"] = change.Path, ["before"] = before, ["after"] = after, ["backup"] = backup, ["what"] = change.What, ["at"] = Documents.Now(),
        };
        if (change.MovedTo != null)
            note["movedTo"] = change.MovedTo;
        if (change.Key != null)
            note["key"] = JsonAccess.ToArray(change.Key);
        return note;
    }

    /// <summary>What was done last, in words for the user, or null if there is nothing to take back.</summary>
    public static string? LastChange(Installation install)
    {
        List<JsonObject> last = LastEdits(Ledger.Read(install));
        // Notes of older versions have no title.
        return last.Count == 0 ? null : last[0].Text("title") is { Length: > 0 } title ? title
            : $"Geändert: {string.Join(", ", last.Select(e => e.Text("path")))}";
    }

    /// <summary>What is in the way of an undo; empty if nothing is.</summary>
    public static string UndoProblem(Installation install)
    {
        try
        {
            return Problems(PlanSteps(install, Ledger.Read(install)));
        }
        catch (Exception e) when (e is EslException or IOException or UnauthorizedAccessException)
        {
            return FileErrors.TextOf(e);
        }
    }

    /// <summary>The files that Undo would restore now. Refuses for the same reasons and changes nothing.</summary>
    public static List<string> PlanUndo(Installation install) => PlanLast(install, Ledger.Read(install)).Select(s => s.Path).ToList();

    /// <summary>
    /// Takes the last change of foreign files back, all of it or nothing. If a file is still as we left it, the
    /// backup returns byte by byte. If it was rewritten since, only the changed value is set back. If that is not
    /// possible for one file, none is changed and the note stays. Returns the restored paths; a file that already
    /// is as before is none.
    /// </summary>
    public static List<string> Undo(Installation install)
    {
        using Operation operation = Operation.Begin(install);
        Ledger ledger = Ledger.Read(install);
        ledger.MakeWritable();
        return TakeLastBack(install, ledger);
    }

    /// <summary>Drops the note of the last change, so that the one before it can be taken back. The files stay as they are.</summary>
    public static void Forget(Installation install)
    {
        using Operation operation = Operation.Begin(install);
        Ledger ledger = Ledger.Read(install);
        ledger.MakeWritable();
        DropNotes(ledger, RequireLast(ledger));
    }

    private static List<string> TakeLastBack(Installation install, Ledger ledger)
    {
        List<UndoStep> steps = PlanLast(install, ledger);
        Dictionary<string, byte[]?> present = steps.SelectMany(s => s.Files).Distinct(StringComparer.OrdinalIgnoreCase)
            .ToDictionary(f => f, f => File.Exists(f) ? Files.ReadAll(f, long.MaxValue) : null);
        try
        {
            foreach (UndoStep step in steps)
                step.Run!();
            DropNotes(ledger, LastEdits(ledger));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            foreach ((string file, byte[]? data) in present)
            {
                if (data == null)
                    File.Delete(file);
                else if (!File.Exists(file) || !Files.ReadAll(file, long.MaxValue).AsSpan().SequenceEqual(data))
                    Files.WriteAtomic(file, data);
            }
            throw new EslException(ExitCode.RolledBack, $"{NothingTakenBack} Grund: {FileErrors.TextOf(e)}", e);
        }
        return steps.Select(s => s.Path).ToList();
    }

    private static void DropNotes(Ledger ledger, List<JsonObject> edits)
    {
        foreach (JsonObject edit in edits)
            ledger.Root.List("foreignEdits").Remove(edit);
        ledger.Save();
    }

    private static List<JsonObject> RequireLast(Ledger ledger) => LastEdits(ledger) is { Count: > 0 } last ? last
        : throw new EslException(ExitCode.Usage, "Es gibt keine Änderung an fremden Dateien, die zurückgenommen werden kann.");

    /// <summary>All edits that were made together with the last one.</summary>
    private static List<JsonObject> LastEdits(Ledger ledger)
    {
        List<JsonObject> edits = ledger.Root.Objects("foreignEdits").ToList();
        return edits.Where(e => StampOf(e) == StampOf(edits[^1])).ToList();
    }

    private static string StampOf(JsonObject edit) => edit.Text("backup").Split('/')[0];

    private const string NothingTakenBack = "Es wurde nichts zurückgenommen.";

    /// <summary>How one file gets back. Files: every path that Run changes. Without Run it is blocked, or as before already.</summary>
    private sealed record UndoStep(string Path, Action? Run, string Blocked, params string[] Files);

    private static List<UndoStep> PlanLast(Installation install, Ledger ledger)
    {
        List<UndoStep> steps = PlanSteps(install, ledger);
        return Problems(steps) is { Length: > 0 } problems ? throw new EslException(ExitCode.ForeignFileInTheWay, $"{NothingTakenBack} {problems}")
            : steps.Where(s => s.Run != null).ToList();
    }

    private static List<UndoStep> PlanSteps(Installation install, Ledger ledger) =>
        RequireLast(ledger).Select(e => e["movedTo"] != null ? PlanRename(install, e) : PlanContent(install, e)).ToList();

    private static string Problems(List<UndoStep> steps) => string.Join(" ", steps.Select(s => s.Blocked).Where(b => b.Length > 0).Distinct());

    private static UndoStep PlanRename(Installation install, JsonObject edit)
    {
        string name = edit.Text("path"), movedName = edit.Text("movedTo");
        string path = SafeNames.Resolve(install.Root, name), moved = SafeNames.Resolve(install.Root, movedName);
        // A file that was already under the new name.
        string older = SafeNames.Resolve(install.BackupDirectory, $"{StampOf(edit)}/{movedName}");
        bool hasOlder = File.Exists(older);
        string movedHash = File.Exists(moved) ? Files.Sha256(moved) : "";
        bool isMovedAway = movedHash == edit.Text("after");
        if (File.Exists(path))
        {
            if (name == Installation.ProxyName && Proxy.StateOf(install) == ProxyState.Ours)
                return Blocked($"{OurName} {RemoveOurs}");
            if (Files.Sha256(path) != edit.Text("after"))
                return Blocked($"„{name}“ gehört inzwischen zu einer anderen Ausgabe oder einem anderen Programm.");
            // It is back already, or the renaming itself failed.
            return movedHash == (hasOlder ? Files.Sha256(older) : "") ? new UndoStep(name, null, "")
                : movedHash.Length == 0 || isMovedAway ? new UndoStep(name, RestoreOlder, "", moved)
                : Blocked($"„{movedName}“ wurde inzwischen geändert.");
        }
        // Our own dinput8.dll may be renamed at the moment. Its name must stay free then.
        if (name == Installation.ProxyName && Proxy.StateOf(install) == ProxyState.Off)
            return Blocked($"{OurName} {RemoveOurs}");
        if (!isMovedAway && movedName == Installation.ProxyName && Proxy.StateOf(install) == ProxyState.Ours)
            return Blocked(OurName);
        if (!isMovedAway)
            return Blocked(movedHash.Length == 0 ? $"„{movedName}“ fehlt." : $"„{movedName}“ wurde inzwischen geändert.");
        return new UndoStep(name, () =>
        {
            Files.Move(moved, path);
            RestoreOlder();
        }, "", path, moved);

        void RestoreOlder()
        {
            File.Delete(moved);
            if (hasOlder)
                Files.Copy(older, moved);
        }

        UndoStep Blocked(string reason) => new(name, null, reason);
    }

    private const string OurName = "„dinput8.dll“ gehört jetzt dem ESL Loader.", RemoveOurs = "Entferne zuerst den ESL Loader unter „Hilfe“, dann geht es.";

    private static UndoStep PlanContent(Installation install, JsonObject edit)
    {
        string name = edit.Text("path"), path = SafeNames.Resolve(install.Root, name);
        string backup = SafeNames.Resolve(install.BackupDirectory, edit.Text("backup"));
        bool wasThere = File.Exists(backup);
        string present = File.Exists(path) ? Files.Sha256(path) : "";
        if (present == (wasThere ? edit.Text("before") : ""))
            return new UndoStep(name, null, "");
        if (!wasThere && edit.Text("before") != Files.Sha256(NoFile))
            return Blocked($"Die Sicherung von „{name}“ fehlt.");
        if (present == edit.Text("after"))
            return new UndoStep(name, wasThere ? () => Files.WriteAtomic(path, Files.ReadAll(backup)) : () => File.Delete(path), "", path);
        if (present.Length == 0)
            return Blocked($"„{name}“ fehlt.");
        // Edits of older versions have no key. The switch was the only value then.
        List<string> key = edit.Text("what") == What ? new List<string> { "active" } : edit.Texts("key");
        if (key.Count == 0)
            return Blocked($"„{name}“ wurde inzwischen geändert.");
        byte[] data = Files.ReadAll(path), old = wasThere ? Files.ReadAll(backup) : NoFile;
        byte[]? written = File.Exists(backup + WrittenSuffix) ? Files.ReadAll(backup + WrittenSuffix) : null;
        try
        {
            bool isIni = name.EndsWith(".ini", StringComparison.OrdinalIgnoreCase);
            string? now = ValueIn(data), before = ValueIn(old), after = written == null ? "false" : ValueIn(written);
            return now == null || before == null ? Blocked($"„{key[^1]}“ steht nicht mehr in „{name}“.")
                : IsSame(now, before) ? new UndoStep(name, null, "")
                : !IsSame(now, after) ? Blocked($"„{key[^1]}“ in „{name}“ wurde inzwischen auf einen anderen Wert gestellt.")
                : new UndoStep(name, () => Files.WriteAtomic(path, isIni ? IniEdit.Set(data, key[0], key[1], before) : JsonEdit.Set(data, key, before)), "", path);

            // A main switch that is missing counts as on.
            string? ValueIn(byte[] file) => isIni ? IniEdit.Get(file, key[0], key[1]) : JsonEdit.Get(file, key) ?? (key.Count == 1 ? "true" : null);
        }
        catch (JsonException)
        {
            return Blocked($"„{name}“ ist beschädigt.");
        }

        UndoStep Blocked(string reason) => new(name, null, reason);
    }

    // Other programs write 0.50 as 0.5.
    private static bool IsSame(string? present, string? written) => present == written
        || (decimal.TryParse(present, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal a)
            && decimal.TryParse(written, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal b) && a == b);
}
