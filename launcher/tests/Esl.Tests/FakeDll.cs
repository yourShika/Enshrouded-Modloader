using System.Buffers.Binary;
using System.Text;

namespace Esl.Tests;

/// <summary>Builds a small but well-formed DLL: headers, export table, optional version resource, no code.</summary>
internal static class FakeDll
{
    private const int SectionRva = 0x1000, ResourceRva = 0x2000, FileAlign = 0x200;

    public static byte[] Build(string[] exports, string content = "", bool x64 = true, string? product = null, (ushort, ushort, ushort) version = default)
    {
        byte[] exportSection = Pad(ExportTable(exports).Concat(Encoding.UTF8.GetBytes(content)).ToArray());
        byte[] resources = product == null ? Array.Empty<byte>() : Pad(VersionResource(product, version));
        byte[] header = new byte[FileAlign * 2];
        W16(header, 0, 0x5A4D);
        W32(header, 0x3C, 0x80);
        W32(header, 0x80, 0x4550);
        W16(header, 0x84, x64 ? 0x8664 : 0x14C);
        W16(header, 0x86, product == null ? 1 : 2);
        W16(header, 0x94, 0xF0);
        W16(header, 0x96, 0x2022);
        const int optional = 0x98;
        W16(header, optional, 0x20B);
        W32(header, optional + 24, 0x80000000);
        W32(header, optional + 28, 1);
        W32(header, optional + 32, 0x1000);
        W32(header, optional + 36, FileAlign);
        W16(header, optional + 40, 6);
        W16(header, optional + 48, 6);
        W32(header, optional + 56, 0x3000);
        W32(header, optional + 60, (uint)header.Length);
        W16(header, optional + 68, 2);
        W32(header, optional + 108, 16);
        W32(header, optional + 112, SectionRva);
        W32(header, optional + 116, (uint)exportSection.Length);
        if (product != null)
        {
            W32(header, optional + 128, ResourceRva);
            W32(header, optional + 132, (uint)resources.Length);
        }
        Section(header, optional + 0xF0, ".rdata", SectionRva, exportSection.Length, header.Length);
        if (product != null)
            Section(header, optional + 0xF0 + 40, ".rsrc", ResourceRva, resources.Length, header.Length + exportSection.Length);
        return header.Concat(exportSection).Concat(resources).ToArray();
    }

    private static byte[] ExportTable(string[] names)
    {
        string[] sorted = names.Order(StringComparer.Ordinal).ToArray();
        int functions = 40, pointers = functions + 4 * sorted.Length, ordinals = pointers + 4 * sorted.Length, texts = ordinals + 2 * sorted.Length;
        List<byte> table = new(new byte[texts]);
        byte[] head = new byte[texts];
        for (int i = 0; i < sorted.Length; ++i)
        {
            W32(head, functions + 4 * i, SectionRva);
            W32(head, pointers + 4 * i, (uint)(SectionRva + table.Count));
            W16(head, ordinals + 2 * i, i);
            table.AddRange(Encoding.ASCII.GetBytes(sorted[i] + "\0"));
        }
        W32(head, 16, 1);
        W32(head, 20, (uint)sorted.Length);
        W32(head, 24, (uint)sorted.Length);
        W32(head, 28, (uint)(SectionRva + functions));
        W32(head, 32, (uint)(SectionRva + pointers));
        W32(head, 36, (uint)(SectionRva + ordinals));
        byte[] result = table.ToArray();
        head.CopyTo(result, 0);
        return result;
    }

    // Resource tree with one entry: type 16 (version), id 1, language 0x409.
    private static byte[] VersionResource(string product, (ushort Major, ushort Minor, ushort Patch) version)
    {
        byte[] fixedInfo = new byte[52];
        W32(fixedInfo, 0, 0xFEEF04BD);
        W32(fixedInfo, 4, 0x10000);
        W32(fixedInfo, 8, (uint)(version.Major << 16 | version.Minor));
        W32(fixedInfo, 12, (uint)(version.Patch << 16));
        W32(fixedInfo, 16, (uint)(version.Major << 16 | version.Minor));
        W32(fixedInfo, 20, (uint)(version.Patch << 16));
        // .NET ignores all texts if the file version is missing.
        byte[] strings = Block("StringFileInfo", Array.Empty<byte>(), 0, true, Block("040904b0", Array.Empty<byte>(), 0, true,
            TextBlock("FileVersion", $"{version.Major}.{version.Minor}.{version.Patch}"), TextBlock("ProductName", product)));
        byte[] translation = new byte[4];
        W16(translation, 0, 0x409);
        W16(translation, 2, 1200);
        byte[] variables = Block("VarFileInfo", Array.Empty<byte>(), 0, true, Block("Translation", translation, 4, isText: false));
        byte[] info = Block("VS_VERSION_INFO", fixedInfo, 52, false, strings, variables);

        byte[] tree = new byte[88 + info.Length];
        Directory(0, 16, 0x80000000 | 24);
        Directory(24, 1, 0x80000000 | 48);
        Directory(48, 0x409, 72);
        W32(tree, 72, ResourceRva + 88);
        W32(tree, 76, (uint)info.Length);
        info.CopyTo(tree, 88);
        return tree;

        void Directory(int at, int id, uint target)
        {
            W16(tree, at + 14, 1);
            W32(tree, at + 16, (uint)id);
            W32(tree, at + 20, target);
        }
    }

    private static byte[] TextBlock(string key, string text) => Block(key, Encoding.Unicode.GetBytes(text + "\0"), text.Length + 1, isText: true);

    private static byte[] Block(string key, byte[] value, int valueLength, bool isText, params byte[][] children)
    {
        List<byte> data = new(new byte[6]);
        data.AddRange(Encoding.Unicode.GetBytes(key + "\0"));
        Align();
        data.AddRange(value);
        foreach (byte[] child in children)
        {
            Align();
            data.AddRange(child);
        }
        byte[] block = data.ToArray();
        W16(block, 0, block.Length);
        W16(block, 2, valueLength);
        W16(block, 4, isText ? 1 : 0);
        return block;

        void Align()
        {
            while (data.Count % 4 != 0)
                data.Add(0);
        }
    }

    private static void Section(byte[] header, int at, string name, int rva, int size, int offset)
    {
        Encoding.ASCII.GetBytes(name).CopyTo(header, at);
        W32(header, at + 8, (uint)size);
        W32(header, at + 12, (uint)rva);
        W32(header, at + 16, (uint)size);
        W32(header, at + 20, (uint)offset);
        W32(header, at + 36, 0x40000040);
    }

    private static byte[] Pad(byte[] data) => data.Concat(new byte[(FileAlign - data.Length % FileAlign) % FileAlign]).ToArray();

    private static void W16(byte[] data, int at, int value) => BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(at), (ushort)value);

    private static void W32(byte[] data, int at, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(at), value);
}
