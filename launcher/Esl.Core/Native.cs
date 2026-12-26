using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Esl.Core;

/// <summary>The few Windows functions that .NET does not offer.</summary>
internal static class Native
{
    public const uint MoveReplaceExisting = 1;
    public const uint MoveWriteThrough = 8;
    public const uint QueryLimitedInformation = 0x1000;
    public const uint Terminate = 0x0001;
    public const uint Synchronize = 0x00100000;
    public const uint CreateNewProcessGroup = 0x200;
    public const uint CreateNoWindow = 0x08000000;
    public const uint CtrlBreakEvent = 1;
    public const int SystemProcessInformation = 5;
    public const int SystemProcessIdInformation = 88;
    public const int WtsCurrentSession = -1;
    public const int WtsSessionInfo = 24;
    public const int StatusInfoLengthMismatch = unchecked((int)0xC0000004);
    public const int StatusInvalidCid = unchecked((int)0xC000000B);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool MoveFileExW(string existing, string target, uint flags);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, ExactSpelling = true)]
    public static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, ExactSpelling = true)]
    public static extern uint GetFinalPathNameByHandleW(SafeFileHandle file, StringBuilder path, uint size, uint flags);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern SafeProcessHandle OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int pid);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool QueryFullProcessImageNameW(SafeProcessHandle process, uint flags, StringBuilder name, ref uint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetProcessTimes(SafeProcessHandle process, out long created, out long exited, out long kernel, out long user);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern uint WaitForSingleObject(SafeProcessHandle handle, uint milliseconds);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool TerminateProcess(SafeProcessHandle process, uint exitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool FreeConsole();

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool AttachConsole(uint pid);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GenerateConsoleCtrlEvent(uint controlEvent, uint processGroup);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool CreateProcessW(string application, StringBuilder commandLine, IntPtr processAttributes, IntPtr threadAttributes,
        [MarshalAs(UnmanagedType.Bool)] bool inheritHandles, uint flags, IntPtr environment, string directory,
        ref StartupInfo startupInfo, out ProcessInformation information);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool CloseHandle(IntPtr handle);

    [DllImport("ntdll.dll")]
    public static extern int NtQuerySystemInformation(int kind, ref ProcessImage image, int size, out int needed);

    [DllImport("ntdll.dll")]
    public static extern int NtQuerySystemInformation(int kind, IntPtr list, int size, out int needed);

    /// <summary>The first fields of SYSTEM_PROCESS_INFORMATION. NextEntry: bytes to the next one, 0 for the last.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct ProcessEntry
    {
        public uint NextEntry, ThreadCount;
        public long PrivateBytes;
        public uint HardFaults, MostThreads;
        public ulong Cycles;
        public long Created, UserTime, KernelTime;
        public ushort NameLength, NameMaximum;
        public IntPtr Name;
        public int BasePriority;
        public IntPtr ProcessId;
    }

    /// <summary>SYSTEM_PROCESS_ID_INFORMATION: the number goes in, the path of the program comes back in the buffer.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct ProcessImage
    {
        public IntPtr ProcessId;
        public ushort Length, MaximumLength;
        public IntPtr Buffer;
    }

    [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool WTSQuerySessionInformationW(IntPtr server, int session, int kind, out IntPtr buffer, out int size);

    [DllImport("wtsapi32.dll")]
    public static extern void WTSFreeMemory(IntPtr buffer);

    /// <summary>WTSINFOW. The times are FILETIMEs.</summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct SessionInfo
    {
        public int State, SessionId, IncomingBytes, OutgoingBytes, IncomingFrames, OutgoingFrames, IncomingCompressedBytes, OutgoingCompressedBytes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Station;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 17)] public string Domain;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 21)] public string User;
        public long ConnectTime, DisconnectTime, LastInputTime, LogonTime, CurrentTime;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct StartupInfo
    {
        public int Size;
        public IntPtr Reserved, Desktop, Title;
        public int X, Y, XSize, YSize, XCountChars, YCountChars, FillAttribute, Flags;
        public short ShowWindow, ReservedSize;
        public IntPtr ReservedPointer, StdInput, StdOutput, StdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct ProcessInformation
    {
        public IntPtr Process, Thread;
        public int ProcessId, ThreadId;
    }
}
