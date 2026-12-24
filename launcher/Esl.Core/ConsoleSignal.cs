using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Esl.Core;

/// <summary>
/// Sends one Ctrl+Break to a server. A program can be attached to one console only, so a short-lived
/// helper does it: our own program with a hidden first argument. Every program that uses ServerControl calls
/// RunAsHelper first in Main.
/// </summary>
public static class ConsoleSignal
{
    private const string HelperArgument = "--send-ctrl-break";
    private const int NotFound = 101;
    private const int NoConsole = 102;
    private const int NotSent = 103;

    /// <summary>The helper is done at once. If it hangs, the server must not stay locked behind it.</summary>
    internal static TimeSpan HelperLimit { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>The program that is started as the helper instead of this one. For the tests.</summary>
    internal static string? HelperProgram { get; set; }

    /// <summary>Returns the exit code if this process was started as the helper, else null.</summary>
    public static int? RunAsHelper(string[] args)
    {
        if (args.Length != 3 || args[0] != HelperArgument)
            return null;
        int pid = int.Parse(args[1], CultureInfo.InvariantCulture);
        long created = long.Parse(args[2], CultureInfo.InvariantCulture);
        // The open handle keeps the number from being reused until the event is sent.
        using SafeProcessHandle handle = Native.OpenProcess(Native.QueryLimitedInformation | Native.Synchronize, false, pid);
        if (handle.IsInvalid || Processes.Describe(handle, pid)?.Created != created)
            return NotFound;
        Native.FreeConsole();
        if (!Native.AttachConsole((uint)pid))
            return NoConsole;
        return Native.GenerateConsoleCtrlEvent(Native.CtrlBreakEvent, (uint)pid) ? 0 : NotSent;
    }

    /// <summary>Sends the event once. False means that surely nothing was sent.</summary>
    internal static bool SendBreak(ProcessIdentity target)
    {
        string self = HelperProgram ?? Environment.ProcessPath ?? throw new InvalidOperationException("no process path");
        List<string> arguments = new();
        if (Path.GetFileNameWithoutExtension(self).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            arguments.Add(Environment.GetCommandLineArgs()[0]);
        arguments.AddRange(new[] { HelperArgument, target.Pid.ToString(CultureInfo.InvariantCulture), target.CreatedText });
        ProcessStartInfo start = new(self) { CreateNoWindow = true, UseShellExecute = false };
        foreach (string argument in arguments)
            start.ArgumentList.Add(argument);
        try
        {
            using Process helper = Process.Start(start)!;
            return !helper.WaitForExit(HelperLimit) || helper.ExitCode is not (NotFound or NoConsole or NotSent);
        }
        catch (Win32Exception)
        {
            // The helper did not start, for example because its file is gone or blocked.
            return false;
        }
    }

    /// <summary>
    /// Starts a console program hidden and in its own process group: only so can Ctrl+Break reach it alone,
    /// and closing the launcher does not end it.
    /// </summary>
    internal static ProcessIdentity StartHidden(string exePath, string directory)
    {
        Native.StartupInfo startup = new() { Size = Marshal.SizeOf<Native.StartupInfo>() };
        bool started = Native.CreateProcessW(exePath, new System.Text.StringBuilder($"\"{exePath}\""), IntPtr.Zero, IntPtr.Zero, false,
            Native.CreateNewProcessGroup | Native.CreateNoWindow, IntPtr.Zero, directory, ref startup, out Native.ProcessInformation info);
        if (!started)
            throw new EslException(ExitCode.StartFailed, $"„{Path.GetFileName(exePath)}“ konnte nicht gestartet werden: {new Win32Exception().Message}");
        Native.CloseHandle(info.Thread);
        using SafeProcessHandle handle = new(info.Process, ownsHandle: true);
        return Processes.Describe(handle, info.ProcessId)
            ?? throw new EslException(ExitCode.StartFailed, $"„{Path.GetFileName(exePath)}“ hat sich sofort wieder beendet.");
    }
}
