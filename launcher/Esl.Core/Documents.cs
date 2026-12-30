using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;

namespace Esl.Core;

public enum DocumentState
{
    Missing,
    Damaged,
    /// <summary>Written by a newer version. It may be read, but never written.</summary>
    Newer,
    Valid,
}

/// <summary>A JSON file as it was read. Root is set for Newer and Valid.</summary>
public sealed record Document(DocumentState State, JsonObject? Root, string Problem)
{
    public bool IsValid => State == DocumentState.Valid;
}

/// <summary>
/// Reads and writes our JSON files (contracts 5.1): UTF-8 without BOM, unknown keys survive, a damaged
/// file is kept once as "&lt;file&gt;.bad", changes of shared files are merged under a lock.
/// </summary>
public static class Documents
{
    /// <summary>
    /// The loader and the mods read files up to this size (kMaxTextFile, kMaxConfigBytes). They take a larger
    /// one for damaged, so it is never written.
    /// </summary>
    public const int MaxSharedBytes = 1024 * 1024;

    /// <summary>Readable for people: indented, umlauts as they are.</summary>
    public static readonly JsonSerializerOptions Format = new()
    {
        WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>UTC time in the only form that the schemas allow.</summary>
    public static string Now() => DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");

    public static JsonObject ParseObject(ReadOnlySpan<byte> data)
    {
        if (data.StartsWith(Encoding.UTF8.Preamble))
            data = data[Encoding.UTF8.Preamble.Length..];
        try
        {
            StrictUtf8.GetCharCount(data);
            JsonNode? node = JsonNode.Parse(data);
            Touch(node);
            return node as JsonObject ?? throw new JsonException("not an object");
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            throw new JsonException("not UTF-8, a key appears twice or a text holds half an emoji", e);
        }
    }

    /// <summary>Reads a file. Without a schema name only the JSON form is checked. A file above maxBytes counts as damaged.</summary>
    public static Document Read(string path, string? schemaName, int maxBytes = Files.MaxReadBytes)
    {
        for (int attempt = 0; ; ++attempt)
        {
            try
            {
                FileInfo file = new(path);
                if (!file.Exists)
                    return new Document(DocumentState.Missing, null, "Die Datei fehlt.");
                return file.Length > maxBytes
                    ? new Document(DocumentState.Damaged, null, $"Die Datei ist größer als {maxBytes / 1024 / 1024} MB.")
                    : Classify(ParseObject(Files.ReadAll(path, maxBytes)), schemaName);
            }
            catch (JsonException)
            {
                return new Document(DocumentState.Damaged, null, "Die Datei ist kein lesbares JSON.");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Another program is replacing the file right now. That must not look like damage.
                if (attempt == 20)
                    throw new EslException(ExitCode.InternalError, $"„{Path.GetFileName(path)}“ kann nicht gelesen werden: {FileErrors.TextOf(e)}", e);
                Thread.Sleep(10);
            }
        }
    }

    /// <summary>Like Read, but the content must be valid (a newer schema is refused, too).</summary>
    public static JsonObject Require(string path, string schemaName)
    {
        Document document = Read(path, schemaName);
        return document.IsValid ? document.Root!
            : throw new EslException(ExitCode.InternalError, $"„{Path.GetFileName(path)}“ kann nicht verwendet werden: {document.Problem}");
    }

    public static Document Classify(JsonObject root, string? schemaName)
    {
        if (schemaName == null)
            return new Document(DocumentState.Valid, root, "");
        if (root["schema"] is JsonValue value && value.TryGetValue(out long schema) && schema > 1)
            return new Document(DocumentState.Newer, root, "Die Datei stammt von einer neueren Version und wird nur gelesen.");
        List<string> problems = Schemas.Validate(schemaName, root);
        return problems.Count == 0
            ? new Document(DocumentState.Valid, root, "")
            : new Document(DocumentState.Damaged, null, string.Join(" ", problems));
    }

    public static byte[] ToBytes(JsonNode root) => Encoding.UTF8.GetBytes(root.ToJsonString(Format).Replace("\r\n", "\n") + "\n");

    /// <summary>Writes a file that only this program writes. The content must fit the schema.</summary>
    public static void Write(string path, string? schemaName, JsonObject root)
    {
        if (schemaName != null)
            RequireNone(Schemas.Validate(schemaName, root));
        Files.WriteAtomic(path, ToBytes(root));
    }

    /// <summary>Refuses to save content with these problems.</summary>
    internal static void RequireNone(IReadOnlyCollection<string> problems)
    {
        if (problems.Count > 0)
            throw new EslException(ExitCode.Usage, $"Nicht gespeichert, die Angaben sind ungültig. {string.Join(" ", problems)}");
    }

    /// <summary>
    /// Changes a file that several programs write: lock, read again, apply only the own change, count the
    /// revision up, write. The change gets the present content (null if the file is missing) and returns the
    /// new one, or null if there is nothing to do.
    /// </summary>
    public static JsonObject? Change(string path, string schemaName, Func<JsonObject?, JsonObject?> change)
    {
        using FileLock fileLock = FileLock.ForFile(path);
        Document current = Read(path, schemaName);
        if (current.State == DocumentState.Damaged)
            KeepDamaged(path);
        if (current.State is DocumentState.Damaged or DocumentState.Newer)
            throw new EslException(ExitCode.InternalError, $"„{Path.GetFileName(path)}“ wird nicht geändert. {current.Problem}");
        JsonObject? next = change(current.Root);
        if (next != null)
            WriteRevision(path, schemaName, next);
        return next;
    }

    /// <summary>Counts the revision up (if the file has one) and writes. The caller holds the lock.</summary>
    internal static void WriteRevision(string path, string schemaName, JsonObject root)
    {
        if (root["revision"] != null)
            root["revision"] = root.Number("revision") + 1;
        CheckSize(path, root);
        Write(path, schemaName, root);
    }

    /// <summary>Refuses content that the loader or the mod would not read any more.</summary>
    internal static void CheckSize(string path, JsonObject root)
    {
        if (ToBytes(root).Length > MaxSharedBytes)
            throw new EslException(ExitCode.Usage, $"Nicht gespeichert: „{Path.GetFileName(path)}“ wäre dann größer als {MaxSharedBytes / 1024 / 1024} MB, und so große Dateien lesen ESL Loader und die Mods nicht. Bitte zuerst Einträge entfernen.");
    }

    /// <summary>Keeps a damaged file once under "&lt;file&gt;.bad".</summary>
    internal static void KeepDamaged(string path)
    {
        if (File.Exists(path) && !File.Exists(path + ".bad"))
            Files.Copy(path, path + ".bad");
    }

    // JsonNode reports a double key only when an object is used for the first time, and bad text when it is read.
    private static void Touch(JsonNode? node)
    {
        if (node is JsonObject members)
        {
            foreach (KeyValuePair<string, JsonNode?> member in members)
                Touch(member.Value);
        }
        else if (node is JsonArray items)
        {
            foreach (JsonNode? item in items)
                Touch(item);
        }
        else if (node is JsonValue value)
        {
            value.TryGetValue(out string? _);
        }
    }
}

/// <summary>Short access to values of a checked document.</summary>
public static class JsonAccess
{
    public static string Text(this JsonObject o, string key, string fallback = "") =>
        o[key] is JsonValue value && value.TryGetValue(out string? text) ? text : fallback;

    public static bool Flag(this JsonObject o, string key, bool fallback = false) =>
        o[key] is JsonValue value && value.TryGetValue(out bool flag) ? flag : fallback;

    public static long Number(this JsonObject o, string key, long fallback = 0) =>
        o[key] is JsonValue value && (value.TryGetValue(out long number) || TryInt(value, out number)) ? number : fallback;

    // A number that this program has just put in is still an int, one from a file is read as long.
    private static bool TryInt(JsonValue value, out long number)
    {
        bool isInt = value.TryGetValue(out int small);
        number = small;
        return isInt;
    }

    public static JsonObject? Object(this JsonObject o, string key) => o[key] as JsonObject;

    public static IEnumerable<JsonObject> Objects(this JsonObject o, string key) =>
        o[key] is JsonArray items ? items.OfType<JsonObject>() : Enumerable.Empty<JsonObject>();

    public static List<string> Texts(this JsonObject o, string key) =>
        o[key] is JsonArray items
            ? items.OfType<JsonValue>().Select(v => v.TryGetValue(out string? text) ? text : null).OfType<string>().ToList()
            : new List<string>();

    /// <summary>The object under a key; it is added if it is missing.</summary>
    public static JsonObject Child(this JsonObject o, string key)
    {
        if (o[key] is not JsonObject child)
            o[key] = child = new JsonObject();
        return child;
    }

    public static JsonArray List(this JsonObject o, string key)
    {
        if (o[key] is not JsonArray list)
            o[key] = list = new JsonArray();
        return list;
    }

    public static JsonArray ToArray(IEnumerable<string> texts) => new(texts.Select(t => (JsonNode?)JsonValue.Create(t)).ToArray());
}
