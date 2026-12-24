using System.Text.Json.Nodes;

namespace Esl.Core;

/// <summary>
/// The right to change an installation (contracts 5.1 rule 6). Held from the first check to the last step.
/// Only the holder may finish or take back an operation that was cut off.
/// </summary>
public sealed class Operation : IDisposable
{
    private readonly FileLock operationLock;

    private Operation(Installation install, FileLock operationLock)
    {
        Install = install;
        this.operationLock = operationLock;
    }

    public Installation Install { get; }

    /// <summary>German text if a cut-off operation was cleaned up at the start, else null.</summary>
    public string? Recovered { get; private init; }

    /// <summary>
    /// Takes the lock and cleans up first. Refuses while the program of this folder runs. whileRunning: for
    /// changes that the running program allows; a cut-off exchange still has to wait for its end.
    /// </summary>
    public static Operation Begin(Installation install, bool whileRunning = false)
    {
        SafeNames.Resolve(install.Root, "esl/state");
        FileLock held = FileLock.TryAcquire(install.State("operation.lock"), FileLock.DefaultWait)
            ?? throw new EslException(ExitCode.OtherOperationRunning, "Eine andere Installation läuft gerade.");
        try
        {
            if (!(whileRunning && !Journal.Exists(install)) && Processes.IsRunning(install.ExePath))
                throw new EslException(ExitCode.GameRunning, $"Der {install.Side.Title()} läuft noch. Bitte zuerst beenden.");
            return new Operation(install, held) { Recovered = Journal.Recover(install) };
        }
        catch
        {
            held.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Called by every program before it looks at an installation: finishes or takes back an operation that was
    /// cut off (contracts 6). Without one it does nothing and creates nothing.
    /// </summary>
    public static CutOffOperation CleanUp(Installation install)
    {
        if (!Journal.Exists(install))
            return new CutOffOperation("", "");
        try
        {
            using Operation operation = Begin(install);
            return new CutOffOperation(operation.Recovered ?? "", "");
        }
        catch (Exception e) when (e is EslException or IOException or UnauthorizedAccessException)
        {
            return new CutOffOperation("", $"Eine Installation ist nicht abgeschlossen. Bis dahin lädt der Modloader keine Mods. {e.Message}");
        }
    }

    public void Dispose() => operationLock.Dispose();
}

/// <summary>German texts, empty if there is nothing to say. Recovered: what was just cleaned up. Pending: why it is still there.</summary>
public sealed record CutOffOperation(string Recovered, string Pending);

/// <summary>One file or folder that is exchanged as a whole. New is null if it is only removed.</summary>
internal sealed record SwapTarget(string Path, string? New);

/// <summary>One file or folder that an import adds. Prepared: where it waits (relative to staging). Hash: of its content.</summary>
internal sealed record AddedTarget(string Path, string Prepared, string Hash);

/// <summary>
/// Exchanges files and folders so that a cut at any moment ends in the old or the new state. Everything
/// new is prepared in esl/staging (same volume), then only renamed. The journal says how far it got.
/// </summary>
internal sealed class Journal
{
    public const string StepStaged = "staged";
    public const string StepOldMoved = "old_moved";
    public const string StepNewMoved = "new_moved";
    public const string StepLedgerWritten = "ledger_written";

    private const string SchemaName = "journal";
    private const string LedgerCopy = "ledger-old.json";

    private readonly Installation install;
    private readonly JsonObject root;

    private Journal(Installation install, JsonObject root)
    {
        this.install = install;
        this.root = root;
    }

    /// <summary>Called after every step. The tests cut the operation off here.</summary>
    internal static Action<string>? StepReached { get; set; }

    public static bool Exists(Installation install) => File.Exists(PathOf(install));

    private static string PathOf(Installation install) => install.State("journal.json");

    private string Staging => Path.Combine(install.StagingDirectory, root.Text("staging"));
    private string LedgerBefore => Path.Combine(Staging, LedgerCopy);
    private string Backup => Path.Combine(install.BackupDirectory, root.Text("backup"));

    /// <summary>
    /// Runs an exchange. created: what the imports add; it is removed again if the exchange is taken back. An
    /// error takes everything back and ends with exit code 11.
    /// </summary>
    public static void Run(Installation install, string operation, string mod, string staging, string backup,
        IReadOnlyList<SwapTarget> targets, IReadOnlyList<AddedTarget> created, Action import, Action writeLedger)
    {
        JsonArray list = new();
        foreach (SwapTarget target in targets)
        {
            list.Add(new JsonObject
            {
                ["path"] = target.Path,
                ["had"] = Files.Exists(Files.Join(install.Root, target.Path)),
                ["new"] = target.New,
            });
        }
        Journal journal = new(install, new JsonObject
        {
            ["schema"] = 1,
            ["operation"] = operation,
            ["mod"] = mod,
            ["staging"] = staging,
            ["backup"] = backup,
            ["step"] = StepStaged,
            ["startedAt"] = Documents.Now(),
            ["hadLedger"] = File.Exists(Ledger.PathOf(install)),
            ["targets"] = list,
            ["created"] = new JsonArray(created.Select(c => (JsonNode)new JsonObject { ["path"] = c.Path, ["prepared"] = c.Prepared, ["sha256"] = c.Hash }).ToArray()),
        });
        try
        {
            if (journal.root.Flag("hadLedger"))
                Files.Copy(Ledger.PathOf(install), journal.LedgerBefore);
            journal.Step(StepStaged);
            foreach (JsonObject target in journal.root.Objects("targets"))
            {
                if (target.Flag("had"))
                    Files.Move(journal.Live(target), journal.Old(target));
            }
            journal.Step(StepOldMoved);
            foreach (JsonObject target in journal.root.Objects("targets"))
            {
                if (journal.New(target) is string prepared)
                    Files.Move(prepared, journal.Live(target));
            }
            import();
            journal.Step(StepNewMoved);
            writeLedger();
            journal.Step(StepLedgerWritten);
            journal.Finish();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or EslException)
        {
            Recover(install);
            throw new EslException(ExitCode.RolledBack, $"Nichts wurde geändert, alle Schritte wurden zurückgenommen. Grund: {FileErrors.TextOf(e)}", e);
        }
    }

    /// <summary>Finishes or takes back a cut-off exchange. The caller holds the operation lock.</summary>
    public static string? Recover(Installation install)
    {
        Document document = Documents.Read(PathOf(install), SchemaName);
        if (document.State == DocumentState.Missing)
        {
            // Without a journal nothing was moved yet: what lies in staging is only a preparation.
            TryDelete(install.StagingDirectory);
            return null;
        }
        if (!document.IsValid)
            throw new EslException(ExitCode.InternalError, $"Eine Installation wurde unterbrochen und ihr Protokoll (journal.json) ist nicht lesbar. Die Sicherungen liegen in „{install.BackupDirectory}“.");
        Journal journal = new(install, document.Root!);
        journal.CheckPaths();
        if (journal.root.Text("step") == StepLedgerWritten)
        {
            journal.Finish();
            return "Eine unterbrochene Installation wurde abgeschlossen.";
        }
        journal.TakeBack();
        return "Eine unterbrochene Installation wurde zurückgenommen. Es gilt wieder der alte Stand.";
    }

    // The order does not matter for the result: every line looks at what is really there, so this also
    // works if it is cut off itself.
    private void TakeBack()
    {
        foreach (JsonObject target in root.Objects("targets"))
        {
            string live = Live(target);
            if (New(target) is string prepared && !Files.Exists(prepared) && Files.Exists(live))
                Files.Move(live, prepared);
            if (Files.Exists(Old(target)))
                Files.Move(Old(target), live);
        }
        foreach (JsonObject added in root.Objects("created"))
        {
            // Somebody else may have made or changed it since: only what is surely the import goes.
            string live = Live(added);
            if (!Files.Exists(Path.Combine(Staging, added.Text("prepared"))) && Files.Exists(live) && Files.HashOfTree(live) == added.Text("sha256"))
                Files.Delete(live);
        }
        Ledger.Restore(install, root.Flag("hadLedger") ? Files.ReadAll(LedgerBefore) : null);
        Finish();
        TryDelete(Backup);
    }

    // The journal goes first: with it, an empty staging folder would look like a finished exchange.
    private void Finish()
    {
        File.Delete(PathOf(install));
        TryDelete(install.StagingDirectory);
    }

    // Leftovers do no harm, the next operation removes them.
    internal static void TryDelete(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
                Files.Delete(directory);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    private void Step(string step)
    {
        root["step"] = step;
        Documents.Write(PathOf(install), SchemaName, root);
        StepReached?.Invoke(step);
    }

    private string Live(JsonObject target) => Files.Join(install.Root, target.Text("path"));

    private string Old(JsonObject target) => Path.Combine(Staging, "old", target.Text("path").Replace('/', '+'));

    private string? New(JsonObject target) => target["new"] == null ? null : Path.Combine(Staging, target.Text("new"));

    // The journal lies in the game folder. A changed one must not lead anywhere else.
    private void CheckPaths()
    {
        List<string> created = root.Objects("created").Select(c => c.Text("path")).ToList();
        IEnumerable<string> names = root.Objects("targets").Select(t => t.Text("path")).Concat(created)
            .Concat(root.Objects("targets").Where(t => t["new"] != null).Select(t => t.Text("new")))
            .Concat(root.Objects("created").Select(c => c.Text("prepared")))
            .Append(root.Text("staging")).Append(root.Text("backup"));
        foreach (string name in names)
            SafeNames.Resolve(install.Root, name);
        bool foreign = root.Objects("targets").Any(t => !Installer.IsOwnTarget(t.Text("path")))
            || created.Any(c => !c.StartsWith("esl/config/", StringComparison.Ordinal) && !c.StartsWith("esl/data/", StringComparison.Ordinal));
        if (foreign)
            throw new EslException(ExitCode.InternalError, "Das Protokoll einer unterbrochenen Installation (journal.json) passt nicht zu diesem Ordner. Es wurde nichts geändert.");
    }
}
