using System.Buffers.Binary;
using System.Text;

namespace Esl.Core;

/// <summary>Reads the few header fields we need from a DLL. The file is never loaded or run.</summary>
public sealed class PortableExecutable
{
    private const ushort MachineX64 = 0x8664;
    private const ushort CharacteristicDll = 0x2000;
    private const int MaxExports = 65536;

    private PortableExecutable(bool isX64Dll, IReadOnlyList<string> exports)
    {
        IsX64Dll = isX64Dll;
        Exports = exports;
    }

    public bool IsX64Dll { get; }

    public IReadOnlyList<string> Exports { get; }

    /// <summary>Returns null if the data is not a Windows program file.</summary>
    public static PortableExecutable? TryRead(byte[] data)
    {
        if (U16(data, 0) != 0x5A4D || U32(data, 0x3C) is not uint header || U32(data, header) != 0x4550)
            return null;
        bool isX64Dll = U16(data, header + 4) == MachineX64 && (U16(data, header + 22) & CharacteristicDll) != 0
            && U16(data, header + 24) == 0x20B;
        return new PortableExecutable(isX64Dll, isX64Dll ? ReadExports(data, header) : Array.Empty<string>());
    }

    /// <summary>Time stamp of a program file, from its first bytes only. Null if it is not one.</summary>
    public static uint? TimeStampOf(string path)
    {
        using FileStream stream = Files.OpenShared(path);
        byte[] data = new byte[4096];
        stream.ReadAtLeast(data, data.Length, throwOnEndOfStream: false);
        return U16(data, 0) == 0x5A4D && U32(data, 0x3C) is uint header && U32(data, header) == 0x4550 ? U32(data, header + 8L) : null;
    }

    private static List<string> ReadExports(byte[] data, long header)
    {
        List<string> names = new();
        long sections = header + 24 + (U16(data, header + 20) ?? 0);
        int sectionCount = U16(data, header + 6) ?? 0;
        if (Offset(U32(data, header + 24 + 112) ?? 0) is not long directory)
            return names;
        uint count = Math.Min(U32(data, directory + 24) ?? 0, MaxExports);
        if (Offset(U32(data, directory + 32) ?? 0) is not long table)
            return names;
        for (uint i = 0; i < count; ++i)
        {
            if (U32(data, table + 4L * i) is uint rva && Offset(rva) is long at)
                names.Add(Name(data, at));
        }
        return names;

        long? Offset(uint rva)
        {
            for (int i = 0; rva != 0 && i < sectionCount; ++i)
            {
                long section = sections + 40L * i;
                uint start = U32(data, section + 12) ?? 0;
                uint size = U32(data, section + 16) ?? 0;
                if (rva >= start && rva - start < size)
                    return (long)(U32(data, section + 20) ?? 0) + (rva - start);
            }
            return null;
        }
    }

    private static string Name(byte[] data, long at)
    {
        int length = 0;
        while (at + length < data.Length && length < 256 && data[at + length] != 0)
            ++length;
        return at < data.Length ? Encoding.ASCII.GetString(data, (int)at, length) : "";
    }

    private static ushort? U16(byte[] data, long at) =>
        at >= 0 && at + 2 <= data.Length ? BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan((int)at)) : null;

    private static uint? U32(byte[] data, long at) =>
        at >= 0 && at + 4 <= data.Length ? BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan((int)at)) : null;
}
