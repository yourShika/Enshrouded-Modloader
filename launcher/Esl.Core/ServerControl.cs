using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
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
    /// <summary>A server of this folder runs that we did not start, perhaps under another account.</summary>
    NotManaged,
}

/// <summary>A run that ended although nobody asked for it. Reasons: what its log says about that, in German; mostly empty.</summary>
public sealed record EndedRun(DateTime StartedAt, IReadOnlyList<string> Reasons);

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
    private static readonly Regex Online = new(@"\[Session\] 'HostOnline' \(up\)!", RegexOptions.CultureInvariant);

    /// <summary>Texts of the server program (1.0.2.0) for reasons that are not in its settings.</summary>
    private static readonly (string Line, string Reason)[] KnownEnds =
    {
        ("Couldn't bind dedicated server socket", "Der Port des Servers ist schon belegt. Vielleicht läuft auf diesem PC noch ein anderer Server."),
        ("Server failed to connected to Steam", "Der Server konnte sich nicht mit Steam verbinden. Prüfe die Internetverbindung dieses PCs."),
    };

    private readonly Installation install;
    private readonly string recordPath;
    /// <summary>The process whose log already said that the world runs: its log is not read again.</summary>
    private ProcessIdentity? ready;
    /// <summary>The same for the line about the online session.</summary>
    private ProcessIdentity? online;

    public ServerControl(Installation install)
    {
        if (install.Side != Side.Server)
            throw new EslException(ExitCode.Usage, "In diesem Ordner liegt kein Dedicated Server.");
        this.install = install;
        recordPath = RecordPathOf(install);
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

    /// <summary>When the running server of this folder was started (UTC), also by somebody else. Null if none runs or if this user may not look at it.</summary>
    public DateTime? StartedAt() => Processes.FindByPath(install.ExePath).FirstOrDefault()?.CreatedUtc;

    /// <summary>
    /// True if the server has written in this run that its online session is up. It says nothing about whether
    /// somebody can reach it from outside. Always false for a server that somebody else has started.
    /// </summary>
    public bool IsOnline()
    {
        if (ReadRecord() is not JsonObject record || record.Text("stopSentAt").Length > 0 || Managed(record) is not ProcessIdentity process)
            return false;
        if (online != process && Online.IsMatch(LogOfRun(record)))
            online = process;
        return online == process;
    }

    /// <summary>
    /// The last run, if we started it and it ended without our stop. Null while a server runs, and if Windows was
    /// started since then or the user has signed out: both end the server. One that a task has started without
    /// anybody being signed in goes on running when the user signs in and out.
    /// </summary>
    public EndedRun? EndedByItself()
    {
        if (ReadRecord() is not JsonObject record || record.Text("stopSentAt").Length > 0 || CreatedOf(record) is not DateTime started
            || Processes.IsRunning(install.ExePath))
            return null;
        // The fast startup of Windows goes on counting the time since the last real start, so that alone says too little.
        if (started < DateTime.UtcNow - TimeSpan.FromMilliseconds(Environment.TickCount64) || HasSignedOutSince(record, started))
            return null;
        string log = LogOfRun(record);
        return new EndedRun(started, KnownEnds.Where(k => log.Contains(k.Line, StringComparison.Ordinal)).Select(k => k.Reason).ToList());
    }

    // Records of older versions do not have the sign-in.
    private static bool HasSignedOutSince(JsonObject record, DateTime started) =>
        record["signedIn"] == null ? started < SignedInAt() : record.Text("signedIn") is { Length: > 0 } then && then != SignInText();

    /// <summary>The sign-in that this program belongs to, empty if it runs without one, for example as a task at the start of Windows.</summary>
    private static string SignInText() => SignedInAt()?.ToFileTimeUtc().ToString(CultureInfo.InvariantCulture) ?? "";

    /// <summary>When the user signed in to Windows (UTC), null if nobody did or Windows does not say it. Tests put another time here.</summary>
    internal static Func<DateTime?> SignedInAt { get; set; } = ReadSignIn;

    internal static DateTime? ReadSignIn()
    {
        if (!Native.WTSQuerySessionInformationW(IntPtr.Zero, Native.WtsCurrentSession, Native.WtsSessionInfo, out IntPtr buffer, out int size))
            return null;
        try
        {
            long time = size < Marshal.SizeOf<Native.SessionInfo>() ? 0 : Marshal.PtrToStructure<Native.SessionInfo>(buffer).LogonTime;
            return time > 0 ? DateTime.FromFileTimeUtc(time) : null;
        }
        finally
        {
            Native.WTSFreeMemory(buffer);
        }
    }

    public ProcessIdentity Start()
    {
        using FileLock fileLock = Lock();
        Processes.RequireStopped(install.ExePath, "Der Server läuft schon.");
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
            ["signedIn"] = SignInText(),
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
        // The user wanted it, so it is no run that ended by itself.
        using FileLock fileLock = Lock();
        if (ReadRecord() is JsonObject now && now.Text("created") == process.CreatedText)
        {
            now["stopSentAt"] = Documents.Now();
            Files.WriteAtomic(recordPath, Documents.ToBytes(now));
        }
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

    // One with a damaged value counts as none: nothing in it can be trusted then.
    private JsonObject? ReadRecord() => Documents.Read(recordPath, null).Root is JsonObject record && CreatedOf(record) != null && TailOf(record) is byte[] tail
        && record.Number("logSize") >= tail.Length ? record : null;

    private static DateTime? CreatedOf(JsonObject record)
    {
        try
        {
            return long.TryParse(record.Text("created"), out long created) ? DateTime.FromFileTimeUtc(created) : null;
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    private static byte[]? TailOf(JsonObject record)
    {
        try
        {
            return Convert.FromHexString(record.Text("logTail"));
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>The living process of the record: same number, creation time and program file.</summary>
    private ProcessIdentity? Managed(JsonObject record)
    {
        ProcessIdentity? process = Processes.Find((int)record.Number("pid"));
        return process != null && process.CreatedText == record.Text("created")
            && process.Path.Equals(install.ExePath, StringComparison.OrdinalIgnoreCase) ? process : null;
    }

    private static bool IsReady(JsonObject record) => Ready.IsMatch(LogOfRun(record));

    // Only lines of this run count. The log may have been continued or started anew:
    // a continued one still has the last old bytes at the same place.
    private static string LogOfRun(JsonObject record)
    {
        string path = record.Text("log");
        byte[] tail = TailOf(record)!;
        long size = record.Number("logSize");
        bool isContinued = File.Exists(path) && new FileInfo(path).Length >= size && ReadPart(path, size - tail.Length, tail.Length).AsSpan().SequenceEqual(tail);
        return Encoding.UTF8.GetString(ReadPart(path, isContinued ? size : 0, StartOfLog));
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
    private FileLock Lock() => KeepStopped(install, TimeSpan.FromSeconds(30));

    /// <summary>While this is held, no program of ours starts the server. For changes that need it to stay off.</summary>
    internal static FileLock KeepStopped(Installation install, TimeSpan wait) => FileLock.TryAcquire(RecordPathOf(install) + ".lock", wait)
        ?? throw new EslException(ExitCode.OtherOperationRunning, "Der Server wird gerade von einem anderen Programm gestartet oder gestoppt.");

    private static string RecordPathOf(Installation install) => Path.Combine(install.PrivateDirectory, "server.json");

    private string LogPath() => Path.Combine(ServerConfig.Read(install).LogDirectory, "enshrouded_server.log");
}
