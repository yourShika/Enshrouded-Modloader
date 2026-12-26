using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Esl.Core;

/// <summary>File helpers: atomic writes, hashes, copies that never follow links.</summary>
public static class Files
{
    /// <summary>Nothing that this program reads as a whole is larger, apart from programs.</summary>
    public const int MaxReadBytes = 64 * 1024 * 1024;

    public static string Sha256(string path)
    {
        using FileStream stream = OpenShared(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    public static string Sha256(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    /// <summary>Reads with all sharing allowed. Replacing the file still has to wait until it is closed.</summary>
    public static FileStream OpenShared(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    public static byte[] ReadAll(string path, long limit = MaxReadBytes)
    {
        using FileStream stream = OpenShared(path);
        if (stream.Length > limit)
            throw new IOException($"„{Path.GetFileName(path)}“ ist zu groß.");
        byte[] data = new byte[stream.Length];
        stream.ReadExactly(data);
        return data;
    }

    /// <summary>
    /// Writes "&lt;file&gt;.tmp", flushes it and puts it in place of the old file. If anything fails, the old
    /// file is untouched. A reader that has the file open for a moment is waited for.
    /// </summary>
    public static void WriteAtomic(string path, byte[] data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + ".tmp";
        using (FileStream stream = new(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(data);
            stream.Flush(flushToDisk: true);
        }
        // Windows refuses to replace a file while anybody has it open, whatever sharing they allow.
        // Half a second, as the mods wait on their side.
        long end = Environment.TickCount64 + 500;
        for (;;)
        {
            if (Native.MoveFileExW(ForWindows(temporary), ForWindows(path), Native.MoveReplaceExisting | Native.MoveWriteThrough))
                return;
            int error = Marshal.GetLastWin32Error();
            if (Environment.TickCount64 >= end)
            {
                File.Delete(temporary);
                throw new IOException($"„{Path.GetFileName(path)}“ konnte nicht geschrieben werden: {new Win32Exception(error).Message}");
            }
            Thread.Sleep(10);
        }
    }

    /// <summary>All files below a folder as relative paths, sorted. A link is refused, not followed.</summary>
    public static List<string> List(string directory)
    {
        List<string> files = new();
        if (Directory.Exists(directory))
            Collect(directory, "", files);
        files.Sort(StringComparer.OrdinalIgnoreCase);
        return files;
    }

    private static void Collect(string directory, string prefix, List<string> files)
    {
        foreach (FileSystemInfo entry in new DirectoryInfo(directory).EnumerateFileSystemInfos())
        {
            if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new EslException(ExitCode.ForeignFileInTheWay, $"„{prefix}{entry.Name}“ ist eine Verknüpfung. Aus Sicherheitsgründen wird dort nichts geändert.");
            if (entry is DirectoryInfo)
                Collect(entry.FullName, prefix + entry.Name + "/", files);
            else
                files.Add(prefix + entry.Name);
        }
    }

    /// <summary>Hash of a file, or of the names and contents of all files below a folder.</summary>
    public static string HashOfTree(string path) => !Directory.Exists(path) ? Sha256(path)
        : Sha256(System.Text.Encoding.UTF8.GetBytes(string.Concat(List(path).Select(f => $"{f}\n{Sha256(Join(path, f))}\n"))));

    /// <summary>Copies one file and keeps its time stamp. The target must not exist.</summary>
    public static void Copy(string source, string target)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        using (FileStream input = OpenShared(source))
        using (FileStream output = new(target, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            input.CopyTo(output);
            output.Flush(flushToDisk: true);
        }
        File.SetLastWriteTimeUtc(target, File.GetLastWriteTimeUtc(source));
    }

    public static void CopyDirectory(string source, string target)
    {
        List<string> files = List(source);
        Directory.CreateDirectory(target);
        foreach (string file in files)
            Copy(Join(source, file), Join(target, file));
    }

    /// <summary>The version resource of a program file. Nothing is executed.</summary>
    public static FileVersionInfo VersionOf(string path) => FileVersionInfo.GetVersionInfo(ForWindows(path));

    /// <summary>
    /// Path for a direct call of Windows, which only takes long ones in this form. .NET does the same when it
    /// opens files.
    /// </summary>
    private static string ForWindows(string path)
    {
        const int longest = 240;
        string full = Path.GetFullPath(path);
        if (full.Length < longest || full.StartsWith(@"\\?\", StringComparison.Ordinal))
            return full;
        return full.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + full[2..] : @"\\?\" + full;
    }

    /// <summary>
    /// The real path without short names and links. Windows reports running programs with it, so only so
    /// is a running game recognised for sure. Returns the input if the folder does not exist.
    /// </summary>
    public static string FinalPath(string path)
    {
        if (RealPath(path, 0) is not string text)
            return path;
        if (text.StartsWith(@"\\?\UNC\", StringComparison.Ordinal))
            return @"\\" + text[8..];
        return text.StartsWith(@"\\?\", StringComparison.Ordinal) ? text[4..] : text;
    }

    /// <summary>The same with the device of the drive ("\Device\HarddiskVolume3\..."), as the kernel names files. Null if there is no such file.</summary>
    internal static string? DevicePath(string path)
    {
        const uint withDevice = 2;
        return RealPath(path, withDevice);
    }

    private static string? RealPath(string path, uint kind)
    {
        const uint shareAll = 7, openExisting = 3, backupSemantics = 0x02000000;
        using Microsoft.Win32.SafeHandles.SafeFileHandle handle = Native.CreateFileW(ForWindows(path), 0, shareAll, IntPtr.Zero, openExisting, backupSemantics, IntPtr.Zero);
        System.Text.StringBuilder real = new(32768);
        return handle.IsInvalid || Native.GetFinalPathNameByHandleW(handle, real, (uint)real.Capacity, kind) == 0 ? null : real.ToString();
    }

    public static string Join(string root, string relative) => Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));

    public static bool Exists(string path) => File.Exists(path) || Directory.Exists(path);

    public static void Delete(string path)
    {
        if (Directory.Exists(path))
            Directory.Delete(path, recursive: true);
        else
            File.Delete(path);
    }

    /// <summary>Rename inside one volume. Virus scanners hold new files for a moment, so it tries again.</summary>
    public static void Move(string source, string target)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        for (int attempt = 0; ; ++attempt)
        {
            try
            {
                if (Directory.Exists(source))
                    Directory.Move(source, target);
                else
                    File.Move(source, target);
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && attempt < 10 && Exists(source) && !Exists(target))
            {
                Thread.Sleep(50);
            }
        }
    }
}
