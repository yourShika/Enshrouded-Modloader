using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Esl.Core;

/// <summary>A process number alone can be reused; with the creation time (FILETIME) it is unique.</summary>
public sealed record ProcessIdentity(int Pid, long Created, string Path)
{
    public string CreatedText => Created.ToString(CultureInfo.InvariantCulture);

    public DateTime CreatedUtc => DateTime.FromFileTimeUtc(Created);
}

/// <summary>Looks at running programs. Uses only the right to query, never opens a game for anything else.</summary>
public static class Processes
{
    private const int AccessDenied = 5;

    /// <summary>The living process with this number, or null.</summary>
    public static ProcessIdentity? Find(int pid)
    {
        using SafeProcessHandle handle = Native.OpenProcess(Native.QueryLimitedInformation | Native.Synchronize, false, pid);
        return handle.IsInvalid ? null : Describe(handle, pid);
    }

    /// <summary>
    /// The same also for a process that this user may not open, if it is this program file: the list of Windows
    /// has its creation time all the same. Only for reading, nothing can be done with it.
    /// </summary>
    internal static ProcessIdentity? FindEvenClosed(int pid, string exePath)
    {
        using SafeProcessHandle handle = Native.OpenProcess(Native.QueryLimitedInformation | Native.Synchronize, false, pid);
        if (!handle.IsInvalid)
            return Describe(handle, pid);
        return Marshal.GetLastWin32Error() == AccessDenied && MayBe(pid, exePath) && CreatedOf(pid) is long created ? new ProcessIdentity(pid, created, exePath) : null;
    }

    /// <summary>Processes of exactly this program file, as far as this user may open them.</summary>
    public static List<ProcessIdentity> FindByPath(string exePath) => Look(exePath).Open;

    /// <summary>Also true for one that this user may not open: a Windows service or a program of another account.</summary>
    public static bool IsRunning(string exePath)
    {
        (List<ProcessIdentity> open, bool hasClosed) = Look(exePath);
        return open.Count > 0 || hasClosed;
    }

    /// <summary>Refuses with this text while the program runs. One that this user may not open he cannot stop here either, so that is said, too.</summary>
    internal static void RequireStopped(string exePath, string text)
    {
        (List<ProcessIdentity> open, bool hasClosed) = Look(exePath);
        if (open.Count > 0)
            throw new EslException(ExitCode.GameRunning, text);
        if (hasClosed)
            throw new EslException(ExitCode.GameRunning, $"{text} Ein Programm „{System.IO.Path.GetFileName(exePath)}“ läuft als Windows-Dienst oder unter einem anderen Konto. Beende es bitte dort, wo es gestartet wurde.");
    }

    private static (List<ProcessIdentity> Open, bool HasClosed) Look(string exePath)
    {
        List<ProcessIdentity> open = new();
        bool hasClosed = false;
        foreach (Process process in Process.GetProcessesByName(System.IO.Path.GetFileNameWithoutExtension(exePath)))
        {
            using (process)
            {
                using SafeProcessHandle handle = Native.OpenProcess(Native.QueryLimitedInformation | Native.Synchronize, false, process.Id);
                if (handle.IsInvalid)
                    hasClosed |= Marshal.GetLastWin32Error() == AccessDenied && MayBe(process.Id, exePath);
                else if (Describe(handle, process.Id) is ProcessIdentity identity && IsSame(identity.Path, exePath))
                    open.Add(identity);
            }
        }
        return (open, hasClosed);
    }

    // Windows names a program the way it was started, so perhaps with short names ("PROGRA~2").
    private static bool IsSame(string started, string exePath) => started.Equals(exePath, StringComparison.OrdinalIgnoreCase)
        || Files.FinalPath(started).Equals(exePath, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// For a process that cannot be opened: false if it is gone or surely another program file. Windows names
    /// its file without opening it, but with the device in place of the drive letter.
    /// </summary>
    private static bool MayBe(int pid, string exePath)
    {
        const ushort size = 65534;
        IntPtr buffer = Marshal.AllocHGlobal(size);
        try
        {
            Native.ProcessImage image = new() { ProcessId = pid, MaximumLength = size, Buffer = buffer };
            int status = Native.NtQuerySystemInformation(Native.SystemProcessIdInformation, ref image, Marshal.SizeOf<Native.ProcessImage>(), out _);
            if (status == Native.StatusInvalidCid)
                return false;
            string path = status >= 0 ? Marshal.PtrToStringUni(buffer, image.Length / 2) : "";
            if (path.Length == 0 || Files.DevicePath(exePath) is not string own || path.Equals(own, StringComparison.OrdinalIgnoreCase))
                return true;
            return Files.DevicePath(@"\\?\GLOBALROOT" + path) is string real ? real.Equals(own, StringComparison.OrdinalIgnoreCase) : path.Contains('~');
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>The creation time of a process from the list of Windows, null if it is not there.</summary>
    private static long? CreatedOf(int pid)
    {
        const int largest = 1 << 28;
        for (int size = 1 << 20; ; size *= 2)
        {
            IntPtr buffer = Marshal.AllocHGlobal(size);
            try
            {
                int status = Native.NtQuerySystemInformation(Native.SystemProcessInformation, buffer, size, out _);
                if (status == Native.StatusInfoLengthMismatch && size < largest)
                    continue;
                if (status < 0)
                    return null;
                for (IntPtr place = buffer; ;)
                {
                    Native.ProcessEntry entry = Marshal.PtrToStructure<Native.ProcessEntry>(place);
                    if (entry.ProcessId == pid)
                        return entry.Created;
                    if (entry.NextEntry == 0)
                        return null;
                    place += (int)entry.NextEntry;
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
    }

    internal static ProcessIdentity? Describe(SafeProcessHandle handle, int pid)
    {
        const uint waitTimeout = 0x102;
        if (Native.WaitForSingleObject(handle, 0) != waitTimeout || !Native.GetProcessTimes(handle, out long created, out _, out _, out _))
            return null;
        StringBuilder path = new(32768);
        uint size = (uint)path.Capacity;
        return Native.QueryFullProcessImageNameW(handle, 0, path, ref size) ? new ProcessIdentity(pid, created, path.ToString()) : null;
    }
}
