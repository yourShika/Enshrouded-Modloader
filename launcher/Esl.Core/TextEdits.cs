using System.Text;
using System.Text.Json;

namespace Esl.Core;

/// <summary>Changes one value of a JSON file of somebody else. Every other byte stays as it is.</summary>
internal static class JsonEdit
{
    /// <summary>The value as it is written in the file, or null if the key is not there.</summary>
    public static string? Get(byte[] json, IReadOnlyList<string> keys) =>
        Find(json, keys) is (int from, int to) ? Encoding.UTF8.GetString(json, from, to - from) : null;

    /// <summary>raw is JSON text. Only a key of the root object is added if it is missing.</summary>
    public static byte[] Set(byte[] json, IReadOnlyList<string> keys, string raw)
    {
        Documents.ParseObject(json);
        if (Find(json, keys) is (int from, int to))
            return Splice(json, from, to, raw);
        if (keys.Count > 1)
            throw new EslException(ExitCode.Usage, $"Die Einstellung „{keys[^1]}“ steht nicht mehr in der Datei. Es wurde nichts geändert.");
        int brace = Array.IndexOf(json, (byte)'{') + 1;
        ReadOnlySpan<byte> rest = json.AsSpan(brace);
        int space = rest.Length - rest.TrimStart(" \t\r\n"u8).Length;
        string name = JsonSerializer.Serialize(keys[0], Documents.Format);
        // A new line looks like the one that follows.
        return rest[space] == '}' ? Splice(json, brace, brace + space, $"\n    {name}: {raw}\n")
            : Splice(json, brace, brace, $"{Encoding.UTF8.GetString(rest[..space])}{name}: {raw},");
    }

    private static (int From, int To)? Find(byte[] json, IReadOnlyList<string> keys)
    {
        int start = json.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.Preamble.Length : 0;
        Utf8JsonReader reader = new(json.AsSpan(start));
        int found = 0;
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject && reader.CurrentDepth == found && found > 0)
                return null;
            if (reader.TokenType != JsonTokenType.PropertyName)
                continue;
            if (!reader.ValueTextEquals(keys[found]))
            {
                reader.Skip();
                continue;
            }
            reader.Read();
            if (++found < keys.Count)
            {
                if (reader.TokenType != JsonTokenType.StartObject)
                    return null;
                continue;
            }
            int from = start + (int)reader.TokenStartIndex;
            reader.Skip();
            return (from, start + (int)reader.BytesConsumed);
        }
        return null;
    }

    private static byte[] Splice(byte[] data, int from, int to, string text) =>
        data[..from].Concat(Encoding.UTF8.GetBytes(text)).Concat(data[to..]).ToArray();
}

/// <summary>One line "key=value". Help: the comment above it. From and To: where the value stands in the text.</summary>
internal sealed record IniLine(string Section, string Key, string Value, string Help, int From, int To);

/// <summary>Reads an INI file and changes one value of it. Comments, order and line ends stay.</summary>
internal static class IniEdit
{
    public static List<IniLine> Read(byte[] ini) => Parse(Decode(ini).Text);

    public static string? Get(byte[] ini, string section, string key) => Find(Read(ini), section, key)?.Value;

    public static byte[] Set(byte[] ini, string section, string key, string value)
    {
        (string text, Encoding encoding) = Decode(ini);
        IniLine line = Find(Parse(text), section, key)
            ?? throw new EslException(ExitCode.Usage, $"Die Einstellung „{key}“ steht nicht mehr in der Datei. Es wurde nichts geändert.");
        if (encoding.GetString(encoding.GetBytes(value)) != value)
            throw new EslException(ExitCode.Usage, $"„{value}“ enthält Zeichen, die diese Datei nicht aufnehmen kann.");
        return encoding.GetBytes(text[..line.From] + value + text[line.To..]);
    }

    // As Windows does it: capitals do not count, and the first of two equal keys is used.
    private static IniLine? Find(List<IniLine> lines, string section, string key) => lines.FirstOrDefault(l =>
        l.Section.Equals(section, StringComparison.OrdinalIgnoreCase) && l.Key.Equals(key, StringComparison.OrdinalIgnoreCase));

    private static List<IniLine> Parse(string text)
    {
        List<IniLine> lines = new();
        List<string> comment = new();
        bool isCommentUsed = false;
        string section = "";
        for (int start = 0, next; start < text.Length; start = next)
        {
            int end = text.IndexOf('\n', start);
            next = end < 0 ? text.Length : end + 1;
            string line = text[start..next].Trim('\uFEFF', ' ', '\t', '\r', '\n');
            if (line.Length > 0 && line[0] is ';' or '#')
            {
                if (isCommentUsed)
                    comment.Clear();
                isCommentUsed = false;
                comment.Add(line.TrimStart(';', '#').Trim());
                continue;
            }
            int equals = text.IndexOf('=', start, next - start);
            if (line.Length == 0 || line[0] == '[' || equals < 0)
            {
                comment.Clear();
                if (line.Length > 1 && line[0] == '[')
                    section = line[1..].Split(']')[0].Trim();
                continue;
            }
            string key = text[start..equals].Trim('\uFEFF', ' ', '\t');
            string value = text[(equals + 1)..next];
            int from = equals + 1 + value.Length - value.TrimStart(' ', '\t').Length;
            int to = Math.Max(from, next - (value.Length - value.TrimEnd().Length));
            string help = string.Join(" ", comment.Where(c => c.Length > 0));
            // One comment may stand above several keys. Then it says which ones it means.
            if (isCommentUsed && !help.Contains(key, StringComparison.OrdinalIgnoreCase))
                help = "";
            isCommentUsed = true;
            if (key.Length > 0 && Find(lines, section, key) == null)
                lines.Add(new IniLine(section, key, text[from..to], help, from, to));
        }
        return lines;
    }

    // Latin-1 keeps every byte, so a file with another encoding is not damaged.
    private static (string Text, Encoding Encoding) Decode(byte[] ini)
    {
        Encoding encoding = ini.AsSpan().StartsWith(Encoding.Unicode.Preamble) ? Encoding.Unicode : Encoding.UTF8;
        string text = encoding.GetString(ini);
        return encoding.GetBytes(text).AsSpan().SequenceEqual(ini) ? (text, encoding) : (Encoding.Latin1.GetString(ini), Encoding.Latin1);
    }
}
