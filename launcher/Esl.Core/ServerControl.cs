using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace Esl.Core;

public enum ServerPhase
{
    Stopped,
    /// <summary>Runs, but its log does not say yet that the world is up. No stop is sent now.</summary>
    Starting,
    Running,
    /// <summary>The one stop event was sent, the server is still saving.</summary>
    Stopping,
    /// <summary>A server of this folder runs that we did not start.</summary>
    NotManaged,
}

/// <summary>
/// Starts and stops the dedicated server of one installation (contracts 14). A second Ctrl+Break would make
/// the server's handler loop for ever, so the fact that it was sent is written down before sending.
/// </summary>
public sealed class ServerControl
{
    public static readonly TimeSpan DefaultStopTimeout = TimeSpan.FromSeconds(90);

    private const int FingerprintLength = 256;
    /// <summary>The line about the running world comes within the first lines after the start.</summary>
    private const int StartOfLog = 8 * 1024 * 1024;
    private static readonly Regex Ready = new(@"\[game_server\] Switching state from \S+ to Run\b", RegexOptions.CultureInvariant);

    private readonly Installation install;
    private readonly string recordPath;
    /// <summary>The process whose log already said that the world runs: its log is not read again.</summary>
    private ProcessIdentity? ready;

    public ServerControl(Installation install)
    {
        if (install.Side != Side.Server)
            throw new EslException(ExitCode.Usage, "In diesem Ordner liegt kein Dedicated Server.");
        this.install = install;
        recordPath = Path.Combine(install.PrivateDirectory, "server.json");
    }

    public ServerPhase Phase()
    {
        if (ReadRecord() is not JsonObject record || Managed(record) is not ProcessIdentity process)
            return Processes.IsRunning(install.ExePath) ? ServerPhase.NotManaged : ServerPhase.Stopped;
        if (record.Text("stopSentAt").Length > 0)
            return ServerPhase.Stopping;
        if (ready != process && IsReady(record))
            ready = process;
        return ready == process ? ServerPhase.Running : ServerPhase.Starting;
    }

    public ProcessIdentity Start()
    {
        using FileLock fileLock = Lock();
        if (Processes.IsRunning(install.ExePath))
            throw new EslException(ExitCode.GameRunning, "Der Server läuft schon.");
        string log = LogPath();
        long size = File.Exists(log) ? new FileInfo(log).Length : 0;
        byte[] tail = ReadPart(log, Math.Max(0, size - FingerprintLength), FingerprintLength);
        ProcessIdentity process = ConsoleSignal.StartHidden(install.ExePath, install.Root);
        Files.WriteAtomic(recordPath, Documents.ToBytes(new JsonObject
        {
            ["schema"] = 1,
            ["pid"] = process.Pid,
            ["created"] = process.CreatedText,
            ["path"] = process.Path,
            ["log"] = log,
            ["logSize"] = size,
            ["logTail"] = Convert.ToHexString(tail),
            ["stopSentAt"] = "",
        }));
        return process;
    }

    /// <summary>
    /// Sends exactly one Ctrl+Break and waits for the end. A second call only waits. Exit code 9 if the
    /// server still starts (nothing was sent) or does not end in time, 10 if it is not our process.
    /// </summary>
    public void Stop(TimeSpan timeout)
    {
        ProcessIdentity process;
        using (Lock())
        {
            JsonObject? record = ReadRecord();
            if (record == null || Managed(record) is not ProcessIdentity managed)
            {
                if (Processes.IsRunning(install.ExePath))
                    throw NotManaged();
                return;
            }
            process = managed;
            if (record.Text("stopSentAt").Length == 0)
            {
                if (!IsReady(record))
                    throw new EslException(ExitCode.StopTimedOut, "Server startet noch. Es wurde nichts gesendet, bitte später noch einmal versuchen.");
                record["stopSentAt"] = Documents.Now();
                Files.WriteAtomic(recordPath, Documents.ToBytes(record));
                if (!ConsoleSignal.SendBreak(process))
                {
                    record["stopSentAt"] = "";
                    Files.WriteAtomic(recordPath, Documents.ToBytes(record));
                    throw new EslException(ExitCode.InternalError, "Das Signal zum Beenden konnte nicht gesendet werden. Der Server läuft weiter.");
                }
            }
        }
        if (!WaitForEnd(process, timeout))
            throw new EslException(ExitCode.StopTimedOut, $"Der Server reagiert nicht. Er hat das Signal zum Beenden bekommen, läuft aber nach {timeout.TotalSeconds:0} Sekunden noch. Es wird kein zweites gesendet.");
    }

    /// <summary>Ends the server at once, without saving. A separate action that the user has to choose.</summary>
    public void Kill()
    {
        JsonObject? record = ReadRecord();
        ProcessIdentity process = (record == null ? null : Managed(record)) ?? throw NotManaged();
        using SafeProcessHandle handle = Native.OpenProcess(Native.QueryLimitedInformation | Native.Synchronize | Native.Terminate, false, process.Pid);
        if (handle.IsInvalid || Processes.Describe(handle, process.Pid) != process || !Native.TerminateProcess(handle, 1))
            throw new EslException(ExitCode.InternalError, "Der Server konnte nicht beendet werden.");
        WaitForEnd(process, TimeSpan.FromSeconds(10));
    }

    private static EslException NotManaged() =>
        new(ExitCode.NotTheManagedProcess, "Der laufende Server wurde nicht mit diesem Programm gestartet. Er wird nicht angefasst.");

    private static bool WaitForEnd(ProcessIdentity process, TimeSpan timeout)
    {
        Stopwatch watch = Stopwatch.StartNew();
        while (Processes.Find(process.Pid) == process)
        {
            if (watch.Elapsed >= timeout)
                return false;
            Thread.Sleep(100);
        }
        return true;
    }

    private JsonObject? ReadRecord() => Documents.Read(recordPath, null).Root;

    /// <summary>The living process of the record: same number, creation time and program file.</summary>
    private ProcessIdentity? Managed(JsonObject record)
    {
        ProcessIdentity? process = Processes.Find((int)record.Number("pid"));
        return process != null && process.CreatedText == record.Text("created")
            && process.Path.Equals(install.ExePath, StringComparison.OrdinalIgnoreCase) ? process : null;
    }

    // Only lines of this run count. The log may have been continued or started anew:
    // a continued one still has the last old bytes at the same place.
    private static bool IsReady(JsonObject record)
    {
        string path = record.Text("log");
        byte[] tail = Convert.FromHexString(record.Text("logTail"));
        long size = record.Number("logSize");
        bool isContinued = File.Exists(path) && new FileInfo(path).Length >= size && ReadPart(path, size - tail.Length, tail.Length).AsSpan().SequenceEqual(tail);
        return Ready.IsMatch(Encoding.UTF8.GetString(ReadPart(path, isContinued ? size : 0, StartOfLog)));
    }

    private static byte[] ReadPart(string path, long offset, int count)
    {
        if (!File.Exists(path))
            return Array.Empty<byte>();
        using FileStream stream = Files.OpenShared(path);
        stream.Seek(offset, SeekOrigin.Begin);
        byte[] data = new byte[Math.Clamp(stream.Length - offset, 0, count)];
        return data[..stream.ReadAtLeast(data, data.Length, throwOnEndOfStream: false)];
    }

    // Longer than usual: the holder may be sending the event through the helper process right now.
    private FileLock Lock() => FileLock.TryAcquire(recordPath + ".lock", TimeSpan.FromSeconds(30))
        ?? throw new EslException(ExitCode.OtherOperationRunning, "Der Server wird gerade von einem anderen Programm gestartet oder gestoppt.");

    // Only the log folder is taken from the server's own settings, nothing else is looked at.
    private string LogPath()
    {
        string folder = Documents.Read(Path.Combine(install.Root, "enshrouded_server.json"), null).Root?.Text("logDirectory") ?? "";
        return Path.GetFullPath(Path.Combine(install.Root, folder.Length > 0 ? folder : "logs", "enshrouded_server.log"));
    }
}
