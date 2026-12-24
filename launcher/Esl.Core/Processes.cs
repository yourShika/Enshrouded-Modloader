using System.Diagnostics;
using System.Globalization;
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
    /// <summary>The living process with this number, or null.</summary>
    public static ProcessIdentity? Find(int pid)
    {
        using SafeProcessHandle handle = Native.OpenProcess(Native.QueryLimitedInformation | Native.Synchronize, false, pid);
        return handle.IsInvalid ? null : Describe(handle, pid);
    }

    /// <summary>Processes of exactly this program file.</summary>
    public static List<ProcessIdentity> FindByPath(string exePath)
    {
        List<ProcessIdentity> found = new();
        foreach (Process process in Process.GetProcessesByName(System.IO.Path.GetFileNameWithoutExtension(exePath)))
        {
            using (process)
            {
                if (Find(process.Id) is ProcessIdentity identity && identity.Path.Equals(exePath, StringComparison.OrdinalIgnoreCase))
                    found.Add(identity);
            }
        }
        return found;
    }

    public static bool IsRunning(string exePath) => FindByPath(exePath).Count > 0;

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
